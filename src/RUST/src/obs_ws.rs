use base64::Engine;
use rand::Rng;
use serde_json::{json, Value};
use sha2::{Digest, Sha256};
use std::time::Duration;
use tokio::io::{AsyncBufReadExt, AsyncReadExt, AsyncWriteExt, BufReader};
use tokio::net::TcpStream;

#[derive(Debug, Clone, Default)]
#[allow(dead_code)]
pub struct ObsStatusSnapshot {
    pub connected: bool,
    pub obs_ws_version: String,
    pub stream_active: bool,
    pub record_active: bool,
    pub timecode: String,
    pub active_fps: f32,
    pub bitrate_kbps: f32,
    pub skipped_frames: u64,
    pub total_frames: u64,
    pub output_bytes: u64,
}

/// Pure-Rust RFC 6455 WebSocket client implementing OBS WebSocket v5 (Hello -> SHA-256 Identify -> Request).
pub struct ObsWebSocketClient {
    reader: BufReader<tokio::net::tcp::OwnedReadHalf>,
    writer: tokio::net::tcp::OwnedWriteHalf,
    next_id: u64,
    pub obs_ws_version: String,
}

impl ObsWebSocketClient {
    pub async fn connect(host: &str, port: u16, password: &str) -> Result<Self, String> {
        let addr = format!("{}:{}", host.trim(), port);
        let stream = tokio::time::timeout(Duration::from_secs(4), TcpStream::connect(&addr))
            .await
            .map_err(|_| format!("Tiempo agotado conectando a OBS WebSocket ({})", addr))?
            .map_err(|e| format!("No se pudo conectar a OBS WebSocket ({}): {}", addr, e))?;
        let _ = stream.set_nodelay(true);

        let (read_half, mut write_half) = stream.into_split();
        let mut reader = BufReader::new(read_half);

        // RFC 6455 HTTP Upgrade handshake
        let key_bytes: [u8; 16] = rand::thread_rng().gen();
        let ws_key = base64::engine::general_purpose::STANDARD.encode(key_bytes);
        let req = format!(
            "GET / HTTP/1.1\r\nHost: {}\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Key: {}\r\nSec-WebSocket-Version: 13\r\n\r\n",
            addr, ws_key
        );
        write_half
            .write_all(req.as_bytes())
            .await
            .map_err(|e| format!("Error enviando handshake WS: {}", e))?;
        write_half.flush().await.map_err(|e| e.to_string())?;

        // Read HTTP response headers
        let mut status_line = String::new();
        reader
            .read_line(&mut status_line)
            .await
            .map_err(|e| format!("Error leyendo respuesta OBS WS: {}", e))?;
        if !status_line.contains("101") {
            return Err(format!("OBS rechazó el upgrade WebSocket: {}", status_line.trim()));
        }
        loop {
            let mut line = String::new();
            let n = reader.read_line(&mut line).await.map_err(|e| e.to_string())?;
            if n == 0 || line == "\r\n" || line == "\n" {
                break;
            }
        }

        let mut client = Self {
            reader,
            writer: write_half,
            next_id: 1,
            obs_ws_version: String::new(),
        };

        // 1. Expect Op 0: Hello
        let hello = client.recv_json().await?;
        let op = hello.get("op").and_then(Value::as_i64).unwrap_or(-1);
        if op != 0 {
            return Err(format!("OBS WebSocket esperaba Hello (op=0), recibió op={}", op));
        }
        let d = hello.get("d").cloned().unwrap_or(Value::Null);
        client.obs_ws_version = d
            .get("obsWebSocketVersion")
            .and_then(Value::as_str)
            .unwrap_or("5.x")
            .to_string();

        // 2. Send Op 1: Identify (with SHA-256 auth when OBS requires authentication)
        let mut identify_d = json!({ "rpcVersion": 1 });
        if let Some(auth) = d.get("authentication") {
            let salt = auth.get("salt").and_then(Value::as_str).unwrap_or("");
            let challenge = auth.get("challenge").and_then(Value::as_str).unwrap_or("");
            if !salt.is_empty() && !challenge.is_empty() {
                if password.is_empty() {
                    return Err("OBS WebSocket requiere contraseña de autenticación.".to_string());
                }
                let auth_str = compute_obs_v5_auth(password, salt, challenge);
                identify_d["authentication"] = Value::String(auth_str);
            }
        }
        client.send_json(&json!({ "op": 1, "d": identify_d })).await?;

        // 3. Expect Op 2: Identified
        let identified = client.recv_json().await?;
        let id_op = identified.get("op").and_then(Value::as_i64).unwrap_or(-1);
        if id_op != 2 {
            return Err("Autenticación rechazada por OBS WebSocket v5 (verifica la contraseña).".to_string());
        }

        Ok(client)
    }

