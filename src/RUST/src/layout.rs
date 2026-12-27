use serde::{Deserialize, Serialize};
use std::collections::HashMap;
use std::fs;
use std::path::Path;

pub const DEFAULT_LAYOUT_JSON: &str = include_str!("../assets/layout-1.4.13.json");

pub const MAIN_TAB_ORDER: &[&str] = &[
    "Streaming",
    "ExInEngine",
    "VisionEngine",
    "Inicio",
    "LinkEngine",
    "Integración",
    "Configuración",
];

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct UiLayoutSpec {
    #[serde(default = "default_active_tab")]
    pub active_tab: String,
    #[serde(default)]
    pub dark: bool,
    #[serde(default = "default_frame")]
    pub frame: String,
    #[serde(default)]
    pub mode: String,
    #[serde(default)]
    pub studio: StudioSettings,
    #[serde(default)]
    pub tabs: HashMap<String, TabLayout>,
}

fn default_active_tab() -> String {
    "Inicio".to_string()
}

fn default_frame() -> String {
    "1000x610".to_string()
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct StudioSettings {
    #[serde(default = "default_brand_h")]
    pub brand_h: f32,
    #[serde(default = "default_nav_h")]
    pub nav_h: f32,
    #[serde(default = "default_msg_h")]
    pub msg_h: f32,
    #[serde(default = "default_radius")]
    pub global_radius: f32,
    #[serde(default = "default_tab_anim")]
    pub tab_anim: String,
    #[serde(default = "default_anim_speed")]
    pub anim_speed: u32,
    #[serde(default)]
    pub nav_labels: HashMap<String, String>,
    #[serde(default)]
    pub theme_colors: ThemeColorSet,
}

impl Default for StudioSettings {
    fn default() -> Self {
        Self {
            brand_h: default_brand_h(),
            nav_h: default_nav_h(),
            msg_h: default_msg_h(),
            global_radius: default_radius(),
            tab_anim: default_tab_anim(),
            anim_speed: default_anim_speed(),
            nav_labels: HashMap::new(),
            theme_colors: ThemeColorSet::default(),
        }
    }
}

fn default_brand_h() -> f32 {
    60.0
}
fn default_nav_h() -> f32 {
    63.0
}
fn default_msg_h() -> f32 {
    24.0
}
fn default_radius() -> f32 {
    8.0
}
fn default_tab_anim() -> String {
    "zoom".to_string()
}
fn default_anim_speed() -> u32 {
    340
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct ThemeColorSet {
    #[serde(default = "ThemeAccentSpec::default_dark")]
    pub dark: ThemeAccentSpec,
    #[serde(default = "ThemeAccentSpec::default_light")]
    pub light: ThemeAccentSpec,
}

impl Default for ThemeColorSet {
    fn default() -> Self {
        Self {
            dark: ThemeAccentSpec::default_dark(),
            light: ThemeAccentSpec::default_light(),
        }
    }
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ThemeAccentSpec {
    pub accent: String,
    pub green: String,
    #[serde(default = "default_bright")]
    pub img_bright: f32,
    #[serde(default = "default_contrast")]
    pub img_contrast: f32,
}

fn default_bright() -> f32 {
    100.0
}
fn default_contrast() -> f32 {
    100.0
}

impl ThemeAccentSpec {
    pub fn default_dark() -> Self {
        Self {
            accent: "#35D7E9".to_string(),
            green: "#2ED192".to_string(),
            img_bright: 100.0,
            img_contrast: 104.0,
        }
    }

    pub fn default_light() -> Self {
        Self {
            accent: "#2443E6".to_string(),
            green: "#0F6B48".to_string(),
            img_bright: 150.0,
            img_contrast: 101.0,
        }
    }
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct TabLayout {
    #[serde(default)]
    pub pan_x: f32,
    #[serde(default)]
    pub pan_y: f32,
    #[serde(default = "default_zoom")]
    pub zoom: f32,
    #[serde(default)]
    pub cards: Vec<CardSpec>,
}

fn default_zoom() -> f32 {
    1.0
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct CardSpec {
    pub id: String,
    pub kind: String,
    #[serde(default)]
    pub eyebrow: String,
    #[serde(default)]
    pub title: String,
    #[serde(default)]
    pub body: String,
    #[serde(default)]
    pub button: String,
    pub x: f32,
    pub y: f32,
    pub w: f32,
    pub h: f32,
    #[serde(default)]
    pub font_size: Option<f32>,
    #[serde(default)]
    pub radius: Option<f32>,
    #[serde(default)]
    pub anim: Option<String>,
}

impl UiLayoutSpec {
    pub fn load_embedded() -> Self {
        serde_json::from_str(DEFAULT_LAYOUT_JSON)
            .expect("Embedded layout-1.4.13.json must be valid UX-UI Studio JSON")
    }

    #[allow(dead_code)]
    pub fn load_from_path(path: &Path) -> Result<Self, String> {
        let raw = fs::read_to_string(path)
            .map_err(|e| format!("No se pudo leer {}: {}", path.display(), e))?;
        serde_json::from_str(&raw)
            .map_err(|e| format!("JSON de layout inválido en {}: {}", path.display(), e))
    }

    pub fn frame_size(&self) -> (f32, f32) {
        let parts: Vec<&str> = self.frame.split('x').collect();
        if parts.len() == 2 {
            if let (Ok(w), Ok(h)) = (parts[0].parse::<f32>(), parts[1].parse::<f32>()) {
                if w >= 640.0 && h >= 400.0 {
                    return (w, h);
                }
            }
        }
        (1000.0, 610.0)
    }

    pub fn nav_label<'a>(&'a self, tab_id: &'a str) -> &'a str {
        self.studio
            .nav_labels
            .get(tab_id)
            .map(|s| s.as_str())
            .unwrap_or(tab_id)
    }

    /// Computes the bounding box `(min_x, min_y, width, height)` of cards in a tab.
    pub fn tab_bounds(&self, tab_id: &str) -> (f32, f32, f32, f32) {
        let Some(tab) = self.tabs.get(tab_id) else {
            return (0.0, 0.0, 956.0, 424.0);
        };
        if tab.cards.is_empty() {
            return (0.0, 0.0, 956.0, 424.0);
        }
        let mut min_x = f32::MAX;
        let mut min_y = f32::MAX;
        let mut max_x = f32::MIN;
        let mut max_y = f32::MIN;
        for c in &tab.cards {
            min_x = min_x.min(c.x);
            min_y = min_y.min(c.y);
            max_x = max_x.max(c.x + c.w);
            max_y = max_y.max(c.y + c.h);
        }
        (min_x, min_y, (max_x - min_x).max(1.0), (max_y - min_y).max(1.0))
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn parses_embedded_1_4_13_layout() {
        let spec = UiLayoutSpec::load_embedded();
        assert_eq!(spec.active_tab, "Inicio");
        assert!(!spec.dark);
        assert_eq!(spec.frame_size(), (1000.0, 610.0));
        assert_eq!(spec.studio.brand_h, 60.0);
        assert_eq!(spec.studio.nav_h, 63.0);
        assert_eq!(spec.studio.msg_h, 24.0);
        assert_eq!(spec.studio.global_radius, 8.0);
        assert_eq!(spec.studio.anim_speed, 340);
        assert_eq!(spec.nav_label("Streaming"), "LIVE / REC");
        assert_eq!(spec.nav_label("Integración"), "FUNCIONES");
        assert_eq!(spec.nav_label("Configuración"), "CONFIGURACION");
        assert!(spec.tabs.contains_key("Inicio"));
        assert!(spec.tabs.contains_key("Rendimiento"));
        assert_eq!(spec.tabs["Inicio"].cards.len(), 3);
        assert_eq!(spec.tabs["VisionEngine"].cards.len(), 5);
    }
}
