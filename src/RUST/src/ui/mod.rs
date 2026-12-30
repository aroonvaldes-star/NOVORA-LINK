pub mod cards;
pub mod gamepad_canvas;
pub mod icons;
pub mod qr;
pub mod vision_window;

use crate::layout::{CardSpec, MAIN_TAB_ORDER};
use crate::state::{AppState, StatusKind};
use crate::theme::{ease_out_cubic, ThemePalette};
use crate::ui::cards::{primary_pill_button, render_card_contents, secondary_button};
use crate::ui::gamepad_canvas::GamepadArtworkTextures;
use crate::ui::icons::{paint_moon_icon, paint_nav_icon, paint_sun_icon, paint_window_control_icon};
use crate::ui::vision_window::{show_vision_live_viewport, VisionLiveTexture};
use egui::{
    Align2, Color32, CornerRadius, FontId, Pos2, Rect, RichText, Sense, Slider, Stroke, StrokeKind,
    TextureHandle, Ui, Vec2, ViewportCommand,
};

const UDEV_RULES: &str = include_str!("../../assets/99-novora-android.rules");

pub struct BrandTextures {
    pub wordmark_dark: Option<TextureHandle>,
    pub wordmark_light: Option<TextureHandle>,
    pub emblem_dark: Option<TextureHandle>,
    pub emblem_light: Option<TextureHandle>,
    pub link_control_dark: Option<TextureHandle>,
    pub gamepad_art: GamepadArtworkTextures,
}

impl BrandTextures {
    pub fn load(ctx: &egui::Context, state: &AppState) -> Self {
        let dk = &state.layout.studio.theme_colors.dark;
        let lt = &state.layout.studio.theme_colors.light;
        Self {
            wordmark_dark: load_png_texture(ctx, "novora_wm_dark", include_bytes!("../../assets/wordmark-dark.png")),
            wordmark_light: load_png_texture(ctx, "novora_wm_light", include_bytes!("../../assets/wordmark-light.png")),
            emblem_dark: load_png_texture(ctx, "novora_emb_dark", include_bytes!("../../assets/emblem-dark.png")),
            emblem_light: load_png_texture(ctx, "novora_emb_light", include_bytes!("../../assets/emblem-light.png")),
            link_control_dark: load_png_texture(ctx, "novora_lc_dark", include_bytes!("../../assets/link-control-dark.png")),
            gamepad_art: GamepadArtworkTextures::load(
                ctx,
                dk.img_bright,
                dk.img_contrast,
                lt.img_bright,
                lt.img_contrast,
            ),
        }
    }
}

fn load_png_texture(ctx: &egui::Context, name: &str, bytes: &[u8]) -> Option<TextureHandle> {
    let img = image::load_from_memory(bytes).ok()?.to_rgba8();
    let size = [img.width() as usize, img.height() as usize];
    let color_image = egui::ColorImage::from_rgba_unmultiplied(size, img.as_raw());
    Some(ctx.load_texture(name, color_image, egui::TextureOptions::LINEAR))
}

pub struct NovoraUniversalApp {
    pub state: AppState,
    pub textures: BrandTextures,
    pub vision_tex: VisionLiveTexture,
    is_maximized: bool,
}

impl NovoraUniversalApp {
    pub fn new(cc: &eframe::CreationContext<'_>) -> Self {
        install_montserrat_fonts(&cc.egui_ctx);
        let state = AppState::new();
        let textures = BrandTextures::load(&cc.egui_ctx, &state);
        let palette = ThemePalette::from_layout(&state.layout, state.dark);
        palette.apply_to_egui(&cc.egui_ctx, state.layout.studio.global_radius);
        Self {
            state,
            textures,
            vision_tex: VisionLiveTexture::default(),
            is_maximized: false,
        }
    }
}

fn install_montserrat_fonts(ctx: &egui::Context) {
    let mut fonts = egui::FontDefinitions::default();
    fonts.font_data.insert(
        "montserrat_regular".to_owned(),
        egui::FontData::from_static(include_bytes!("../../assets/Montserrat-Regular.ttf")).into(),
    );
    fonts.font_data.insert(
        "montserrat_semibold".to_owned(),
        egui::FontData::from_static(include_bytes!("../../assets/Montserrat-SemiBold.ttf")).into(),
    );
    if let Some(fam) = fonts.families.get_mut(&egui::FontFamily::Proportional) {
        fam.insert(0, "montserrat_regular".to_owned());
    }
    fonts.families.insert(
        egui::FontFamily::Name("SemiBold".into()),
        vec!["montserrat_semibold".to_owned(), "montserrat_regular".to_owned()],
    );
    ctx.set_fonts(fonts);
}

