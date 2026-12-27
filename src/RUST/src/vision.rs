use crate::platform::{ffmpeg_binary, tokio_command_no_window};
use serde::{Deserialize, Serialize};

pub const VISION_PROFILES: &[&str] = &[
    "Automático",
    "Competitivo",
    "Balanceado",
    "Calidad",
    "Fluidez",
    "Software",
    "Móvil extremo",
    "Móvil ahorro",
];

pub const VISION_RESOLUTIONS: &[u32] = &[480, 720, 960, 1080, 1280, 1440, 1600, 1920, 2160];
pub const VISION_FPS: &[u32] = &[15, 24, 30, 45, 60, 90, 120];
pub const VISION_BITRATES: &[&str] = &[
    "500K", "1M", "2M", "4M", "6M", "8M", "12M", "16M", "20M", "30M", "50M",
];

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum VideoCodec {
    H264 = 0x68323634,
    H265 = 0x68323635,
    Av1 = 0x00617631,
    Vp8 = 0x00767038,
    Vp9 = 0x00767039,
}

impl VideoCodec {
    pub fn from_be_u32(v: u32) -> Option<Self> {
        match v {
            0x68323634 => Some(Self::H264),
            0x68323635 => Some(Self::H265),
            0x00617631 => Some(Self::Av1),
            0x00767038 => Some(Self::Vp8),
            0x00767039 => Some(Self::Vp9),
            _ => None,
        }
    }

    #[allow(dead_code)]
    pub fn ffmpeg_demuxer(self) -> &'static str {
        match self {
            Self::H264 => "h264",
            Self::H265 => "hevc",
            Self::Av1 => "av1",
            Self::Vp8 | Self::Vp9 => "ivf",
        }
    }
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct VisionSettings {
    pub profile: String,
    pub resolution: u32,
    pub fps: u32,
    pub bitrate: String,
    pub monitor: String,
    pub audio_output: String,
    pub hw_accel_mode: String,
    pub mute_device_audio: bool,
}

impl Default for VisionSettings {
    fn default() -> Self {
        Self {
            profile: "Automático".to_string(),
            resolution: 1080,
            fps: 60,
            bitrate: "12M".to_string(),
            monitor: "Monitor principal (0)".to_string(),
            audio_output: "Audio en PC".to_string(),
            hw_accel_mode: "Automático".to_string(),
            mute_device_audio: false,
        }
    }
}

#[derive(Debug, Clone, Default)]
#[allow(dead_code)]
pub struct HwAccelProbeResult {
    pub checked: bool,
    pub ffmpeg_found: bool,
    pub available_backends: Vec<String>,
    pub recommended: String,
    pub summary: String,
}

#[derive(Debug, Clone)]
pub struct VisionRuntimeState {
    pub running: bool,
    pub transport: String,
    pub state_label: String,
    pub message: String,
    pub active_decoder: String,
    pub live_fps: f32,
    pub live_bitrate_mbps: f32,
    pub latency_ms: f32,
    pub frame_counter: u64,
    pub settings: VisionSettings,
    pub hw_probe: HwAccelProbeResult,
    pub available_monitors: Vec<String>,
    pub available_audio_outputs: Vec<String>,
}

impl Default for VisionRuntimeState {
    fn default() -> Self {
        Self {
            running: false,
            transport: "USB".to_string(),
            state_label: "Listo".to_string(),
            message: "Conecta tu teléfono y pulsa INICIAR VE para abrir captura nativa.".to_string(),
            active_decoder: "Auto (esperando sesión)".to_string(),
            live_fps: 0.0,
            live_bitrate_mbps: 0.0,
            latency_ms: 0.0,
            frame_counter: 0,
            settings: VisionSettings::default(),
            hw_probe: HwAccelProbeResult {
                checked: false,
                ffmpeg_found: false,
                available_backends: Vec::new(),
                recommended: "Automático → Software fallback".to_string(),
                summary: "Pulsa «Comprobar real» para sondear aceleración GPU en este equipo.".to_string(),
            },
            available_monitors: vec![
                "Monitor principal (0)".to_string(),
                "Ventana acoplada".to_string(),
                "Pantalla completa".to_string(),
            ],
            available_audio_outputs: vec![
                "Audio en PC".to_string(),
                "Audio en Teléfono".to_string(),
                "Silenciado".to_string(),
            ],
        }
    }
}

