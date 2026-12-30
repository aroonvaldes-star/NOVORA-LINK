use crate::platform::recordings_dir;
use crate::state::{AppState, StatusKind};
use crate::theme::ThemePalette;
use crate::vision_engine::VisionInputCommand;
use egui::{
    Align2, Color32, ColorImage, CornerRadius, Event, FontId, Key, Pos2, Rect, RichText, Sense,
    Stroke, StrokeKind, TextureHandle, TextureOptions, Vec2, ViewportBuilder, ViewportId,
};

pub struct VisionLiveTexture {
    pub handle: Option<TextureHandle>,
    pub last_seq: u64,
    pub dragging: bool,
    pub fullscreen: bool,
}

impl Default for VisionLiveTexture {
    fn default() -> Self {
        Self {
            handle: None,
            last_seq: 0,
            dragging: false,
            fullscreen: false,
        }
    }
}

impl VisionLiveTexture {
    /// Uploads the newest decoded RGBA frame from VisionLiveBridge onto the GPU texture.
    pub fn sync_from_bridge(&mut self, ctx: &egui::Context, app: &AppState) -> Option<(u32, u32)> {
        let (dims, maybe_upload) = {
            let guard = app.vision_bridge.latest_frame.lock().ok()?;
            let frame = guard.as_ref()?;
            let dims = (frame.width, frame.height);
            if frame.seq == self.last_seq {
                return Some(dims);
            }
            let upload = if frame.rgba.len() == (frame.width * frame.height * 4) as usize {
                let ci = ColorImage::from_rgba_unmultiplied(
                    [frame.width as usize, frame.height as usize],
                    &frame.rgba,
                );
                Some((frame.seq, ci))
            } else {
                None
            };
            (dims, upload)
        };

        if let Some((seq, ci)) = maybe_upload {
            if let Some(ref mut tex) = self.handle {
                tex.set(ci, TextureOptions::LINEAR);
            } else {
                self.handle = Some(ctx.load_texture("ve_live_screen", ci, TextureOptions::LINEAR));
            }
            self.last_seq = seq;
        }
        Some(dims)
    }

    pub fn save_screenshot(&self, app: &AppState) -> Result<String, String> {
        let frame = app
            .vision_bridge
            .latest_frame
            .lock()
            .ok()
            .and_then(|g| g.clone())
            .ok_or_else(|| "Aún no hay ningún fotograma recibido para capturar.".to_string())?;
        let dir = recordings_dir();
        std::fs::create_dir_all(&dir).map_err(|e| e.to_string())?;
        let name = format!("VE_Captura_{}.png", chrono::Local::now().format("%Y%m%d_%H%M%S"));
        let path = dir.join(&name);
        let img = image::RgbaImage::from_raw(frame.width, frame.height, frame.rgba)
            .ok_or_else(|| "Buffer de imagen inválido.".to_string())?;
        img.save(&path).map_err(|e| format!("Error guardando PNG: {}", e))?;
        Ok(path.to_string_lossy().to_string())
    }
}