impl eframe::App for NovoraUniversalApp {
    fn update(&mut self, ctx: &egui::Context, _frame: &mut eframe::Frame) {
        let now_sec = ctx.input(|i| i.time);
        self.state.drain_events_and_tick(now_sec);

        // Capture Drag & Drop files anywhere on the window for ExchangeVE / Files V2
        let dropped: Vec<String> = ctx.input(|i| {
            i.raw
                .dropped_files
                .iter()
                .filter_map(|f| f.path.as_ref().map(|p| p.to_string_lossy().to_string()))
                .collect()
        });
        if !dropped.is_empty() {
            let count = dropped.len();
            self.state.integration.staged_drop_files.extend(dropped);
            self.state.set_status(
                format!("{} archivo(s) añadidos a ExchangeVE. Pulsa Sincronizar.", count),
                StatusKind::Success,
            );
        }

        let palette = ThemePalette::from_layout(&self.state.layout, self.state.dark);
        palette.apply_to_egui(ctx, self.state.layout.studio.global_radius);

        let brand_h = self.state.layout.studio.brand_h;
        let nav_h = self.state.layout.studio.nav_h;
        let msg_h = self.state.layout.studio.msg_h;

        // 1. Original Brand Header Bar (`brandH: 60`) - Wordmark left, clean drag zone center, Dynamic/Theme/Window controls right
        egui::TopBottomPanel::top("novora_brand_bar")
            .exact_height(brand_h)
            .frame(egui::Frame::NONE.fill(palette.brand_bg).inner_margin(egui::Margin::symmetric(14, 0)))
            .show(ctx, |ui| {
                draw_brand_bar(ui, ctx, &mut self.state, &self.textures, &palette, &mut self.is_maximized);
            });

        // 2. Original Navigation Bar (`navH: 63`) with icons above labels & real PNG emblem on INICIO
        if !self.state.dynamic_mode {
            egui::TopBottomPanel::top("novora_nav_bar")
                .exact_height(nav_h)
                .frame(
                    egui::Frame::NONE
                        .fill(palette.brand_bg)
                        .stroke(Stroke::new(1.0_f32, palette.border))
                        .inner_margin(egui::Margin::symmetric(12, 4)),
                )
                .show(ctx, |ui| {
                    draw_nav_bar(ui, &mut self.state, &self.textures, &palette);
                });
        }

        // 3. Original Centered Message Strip (`msgH: 24`)
        egui::TopBottomPanel::top("novora_msg_bar")
            .exact_height(msg_h)
            .frame(
                egui::Frame::NONE
                    .fill(palette.card_sub_bg)
                    .stroke(Stroke::new(1.0_f32, palette.border))
                    .inner_margin(egui::Margin::symmetric(14, 2)),
            )
            .show(ctx, |ui| {
                draw_message_bar(ui, &self.state, &palette);
            });

        // 4. Main Workspace Canvas
        egui::CentralPanel::default()
            .frame(egui::Frame::NONE.fill(palette.window_top))
            .show(ctx, |ui| {
                let full_rect = ui.max_rect();
                paint_window_gradient(ui.painter(), full_rect, &palette);

                if self.state.dynamic_mode {
                    draw_dynamic_mode_view(ui, &mut self.state, &palette);
                } else {
                    if self.state.vision.running || self.state.vision_window_open {
                        let _ = self.vision_tex.sync_from_bridge(ctx, &self.state);
                    }
                    draw_studio_tab_canvas(
                        ui,
                        &mut self.state,
                        &self.textures,
                        self.vision_tex.handle.as_ref(),
                        &palette,
                    );
                }
            });

        // Dedicated native VisionEngine Live Viewport Window (USB & LAN H.264/H.265/AV1 + Audio + Touch/Keyboard + Overlay Bar)
        show_vision_live_viewport(ctx, &mut self.state, &mut self.vision_tex, &palette);

        // Outer 1px original window border (`WindowBorderBrush`)
        let screen = ctx.screen_rect();
        let win_border = if self.state.dark {
            Color32::from_rgb(0x36, 0x43, 0x5E)
        } else {
            Color32::from_rgb(0xB8, 0xC3, 0xD2)
        };
        ctx.layer_painter(egui::LayerId::new(
            egui::Order::Foreground,
            egui::Id::new("novora_window_border"),
        ))
        .rect_stroke(screen, CornerRadius::ZERO, Stroke::new(1.0_f32, win_border), StrokeKind::Inside);

        // 5. Optional Help / udev Guide Modal
        if self.state.show_guide_modal {
            draw_guide_modal(ctx, &mut self.state, &palette);
        }

        let anim_ms = self.state.layout.studio.anim_speed.max(100) as f32;
        let animating_tab = self.state.tab_changed_at.elapsed().as_secs_f32() * 1000.0 < anim_ms + 50.0;
        if animating_tab
            || (self.state.vision_window_open && self.state.vision.running)
            || self.state.streaming.is_active()
            || self.state.gamepad_poller.physical.connected
        {
            ctx.request_repaint_after(std::time::Duration::from_millis(16));
        } else {
            ctx.request_repaint_after(std::time::Duration::from_millis(500));
        }
    }
}