impl VisionRuntimeState {
    pub fn apply_profile_preset(&mut self, profile: &str) {
        self.settings.profile = profile.to_string();
        match profile {
            "Competitivo" => {
                self.settings.resolution = 1080;
                self.settings.fps = 120;
                self.settings.bitrate = "16M".to_string();
            }
            "Balanceado" => {
                self.settings.resolution = 1080;
                self.settings.fps = 60;
                self.settings.bitrate = "12M".to_string();
            }
            "Calidad" => {
                self.settings.resolution = 1440;
                self.settings.fps = 60;
                self.settings.bitrate = "20M".to_string();
            }
            "Fluidez" => {
                self.settings.resolution = 960;
                self.settings.fps = 90;
                self.settings.bitrate = "12M".to_string();
            }
            "Software" => {
                self.settings.resolution = 720;
                self.settings.fps = 60;
                self.settings.bitrate = "8M".to_string();
                self.settings.hw_accel_mode = "Software".to_string();
            }
            "Móvil extremo" => {
                self.settings.resolution = 720;
                self.settings.fps = 30;
                self.settings.bitrate = "2M".to_string();
            }
            "Móvil ahorro" => {
                self.settings.resolution = 480;
                self.settings.fps = 24;
                self.settings.bitrate = "1M".to_string();
            }
            _ => {
                self.settings.resolution = 1080;
                self.settings.fps = 60;
                self.settings.bitrate = "12M".to_string();
            }
        }
    }
}

/// Runs real `ffmpeg -hwaccels` on both Linux and Windows and chooses the best GPU decoder.
pub async fn probe_hw_acceleration() -> HwAccelProbeResult {
    let output = tokio_command_no_window(ffmpeg_binary())
        .args(["-hide_banner", "-hwaccels"])
        .output()
        .await;

    let Ok(out) = output else {
        return HwAccelProbeResult {
            checked: true,
            ffmpeg_found: false,
            available_backends: vec!["software".to_string()],
            recommended: "Software (FFmpeg no encontrado en PATH)".to_string(),
            summary: format!(
                "No se detectó {} en PATH. Instala FFmpeg para decodificación acelerada.",
                ffmpeg_binary()
            ),
        };
    };

    let stdout = String::from_utf8_lossy(&out.stdout);
    let mut backends = Vec::new();
    let mut past_header = false;
    for line in stdout.lines() {
        let t = line.trim();
        if t.eq_ignore_ascii_case("Hardware acceleration methods:") {
            past_header = true;
            continue;
        }
        if past_header && !t.is_empty() {
            backends.push(t.to_string());
        }
    }

    #[cfg(target_os = "windows")]
    let priority = ["d3d11va", "cuda", "qsv", "dxva2", "vulkan"];
    #[cfg(not(target_os = "windows"))]
    let priority = ["vaapi", "cuda", "qsv", "vulkan", "vdpau"];

    let recommended = priority
        .iter()
        .find(|p| backends.iter().any(|b| b.eq_ignore_ascii_case(p)))
        .map(|s| s.to_uppercase())
        .unwrap_or_else(|| "SOFTWARE".to_string());

    let summary = if backends.is_empty() {
        "FFmpeg activo sin backends GPU listados; respaldo Software listo.".to_string()
    } else {
        format!(
            "FFmpeg verificado · Recomendado: {} · Disponibles: {}",
            recommended,
            backends.join(", ")
        )
    };

    HwAccelProbeResult {
        checked: true,
        ffmpeg_found: true,
        available_backends: backends,
        recommended,
        summary,
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn parses_vision_codec_fourcc() {
        assert_eq!(VideoCodec::from_be_u32(0x68323634), Some(VideoCodec::H264));
        assert_eq!(VideoCodec::from_be_u32(0x68323635), Some(VideoCodec::H265));
        assert_eq!(VideoCodec::H265.ffmpeg_demuxer(), "hevc");
    }
}