/// Renders the dedicated native VisionEngine Live Viewport window with:
/// - Real decoded Android RGBA frames at full refresh rate
/// - Real mouse/touch/drag/scroll/right-click(Back)/middle-click(Home)/keyboard/text forwarding to Android
/// - Original NOVORA VisionEngine bottom overlay bar (Back, Home, Recents, Mute, Screenshot, Vol-, Vol+, Power, Close)
pub fn show_vision_live_viewport(
    ctx: &egui::Context,
    app: &mut AppState,
    live_tex: &mut VisionLiveTexture,
    palette: &ThemePalette,
) {
    if !app.vision_window_open {
        return;
    }

    let vp_id = ViewportId::from_hash_of("novora_vision_live_viewport");
    let builder = ViewportBuilder::default()
        .with_title("NOVORA VisionEngine")
        .with_inner_size([440.0, 820.0])
        .with_min_inner_size([300.0, 480.0]);

    let mut close_requested = false;
    let mut screenshot_requested = false;

    ctx.show_viewport_immediate(vp_id, builder, |vp_ctx, _class| {
        if vp_ctx.input(|i| i.viewport().close_requested()) {
            close_requested = true;
        }

        let live_dims = live_tex.sync_from_bridge(vp_ctx, app);
        let metrics = app.vision_bridge.snapshot_metrics();

        // Bottom Overlay Control Bar (matching LinuxVisionOverlayBars.cs)
        egui::TopBottomPanel::bottom("ve_overlay_bar")
            .exact_height(44.0)
            .frame(
                egui::Frame::NONE
                    .fill(Color32::from_rgba_unmultiplied(0x0B, 0x10, 0x1D, 0xF5))
                    .stroke(Stroke::new(1.0_f32, palette.border))
                    .inner_margin(egui::Margin::symmetric(8, 6)),
            )
            .show(vp_ctx, |ui| {
                ui.horizontal_centered(|ui| {
                    if overlay_btn(ui, "◀", "Atrás (Android Back)").clicked() {
                        app.vision_bridge.send_nav_key(4);
                    }
                    if overlay_btn(ui, "●", "Inicio (Android Home)").clicked() {
                        app.vision_bridge.send_nav_key(3);
                    }
                    if overlay_btn(ui, "▢", "Recientes").clicked() {
                        app.vision_bridge.send_nav_key(187);
                    }
                    ui.separator();
                    let muted = metrics.audio_muted;
                    if overlay_btn(ui, if muted { "🔇" } else { "🔊" }, "Silenciar / Activar audio").clicked() {
                        app.vision_bridge.set_muted(!muted);
                    }
                    if overlay_btn(ui, "📷", "Guardar captura PNG").clicked() {
                        screenshot_requested = true;
                    }
                    if overlay_btn(ui, "🔉", "Bajar volumen").clicked() {
                        app.vision_bridge.send_nav_key(25);
                    }
                    if overlay_btn(ui, "🔊+", "Subir volumen").clicked() {
                        app.vision_bridge.send_nav_key(24);
                    }
                    if overlay_btn(ui, "⏻", "Encender / Apagar pantalla").clicked() {
                        app.vision_bridge.send_nav_key(26);
                    }

                    ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                        if overlay_btn(ui, "✕", "Detener VisionEngine").clicked() {
                            close_requested = true;
                        }
                        let fs_label = if live_tex.fullscreen { "🗗" } else { "⛶" };
                        let fs_tip = if live_tex.fullscreen {
                            "Salir de pantalla completa"
                        } else {
                            "Pantalla completa"
                        };
                        if overlay_btn(ui, fs_label, fs_tip).clicked() {
                            live_tex.fullscreen = !live_tex.fullscreen;
                            vp_ctx.send_viewport_cmd(egui::ViewportCommand::Fullscreen(
                                live_tex.fullscreen,
                            ));
                        }
                        let stat = if metrics.frames_decoded > 0 {
                            format!(
                                "{}×{} · {:.0} FPS · {}",
                                metrics.width, metrics.height, metrics.fps, metrics.actual_decoder
                            )
                        } else {
                            metrics.phase.clone()
                        };
                        ui.label(RichText::new(stat).size(10.0).color(Color32::from_rgb(0xB8, 0xC2, 0xD6)));
                    });
                });
            });

        // Main Screen Canvas
        egui::CentralPanel::default()
            .frame(egui::Frame::NONE.fill(Color32::from_rgb(0x05, 0x07, 0x0E)))
            .show(vp_ctx, |ui| {
                let avail = ui.available_rect_before_wrap();
                let response = ui.allocate_rect(avail, Sense::click_and_drag());
                let painter = ui.painter_at(avail);

                if let (Some(tex), Some((vw, vh))) = (&live_tex.handle, live_dims) {
                    let aspect = vw as f32 / vh.max(1) as f32;
                    let avail_aspect = avail.width() / avail.height().max(1.0);
                    let (dw, dh) = if avail_aspect > aspect {
                        (avail.height() * aspect, avail.height())
                    } else {
                        (avail.width(), avail.width() / aspect.max(0.01))
                    };
                    let video_rect = Rect::from_center_size(avail.center(), Vec2::new(dw, dh));
                    painter.image(
                        tex.id(),
                        video_rect,
                        Rect::from_min_max(Pos2::ZERO, Pos2::new(1.0, 1.0)),
                        Color32::WHITE,
                    );

                    // Forward real pointer, drag, scroll, right-click (Back), middle-click (Home), keyboard & text!
                    forward_viewport_input(vp_ctx, &response, video_rect, vw as u16, vh as u16, app, live_tex);
                } else {
                    // Waiting for Android capture authorization / first H.264/H.265 keyframe
                    painter.rect_stroke(
                        avail.shrink(14.0),
                        CornerRadius::same(12),
                        Stroke::new(1.0_f32, palette.border),
                        StrokeKind::Inside,
                    );
                    painter.text(
                        avail.center() - Vec2::new(0.0, 26.0),
                        Align2::CENTER_CENTER,
                        "NOVORA VisionEngine",
                        FontId::proportional(18.0),
                        Color32::WHITE,
                    );
                    painter.text(
                        avail.center() + Vec2::new(0.0, 4.0),
                        Align2::CENTER_CENTER,
                        &metrics.phase,
                        FontId::proportional(12.0),
                        palette.accent,
                    );
                    painter.text(
                        avail.center() + Vec2::new(0.0, 32.0),
                        Align2::CENTER_CENTER,
                        "Mantén LINK Control abierto en Android y acepta el permiso de captura.\nEl flujo H.264/H.265 aparecerá automáticamente aquí.",
                        FontId::proportional(11.0),
                        Color32::from_rgb(0x9A, 0xA6, 0xBF),
                    );
                }
            });

        vp_ctx.request_repaint_after(std::time::Duration::from_millis(16));
    });

    if screenshot_requested {
        match live_tex.save_screenshot(app) {
            Ok(path) => app.set_status(format!("Captura guardada en {}", path), StatusKind::Success),
            Err(e) => app.set_status(e, StatusKind::Warning),
        }
    }

    if close_requested {
        app.vision_window_open = false;
        if app.vision.running {
            app.toggle_vision_session();
        }
    }
}

