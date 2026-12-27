use crate::platform::config_dir;
use crate::vision::VisionSettings;
use serde::{Deserialize, Serialize};
use std::fs;
use std::path::PathBuf;

/// Atomically writes JSON to `~/.config/novora-link/<filename>` (Linux) or `%APPDATA%\NOVORA-LINK\<filename>` (Windows),
/// applying user-only `0o600` permissions on Unix so stream keys and OBS passwords stay private.
pub fn write_json_atomic<T: Serialize>(filename: &str, value: &T, private: bool) -> Result<PathBuf, String> {
    let dir = config_dir();
    fs::create_dir_all(&dir).map_err(|e| format!("Error creando carpeta de configuración: {}", e))?;
    #[cfg(unix)]
    if private {
        use std::os::unix::fs::PermissionsExt;
        let _ = fs::set_permissions(&dir, fs::Permissions::from_mode(0o700));
    }

    let final_path = dir.join(filename);
    let tmp_path = dir.join(format!("{}.tmp", filename));
    let json = serde_json::to_string_pretty(value).map_err(|e| e.to_string())?;
    fs::write(&tmp_path, json).map_err(|e| format!("Error escribiendo {}: {}", tmp_path.display(), e))?;

    #[cfg(unix)]
    if private {
        use std::os::unix::fs::PermissionsExt;
        let _ = fs::set_permissions(&tmp_path, fs::Permissions::from_mode(0o600));
    }

    fs::rename(&tmp_path, &final_path).map_err(|e| format!("Error guardando {}: {}", final_path.display(), e))?;
    Ok(final_path)
}

pub fn read_json<T: for<'de> Deserialize<'de>>(filename: &str) -> Option<T> {
    let path = config_dir().join(filename);
    let raw = fs::read_to_string(path).ok()?;
    serde_json::from_str(&raw).ok()
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct AppPersistentSettings {
    pub dark: bool,
    #[serde(default = "default_lang")]
    pub language: String,
    pub active_tab: String,
    pub controller_art: String,
    pub vision: VisionSettings,
    pub link_exp_enabled: bool,
    pub link_le_cap_mbps: u32,
    pub link_ve_cap_mbps: u32,
    pub link_files_cap_mbps: u32,
    pub clipboard_sync_enabled: bool,
}

fn default_lang() -> String {
    "es".to_string()
}

impl Default for AppPersistentSettings {
    fn default() -> Self {
        Self {
            dark: false,
            language: "es".to_string(),
            active_tab: "Inicio".to_string(),
            controller_art: "Xbox".to_string(),
            vision: VisionSettings::default(),
            link_exp_enabled: false,
            link_le_cap_mbps: 150,
            link_ve_cap_mbps: 35,
            link_files_cap_mbps: 80,
            clipboard_sync_enabled: true,
        }
    }
}

impl AppPersistentSettings {
    pub fn load() -> Option<Self> {
        read_json("app-settings.json")
    }

    pub fn save(&self) {
        let _ = write_json_atomic("app-settings.json", self, false);
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn serializes_app_persistent_settings_roundtrip() {
        let s = AppPersistentSettings {
            dark: true,
            active_tab: "Streaming".into(),
            controller_art: "DualShock4".into(),
            ..Default::default()
        };
        let raw = serde_json::to_string(&s).unwrap();
        let back: AppPersistentSettings = serde_json::from_str(&raw).unwrap();
        assert!(back.dark);
        assert_eq!(back.active_tab, "Streaming");
        assert_eq!(back.controller_art, "DualShock4");
    }
}
