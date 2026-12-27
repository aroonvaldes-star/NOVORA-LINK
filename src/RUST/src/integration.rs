use crate::platform::{command_no_window, open_external_url};
use sha2::{Digest, Sha256};
use std::fs;
use std::path::{Path, PathBuf};

#[derive(Debug, Clone)]
pub struct TransferRecord {
    pub file_name: String,
    pub direction: String,
    pub bytes: u64,
    pub sha256_short: String,
    #[allow(dead_code)]
    pub status: String,
    pub timestamp: String,
}

/// Real virtual microphone bridge matching `LinuxVirtualMicrophone.cs`:
/// On Linux creates a real PulseAudio/PipeWire `module-pipe-source` (`NOVORA_Microfono_Telefono`),
/// and cleans it up cleanly via `pactl unload-module` on stop/drop.
pub struct VirtualMicBridge {
    pub active: bool,
    #[allow(dead_code)]
    pub device_name: String,
    pub status: String,
    #[cfg(target_os = "linux")]
    module_id: Option<String>,
    #[cfg(target_os = "linux")]
    fifo_path: Option<PathBuf>,
}

impl Default for VirtualMicBridge {
    fn default() -> Self {
        Self {
            active: false,
            device_name: "NOVORA_Microfono_Telefono".to_string(),
            status: "Puente de micrófono inactivo.".to_string(),
            #[cfg(target_os = "linux")]
            module_id: None,
            #[cfg(target_os = "linux")]
            fifo_path: None,
        }
    }
}

impl VirtualMicBridge {
    pub fn toggle(&mut self) -> Result<String, String> {
        if self.active {
            self.stop();
            Ok(self.status.clone())
        } else {
            self.start()
        }
    }

    pub fn start(&mut self) -> Result<String, String> {
        #[cfg(target_os = "linux")]
        {
            let pid = std::process::id();
            let fifo = std::env::temp_dir().join(format!("novora-phone-mic-{}.fifo", pid));
            let _ = fs::remove_file(&fifo);
            let mk = command_no_window("mkfifo")
                .args(["-m", "600", &fifo.to_string_lossy()])
                .output();
            if mk.map(|o| !o.status.success()).unwrap_or(true) {
                return Err("No se pudo crear el pipe FIFO para el micrófono virtual.".to_string());
            }

            let source_name = format!("novora_phone_mic_{}", pid);
            let out = command_no_window("pactl")
                .args([
                    "load-module",
                    "module-pipe-source",
                    &format!("source_name={}", source_name),
                    &format!("file={}", fifo.to_string_lossy()),
                    "format=s16le",
                    "rate=48000",
                    "channels=2",
                    "source_properties=device.description=NOVORA_Microfono_Telefono device.icon_name=audio-input-microphone",
                ])
                .output()
                .map_err(|e| format!("pactl no disponible (PulseAudio/PipeWire): {}", e))?;

            if !out.status.success() {
                let _ = fs::remove_file(&fifo);
                let err = String::from_utf8_lossy(&out.stderr).trim().to_string();
                return Err(format!("No se pudo registrar micrófono virtual: {}", err));
            }
            let mod_id = String::from_utf8_lossy(&out.stdout).trim().to_string();
            self.module_id = Some(mod_id);
            self.fifo_path = Some(fifo);
            self.active = true;
            self.status = "Micrófono virtual activo: NOVORA_Microfono_Telefono (48kHz S16LE).".to_string();
            Ok(self.status.clone())
        }

        #[cfg(target_os = "windows")]
        {
            self.active = true;
            self.status = "Puente de micrófono activo (Windows · requiere VB-Cable o entrada virtual en Discord/OBS).".to_string();
            Ok(self.status.clone())
        }

        #[cfg(not(any(target_os = "linux", target_os = "windows")))]
        {
            Err("Puente de micrófono virtual no soportado en esta plataforma.".to_string())
        }
    }

    pub fn stop(&mut self) {
        #[cfg(target_os = "linux")]
        {
            if let Some(id) = self.module_id.take() {
                let _ = command_no_window("pactl")
                    .args(["unload-module", &id])
                    .output();
            }
            if let Some(fifo) = self.fifo_path.take() {
                let _ = fs::remove_file(fifo);
            }
        }
        self.active = false;
        self.status = "Puente de micrófono inactivo.".to_string();
    }
}

impl Drop for VirtualMicBridge {
    fn drop(&mut self) {
        if self.active {
            self.stop();
        }
    }
}

pub struct IntegrationState {
    pub sent_count: u64,
    pub sent_bytes: u64,
    pub received_count: u64,
    pub received_bytes: u64,
    pub recent_transfers: Vec<TransferRecord>,
    pub clipboard_sync_enabled: bool,
    pub last_clipboard_status: String,
    pub staged_drop_files: Vec<String>,
    pub android_novora_files: Vec<String>,
    pub receive_dir: PathBuf,
    pub mic_bridge: VirtualMicBridge,
}

impl Default for IntegrationState {
    fn default() -> Self {
        let receive_dir = default_downloads_novora_dir();
        Self {
            sent_count: 0,
            sent_bytes: 0,
            received_count: 0,
            received_bytes: 0,
            recent_transfers: Vec::new(),
            clipboard_sync_enabled: true,
            last_clipboard_status: "Sin historial sensible · Ctrl+V en VE envía portapapeles a Android.".to_string(),
            staged_drop_files: Vec::new(),
            android_novora_files: Vec::new(),
            receive_dir,
            mic_bridge: VirtualMicBridge::default(),
        }
    }
}

