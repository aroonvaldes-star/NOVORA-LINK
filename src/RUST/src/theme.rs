use crate::layout::UiLayoutSpec;
use egui::{Color32, CornerRadius, Stroke, Visuals};

#[derive(Debug, Clone, Copy)]
#[allow(dead_code)]
pub struct ThemePalette {
    pub dark: bool,
    pub window_top: Color32,
    pub window_mid: Color32,
    pub window_bot: Color32,
    pub brand_bg: Color32,
    pub nav_bg: Color32,
    pub msg_bg: Color32,
    pub card_bg: Color32,
    pub card_bg_hover: Color32,
    pub card_sub_bg: Color32,
    pub border: Color32,
    pub border_hover: Color32,
    pub glass_edge: Color32,
    pub text: Color32,
    pub muted: Color32,
    pub accent: Color32,
    pub accent_soft: Color32,
    pub accent_text: Color32,
    pub green: Color32,
    pub green_soft: Color32,
    pub orange: Color32,
    pub danger: Color32,
    pub danger_soft: Color32,
    pub track: Color32,
    pub input_bg: Color32,
    pub console_bg: Color32,
    pub primary_btn_text: Color32,
}

impl ThemePalette {
    pub fn from_layout(spec: &UiLayoutSpec, dark: bool) -> Self {
        let colors = if dark {
            &spec.studio.theme_colors.dark
        } else {
            &spec.studio.theme_colors.light
        };
        let accent = parse_hex_color(&colors.accent).unwrap_or(if dark {
            Color32::from_rgb(0x35, 0xD7, 0xE9)
        } else {
            Color32::from_rgb(0x24, 0x43, 0xE6)
        });
        let green = parse_hex_color(&colors.green).unwrap_or(if dark {
            Color32::from_rgb(0x2E, 0xD1, 0x92)
        } else {
            Color32::from_rgb(0x0F, 0x6B, 0x48)
        });

        if dark {
            Self {
                dark: true,
                window_top: Color32::from_rgb(0x07, 0x09, 0x12),
                window_mid: Color32::from_rgb(0x0D, 0x15, 0x2B),
                window_bot: Color32::from_rgb(0x06, 0x08, 0x0F),
                brand_bg: Color32::from_rgba_unmultiplied(0x0E, 0x13, 0x20, 0xEC),
                nav_bg: Color32::from_rgba_unmultiplied(0x11, 0x17, 0x26, 0xE4),
                msg_bg: Color32::from_rgba_unmultiplied(0x0B, 0x10, 0x1C, 0xF4),
                card_bg: Color32::from_rgba_unmultiplied(0x11, 0x17, 0x26, 0xE2),
                card_bg_hover: Color32::from_rgba_unmultiplied(0x16, 0x1F, 0x33, 0xEE),
                card_sub_bg: Color32::from_rgba_unmultiplied(0x17, 0x1F, 0x33, 0xE8),
                border: Color32::from_rgba_unmultiplied(0x3E, 0x4D, 0x6B, 0x9C),
                border_hover: accent.linear_multiply(0.85),
                glass_edge: Color32::from_rgba_unmultiplied(0xFF, 0xFF, 0xFF, 0x24),
                text: Color32::from_rgb(0xF5, 0xF7, 0xF9),
                muted: Color32::from_rgb(0xB8, 0xC2, 0xD6),
                accent,
                accent_soft: Color32::from_rgba_unmultiplied(accent.r(), accent.g(), accent.b(), 0x24),
                accent_text: accent,
                green,
                green_soft: Color32::from_rgba_unmultiplied(green.r(), green.g(), green.b(), 0x28),
                orange: Color32::from_rgb(0xFF, 0xC6, 0x66),
                danger: Color32::from_rgb(0xFF, 0x8A, 0x8A),
                danger_soft: Color32::from_rgb(0x2A, 0x19, 0x1D),
                track: Color32::from_rgb(0x23, 0x2B, 0x3B),
                input_bg: Color32::from_rgb(0x10, 0x15, 0x21),
                console_bg: Color32::from_rgb(0x0A, 0x0E, 0x17),
                primary_btn_text: Color32::from_rgb(0x06, 0x10, 0x1B),
            }
        } else {
            Self {
                dark: false,
                window_top: Color32::from_rgb(0xF7, 0xF9, 0xFD),
                window_mid: Color32::from_rgb(0xE6, 0xEC, 0xF8),
                window_bot: Color32::from_rgb(0xF3, 0xF6, 0xFC),
                brand_bg: Color32::from_rgba_unmultiplied(0xE9, 0xED, 0xF4, 0xF5),
                nav_bg: Color32::from_rgba_unmultiplied(0xF5, 0xF8, 0xFD, 0xF0),
                msg_bg: Color32::from_rgba_unmultiplied(0xE7, 0xEC, 0xF5, 0xFA),
                card_bg: Color32::from_rgba_unmultiplied(0xFF, 0xFF, 0xFF, 0xF2),
                card_bg_hover: Color32::from_rgba_unmultiplied(0xFF, 0xFF, 0xFF, 0xFF),
                card_sub_bg: Color32::from_rgba_unmultiplied(0xED, 0xF2, 0xFA, 0xF5),
                border: Color32::from_rgba_unmultiplied(0xC2, 0xCF, 0xDD, 0xCC),
                border_hover: accent.linear_multiply(0.85),
                glass_edge: Color32::from_rgba_unmultiplied(0xFF, 0xFF, 0xFF, 0xCC),
                text: Color32::from_rgb(0x10, 0x16, 0x22),
                muted: Color32::from_rgb(0x47, 0x52, 0x69),
                accent,
                accent_soft: Color32::from_rgba_unmultiplied(accent.r(), accent.g(), accent.b(), 0x1C),
                accent_text: accent,
                green,
                green_soft: Color32::from_rgba_unmultiplied(green.r(), green.g(), green.b(), 0x1C),
                orange: Color32::from_rgb(0x9A, 0x67, 0x00),
                danger: Color32::from_rgb(0xB4, 0x23, 0x2A),
                danger_soft: Color32::from_rgb(0xFF, 0xF0, 0xF1),
                track: Color32::from_rgb(0xD3, 0xDC, 0xE9),
                input_bg: Color32::WHITE,
                console_bg: Color32::from_rgb(0xF8, 0xFA, 0xFD),
                primary_btn_text: Color32::WHITE,
            }
        }
    }