fn paint_window_gradient(painter: &egui::Painter, rect: Rect, palette: &ThemePalette) {
    let mut mesh = egui::Mesh::default();
    let idx = |x: f32, y: f32, c: Color32, m: &mut egui::Mesh| {
        let i = m.vertices.len() as u32;
        m.vertices.push(egui::epaint::Vertex {
            pos: Pos2::new(x, y),
            uv: egui::epaint::WHITE_UV,
            color: c,
        });
        i
    };
    let tl = idx(rect.left(), rect.top(), palette.window_top, &mut mesh);
    let tr = idx(rect.right(), rect.top(), palette.window_mid, &mut mesh);
    let br = idx(rect.right(), rect.bottom(), palette.window_bot, &mut mesh);
    let bl = idx(rect.left(), rect.bottom(), palette.window_mid, &mut mesh);
    mesh.add_triangle(tl, tr, br);
    mesh.add_triangle(tl, br, bl);
    painter.add(egui::Shape::mesh(mesh));
}

fn draw_brand_bar(
    ui: &mut Ui,
    ctx: &egui::Context,
    app: &mut AppState,
    textures: &BrandTextures,
    palette: &ThemePalette,
    is_maximized: &mut bool,
) {
    let full = ui.max_rect();
    // Allow dragging the borderless window on empty titlebar space
    let drag_rect = Rect::from_min_max(
        Pos2::new(full.left() + 200.0, full.top()),
        Pos2::new((full.right() - 390.0).max(full.left() + 220.0), full.bottom()),
    );
    let drag_resp = ui.interact(drag_rect, ui.id().with("titlebar_drag"), Sense::click_and_drag());
    if drag_resp.drag_started() {
        ctx.send_viewport_cmd(ViewportCommand::StartDrag);
    }
    if drag_resp.double_clicked() {
        *is_maximized = !*is_maximized;
        ctx.send_viewport_cmd(ViewportCommand::Maximized(*is_maximized));
    }

    ui.horizontal_centered(|ui| {
        // Left: Exact official NOVORA-LINK wordmark PNG (`176×40`), zero extra badges
        let wm = if app.dark {
            textures.wordmark_dark.as_ref()
        } else {
            textures.wordmark_light.as_ref()
        };
        if let Some(tex) = wm {
            let size = tex.size_vec2();
            let aspect = if size.y > 0.0 { size.x / size.y } else { 2.5 };
            let target_h = 38.0;
            let target_w = (target_h * aspect).min(176.0);
            ui.image(egui::load::SizedTexture::new(tex.id(), Vec2::new(target_w, target_h)));
        } else {
            ui.label(RichText::new("NOVORA-LINK").size(18.0).strong().color(palette.text));
        }

        // Right: Exact original Dynamic Mode pill + Dark/Light Theme pill + Borderless Window controls
        ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
            ui.spacing_mut().item_spacing.x = 4.0;

            // Window controls (Close, Maximize, Minimize — 40×40)
            for kind in ["close", "max", "min"] {
                let (r, resp) = ui.allocate_exact_size(Vec2::new(38.0, 38.0), Sense::click());
                if resp.hovered() {
                    let hover_bg = if kind == "close" {
                        Color32::from_rgba_unmultiplied(0xE8, 0x3A, 0x45, 0x38)
                    } else if app.dark {
                        Color32::from_rgb(0x1A, 0x23, 0x40)
                    } else {
                        Color32::from_rgb(0xEA, 0xEF, 0xFF)
                    };
                    ui.painter().rect_filled(r, CornerRadius::same(6), hover_bg);
                }
                paint_window_control_icon(ui.painter(), r.center(), kind, palette.text);
                if resp.clicked() {
                    match kind {
                        "close" => ctx.send_viewport_cmd(ViewportCommand::Close),
                        "max" => {
                            *is_maximized = !*is_maximized;
                            ctx.send_viewport_cmd(ViewportCommand::Maximized(*is_maximized));
                        }
                        "min" => ctx.send_viewport_cmd(ViewportCommand::Minimized(true)),
                        _ => {}
                    }
                }
            }

            ui.add_space(6.0);

            // Original Theme Toggle Pill (Moon + "Dark" | Sun + "Light")
            let (theme_bg, theme_border, theme_txt_col, theme_lbl) = if app.dark {
                (
                    Color32::from_rgb(0x11, 0x18, 0x2E),
                    Color32::from_rgb(0x43, 0x5E, 0xFF),
                    Color32::from_rgb(0xE8, 0xED, 0xFF),
                    "Dark",
                )
            } else {
                (
                    Color32::WHITE,
                    Color32::from_rgb(0xD9, 0x77, 0x06),
                    Color32::from_rgb(0x92, 0x40, 0x0E),
                    "Light",
                )
            };
            let (tr, tresp) = ui.allocate_exact_size(Vec2::new(82.0, 32.0), Sense::click());
            ui.painter().rect_filled(tr, CornerRadius::same(16), theme_bg);
            ui.painter().rect_stroke(tr, CornerRadius::same(16), Stroke::new(1.5_f32, theme_border), StrokeKind::Inside);
            let icon_c = Pos2::new(tr.left() + 20.0, tr.center().y);
            if app.dark {
                paint_moon_icon(ui.painter(), icon_c, 15.0);
            } else {
                paint_sun_icon(ui.painter(), icon_c, 15.0);
            }
            ui.painter().text(
                Pos2::new(tr.left() + 34.0, tr.center().y),
                Align2::LEFT_CENTER,
                theme_lbl,
                FontId::proportional(11.0),
                theme_txt_col,
            );
            if tresp.clicked() {
                app.dark = !app.dark;
                app.save_app_settings();
            }

            ui.add_space(6.0);

            // Original Dynamic Mode Pill ("MODO DINÁMICO" / "NOVORA NORMAL")
            let dyn_active = app.dynamic_mode;
            let (dyn_bg, dyn_border, dyn_fg, dyn_lbl) = if dyn_active {
                (
                    Color32::from_rgb(0x24, 0x43, 0xE6),
                    Color32::from_rgb(0x24, 0x43, 0xE6),
                    Color32::WHITE,
                    "NOVORA NORMAL",
                )
            } else {
                (palette.card_sub_bg, palette.border, palette.text, "MODO DINÁMICO")
            };
            let (dr, dresp) = ui.allocate_exact_size(Vec2::new(136.0, 32.0), Sense::click());
            ui.painter().rect_filled(dr, CornerRadius::same(16), dyn_bg);
            ui.painter().rect_stroke(dr, CornerRadius::same(16), Stroke::new(1.5_f32, dyn_border), StrokeKind::Inside);
            let dot_col = if dyn_active {
                Color32::WHITE
            } else if app.is_connected() {
                palette.green
            } else {
                palette.muted
            };
            ui.painter().circle_filled(Pos2::new(dr.left() + 14.0, dr.center().y), 3.8, dot_col);
            ui.painter().text(
                Pos2::new(dr.left() + 24.0, dr.center().y),
                Align2::LEFT_CENTER,
                dyn_lbl,
                FontId::proportional(10.5),
                dyn_fg,
            );
            if dresp.clicked() {
                app.dynamic_mode = !app.dynamic_mode;
                app.tab_changed_at = std::time::Instant::now();
                if app.dynamic_mode {
                    ctx.send_viewport_cmd(ViewportCommand::InnerSize(Vec2::new(840.0, 580.0)));
                } else {
                    ctx.send_viewport_cmd(ViewportCommand::InnerSize(Vec2::new(1080.0, 660.0)));
                }
            }
        });
    });
}