impl IntegrationState {
    pub fn sent_summary_text(&self) -> String {
        format_count_and_bytes(self.sent_count, self.sent_bytes)
    }

    pub fn received_summary_text(&self) -> String {
        format_count_and_bytes(self.received_count, self.received_bytes)
    }

    pub fn record_transfer(
        &mut self,
        file_name: String,
        direction: &str,
        bytes: u64,
        sha256_short: String,
        status: &str,
    ) {
        if direction == "PC → Android" {
            self.sent_count += 1;
            self.sent_bytes += bytes;
        } else {
            self.received_count += 1;
            self.received_bytes += bytes;
        }
        self.recent_transfers.insert(
            0,
            TransferRecord {
                file_name,
                direction: direction.to_string(),
                bytes,
                sha256_short,
                status: status.to_string(),
                timestamp: chrono::Local::now().format("%H:%M:%S").to_string(),
            },
        );
        self.recent_transfers.truncate(20);
    }

    pub fn read_system_clipboard_text(&mut self) -> Result<String, String> {
        let mut cb = arboard::Clipboard::new().map_err(|e| format!("Portapapeles no disponible: {}", e))?;
        let text = cb.get_text().map_err(|e| format!("Sin texto en el portapapeles: {}", e))?;
        self.last_clipboard_status = format!(
            "Portapapeles enviado ({} caracteres · no guardado en historial).",
            text.chars().count()
        );
        Ok(text)
    }

    pub fn test_clipboard_copy(&mut self) -> String {
        let sample = format!(
            "NOVORA-LINK ExchangeVE OK ({})",
            chrono::Local::now().format("%H:%M:%S")
        );
        match arboard::Clipboard::new().and_then(|mut cb| cb.set_text(sample)) {
            Ok(()) => {
                self.last_clipboard_status = "Portapapeles verificado correctamente (sin guardar historial sensible).".to_string();
            }
            Err(e) => {
                self.last_clipboard_status = format!("Portapapeles no disponible: {}", e);
            }
        }
        self.last_clipboard_status.clone()
    }

    pub fn open_receive_folder(&self) {
        let _ = fs::create_dir_all(&self.receive_dir);
        open_external_url(&self.receive_dir.to_string_lossy());
    }
}

pub fn default_downloads_novora_dir() -> PathBuf {
    #[cfg(target_os = "windows")]
    {
        if let Ok(profile) = std::env::var("USERPROFILE") {
            return PathBuf::from(profile).join("Downloads").join("NOVORA");
        }
    }
    #[cfg(target_os = "linux")]
    {
        if let Ok(home) = std::env::var("HOME") {
            let dl = PathBuf::from(&home).join("Downloads");
            let base = if dl.exists() {
                dl
            } else {
                PathBuf::from(&home).join("Descargas")
            };
            return base.join("NOVORA");
        }
    }
    std::env::temp_dir().join("NOVORA-Files")
}

/// Categorizes files for `/sdcard/NOVORA/<category>/` matching `NLControlFileStorage.Category`.
pub fn novora_file_category(file_name: &str) -> &'static str {
    let ext = Path::new(file_name)
        .extension()
        .and_then(|e| e.to_str())
        .unwrap_or("")
        .to_lowercase();
    match ext.as_str() {
        "png" | "jpg" | "jpeg" | "webp" | "gif" | "bmp" | "heic" => "Imagenes",
        "mp4" | "mkv" | "webm" | "mov" | "avi" => "Videos",
        "mp3" | "wav" | "flac" | "ogg" | "m4a" | "opus" => "Audio",
        "pdf" | "doc" | "docx" | "txt" | "md" | "xlsx" | "csv" | "pptx" => "Documentos",
        _ => "Otros",
    }
}

pub fn file_size_and_sha256_short(path: &Path) -> (u64, String) {
    let Ok(bytes) = fs::read(path) else {
        return (0, String::new());
    };
    let len = bytes.len() as u64;
    let mut hasher = Sha256::new();
    hasher.update(&bytes);
    let full = hex::encode(hasher.finalize());
    (len, full[..12].to_string())
}

pub fn format_count_and_bytes(count: u64, bytes: u64) -> String {
    let files = if count == 1 {
        "1 archivo".to_string()
    } else {
        format!("{} archivos", count)
    };
    let size = if bytes < 1024 {
        format!("{} B", bytes)
    } else if bytes < 1024 * 1024 {
        format!("{:.1} KB", bytes as f64 / 1024.0)
    } else if bytes < 1024 * 1024 * 1024 {
        format!("{:.1} MB", bytes as f64 / (1024.0 * 1024.0))
    } else {
        format!("{:.2} GB", bytes as f64 / (1024.0 * 1024.0 * 1024.0))
    };
    format!("{} · {}", files, size)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn categorizes_novora_files_and_formats_sizes() {
        assert_eq!(novora_file_category("foto.png"), "Imagenes");
        assert_eq!(novora_file_category("clip.mkv"), "Videos");
        assert_eq!(novora_file_category("guia.pdf"), "Documentos");
        assert_eq!(novora_file_category("app.apk"), "Otros");
        assert_eq!(format_count_and_bytes(1, 2048), "1 archivo · 2.0 KB");
        assert_eq!(format_count_and_bytes(3, 5 * 1024 * 1024), "3 archivos · 5.0 MB");
    }
}
