using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace NOVORA.LinkEngine.Metrics;

public sealed record LESpeedTestResult(DateTimeOffset SampledAtUtc, string Transport,
    double DownloadMbps, double UploadMbps, double LatencyMs, double JitterMs,
    string SessionId);
public sealed record LEInternetSpeedTestResult(DateTimeOffset SampledAtUtc, string Transport,
    double DownloadMbps, double UploadMbps, double LatencyMs, double JitterMs,
    string Provider, string SessionId);

// The browser reaches 10.0.2.2 through the Android VPN. NovoraRelay maps only
// this test port to the PC loopback listener; it never exposes this listener on LAN.
public sealed class LESpeedTestServer : IDisposable
{
    public const int Port = 28085;
    private readonly TcpListener _listener = new(IPAddress.Loopback, Port);
    private readonly CancellationTokenSource _stop = new();
    private sealed record TestSession(string Token, string Transport, string Id, DateTimeOffset Expires);
    private TestSession? _session;
    public string? CurrentTestId => Volatile.Read(ref _session)?.Id;
    public void Invalidate() => Volatile.Write(ref _session, null);
    private bool _started;
    public event EventHandler<LESpeedTestResult>? ResultReceived;
    public event EventHandler<LEInternetSpeedTestResult>? InternetResultReceived;