    pub async fn request(&mut self, request_type: &str, request_data: Option<Value>) -> Result<Value, String> {
        let req_id = format!("nv-{}", self.next_id);
        self.next_id += 1;

        let mut d = json!({
            "requestType": request_type,
            "requestId": req_id,
        });
        if let Some(data) = request_data {
            d["requestData"] = data;
        }
        self.send_json(&json!({ "op": 6, "d": d })).await?;

        // Wait for matching Op 7 RequestResponse (skipping any Op 5 events)
        for _ in 0..32 {
            let msg = self.recv_json().await?;
            let op = msg.get("op").and_then(Value::as_i64).unwrap_or(-1);
            if op == 7 {
                let rd = msg.get("d").cloned().unwrap_or(Value::Null);
                if rd.get("requestId").and_then(Value::as_str) == Some(req_id.as_str()) {
                    let ok = rd
                        .get("requestStatus")
                        .and_then(|s| s.get("result"))
                        .and_then(Value::as_bool)
                        .unwrap_or(false);
                    if !ok {
                        let comment = rd
                            .get("requestStatus")
                            .and_then(|s| s.get("comment"))
                            .and_then(Value::as_str)
                            .unwrap_or("Error en solicitud OBS");
                        return Err(format!("OBS {}: {}", request_type, comment));
                    }
                    return Ok(rd.get("responseData").cloned().unwrap_or(Value::Null));
                }
            }
        }
        Err(format!("Sin respuesta de OBS para {}", request_type))
    }

    pub async fn query_status(&mut self) -> Result<ObsStatusSnapshot, String> {
        let stream = self.request("GetStreamStatus", None).await?;
        let stats = self.request("GetStats", None).await.unwrap_or(Value::Null);
        let rec = self.request("GetRecordStatus", None).await.unwrap_or(Value::Null);

        let stream_active = stream.get("outputActive").and_then(Value::as_bool).unwrap_or(false);
        let record_active = rec.get("outputActive").and_then(Value::as_bool).unwrap_or(false);
        let timecode = stream
            .get("outputTimecode")
            .and_then(Value::as_str)
            .filter(|s| !s.is_empty() && stream_active)
            .or_else(|| rec.get("outputTimecode").and_then(Value::as_str))
            .unwrap_or("00:00:00")
            .split('.')
            .next()
            .unwrap_or("00:00:00")
            .to_string();
        let active_fps = stats.get("activeFps").and_then(Value::as_f64).unwrap_or(0.0) as f32;
        let output_bytes = stream.get("outputBytes").and_then(Value::as_u64).unwrap_or(0);
        let duration_ms = stream.get("outputDuration").and_then(Value::as_u64).unwrap_or(0);
        let bitrate_kbps = if duration_ms > 500 && output_bytes > 0 {
            (output_bytes as f64 * 8.0 / duration_ms as f64) as f32
        } else {
            0.0
        };
        let skipped_frames = stream
            .get("outputSkippedFrames")
            .and_then(Value::as_u64)
            .unwrap_or(0);
        let total_frames = stream
            .get("outputTotalFrames")
            .and_then(Value::as_u64)
            .unwrap_or(0);

        Ok(ObsStatusSnapshot {
            connected: true,
            obs_ws_version: self.obs_ws_version.clone(),
            stream_active,
            record_active,
            timecode,
            active_fps,
            bitrate_kbps,
            skipped_frames,
            total_frames,
            output_bytes,
        })
    }

    async fn send_json(&mut self, value: &Value) -> Result<(), String> {
        let payload = serde_json::to_vec(value).map_err(|e| e.to_string())?;
        self.write_ws_frame(0x1, &payload).await
    }