/// Original Navigation Bar: 7 centered tabs, vertical icon (or real NOVORA PNG emblem on INICIO) above 10.5px bold label,
/// active tab styled as outlined pill (`nv-selected`) in `TextBrush` over `PanelBrush2`.
fn draw_nav_bar(
    ui: &mut Ui,
    app: &mut AppState,
    textures: &BrandTextures,
    palette: &ThemePalette,
) {
    ui.horizontal_centered(|ui| {
        let total_tabs = MAIN_TAB_ORDER.len() as f32;
        let avail_w = ui.available_width();
        let spacing = 6.0;
        let tab_w = ((avail_w - spacing * (total_tabs - 1.0)) / total_tabs).clamp(108.0, 136.0);
        let total_row_w = tab_w * total_tabs + spacing * (total_tabs - 1.0);
        let left_pad = ((avail_w - total_row_w) * 0.5).max(0.0);
        ui.add_space(left_pad);

        let tab_h = (ui.available_height() - 2.0).clamp(46.0, 58.0);
        let hover_bg = if app.dark {
            Color32::from_rgb(0x1A, 0x23, 0x40)
        } else {
            Color32::from_rgb(0xEA, 0xEF, 0xFF)
        };

        for &tab_id in MAIN_TAB_ORDER {
            let label = app.layout.nav_label(tab_id).to_string();
            let active = app.active_tab == tab_id
                || (tab_id == "Configuración" && app.active_tab == "Rendimiento");

            let (rect, resp) = ui.allocate_exact_size(Vec2::new(tab_w, tab_h), Sense::click());
            let painter = ui.painter();

            if active {
                painter.rect_filled(rect, CornerRadius::same(12), palette.card_sub_bg);
                painter.rect_stroke(
                    rect,
                    CornerRadius::same(12),
                    Stroke::new(1.5_f32, palette.text),
                    StrokeKind::Inside,
                );
            } else if resp.hovered() {
                painter.rect_filled(rect, CornerRadius::same(12), hover_bg);
            }

            let icon_center = Pos2::new(rect.center().x, rect.top() + tab_h * 0.36);
            if tab_id == "Inicio" {
                let emb = if app.dark {
                    textures.emblem_dark.as_ref()
                } else {
                    textures.emblem_light.as_ref()
                };
                if let Some(tex) = emb {
                    let img_r = Rect::from_center_size(icon_center, Vec2::splat(26.0));
                    painter.image(
                        tex.id(),
                        img_r,
                        Rect::from_min_max(Pos2::ZERO, Pos2::new(1.0, 1.0)),
                        Color32::WHITE,
                    );
                }
            } else {
                paint_nav_icon(painter, icon_center, 21.0, tab_id, palette.accent);
            }

            painter.text(
                Pos2::new(rect.center().x, rect.bottom() - 10.0),
                Align2::CENTER_CENTER,
                label,
                FontId::proportional(10.0),
                if active || resp.hovered() {
                    palette.text
                } else {
                    palette.text.linear_multiply(0.88)
                },
            );

            if resp.clicked() {
                app.switch_tab(tab_id);
            }
        }
    });
}

