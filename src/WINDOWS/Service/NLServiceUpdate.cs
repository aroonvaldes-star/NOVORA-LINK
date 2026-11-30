using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace NOVORA.Service;

/// <summary>
/// Información de una actualización de NOVORA.
/// </summary>
public sealed record NLServiceNovoraUpdateInfo(
    Version Version,
    string TagName,
    string ReleaseName,
    string AssetName,
    string ExpectedSha256,
    Uri DownloadUri,
    string ReleaseUrl,
    string ReleaseNotes = "",
    string? InstalledVersion = null)
{
    /// <summary>
    /// Indica si existe una versión más reciente.
    /// </summary>
    public bool Available => NLServiceReleaseVersion.ShouldOffer(
        InstalledVersion ?? NLServiceReleaseVersion.Installed, TagName);

    public string LatestVersion => NLServiceReleaseVersion.PublicLabel(Version);
}
/// <summary>
/// Comprueba, descarga y prepara la instalación de actualizaciones
/// oficiales de NOVORA.
/// </summary>
public sealed class NLServiceUpdate
{
    private const string Repository =
        "aroonvaldes-star/NOVORA-LINK";

    private const string ReleasesApi =
        "https://api.github.com/repos/aroonvaldes-star/NOVORA-LINK/releases/latest";

    private static readonly HttpClient SharedHttp = CreateHttpClient();
    private readonly HttpClient Http;
    private readonly string _installedVersion;
    private readonly object _startupGate = new();
    private Task<NLServiceNovoraUpdateInfo?>? _startupCheck;

    public NLServiceUpdate() : this(SharedHttp, NLServiceReleaseVersion.Installed) { }

    internal NLServiceUpdate(HttpClient http, string installedVersion)
    {
        Http = http;
        _installedVersion = installedVersion;
    }

    public Version CurrentVersion => ParseVersion(_installedVersion);