    async fn write_ws_frame(&mut self, opcode: u8, payload: &[u8]) -> Result<(), String> {
        let mut frame = Vec::with_capacity(payload.len() + 14);
        frame.push(0x80 | (opcode & 0x0F));
        let len = payload.len();
        if len < 126 {
            frame.push(0x80 | (len as u8));
        } else if len <= u16::MAX as usize {
            frame.push(0x80 | 126);
            frame.extend_from_slice(&(len as u16).to_be_bytes());
        } else {
            frame.push(0x80 | 127);
            frame.extend_from_slice(&(len as u64).to_be_bytes());
        }
        let mask: [u8; 4] = rand::thread_rng().gen();
        frame.extend_from_slice(&mask);
        for (i, &b) in payload.iter().enumerate() {
            frame.push(b ^ mask[i % 4]);
        }
        self.writer
            .write_all(&frame)
            .await
            .map_err(|e| format!("Error enviando trama OBS WS: {}", e))?;
        self.writer.flush().await.map_err(|e| e.to_string())
    }

    async fn recv_json(&mut self) -> Result<Value, String> {
        loop {
            let mut hdr = [0u8; 2];
            tokio::time::timeout(Duration::from_secs(5), self.reader.read_exact(&mut hdr))
                .await
                .map_err(|_| "Timeout esperando respuesta de OBS WebSocket.".to_string())?
                .map_err(|e| format!("Conexión OBS WS cerrada: {}", e))?;

            let opcode = hdr[0] & 0x0F;
            let masked = (hdr[1] & 0x80) != 0;
            let mut len = (hdr[1] & 0x7F) as u64;
            if len == 126 {
                let mut ext = [0u8; 2];
                self.reader.read_exact(&mut ext).await.map_err(|e| e.to_string())?;
                len = u16::from_be_bytes(ext) as u64;
            } else if len == 127 {
                let mut ext = [0u8; 8];
                self.reader.read_exact(&mut ext).await.map_err(|e| e.to_string())?;
                len = u64::from_be_bytes(ext);
            }
            if len > 4 * 1024 * 1024 {
                return Err("Trama OBS WebSocket excede el límite.".to_string());
            }

            let mask = if masked {
                let mut m = [0u8; 4];
                self.reader.read_exact(&mut m).await.map_err(|e| e.to_string())?;
                Some(m)
            } else {
                None
            };

            let mut payload = vec![0u8; len as usize];
            self.reader.read_exact(&mut payload).await.map_err(|e| e.to_string())?;
            if let Some(m) = mask {
                for (i, b) in payload.iter_mut().enumerate() {
                    *b ^= m[i % 4];
                }
            }

            match opcode {
                0x1 => {
                    return serde_json::from_slice(&payload)
                        .map_err(|e| format!("JSON inválido desde OBS WS: {}", e));
                }
                0x9 => {
                    // Ping -> Pong
                    let _ = self.write_ws_frame(0xA, &payload).await;
                }
                0x8 => return Err("OBS WebSocket cerró la sesión.".to_string()),
                _ => continue,
            }
        }
    }
}

/// Official OBS WebSocket v5 authentication formula:
/// `base64(sha256(base64(sha256(password + salt)) + challenge))`
pub fn compute_obs_v5_auth(password: &str, salt: &str, challenge: &str) -> String {
    let mut h1 = Sha256::new();
    h1.update(password.as_bytes());
    h1.update(salt.as_bytes());
    let secret = base64::engine::general_purpose::STANDARD.encode(h1.finalize());

    let mut h2 = Sha256::new();
    h2.update(secret.as_bytes());
    h2.update(challenge.as_bytes());
    base64::engine::general_purpose::STANDARD.encode(h2.finalize())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn computes_obs_v5_sha256_auth_matching_spec() {
        // Official obs-websocket v5 protocol specification test vector
        let auth = compute_obs_v5_auth(
            "supersecretpassword",
            "lM1GncleQOaCu9lT1yeUZhFYnqhsLLP1G5lAGo3ixaI=",
            "+IxH4CnCiqpX1rM9scsNynZzbOe4KhDeYcTNS3PDaeY=",
        );
        assert_eq!(auth, "1Ct943GAT+6YQUUX47Ia/ncufilbe6+oD6lY+5kaCu4=");
    }
}