fn draw_message_bar(ui: &mut Ui, app: &AppState, palette: &ThemePalette) {
    let dot_col = match app.status_kind {
        StatusKind::Info => palette.green,
        StatusKind::Success => palette.green,
        StatusKind::Warning => palette.orange,
        StatusKind::Error => palette.danger,
    };
    let text_col = match app.status_kind {
        StatusKind::Error => palette.danger,
        StatusKind::Warning => palette.orange,
        _ => palette.text,
    };
    ui.with_layout(egui::Layout::centered_and_justified(egui::Direction::LeftToRight), |ui| {
        ui.horizontal_centered(|ui| {
            let (dr, _) = ui.allocate_exact_size(Vec2::splat(10.0), Sense::hover());
            ui.painter().circle_filled(dr.center(), 4.5, dot_col);
            ui.label(RichText::new(&app.status_message).size(11.5).color(text_col));
        });
    });
}

/// Renders the exact UX-UI Studio card coordinates (`x, y, w, h`) from `1.4.13.json`,
/// proportionally scaled to the available viewport with 340ms `zoom` tab entrance and `lift` hover.
fn draw_studio_tab_canvas(
    ui: &mut Ui,
    app: &mut AppState,
    textures: &BrandTextures,
    live_stream_tex: Option<&TextureHandle>,
    palette: &ThemePalette,
) {
    let tab_id = app.active_tab.clone();
    let cards: Vec<CardSpec> = app
        .layout
        .tabs
        .get(&tab_id)
        .map(|t| t.cards.clone())
        .unwrap_or_default();

    let (min_x, min_y, content_w, content_h) = app.layout.tab_bounds(&tab_id);
    let viewport = ui.max_rect().shrink2(Vec2::new(16.0, 12.0));
    let scale_x = viewport.width() / content_w.max(1.0);
    let scale_y = viewport.height() / content_h.max(1.0);
    let scale = scale_x.min(scale_y).clamp(0.62, 1.38);

    let scaled_w = content_w * scale;
    let scaled_h = content_h * scale;
    let origin = Pos2::new(
        viewport.left() + (viewport.width() - scaled_w) * 0.5,
        viewport.top() + (viewport.height() - scaled_h) * 0.5,
    );

    let anim_ms = app.layout.studio.anim_speed.max(80) as f32;
    let raw_t = (app.tab_changed_at.elapsed().as_secs_f32() * 1000.0 / anim_ms).clamp(0.0, 1.0);
    let eased = ease_out_cubic(raw_t);
    let zoom_factor = if app.layout.studio.tab_anim == "zoom" {
        0.94 + 0.06 * eased
    } else {
        1.0
    };
    let canvas_center = Pos2::new(origin.x + scaled_w * 0.5, origin.y + scaled_h * 0.5);

    let global_radius = app.layout.studio.global_radius;
    let pointer_pos = ui.input(|i| i.pointer.hover_pos());

    for card in &cards {
        let rx = origin.x + (card.x - min_x) * scale;
        let ry = origin.y + (card.y - min_y) * scale;
        let rw = card.w * scale;
        let rh = card.h * scale;

        let base_rect = Rect::from_min_size(Pos2::new(rx, ry), Vec2::new(rw, rh));
        let zoomed_min = canvas_center + (base_rect.min - canvas_center) * zoom_factor;
        let zoomed_max = canvas_center + (base_rect.max - canvas_center) * zoom_factor;
        let mut rect = Rect::from_min_max(zoomed_min, zoomed_max);

        let wants_lift = card.anim.as_deref() == Some("lift");
        let hovered = pointer_pos.map(|p| rect.contains(p)).unwrap_or(false);
        let prog = app
            .card_hover_progress
            .entry(card.id.clone())
            .or_insert(0.0);
        let target = if hovered && wants_lift { 1.0 } else { 0.0 };
        *prog += (target - *prog) * 0.22;
        if (*prog - target).abs() > 0.01 {
            ui.ctx().request_repaint();
        }
        rect = rect.translate(Vec2::new(0.0, -(*prog * 2.5)));

        let radius = (card.radius.unwrap_or(global_radius) * scale.clamp(0.85, 1.15)).round() as u8;
        let painter = ui.painter();

        // Subtle card shadow matching original (`0 4 22 #38000000`)
        let shadow_alpha = (22.0 + 24.0 * *prog) as u8;
        painter.rect_filled(
            rect.translate(Vec2::new(0.0, 3.0 + *prog * 2.0)),
            CornerRadius::same(radius),
            Color32::from_rgba_unmultiplied(0, 0, 0, shadow_alpha),
        );

        let bg = if hovered {
            palette.card_bg_hover
        } else {
            palette.card_bg
        };
        let stroke_col = if hovered {
            palette.border_hover
        } else {
            palette.border
        };
        painter.rect_filled(rect, CornerRadius::same(radius), bg);
        painter.rect_stroke(
            rect,
            CornerRadius::same(radius),
            Stroke::new(if hovered { 1.3_f32 } else { 1.0_f32 }, stroke_col),
            StrokeKind::Inside,
        );
        painter.line_segment(
            [
                Pos2::new(rect.left() + radius as f32, rect.top() + 1.0),
                Pos2::new(rect.right() - radius as f32, rect.top() + 1.0),
            ],
            Stroke::new(1.0_f32, palette.glass_edge),
        );

        let inner = rect.shrink2(Vec2::new(
            12.0 * scale.clamp(0.85, 1.1),
            10.0 * scale.clamp(0.85, 1.1),
        ));
        let mut child_ui = ui.new_child(
            egui::UiBuilder::new()
                .max_rect(inner)
                .layout(egui::Layout::top_down(egui::Align::LEFT)),
        );
        child_ui.set_clip_rect(inner);
        render_card_contents(
            &mut child_ui,
            card,
            app,
            palette,
            &textures.gamepad_art,
            textures.link_control_dark.as_ref(),
            live_stream_tex,
            scale,
        );
    }
}