    pub fn apply_to_egui(&self, ctx: &egui::Context, global_radius: f32) {
        let mut visuals = if self.dark {
            Visuals::dark()
        } else {
            Visuals::light()
        };
        let r = global_radius.clamp(2.0, 20.0).round() as u8;
        visuals.window_fill = self.card_bg;
        visuals.panel_fill = self.window_top;
        visuals.faint_bg_color = self.card_sub_bg;
        visuals.extreme_bg_color = self.input_bg;
        visuals.override_text_color = Some(self.text);
        visuals.selection.bg_fill = self.accent_soft;
        visuals.selection.stroke = Stroke::new(1.0_f32, self.accent);
        visuals.widgets.noninteractive.bg_fill = self.card_bg;
        visuals.widgets.noninteractive.fg_stroke = Stroke::new(1.0_f32, self.text);
        visuals.widgets.noninteractive.bg_stroke = Stroke::new(1.0_f32, self.border);
        visuals.widgets.noninteractive.corner_radius = CornerRadius::same(r);

        visuals.widgets.inactive.bg_fill = self.card_sub_bg;
        visuals.widgets.inactive.weak_bg_fill = self.card_sub_bg;
        visuals.widgets.inactive.fg_stroke = Stroke::new(1.0_f32, self.text);
        visuals.widgets.inactive.bg_stroke = Stroke::new(1.0_f32, self.border);
        visuals.widgets.inactive.corner_radius = CornerRadius::same(r.min(8));

        visuals.widgets.hovered.bg_fill = self.accent_soft;
        visuals.widgets.hovered.weak_bg_fill = self.accent_soft;
        visuals.widgets.hovered.fg_stroke = Stroke::new(1.2_f32, self.text);
        visuals.widgets.hovered.bg_stroke = Stroke::new(1.2_f32, self.accent);
        visuals.widgets.hovered.corner_radius = CornerRadius::same(r.min(8));

        visuals.widgets.active.bg_fill = self.accent;
        visuals.widgets.active.weak_bg_fill = self.accent;
        visuals.widgets.active.fg_stroke = Stroke::new(1.2_f32, self.primary_btn_text);
        visuals.widgets.active.bg_stroke = Stroke::new(1.2_f32, self.accent);
        visuals.widgets.active.corner_radius = CornerRadius::same(r.min(8));

        ctx.set_visuals(visuals);
    }
}

pub fn parse_hex_color(hex: &str) -> Option<Color32> {
    let s = hex.trim().trim_start_matches('#');
    match s.len() {
        6 => {
            let r = u8::from_str_radix(&s[0..2], 16).ok()?;
            let g = u8::from_str_radix(&s[2..4], 16).ok()?;
            let b = u8::from_str_radix(&s[4..6], 16).ok()?;
            Some(Color32::from_rgb(r, g, b))
        }
        8 => {
            let a = u8::from_str_radix(&s[0..2], 16).ok()?;
            let r = u8::from_str_radix(&s[2..4], 16).ok()?;
            let g = u8::from_str_radix(&s[4..6], 16).ok()?;
            let b = u8::from_str_radix(&s[6..8], 16).ok()?;
            Some(Color32::from_rgba_unmultiplied(r, g, b, a))
        }
        _ => None,
    }
}

/// Smooth ease-out cubic for 340ms tab zoom transitions.
pub fn ease_out_cubic(t: f32) -> f32 {
    let clamped = t.clamp(0.0, 1.0);
    1.0 - (1.0 - clamped).powi(3)
}