    // Cache the startup request, including failures: no timers or automatic retries.
    public Task<NLServiceNovoraUpdateInfo?> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        lock (_startupGate)
            return _startupCheck ??= CheckForUpdateAsync(cancellationToken);
    }
    // ============================================================
    // COMPROBAR ACTUALIZACIÓN
    // ============================================================

    public async Task<NLServiceNovoraUpdateInfo?> CheckForUpdateAsync(
        CancellationToken cancellationToken = default)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        cancellationToken = deadline.Token;
        using var response =
            await Http.GetAsync(
                ReleasesApi,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);

        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;

        response.EnsureSuccessStatusCode();

        await using var stream =
            await response.Content.ReadAsStreamAsync(
                cancellationToken);

        using var document =
            await JsonDocument.ParseAsync(
                stream,
                cancellationToken: cancellationToken);

        var root =
            document.RootElement;

        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("draft", out var draft) || draft.ValueKind != JsonValueKind.False ||
            !root.TryGetProperty("prerelease", out var prerelease) || prerelease.ValueKind != JsonValueKind.False ||
            !root.TryGetProperty("tag_name", out var tagElement) || tagElement.ValueKind != JsonValueKind.String)
            return null;
        var tag = tagElement.GetString() ?? string.Empty;
        if (!NLServiceReleaseVersion.ShouldOffer(_installedVersion, tag)) return null;
        var version = ParseVersion(tag);
        // --------------------------------------------------------
        // NOMBRE DE RELEASE
        // --------------------------------------------------------

        var releaseName =
            root.TryGetProperty(
                    "name",
                    out var nameElement)
                ? nameElement.GetString() ??
                  tag
                : tag;

        // --------------------------------------------------------
        // RELEASE NOTES
        // --------------------------------------------------------

        var releaseNotes =
            root.TryGetProperty(
                    "body",
                    out var bodyElement)
                ? bodyElement.GetString() ??
                  string.Empty
                : string.Empty;

        // --------------------------------------------------------
        // URL DE RELEASE
        // --------------------------------------------------------

        var releaseUrl = $"https://github.com/{Repository}/releases/tag/{Uri.EscapeDataString(tag)}";
        // --------------------------------------------------------
        // ASSETS
        // --------------------------------------------------------

        if (!root.TryGetProperty(
                "assets",
                out var assets) ||
            assets.ValueKind !=
                JsonValueKind.Array)
        {
            return null;
        }

        foreach (var asset in assets.EnumerateArray())
        {
            // ----------------------------------------------------
            // Nombre
            // ----------------------------------------------------

            var assetName =
                asset.TryGetProperty(
                        "name",
                        out var assetNameElement)
                    ? assetNameElement.GetString()
                    : null;

            // ----------------------------------------------------
            // URL
            // ----------------------------------------------------

            var urlText =
                asset.TryGetProperty(
                        "browser_download_url",
                        out var urlElement)
                    ? urlElement.GetString()
                    : null;

            // ----------------------------------------------------
            // SHA-256
            // ----------------------------------------------------

            var digestText =
                asset.TryGetProperty(
                        "digest",
                        out var digestElement)
                    ? digestElement.GetString()
                    : null;

            if (string.IsNullOrWhiteSpace(assetName) ||
                string.IsNullOrWhiteSpace(urlText))
            {
                continue;
            }

            // ----------------------------------------------------
            // Solo instaladores NOVORA
            // ----------------------------------------------------

            var isSetup = IsOfficialInstallerName(assetName);
            if (!isSetup) continue;
            // ----------------------------------------------------
            // HTTPS obligatorio
            // ----------------------------------------------------

            if (!Uri.TryCreate(
                    urlText,
                    UriKind.Absolute,
                    out var downloadUri) ||
                downloadUri.Scheme !=
                    Uri.UriSchemeHttps || !IsOfficialAssetUri(downloadUri, tag, assetName))
            {
                continue;
            }

            // ----------------------------------------------------
            // SHA-256 obligatorio
            // ----------------------------------------------------

            if (!TryParseSha256Digest(
                    digestText,
                    out var expectedSha256))
            {
                continue;
            }

            return new NLServiceNovoraUpdateInfo(
                version,
                tag,
                releaseName,
                assetName,
                expectedSha256,
                downloadUri,
                releaseUrl,
                releaseNotes,
                _installedVersion);
        }

        return null;
    }

    // ============================================================
    // DESCARGAR INSTALADOR
    // ============================================================

    public async Task<string> DownloadInstallerAsync(
        NLServiceNovoraUpdateInfo update,
        IProgress<int>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);

        if (update.DownloadUri.Scheme !=
            Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException(
                "La actualización no utiliza HTTPS.");
        }

        var tempFolder =
            Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                "NOVORA-LINK",
                "Updates");

        Directory.CreateDirectory(
            tempFolder);

        // --------------------------------------------------------
        // Validar nombre de archivo
        // --------------------------------------------------------

        if (!string.Equals(
                Path.GetFileName(update.AssetName),
                update.AssetName,
                StringComparison.Ordinal) ||
            update.AssetName.IndexOfAny(
                Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new InvalidDataException(
                "El nombre del instalador de actualización no es válido.");
        }

        var filePath =
            Path.Combine(
                tempFolder,
                update.AssetName);

        // --------------------------------------------------------
        // Descargar
        // --------------------------------------------------------

        using var response =
            await Http.GetAsync(
                update.DownloadUri,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);

        response.EnsureSuccessStatusCode();

        var total =
            response.Content.Headers.ContentLength;

        await using var input =
            await response.Content.ReadAsStreamAsync(
                cancellationToken);

        await using var output =
            new FileStream(
                filePath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                128 * 1024,
                useAsync: true);

        var buffer =
            new byte[128 * 1024];

        long readTotal = 0;
        int read;

        while (
            (read =
                await input.ReadAsync(
                    buffer.AsMemory(
                        0,
                        buffer.Length),
                    cancellationToken)) > 0)
        {
            await output.WriteAsync(
                buffer.AsMemory(
                    0,
                    read),
                cancellationToken);

            readTotal += read;

            if (total is > 0)
            {
                progress?.Report(
                    (int)Math.Clamp(
                        readTotal * 100L /
                        total.Value,
                        0,
                        100));
            }
        }

        await output.FlushAsync(
            cancellationToken);

        // --------------------------------------------------------
        // SHA-256
        // --------------------------------------------------------

        var actualSha256 =
            await ComputeSha256Async(
                filePath,
                cancellationToken);

        if (!actualSha256.Equals(
                update.ExpectedSha256,
                StringComparison.OrdinalIgnoreCase))
        {
            TryDelete(filePath);

            throw new InvalidDataException(
                "La actualización no coincide con la huella SHA-256 publicada por NOVORA.");
        }

        progress?.Report(100);

        return filePath;
    }

    // ============================================================
    // INSTALAR Y REINICIAR
    // ============================================================

    public async Task InstallAndRestartAsync(
        NLServiceNovoraUpdateInfo update,
        IProgress<int>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);

        // --------------------------------------------------------
        // Descargar
        // --------------------------------------------------------

        var installerPath =
            await DownloadInstallerAsync(
                update,
                progress,
                cancellationToken);

        // --------------------------------------------------------
        // PID actual
        // --------------------------------------------------------

        var processId =
            Environment.ProcessId;

        // --------------------------------------------------------
        // EXE actual
        // --------------------------------------------------------

        var currentExePath =
            Environment.ProcessPath;

        if (string.IsNullOrWhiteSpace(
                currentExePath))
        {
            TryDelete(installerPath);

            throw new InvalidOperationException(
                "NOVORA no pudo determinar la ruta de su ejecutable.");
        }

        // --------------------------------------------------------
        // Crear helper
        // --------------------------------------------------------

        // El hash se vuelve a comprobar en el helper justo antes de ejecutar el instalador.
        string expectedSha256 = update.ExpectedSha256 ?? string.Empty;
        if (!System.Text.RegularExpressions.Regex.IsMatch(
                expectedSha256,
                "^[0-9a-fA-F]{64}$"))
        {
            TryDelete(installerPath);

            throw new InvalidDataException(
                "La huella SHA-256 de la actualización no tiene un formato válido.");
        }

        var helperPath =
            CreateUpdateHelper(
                installerPath,
                currentExePath,
                processId,
                expectedSha256);

        try
        {
            var helperInfo =
                new ProcessStartInfo
                {
                    FileName =
                        "powershell.exe",

                    UseShellExecute =
                        false,

                    CreateNoWindow =
                        true,

                    WindowStyle =
                        ProcessWindowStyle.Hidden
                };

            helperInfo.ArgumentList.Add(
                "-NoProfile");

            helperInfo.ArgumentList.Add(
                "-NonInteractive");

            helperInfo.ArgumentList.Add(
                "-ExecutionPolicy");

            helperInfo.ArgumentList.Add(
                "Bypass");

            helperInfo.ArgumentList.Add(
                "-File");

            helperInfo.ArgumentList.Add(
                helperPath);

            var helper =
                Process.Start(
                    helperInfo);

            if (helper is null)
            {
                throw new InvalidOperationException(
                    "NOVORA no pudo iniciar el proceso de actualización.");
            }
        }
        catch
        {
            TryDelete(helperPath);
            TryDelete(installerPath);

            throw;
        }

        // --------------------------------------------------------
        // El helper espera a que NOVORA termine.
        // --------------------------------------------------------

        Environment.Exit(0);
    }

    // ============================================================
    // CREAR HELPER
    // ============================================================

    private static string CreateUpdateHelper(
        string installerPath,
        string currentExePath,
        int processId,
        string expectedSha256)
    {
        var folder =
            Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                "NOVORA-LINK",
                "Updates");

        Directory.CreateDirectory(
            folder);

        var helperPath =
            Path.Combine(
                folder,
                $"install-{processId}-{Guid.NewGuid():N}.ps1");

        var installer =
            installerPath.Replace(
                "'",
                "''",
                StringComparison.Ordinal);

        var executable =
            currentExePath.Replace(
                "'",
                "''",
                StringComparison.Ordinal);

        var helper =
            helperPath.Replace(
                "'",
                "''",
                StringComparison.Ordinal);

        var script = @"