/// 100% faithful original Dynamic Mode (`MainWindow.DynamicMode.cs`):
/// Panel A (connection pill, route, buttons, MEDICIONES · LE) +
/// Panel B (left vertical BAT bar + 3 rows: CPU/RAM/Temp, LE metrics, 4 vertical ExIn sliders).
fn draw_dynamic_mode_view(ui: &mut Ui, app: &mut AppState, palette: &ThemePalette) {
    let area = ui.max_rect().shrink2(Vec2::new(16.0, 12.0));
    let mut child = ui.new_child(
        egui::UiBuilder::new()
            .max_rect(area)
            .layout(egui::Layout::top_down(egui::Align::LEFT)),
    );

    // Panel A (top docked card)
    egui::Frame::NONE
        .fill(palette.card_bg)
        .stroke(Stroke::new(1.0_f32, palette.border))
        .corner_radius(CornerRadius::same(14))
        .inner_margin(egui::Margin::symmetric(14, 12))
        .show(&mut child, |ui| {
            ui.set_width(ui.available_width());
            ui.horizontal(|ui| {
                // Left block
                ui.vertical(|ui| {
                    let conn = app.is_connected();
                    egui::Frame::NONE
                        .fill(palette.card_sub_bg)
                        .stroke(Stroke::new(1.0_f32, palette.border))
                        .corner_radius(CornerRadius::same(12))
                        .inner_margin(egui::Margin::symmetric(10, 4))
                        .show(ui, |ui| {
                            ui.horizontal(|ui| {
                                let (dr, _) = ui.allocate_exact_size(Vec2::splat(8.0), Sense::hover());
                                ui.painter().circle_filled(
                                    dr.center(),
                                    4.0,
                                    if conn { palette.green } else { palette.muted },
                                );
                                ui.label(
                                    RichText::new(if conn { "CONECTADO" } else { "DESCONECTADO" })
                                        .size(11.0)
                                        .strong()
                                        .color(palette.text),
                                );
                            });
                        });
                    ui.add_space(6.0);
                    ui.label(
                        RichText::new(app.active_device_label())
                            .size(15.0)
                            .strong()
                            .color(palette.text),
                    );
                    ui.add_space(6.0);
                    ui.horizontal(|ui| {
                        let switch_lbl = if app.link.route == "USB" {
                            "CAMBIAR A LAN"
                        } else {
                            "CAMBIAR A USB"
                        };
                        if secondary_button(ui, switch_lbl, palette).clicked() {
                            if app.link.route == "USB" {
                                app.start_lan_control();
                            } else {
                                app.prepare_usb_route();
                            }
                        }
                        if primary_pill_button(
                            ui,
                            if app.vision.running { "DETENER" } else { "INICIAR" },
                            app.vision.running,
                            palette,
                        )
                        .clicked()
                        {
                            app.toggle_vision_session();
                        }
                    });
                });

                // Right block: action column + MEDICIONES · LE box
                ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                    egui::Frame::NONE
                        .fill(palette.card_sub_bg)
                        .stroke(Stroke::new(1.0_f32, palette.border))
                        .corner_radius(CornerRadius::same(10))
                        .inner_margin(egui::Margin::symmetric(10, 8))
                        .show(ui, |ui| {
                            ui.set_min_width(220.0);
                            ui.vertical(|ui| {
                                ui.label(
                                    RichText::new("MEDICIONES · LE")
                                        .size(10.0)
                                        .strong()
                                        .color(palette.accent_text),
                                );
                                ui.add_space(4.0);
                                egui::Grid::new("dyn_panel_a_le")
                                    .num_columns(2)
                                    .spacing([14.0, 4.0])
                                    .show(ui, |ui| {
                                        dyn_cell(ui, "↑ Mb", &format!("{:.2} Mbps", app.link.up_mbps), palette);
                                        dyn_cell(ui, "↓ Mb", &format!("{:.2} Mbps", app.link.down_mbps), palette);
                                        ui.end_row();
                                        dyn_cell(ui, "TRAFICO RELAY", &format!("{:.2} MB", app.link.relay_mb), palette);
                                        let tun = app
                                            .link
                                            .tunnel_rtt_ms
                                            .map(|v| format!("{:.1} ms", v))
                                            .unwrap_or_else(|| "—".to_string());
                                        dyn_cell(ui, "Túnel ↔ AND", &tun, palette);
                                        ui.end_row();
                                    });
                            });
                        });

                    ui.add_space(10.0);

                    ui.vertical(|ui| {
                        if secondary_button(ui, "DESACTIVAR", palette).clicked() {
                            app.deactivate_all_engines();
                        }
                        ui.add_space(4.0);
                        let exin_lbl = if !app.exin_settings.enabled {
                            "EXIN INACTIVO".to_string()
                        } else {
                            format!("EXIN ACTIVO · {}", app.exin_settings.mode.to_uppercase())
                        };
                        if secondary_button(ui, &exin_lbl, palette).clicked() {
                            app.exin_settings.enabled = !app.exin_settings.enabled;
                            app.exin_settings.save();
                        }
                    });
                });
            });
        });

    child.add_space(10.0);

    // Panel B (bottom docked card)
    egui::Frame::NONE
        .fill(palette.card_bg)
        .stroke(Stroke::new(1.0_f32, palette.border))
        .corner_radius(CornerRadius::same(14))
        .inner_margin(egui::Margin::symmetric(14, 12))
        .show(&mut child, |ui| {
            ui.set_width(ui.available_width());
            ui.horizontal(|ui| {
                // Left vertical Battery bar (`26×136`) with original thresholds
                let has_bat = app.android_metrics.is_some();
                let bat = app.android_metrics.as_ref().map(|m| m.battery_percent).unwrap_or(0);
                let chg = app.android_metrics.as_ref().map(|m| m.is_charging).unwrap_or(false);
                ui.vertical(|ui| {
                    ui.label(RichText::new("BAT").size(10.0).strong().color(palette.muted));
                    ui.add_space(4.0);
                    let (rect, _) = ui.allocate_exact_size(Vec2::new(28.0, 146.0), Sense::hover());
                    let p = ui.painter();
                    p.rect_filled(rect, CornerRadius::same(8), palette.card_sub_bg);
                    p.rect_stroke(rect, CornerRadius::same(8), Stroke::new(1.0_f32, palette.border), StrokeKind::Inside);
                    if has_bat {
                        let inner = rect.shrink(2.0);
                        let fill_h = (inner.height() * (bat as f32 / 100.0)).max(4.0);
                        let fill = Rect::from_min_max(Pos2::new(inner.left(), inner.bottom() - fill_h), inner.max);
                        let fill_col = if bat <= 20 {
                            palette.danger
                        } else if bat <= 40 {
                            palette.orange
                        } else {
                            palette.green
                        };
                        p.rect_filled(fill, CornerRadius::same(6), fill_col);
                    }
                    ui.add_space(4.0);
                    let bat_txt = if !has_bat {
                        "—%".to_string()
                    } else if chg {
                        format!("{}% ⚡", bat)
                    } else {
                        format!("{}%", bat)
                    };
                    ui.label(RichText::new(bat_txt).size(11.0).strong().color(palette.text));
                });

                ui.add_space(12.0);

                // Right column: 3 stacked rows matching original Panel B
                ui.vertical(|ui| {
                    let avail_w = ui.available_width();
                    // Row 1: CPU / RAM / % Temperatura
                    let (cpu, ram, temp) = app
                        .android_metrics
                        .as_ref()
                        .map(|m| {
                            (
                                format!("{:.0}%", m.cpu_percent),
                                format!("{:.0}%", m.ram_percent),
                                format!("{:.1}°C · {}%", m.temperature_c, m.temperature_percent),
                            )
                        })
                        .unwrap_or_else(|| ("—%".into(), "—%".into(), "—°C · —%".into()));

                    let col3 = ((avail_w - 16.0) / 3.0).max(90.0);
                    ui.horizontal(|ui| {
                        dyn_metric_card(ui, col3, "CPU", &cpu, palette.accent_text, palette);
                        dyn_metric_card(ui, col3, "RAM", &ram, palette.text, palette);
                        dyn_metric_card(ui, col3, "% Temperatura", &temp, palette.accent_text, palette);
                    });

                    ui.add_space(8.0);

                    // Row 2: 4 LinkEngine boxes
                    let col4 = ((avail_w - 24.0) / 4.0).max(75.0);
                    let rates = if app.link.active {
                        format!("↑{:.1} / ↓{:.1}", app.link.up_mbps, app.link.down_mbps)
                    } else {
                        "— / —".to_string()
                    };
                    let tun = app
                        .link
                        .tunnel_rtt_ms
                        .map(|v| format!("{:.1} ms", v))
                        .unwrap_or_else(|| "—".to_string());
                    ui.horizontal(|ui| {
                        dyn_metric_card(ui, col4, "ESTADO LE", &app.link.state_label, palette.text, palette);
                        dyn_metric_card(ui, col4, "TRAFICO RELAY", &format!("{:.1} MB", app.link.relay_mb), palette.text, palette);
                        dyn_metric_card(ui, col4, "Mb↑ / Mb↓", &rates, palette.text, palette);
                        dyn_metric_card(ui, col4, "TUNEL ↔ ANDROID", &tun, palette.text, palette);
                    });

                    ui.add_space(8.0);

                    // Row 3: 4 Vertical ExIn Sensitivity Slider Boxes
                    let mut changed = false;
                    ui.horizontal(|ui| {
                        changed |= dyn_vslider_card(ui, col4, "GAME · GATILLOS", &mut app.exin_settings.game_trigger_sensitivity, 25..=200, palette);
                        changed |= dyn_vslider_card(ui, col4, "GAME · JOYSTICKS", &mut app.exin_settings.game_stick_sensitivity, 25..=150, palette);
                        changed |= dyn_vslider_card(ui, col4, "UI · JOYSTICKS", &mut app.exin_settings.pointer_sensitivity, 5..=40, palette);
                        changed |= dyn_vslider_card(ui, col4, "UI · MOUSE", &mut app.exin_settings.ui_mouse_sensitivity, 5..=40, palette);
                    });
                    if changed {
                        app.exin_settings.save();
                    }
                });
            });
        });
}