    public string Begin(string transport)
    {
        if (transport is not ("USB" or "LAN"))
            throw new ArgumentException("Transporte LE no válido.", nameof(transport));
        if (!_started)
        {
            _listener.Start();
            _started = true;
            _ = Task.Run(AcceptAsync);
        }
        var session = new TestSession(Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)),
            transport, Guid.NewGuid().ToString("N"), DateTimeOffset.UtcNow.AddMinutes(5));
        Volatile.Write(ref _session, session);
        return $"http://10.0.2.2:{Port}/{session.Token}/";
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                TcpClient client = await _listener.AcceptTcpClientAsync(_stop.Token);
                _ = Task.Run(() => HandleAsync(client));
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { break; }
            catch (SocketException) when (_stop.IsCancellationRequested) { break; }
        }
    }

    private async Task HandleAsync(TcpClient client)
    {
        using (client)
        {
            client.NoDelay = true;
            client.ReceiveTimeout = client.SendTimeout = 25000;
            await using NetworkStream stream = client.GetStream();
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                string request = await ReadLineAsync(stream, 2048, timeout.Token);
                string[] parts = request.Split(' ');
                if (parts.Length < 2) return;
                int contentLength = 0;
                for (int i = 0; i < 80; i++)
                {
                    string line = await ReadLineAsync(stream, 8192, timeout.Token);
                    if (line.Length == 0) break;
                    if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                        int.TryParse(line[15..].Trim(), NumberStyles.None,
                            CultureInfo.InvariantCulture, out contentLength);
                }
                var session = Volatile.Read(ref _session);
                string prefix = "/" + session?.Token + "/";
                if (session is null || DateTimeOffset.UtcNow > session.Expires || !parts[1].StartsWith(prefix, StringComparison.Ordinal))
                {
                    // Drain only small result bodies before closing, so a rejected late
                    // POST receives its 404 instead of a TCP reset with unread bytes.
                    if (contentLength is > 0 and <= 4096)
                        await stream.ReadExactlyAsync(new byte[contentLength], timeout.Token);
                    await RespondAsync(stream, 404, "text/plain", Encoding.UTF8.GetBytes("No disponible"), timeout.Token);
                    return;
                }
                string[] actionAndQuery = parts[1][prefix.Length..].Split('?', 2);
                string action = actionAndQuery[0];
                string query = actionAndQuery.Length > 1 ? actionAndQuery[1] : string.Empty;
                if (parts[0] == "GET" && action == "")
                    await RespondAsync(stream, 200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(Page), timeout.Token);
                else if (parts[0] == "GET" && action == "ping")
                    await RespondAsync(stream, 200, "text/plain", [1], timeout.Token);
                else if (parts[0] == "GET" && action == "download")
                    await DownloadAsync(stream, ParseDownloadBytes(query), timeout.Token);
                else if (parts[0] == "POST" && action == "upload" && contentLength is > 0 and <= MaxTestBytes)
                {
                    byte[] buffer = new byte[65536];
                    int left = contentLength;
                    while (left > 0)
                    {
                        int count = await stream.ReadAsync(buffer.AsMemory(0, Math.Min(left, buffer.Length)), timeout.Token);
                        if (count == 0) return;
                        left -= count;
                    }
                    await RespondAsync(stream, 200, "text/plain", [1], timeout.Token);
                }
                else if (parts[0] == "POST" && action == "result" && contentLength is > 0 and <= 4096)
                {
                    byte[] body = new byte[contentLength];
                    await stream.ReadExactlyAsync(body, timeout.Token);
                    var numbers = JsonSerializer.Deserialize<double[]>(body);
                    if (numbers is not { Length: 4 } || numbers.Any(x => !double.IsFinite(x) || x < 0 || x > 100000))
                        return;
                    if (!ReferenceEquals(session, Volatile.Read(ref _session))) return;
                    var result = new LESpeedTestResult(DateTimeOffset.UtcNow, session.Transport,
                        numbers[0], numbers[1], numbers[2], numbers[3], session.Id);
                    ResultReceived?.Invoke(this, result);
                    await RespondAsync(stream, 200, "text/plain", Encoding.UTF8.GetBytes("Recibido para esta sesión"), timeout.Token);
                }
                else if (parts[0] == "POST" && action == "result-internet" && contentLength is > 0 and <= 4096)
                {
                    byte[] body = new byte[contentLength];
                    await stream.ReadExactlyAsync(body, timeout.Token);
                    var numbers = JsonSerializer.Deserialize<double[]>(body);
                    if (numbers is not { Length: 4 } || numbers.Any(x => !double.IsFinite(x) || x < 0 || x > 100000))
                        return;
                    if (!ReferenceEquals(session, Volatile.Read(ref _session))) return;
                    var result = new LEInternetSpeedTestResult(DateTimeOffset.UtcNow, session.Transport,
                        numbers[0], numbers[1], numbers[2], numbers[3], "Cloudflare", session.Id);
                    InternetResultReceived?.Invoke(this, result);
                    await RespondAsync(stream, 200, "text/plain", Encoding.UTF8.GetBytes("Recibido para esta sesión"), timeout.Token);
                }
                else await RespondAsync(stream, 404, "text/plain", Encoding.UTF8.GetBytes("No disponible"), timeout.Token);
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or JsonException or SocketException)
            {
                // The browser can cancel an individual measurement without stopping LE.
            }
        }
    }

    private const int TestBytes = 8 * 1024 * 1024;
    private const int MaxTestBytes = 16 * 1024 * 1024;
    private static int ParseDownloadBytes(string query)
    {
        foreach (string pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            if (pair.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(pair[6..], NumberStyles.None, CultureInfo.InvariantCulture, out int requested))
                return Math.Clamp(requested, 1024, MaxTestBytes);
        }
        return TestBytes;
    }
    private static async Task DownloadAsync(Stream stream, int totalBytes, CancellationToken token)
    {
        await WriteHeaderAsync(stream, 200, "application/octet-stream", totalBytes, token);
        byte[] chunk = new byte[65536];
        for (int remaining = totalBytes; remaining > 0;)
        {
            int toWrite = Math.Min(remaining, chunk.Length);
            await stream.WriteAsync(chunk.AsMemory(0, toWrite), token);
            remaining -= toWrite;
        }
    }
    private static async Task RespondAsync(Stream stream, int status, string type, byte[] body, CancellationToken token)
    {
        await WriteHeaderAsync(stream, status, type, body.Length, token);
        await stream.WriteAsync(body, token);
    }
    private static Task WriteHeaderAsync(Stream stream, int status, string type, int length, CancellationToken token) =>
        stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status} {(status == 200 ? "OK" : "Not Found")}\r\n" +
            $"Content-Type: {type}\r\nContent-Length: {length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n"), token).AsTask();
    private static async Task<string> ReadLineAsync(Stream stream, int max, CancellationToken token)
    {
        byte[] one = new byte[1];
        var buffer = new List<byte>();
        while (buffer.Count < max)
        {
            if (await stream.ReadAsync(one, token) == 0) throw new EndOfStreamException();
            if (one[0] == '\n') return Encoding.ASCII.GetString(buffer.ToArray()).TrimEnd('\r');
            buffer.Add(one[0]);
        }
        throw new InvalidDataException("Encabezado HTTP demasiado largo.");
    }
    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
        _stop.Dispose();
    }

    private const string Page = """
<!doctype html><html lang="es"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>NOVORA LinkEngine · SpeedTest</title>
<style>
:root{--bg:#0b1120;--card:#131c31;--border:#233354;--text:#f1f5f9;--muted:#94a3b8;--accent:#3b82f6;--accent2:#22c55e;--warn:#fbbf24}
*{box-sizing:border-box}
body{margin:0;font:15px/1.5 system-ui,-apple-system,Segoe UI,Roboto,sans-serif;background:radial-gradient(circle at top,#162447,var(--bg) 62%);color:var(--text);min-height:100vh;padding:20px 14px}
.wrap{max-width:620px;margin:0 auto}
.card{background:var(--card);border:1px solid var(--border);border-radius:14px;padding:18px;box-shadow:0 12px 30px rgba(0,0,0,.35)}
.eyebrow{font-size:11px;font-weight:700;letter-spacing:.08em;color:var(--accent);text-transform:uppercase;margin-bottom:4px}
h1{margin:0 0 6px;font-size:22px}
.lead{margin:0 0 16px;color:var(--muted);font-size:13px}
.actions{display:grid;grid-template-columns:1fr 1fr;gap:10px;margin-bottom:16px}
@media(max-width:460px){.actions{grid-template-columns:1fr}}
button{padding:13px 14px;border:1px solid var(--border);border-radius:10px;background:#1b2946;color:var(--text);font-weight:700;font-size:14px;cursor:pointer}
button.primary{background:var(--accent);border-color:#60a5fa;color:#fff}
button:disabled{opacity:.55;cursor:wait}
.stage{display:flex;justify-content:space-between;align-items:center;font-size:12px;color:var(--muted);margin-bottom:6px}
.bar{height:8px;background:#0b1222;border-radius:999px;overflow:hidden;border:1px solid var(--border);margin-bottom:16px}
.bar>i{display:block;height:100%;width:0;background:linear-gradient(90deg,var(--accent),var(--accent2));transition:width .25s ease}
.grid{display:grid;grid-template-columns:repeat(2,1fr);gap:10px;margin-bottom:14px}
.metric{background:#0e1628;border:1px solid var(--border);border-radius:10px;padding:10px 12px}
.metric span{display:block;font-size:11px;color:var(--muted);text-transform:uppercase;letter-spacing:.05em}
.metric strong{display:block;font-size:20px;margin-top:2px}
.note{font-size:12px;color:var(--muted);min-height:18px}
.note a{color:#7cb6ff}
</style>
<div class="wrap"><div class="card">
<div class="eyebrow">NOVORA-LINK · LinkEngine</div>
<h1>Medición de velocidad y latencia</h1>
<p class="lead">Pruebas adaptativas acotadas por tiempo (hasta 4.5 s) enviadas directamente a tu sesión actual de NOVORA PC.</p>
<label style="display:flex;align-items:center;gap:8px;font-size:13px;color:var(--muted);margin-bottom:12px;cursor:pointer">
  <input id="bidir" type="checkbox" checked> Medición bidireccional simultánea (Descarga + Subida al mismo tiempo)
</label>
<div class="actions">
  <button id="internet" class="primary">Medir Internet por LE</button>
  <button id="start">Medir túnel PC ↔ Android</button>
</div>
<div class="stage"><span id="phase">Listo para iniciar</span><span id="pct">0%</span></div>
<div class="bar"><i id="fill"></i></div>
<div class="grid">
  <div class="metric"><span>Descarga</span><strong id="m-down">— Mbps</strong></div>
  <div class="metric"><span>Subida</span><strong id="m-up">— Mbps</strong></div>
  <div class="metric"><span>Latencia HTTP</span><strong id="m-lat">— ms</strong></div>
  <div class="metric"><span>Variación (Jitter)</span><strong id="m-jit">— ms</strong></div>
</div>
<div id="result" class="note">Sin historial automático: el resultado se borra al cerrar la sesión.</div>
</div></div>
<script>
const base=location.pathname;
const el=id=>document.getElementById(id);
const setBar=(pct,label)=>{el('fill').style.width=pct+'%';el('pct').textContent=pct+'%';el('phase').textContent=label};
const fmtMbps=v=>v==null?'— Mbps':(v>0&&v<1?v.toFixed(2):v.toFixed(1))+' Mbps';
const setMetrics=(d,u,l,j)=>{el('m-down').textContent=fmtMbps(d);el('m-up').textContent=fmtMbps(u);el('m-lat').textContent=l!=null?l.toFixed(1)+' ms':'— ms';el('m-jit').textContent=j!=null?j.toFixed(1)+' ms':'— ms'};
const setBusy=busy=>{el('start').disabled=busy;el('internet').disabled=busy};
async function measureDown(cfg,budgetMs,onProgress){
  let total=0,t0=performance.now();
  const ac=new AbortController();
  const timer=setTimeout(()=>ac.abort(),budgetMs+1500);
  try{
    while(performance.now()-t0<budgetMs){
      const chunkBytes=total<1048576?2097152:4194304;
      const res=await fetch(cfg.downUrl(chunkBytes),{cache:'no-store',signal:ac.signal});
      if(!res.ok)throw Error('Descarga');
      if(res.body&&res.body.getReader){
        const rd=res.body.getReader();
        while(true){
          const {done,value}=await rd.read();
          if(done)break;
          total+=value.byteLength;
          if(onProgress)onProgress(total*8/Math.max(1,performance.now()-t0)/1000);
          if(performance.now()-t0>=budgetMs){ac.abort();break}
        }
      }else{
        const buf=await res.arrayBuffer();
        total+=buf.byteLength;
        if(onProgress)onProgress(total*8/Math.max(1,performance.now()-t0)/1000);
      }
      if(performance.now()-t0>=budgetMs)break;
    }
  }catch(e){
    if(e.name!=='AbortError'||total===0)throw e;
  }finally{clearTimeout(timer)}
  if(total===0)throw Error('Descarga sin datos');
  return total*8/Math.max(1,performance.now()-t0)/1000;
}
async function measureUp(cfg,budgetMs,onProgress){
  const ac=new AbortController();
  const timer=setTimeout(()=>ac.abort(),budgetMs+5000);
  let total=0,chunkSize=32768,t0=performance.now();
  try{
    await fetch(cfg.upUrl,{method:'POST',body:new Uint8Array(1024),signal:ac.signal}).then(r=>{if(cfg.readUp)return r.arrayBuffer()});
    t0=performance.now();
    while(performance.now()-t0<budgetMs){
      const payload=new Uint8Array(chunkSize);
      const tc=performance.now();
      const res=await fetch(cfg.upUrl,{method:'POST',body:payload,signal:ac.signal});
      if(!res.ok)throw Error('Subida');
      if(cfg.readUp)await res.arrayBuffer();
      const dt=performance.now()-tc;
      total+=payload.byteLength;
      if(onProgress)onProgress(total*8/Math.max(1,performance.now()-t0)/1000);
      if(dt<300&&chunkSize<1048576)chunkSize*=2;
    }
  }catch(e){
    if(e.name!=='AbortError'||total===0)throw e;
  }finally{clearTimeout(timer)}
  if(total===0)throw Error('Subida sin datos');
  return total*8/Math.max(1,performance.now()-t0)/1000;
}
async function runMeasure(cfg){
  const bidir=el('bidir').checked;
  setBusy(true);setMetrics(null,null,null,null);el('result').textContent=cfg.intro;
  try{
    setBar(12,'Midiendo latencia y jitter…');
    await fetch(cfg.pingWarm,{cache:'no-store'}).then(r=>r.arrayBuffer());
    let p=[];for(let i=0;i<5;i++){let t=performance.now();let r=await fetch(cfg.pingUrl(i),{cache:'no-store'});if(!r.ok)throw Error('Ping');await r.arrayBuffer();p.push(performance.now()-t)}
    let lat=p.reduce((a,b)=>a+b,0)/p.length;
    let jit=p.slice(1).reduce((a,b,i)=>a+Math.abs(b-p[i]),0)/(p.length-1);
    setMetrics(null,null,lat,jit);
    let down=0,up=0;
    if(bidir){
      setBar(45,'Midiendo descarga y subida simultáneas (bidireccional)…');
      [down,up]=await Promise.all([
        measureDown(cfg,5000,v=>{down=v;setMetrics(down,up||null,lat,jit)}),
        measureUp(cfg,5000,v=>{up=v;setMetrics(down||null,up,lat,jit)})
      ]);
    }else{
      setBar(38,'Midiendo descarga…');
      down=await measureDown(cfg,5000,v=>setMetrics(v,null,lat,jit));
      setMetrics(down,null,lat,jit);setBar(70,'Midiendo subida…');
      up=await measureUp(cfg,5000,v=>setMetrics(down,v,lat,jit));
    }
    setMetrics(down,up,lat,jit);setBar(92,'Enviando resultado a NOVORA PC…');
    let saved=await fetch(base+cfg.saveAction,{method:'POST',body:JSON.stringify([down,up,lat,jit])});
    if(!saved.ok)throw Error('Enviar resultado');
    setBar(100,cfg.doneTitle);
    el('result').textContent=cfg.doneNote+(bidir?' (Bidireccional simultáneo)':' (Secuencial)');
  }catch(e){
    setBar(0,'Prueba interrumpida');
    if(cfg.fallbackLink){
      el('result').innerHTML='Internet no disponible: '+String(e.message).replace(/[&<>]/g,'')+' · <a href="https://speed.cloudflare.com/">Abrir Cloudflare</a>';
    }else{
      el('result').textContent='Prueba incompleta: '+e.message;
    }
  }finally{setBusy(false)}
}
el('start').onclick=()=>runMeasure({
  intro:'Evaluando enlace directo PC ↔ Android…',
  pingWarm:base+'ping?warm=1',pingUrl:i=>base+'ping?i='+i,
  downUrl:b=>base+'download?bytes='+b,upUrl:base+'upload',
  readUp:false,saveAction:'result',doneTitle:'Túnel PC ↔ Android completado',
  doneNote:'Resultado enviado a la sesión actual de NOVORA PC.',fallbackLink:false
});
el('internet').onclick=()=>runMeasure({
  intro:'Evaluando salida a Internet por LE (Cloudflare)…',
  pingWarm:'https://speed.cloudflare.com/__down?bytes=0&warm=1',
  pingUrl:i=>'https://speed.cloudflare.com/__down?bytes=0&i='+i,
  downUrl:b=>'https://speed.cloudflare.com/__down?bytes='+b,
  upUrl:'https://speed.cloudflare.com/__up',
  readUp:true,saveAction:'result-internet',doneTitle:'Internet por LE (Cloudflare) completado',
  doneNote:'Resultado enviado a la sesión actual de NOVORA PC.',fallbackLink:true
});
const mode=new URLSearchParams(location.search).get('mode');
if(mode==='internet')el('internet').click();else if(mode==='tunnel')el('start').click();
</script></html>
""";
}