$ErrorActionPreference = 'Stop'

$pidToWait = __PROCESS_ID__

$installer = '__INSTALLER__'

$novoraExe = '__NOVORA_EXE__'

$helper = '__HELPER__'

$arguments = @(
    '/VERYSILENT'
    '/SUPPRESSMSGBOXES'
    '/NORESTART'
    '/CLOSEAPPLICATIONS'
)

$errorFolder =
    Join-Path `
        $env:LOCALAPPDATA `
        'NOVORA-LINK\Updates'

$errorLog =
    Join-Path `
        $errorFolder `
        'update-error.log'

try {

    if (-not (Test-Path -LiteralPath $errorFolder)) {

        New-Item `
            -ItemType Directory `
            -Path $errorFolder `
            -Force |
            Out-Null
    }

    # ============================================================
    # ESPERAR A NOVORA
    # ============================================================

    $elapsed = 0

    while ($elapsed -lt 60) {

        $process =
            Get-Process `
                -Id $pidToWait `
                -ErrorAction SilentlyContinue

        if (-not $process) {
            break
        }

        Start-Sleep `
            -Seconds 1

        $elapsed++
    }

    # ============================================================
    # CERRAR SI SIGUE ABIERTO
    # ============================================================

    $process =
        Get-Process `
            -Id $pidToWait `
            -ErrorAction SilentlyContinue

    if ($process) {

        try {

            Stop-Process `
                -Id $pidToWait `
                -Force `
                -ErrorAction SilentlyContinue

        }
        catch {
        }

        Start-Sleep `
            -Seconds 2
    }

    # ============================================================
    # COMPROBAR INSTALADOR
    # ============================================================

    if (-not (
        Test-Path `
            -LiteralPath $installer `
            -PathType Leaf
    )) {

        throw (
            'No se encontró el instalador descargado: ' +
            $installer
        )
    }

    # ============================================================
    # BLOQUEAR LECTURA EXCLUSIVA + VERIFICAR HASH Y AUTHENTICODE
    # Mantiene FileShare.Read durante la verificación y ejecución
    # para impedir cualquier sustitución TOCTOU antes de Start-Process.
    # ============================================================

    $lockStream = [System.IO.File]::Open(
        $installer,
        [System.IO.FileMode]::Open,
        [System.IO.FileAccess]::Read,
        [System.IO.FileShare]::Read)

    try {
        $sha = [System.Security.Cryptography.SHA256]::Create()
        try {
            $actualSha256 = [System.BitConverter]::ToString($sha.ComputeHash($lockStream)).Replace('-', '')
        }
        finally {
            $sha.Dispose()
        }

        if ($actualSha256 -ine '__EXPECTED_SHA256__') {
            throw 'El instalador no coincide con la huella SHA-256 publicada; no se ejecuta.'
        }

        $installerSig = Get-AuthenticodeSignature -LiteralPath $installer
        if ($installerSig.Status -in @('HashMismatch', 'NotTrusted', 'Incompatible')) {
            throw ('Firma Authenticode inválida en el instalador: ' + $installerSig.Status)
        }

        $requireSigned = ($env:NOVORA_REQUIRE_AUTHENTICODE -eq '1')
        if ((Test-Path -LiteralPath $novoraExe -PathType Leaf)) {
            $currentSig = Get-AuthenticodeSignature -LiteralPath $novoraExe
            if ($currentSig.Status -eq 'Valid') {
                if ($installerSig.Status -ne 'Valid' -or
                    $installerSig.SignerCertificate.Subject -ne $currentSig.SignerCertificate.Subject) {
                    throw 'El instalador no está firmado por el mismo certificado Authenticode que la aplicación actual.'
                }
            }
            elseif ($requireSigned -and $installerSig.Status -ne 'Valid') {
                throw 'Se exige firma Authenticode válida para ejecutar el instalador.'
            }
        }
        elseif ($requireSigned -and $installerSig.Status -ne 'Valid') {
            throw 'Se exige firma Authenticode válida para ejecutar el instalador.'
        }

        # ============================================================
        # INSTALAR (con $lockStream retenido en FileShare.Read)
        # ============================================================

        $installProcess =
            Start-Process `
                -FilePath $installer `
                -ArgumentList $arguments `
                -Wait `
                -PassThru
    }
    finally {
        $lockStream.Dispose()
    }

    if ($installProcess.ExitCode -ne 0) {

        throw (
            'El instalador terminó con código ' +
            $installProcess.ExitCode
        )
    }

    # ============================================================
    # ESPERAR INSTALACIÓN
    # ============================================================

    Start-Sleep `
        -Seconds 2

    # ============================================================
    # INICIAR NOVORA ORIGINAL
    # ============================================================

    if (
        Test-Path `
            -LiteralPath $novoraExe `
            -PathType Leaf
    ) {

        $workingDirectory =
            Split-Path `
                -Path $novoraExe `
                -Parent

        Start-Process `
            -FilePath $novoraExe `
            -WorkingDirectory $workingDirectory
    }
    else {

        # ========================================================
        # FALLBACK
        # ========================================================

        $possiblePaths = @(
            (
                Join-Path `
                    $env:ProgramFiles `
                    'NOVORA\NOVORA-LINK.exe'
            ),
            (
                Join-Path `
                    $env:LOCALAPPDATA `
                    'Programs\NOVORA\NOVORA-LINK.exe'
            )
        )

        $foundExe = $null

        foreach ($path in $possiblePaths) {

            if (
                Test-Path `
                    -LiteralPath $path `
                    -PathType Leaf
            ) {

                $foundExe = $path
                break
            }
        }

        if ($foundExe) {

            $workingDirectory =
                Split-Path `
                    -Path $foundExe `
                    -Parent

            Start-Process `
                -FilePath $foundExe `
                -WorkingDirectory $workingDirectory
        }
        else {

            Add-Content `
                -LiteralPath $errorLog `
                -Value 'NOVORA-LINK.exe no fue encontrado después de la instalación.'
        }
    }
}
catch {

    Add-Content `
        -LiteralPath $errorLog `
        -Value (
            (
                Get-Date `
                    -Format 'yyyy-MM-dd HH:mm:ss'
            ) +
            ' - ' +
            $_.Exception.Message
        )
}
finally {

    Start-Sleep `
        -Seconds 2

    Remove-Item `
        -LiteralPath $installer `
        -Force `
        -ErrorAction SilentlyContinue

    Remove-Item `
        -LiteralPath $helper `
        -Force `
        -ErrorAction SilentlyContinue
}
";

        script =
            script.Replace(
                "__PROCESS_ID__",
                processId.ToString(
                    System.Globalization.CultureInfo.InvariantCulture),
                StringComparison.Ordinal);

        script =
            script.Replace(
                "__INSTALLER__",
                installer,
                StringComparison.Ordinal);

        script =
            script.Replace(
                "__NOVORA_EXE__",
                executable,
                StringComparison.Ordinal);

        script =
            script.Replace(
                "__HELPER__",
                helper,
                StringComparison.Ordinal);

        // Validado como 64 hex antes de llegar aquí; nunca se inserta texto libre en el script.
        script =
            script.Replace(
                "__EXPECTED_SHA256__",
                expectedSha256.ToLowerInvariant(),
                StringComparison.Ordinal);

        File.WriteAllText(
            helperPath,
            script,
            new UTF8Encoding(false));

        return helperPath;
    }

    // ============================================================
    // SHA-256
    // ============================================================

    private static bool TryParseSha256Digest(
        string? digest,
        out string sha256)
    {
        sha256 = string.Empty;

        if (string.IsNullOrWhiteSpace(digest))
        {
            return false;
        }

        const string prefix =
            "sha256:";

        if (!digest.StartsWith(
                prefix,
                StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var value =
            digest[prefix.Length..]
                .Trim();

        if (value.Length != 64)
        {
            return false;
        }

        foreach (var c in value)
        {
            if (!Uri.IsHexDigit(c))
            {
                return false;
            }
        }

        sha256 = value;

        return true;
    }

    private static async Task<string> ComputeSha256Async(
        string filePath,
        CancellationToken cancellationToken)
    {
        await using var stream =
            new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                128 * 1024,
                useAsync: true);

        using var sha =
            SHA256.Create();

        var hash =
            await sha.ComputeHashAsync(
                stream,
                cancellationToken);

        return Convert.ToHexString(hash)
            .ToLowerInvariant();
    }

    // ============================================================
    // VERSIÓN
    // ============================================================

    private static Version ParseVersion(string tag) =>
        NLServiceReleaseVersion.TryParse(tag, out var version, out _) ? version : new Version(0, 0, 0, 0);

    internal static bool IsOfficialInstallerName(string name)
    {
        if (Path.GetFileName(name) != name || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name.Contains("arm", StringComparison.OrdinalIgnoreCase) || name.Contains("x86", StringComparison.OrdinalIgnoreCase))
            return false;
        return (name.StartsWith("NOVORA-Setup-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) ||
            (name.StartsWith("NOVORA-LINK-", StringComparison.OrdinalIgnoreCase) &&
             (name.EndsWith("-Setup-x64.exe", StringComparison.OrdinalIgnoreCase) || name.EndsWith("_Setup.exe", StringComparison.OrdinalIgnoreCase)));
    }

    private static bool IsOfficialAssetUri(Uri uri, string tag, string name) =>
        uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && string.IsNullOrEmpty(uri.UserInfo) &&
        uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) &&
        uri.AbsolutePath.Equals($"/{Repository}/releases/download/{Uri.EscapeDataString(tag)}/{Uri.EscapeDataString(name)}", StringComparison.Ordinal) &&
        string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment);
    // ============================================================
    // HTTP
    // ============================================================

    private static HttpClient CreateHttpClient()
    {
        var client =
            new HttpClient
            {
                Timeout =
                    TimeSpan.FromSeconds(30)
            };

        client.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue(
                "NOVORA",
                "1.4"));

        client.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue(
                "application/vnd.github+json"));

        client.DefaultRequestHeaders.Add(
            "X-GitHub-Api-Version",
            "2022-11-28");

        return client;
    }

    // ============================================================
    // LIMPIEZA
    // ============================================================

    private static void TryDelete(
        string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // No hacer nada si no puede eliminarse.
        }
    }
}