fn dyn_cell(ui: &mut Ui, label: &str, value: &str, palette: &ThemePalette) {
    ui.vertical(|ui| {
        ui.label(RichText::new(label).size(9.5).strong().color(palette.muted));
        ui.label(RichText::new(value).size(11.5).strong().color(palette.text));
    });
}

fn dyn_metric_card(
    ui: &mut Ui,
    width: f32,
    label: &str,
    value: &str,
    val_col: Color32,
    palette: &ThemePalette,
) {
    egui::Frame::NONE
        .fill(palette.card_sub_bg)
        .stroke(Stroke::new(1.0_f32, palette.border))
        .corner_radius(CornerRadius::same(8))
        .inner_margin(egui::Margin::symmetric(8, 6))
        .show(ui, |ui| {
            ui.set_width((width - 16.0).max(60.0));
            ui.vertical(|ui| {
                ui.label(RichText::new(label).size(9.0).strong().color(palette.muted));
                ui.label(RichText::new(value).size(12.5).strong().color(val_col));
            });
        });
}

fn dyn_vslider_card(
    ui: &mut Ui,
    width: f32,
    title: &str,
    value: &mut i32,
    range: std::ops::RangeInclusive<i32>,
    palette: &ThemePalette,
) -> bool {
    let mut changed = false;
    egui::Frame::NONE
        .fill(palette.card_sub_bg)
        .stroke(Stroke::new(1.0_f32, palette.border))
        .corner_radius(CornerRadius::same(8))
        .inner_margin(egui::Margin::same(6))
        .show(ui, |ui| {
            ui.set_width((width - 14.0).max(60.0));
            ui.vertical_centered(|ui| {
                ui.label(RichText::new(title).size(8.8).strong().color(palette.muted));
                ui.spacing_mut().slider_width = 72.0;
                changed = ui
                    .add(Slider::new(value, range).vertical().show_value(false))
                    .changed();
                ui.label(
                    RichText::new(format!("{}%", *value))
                        .size(11.0)
                        .strong()
                        .color(palette.accent_text),
                );
            });
        });
    changed
}