fn overlay_btn(ui: &mut egui::Ui, label: &str, tooltip: &str) -> egui::Response {
    ui.add(
        egui::Button::new(RichText::new(label).size(12.0).color(Color32::WHITE))
            .fill(Color32::from_rgb(0x18, 0x22, 0x38))
            .stroke(Stroke::new(1.0_f32, Color32::from_rgb(0x33, 0x41, 0x55)))
            .corner_radius(CornerRadius::same(6))
            .min_size(Vec2::new(30.0, 28.0)),
    )
    .on_hover_text(tooltip)
}

fn map_to_android(pos: Pos2, video_rect: Rect, w: u16, h: u16, clamp: bool) -> Option<(i32, i32)> {
    if !clamp && !video_rect.contains(pos) {
        return None;
    }
    let nx = ((pos.x - video_rect.left()) / video_rect.width().max(1.0)).clamp(0.0, 1.0);
    let ny = ((pos.y - video_rect.top()) / video_rect.height().max(1.0)).clamp(0.0, 1.0);
    let px = (nx * (w.saturating_sub(1) as f32)).round() as i32;
    let py = (ny * (h.saturating_sub(1) as f32)).round() as i32;
    Some((px, py))
}

fn forward_viewport_input(
    ctx: &egui::Context,
    response: &egui::Response,
    video_rect: Rect,
    w: u16,
    h: u16,
    app: &AppState,
    live_tex: &mut VisionLiveTexture,
) {
    // Secondary click = Android Back, Middle click = Android Home (matching LinuxVisionInput.cs)
    if response.secondary_clicked() {
        app.vision_bridge.send_nav_key(4);
    }
    if response.middle_clicked() {
        app.vision_bridge.send_nav_key(3);
    }

    // Left pointer down / drag / up -> Android Touch MotionEvent
    let (primary_down, primary_pressed, primary_released, hover_pos, scroll_delta, events) =
        ctx.input(|i| {
            (
                i.pointer.primary_down(),
                i.pointer.primary_pressed(),
                i.pointer.primary_released(),
                i.pointer.interact_pos(),
                i.smooth_scroll_delta,
                i.events.clone(),
            )
        });

    if let Some(pos) = hover_pos {
        if primary_pressed {
            if let Some((px, py)) = map_to_android(pos, video_rect, w, h, false) {
                live_tex.dragging = true;
                app.vision_bridge
                    .send_input(&VisionInputCommand::touch(0, px, py, w, h, true));
            }
        } else if primary_down && live_tex.dragging {
            if let Some((px, py)) = map_to_android(pos, video_rect, w, h, true) {
                app.vision_bridge
                    .send_input(&VisionInputCommand::touch(2, px, py, w, h, true));
            }
        } else if primary_released && live_tex.dragging {
            live_tex.dragging = false;
            if let Some((px, py)) = map_to_android(pos, video_rect, w, h, true) {
                app.vision_bridge
                    .send_input(&VisionInputCommand::touch(1, px, py, w, h, false));
            }
        }

        if scroll_delta.length_sq() > 0.1 {
            if let Some((px, py)) = map_to_android(pos, video_rect, w, h, false) {
                app.vision_bridge.send_input(&VisionInputCommand::scroll(
                    px,
                    py,
                    w,
                    h,
                    scroll_delta.x / 20.0,
                    scroll_delta.y / 20.0,
                ));
            }
        }
    }

    // Keyboard & Text forwarding
    for ev in events {
        match ev {
            Event::Paste(pasted) if !pasted.is_empty() && app.integration.clipboard_sync_enabled => {
                app.vision_bridge.send_input(&VisionInputCommand::text(pasted));
            }
            Event::Text(txt) if !txt.is_empty() => {
                app.vision_bridge.send_input(&VisionInputCommand::text(txt));
            }
            Event::Key {
                key,
                pressed,
                modifiers,
                ..
            } => {
                if let Some(kc) = map_egui_key_to_android(key) {
                    let mut meta = 0u32;
                    if modifiers.shift { meta |= 1; }
                    if modifiers.ctrl { meta |= 0x1000; }
                    if modifiers.alt { meta |= 2; }
                    app.vision_bridge.send_input(&VisionInputCommand::key(
                        if pressed { 0 } else { 1 },
                        kc,
                        meta,
                    ));
                }
            }
            _ => {}
        }
    }
}

fn map_egui_key_to_android(key: Key) -> Option<u32> {
    match key {
        Key::Enter => Some(66),
        Key::Escape => Some(4),
        Key::Backspace => Some(67),
        Key::Tab => Some(61),
        Key::Delete => Some(112),
        Key::ArrowUp => Some(19),
        Key::ArrowDown => Some(20),
        Key::ArrowLeft => Some(21),
        Key::ArrowRight => Some(22),
        Key::Home => Some(122),
        Key::End => Some(123),
        Key::PageUp => Some(92),
        Key::PageDown => Some(93),
        _ => None,
    }
}