fn draw_guide_modal(ctx: &egui::Context, app: &mut AppState, palette: &ThemePalette) {
    let mut open = app.show_guide_modal;
    egui::Window::new("Guía USB / LAN y reglas udev (NOVORA-LINK)")
        .open(&mut open)
        .collapsible(false)
        .resizable(true)
        .default_width(560.0)
        .show(ctx, |ui| {
            ui.label(
                RichText::new(format!("Plataforma actual: {}", crate::platform::os_label()))
                    .strong()
                    .color(palette.accent_text),
            );
            ui.add_space(6.0);
            if cfg!(target_os = "windows") {
                ui.label("1. Instala el driver USB de tu fabricante Android y activa Depuración USB.");
                ui.label("2. Asegúrate de tener adb.exe y ffmpeg.exe disponibles en PATH.");
                ui.label("3. Permite TCP 27215 y UDP 27216 en el perfil de red privada de Windows Defender.");
            } else {
                ui.label("1. Copia estas reglas a /etc/udev/rules.d/99-novora-android.rules:");
                egui::ScrollArea::vertical().max_height(210.0).show(ui, |ui| {
                    ui.add(
                        egui::TextEdit::multiline(&mut UDEV_RULES.to_string())
                            .font(egui::TextStyle::Monospace)
                            .desired_width(f32::INFINITY),
                    );
                });
                ui.add_space(4.0);
                ui.horizontal(|ui| {
                    if secondary_button(ui, "Copiar reglas udev", palette).clicked() {
                        app.copy_text_to_clipboard(UDEV_RULES, "Reglas 99-novora-android.rules copiadas al portapapeles.");
                    }
                    ui.label("sudo udevadm control --reload-rules && sudo udevadm trigger");
                });
            }
        });
    app.show_guide_modal = open;
}
