pub use crate::exin::ControllerArtKind;
use crate::exin::GamepadSnapshot;
use crate::state::AppState;
use crate::theme::ThemePalette;
use egui::{
    Align2, Color32, ColorImage, CornerRadius, FontId, Pos2, Rect, Sense, Stroke, StrokeKind,
    TextureHandle, TextureOptions, Ui, Vec2,
};

pub struct ControllerArtSet {
    pub front: TextureHandle,
    pub side_right: TextureHandle,
    pub side_left: TextureHandle,
    pub front_aspect: f32,
    pub side_aspect: f32,
}

pub struct GamepadArtworkTextures {
    pub xbox_dark: Option<ControllerArtSet>,
    pub xbox_light: Option<ControllerArtSet>,
    pub ds4_dark: Option<ControllerArtSet>,
    pub ds4_light: Option<ControllerArtSet>,
}

impl GamepadArtworkTextures {
    pub fn load(ctx: &egui::Context, dark_bright: f32, dark_contrast: f32, light_bright: f32, light_contrast: f32) -> Self {
        let xbox_bytes = include_bytes!("../../assets/xbox-matte.png");
        let ds4_bytes = include_bytes!("../../assets/ds4-matte.png");

        let (xbox_dark, xbox_light) = match image::load_from_memory(xbox_bytes) {
            Ok(img) => {
                let rgba = img.to_rgba8();
                // Exact original crops from LinuxExInCalibrationView.cs:
                // Front: (0, 40, 1045, 715), Side: (1100, 185, 922, 560)
                let dk = build_art_set(ctx, "xbox_dk", &rgba, (0, 40, 1045, 715), (1100, 185, 922, 560), dark_bright, dark_contrast);
                let lt = build_art_set(ctx, "xbox_lt", &rgba, (0, 40, 1045, 715), (1100, 185, 922, 560), light_bright, light_contrast);
                (Some(dk), Some(lt))
            }
            Err(_) => (None, None),
        };

        let (ds4_dark, ds4_light) = match image::load_from_memory(ds4_bytes) {
            Ok(img) => {
                let rgba = img.to_rgba8();
                // Exact original crops from LinuxExInCalibrationView.cs:
                // Front: (0, 150, 960, 600), Side: (975, 300, 799, 390)
                let dk = build_art_set(ctx, "ds4_dk", &rgba, (0, 150, 960, 600), (975, 300, 799, 390), dark_bright, dark_contrast);
                let lt = build_art_set(ctx, "ds4_lt", &rgba, (0, 150, 960, 600), (975, 300, 799, 390), light_bright, light_contrast);
                (Some(dk), Some(lt))
            }
            Err(_) => (None, None),
        };

        Self {
            xbox_dark,
            xbox_light,
            ds4_dark,
            ds4_light,
        }
    }

    pub fn get(&self, kind: ControllerArtKind, dark: bool) -> Option<&ControllerArtSet> {
        match (kind, dark) {
            (ControllerArtKind::Xbox, true) => self.xbox_dark.as_ref(),
            (ControllerArtKind::Xbox, false) => self.xbox_light.as_ref(),
            (ControllerArtKind::DualShock4, true) => self.ds4_dark.as_ref(),
            (ControllerArtKind::DualShock4, false) => self.ds4_light.as_ref(),
        }
    }
}

fn build_art_set(
    ctx: &egui::Context,
    prefix: &str,
    src: &image::RgbaImage,
    front_crop: (u32, u32, u32, u32),
    side_crop: (u32, u32, u32, u32),
    bright_pct: f32,
    contrast_pct: f32,
) -> ControllerArtSet {
    let front_img = crop_and_grade(src, front_crop, false, bright_pct, contrast_pct);
    let side_r_img = crop_and_grade(src, side_crop, false, bright_pct, contrast_pct);
    let side_l_img = crop_and_grade(src, side_crop, true, bright_pct, contrast_pct);

    let front_aspect = front_crop.2 as f32 / front_crop.3.max(1) as f32;
    let side_aspect = side_crop.2 as f32 / side_crop.3.max(1) as f32;

    let front = ctx.load_texture(format!("{}_front", prefix), front_img, TextureOptions::LINEAR);
    let side_right = ctx.load_texture(format!("{}_side_r", prefix), side_r_img, TextureOptions::LINEAR);
    let side_left = ctx.load_texture(format!("{}_side_l", prefix), side_l_img, TextureOptions::LINEAR);

    ControllerArtSet {
        front,
        side_right,
        side_left,
        front_aspect,
        side_aspect,
    }
}

fn crop_and_grade(
    src: &image::RgbaImage,
    (cx, cy, cw, ch): (u32, u32, u32, u32),
    flip_h: bool,
    bright_pct: f32,
    contrast_pct: f32,
) -> ColorImage {
    // Downscale cleanly by 2x for crisp high-DPI GPU upload without wasting VRAM
    let target_w = (cw / 2).max(1);
    let target_h = (ch / 2).max(1);
    let cropped = image::imageops::crop_imm(src, cx, cy, cw.min(src.width().saturating_sub(cx)), ch.min(src.height().saturating_sub(cy))).to_image();
    let mut resized = image::imageops::resize(&cropped, target_w, target_h, image::imageops::FilterType::Triangle);
    if flip_h {
        image::imageops::flip_horizontal_in_place(&mut resized);
    }

    let b = (bright_pct / 100.0).clamp(0.6, 1.8);
    let c = (contrast_pct / 100.0).clamp(0.7, 1.5);
    if (b - 1.0).abs() > 0.01 || (c - 1.0).abs() > 0.01 {
        for px in resized.pixels_mut() {
            if px[3] == 0 {
                continue;
            }
            for ch_i in 0..3 {
                let mut v = px[ch_i] as f32 / 255.0;
                v = ((v - 0.5) * c + 0.5) * b;
                px[ch_i] = (v.clamp(0.0, 1.0) * 255.0) as u8;
            }
        }
    }

    ColorImage::from_rgba_unmultiplied([target_w as usize, target_h as usize], resized.as_raw())
}

fn fit_rect(slot: Rect, aspect: f32) -> Rect {
    let slot_aspect = slot.width() / slot.height().max(1.0);
    let (w, h) = if slot_aspect > aspect {
        (slot.height() * aspect, slot.height())
    } else {
        (slot.width(), slot.width() / aspect.max(0.01))
    };
    Rect::from_center_size(slot.center(), Vec2::new(w, h))
}

/// Photorealistic matte Xbox / DualShock 4 calibration canvas matching `LinuxExInCalibrationView.cs`:
/// Left side (mirrored PNG + LT/L2 Bezier arc) | Front view (PNG + exact stick/button overlays) | Right side (unmirrored PNG + RT/R2 Bezier arc).
pub fn draw_gamepad_calibration(
    ui: &mut Ui,
    app: &mut AppState,
    palette: &ThemePalette,
    artwork: &GamepadArtworkTextures,
    avail: Vec2,
) {
    let canvas_h = (avail.y - 2.0).max(110.0);
    let canvas_w = avail.x.max(280.0);
    let (rect, response) = ui.allocate_exact_size(Vec2::new(canvas_w, canvas_h), Sense::click_and_drag());
    let painter = ui.painter_at(rect);

    painter.rect_filled(rect, CornerRadius::same(8), palette.card_sub_bg);
    painter.rect_stroke(
        rect,
        CornerRadius::same(8),
        Stroke::new(1.0_f32, palette.border),
        StrokeKind::Inside,
    );

    let snap = app.combined_gamepad();
    let (slx, sly, srx, sry) =
        snap.apply_stick_sensitivity(app.exin_settings.game_stick_sensitivity);
    let (slt, srt) = snap.apply_trigger_sensitivity(app.exin_settings.game_trigger_sensitivity);

    // Auto-select DualShock 4 if connected controller name indicates Sony/DualShock/PS4/PS5, else user toggle
    let detected_sony = snap.connected && {
        let lower = snap.device_name.to_lowercase();
        lower.contains("dualshock")
            || lower.contains("sony")
            || lower.contains("playstation")
            || lower.contains("wireless controller")
            || lower.contains("ps4")
            || lower.contains("ps5")
    };
    let art_kind = if detected_sony {
        ControllerArtKind::DualShock4
    } else {
        app.controller_art_kind
    };

    // Subtle header strip inside calibration stage
    let header_y = rect.top() + 10.0;
    let header_left = if snap.connected {
        format!(
            "{} · {}",
            if art_kind == ControllerArtKind::DualShock4 { "DUALSHOCK 4" } else { "XBOX" },
            snap.device_name
        )
    } else {
        "ESPERANDO MANDO · INTERACTIVO".to_string()
    };
    painter.text(
        Pos2::new(rect.left() + 10.0, header_y),
        Align2::LEFT_CENTER,
        header_left,
        FontId::proportional(9.5),
        if snap.connected { palette.green } else { palette.muted },
    );

    // Clickable Xbox / DS4 switcher chip in top-right corner
    let switch_rect = Rect::from_min_size(
        Pos2::new(rect.right() - 118.0, rect.top() + 3.0),
        Vec2::new(110.0, 16.0),
    );
    painter.rect_filled(switch_rect, CornerRadius::same(8), palette.card_bg);
    painter.rect_stroke(switch_rect, CornerRadius::same(8), Stroke::new(1.0_f32, palette.border), StrokeKind::Inside);
    painter.text(
        switch_rect.center(),
        Align2::CENTER_CENTER,
        if art_kind == ControllerArtKind::Xbox {
            "Vista: Xbox ⇄"
        } else {
            "Vista: DS4 ⇄"
        },
        FontId::proportional(9.0),
        palette.accent_text,
    );
    if response.clicked() {
        if let Some(pos) = response.interact_pointer_pos() {
            if switch_rect.contains(pos) {
                app.controller_art_kind = match app.controller_art_kind {
                    ControllerArtKind::Xbox => ControllerArtKind::DualShock4,
                    ControllerArtKind::DualShock4 => ControllerArtKind::Xbox,
                };
                app.save_app_settings();
            }
        }
    }

    // Panoramic 3-column stage: Left Side (26%) | Front View (48%) | Right Side (26%)
    let stage = Rect::from_min_max(
        Pos2::new(rect.left() + 8.0, rect.top() + 21.0),
        Pos2::new(rect.right() - 8.0, rect.bottom() - 18.0),
    );
    let side_w = stage.width() * 0.255;
    let left_slot = Rect::from_min_max(stage.min, Pos2::new(stage.left() + side_w, stage.bottom()));
    let right_slot = Rect::from_min_max(Pos2::new(stage.right() - side_w, stage.top()), stage.max);
    let front_slot = Rect::from_min_max(
        Pos2::new(left_slot.right() + 6.0, stage.top()),
        Pos2::new(right_slot.left() - 6.0, stage.bottom()),
    );

    let art_set = artwork.get(art_kind, palette.dark);
    let front_aspect = art_set.map(|a| a.front_aspect).unwrap_or(1.48);
    let side_aspect = art_set.map(|a| a.side_aspect).unwrap_or(1.65);

    let left_bounds = fit_rect(left_slot.shrink2(Vec2::new(4.0, 10.0)), side_aspect);
    let right_bounds = fit_rect(right_slot.shrink2(Vec2::new(4.0, 10.0)), side_aspect);
    let front_bounds = fit_rect(front_slot.shrink2(Vec2::new(4.0, 2.0)), front_aspect);

    // Exact normalized coordinates from LinuxExInCalibrationView.cs
    let (ls_nx, ls_ny, rs_nx, rs_ny) = match art_kind {
        ControllerArtKind::Xbox => (0.233_f32, 0.300_f32, 0.606_f32, 0.483_f32),
        ControllerArtKind::DualShock4 => (0.338_f32, 0.535_f32, 0.643_f32, 0.535_f32),
    };
    let l_stick_center = norm_pos(front_bounds, ls_nx, ls_ny);
    let r_stick_center = norm_pos(front_bounds, rs_nx, rs_ny);
    let marker_r = (front_bounds.width().min(front_bounds.height()) * 0.088).clamp(13.0, 28.0);

    // Handle interactive pointer dragging on real controller artwork
    handle_pointer_interaction(
        &response,
        switch_rect,
        &mut app.virtual_gamepad,
        left_slot,
        right_slot,
        front_bounds,
        art_kind,
        l_stick_center,
        r_stick_center,
        marker_r,
    );

    // 1. Paint matte PNG textures
    if let Some(art) = art_set {
        let uv = Rect::from_min_max(Pos2::ZERO, Pos2::new(1.0, 1.0));
        painter.image(art.side_left.id(), left_bounds, uv, Color32::WHITE);
        painter.image(art.front.id(), front_bounds, uv, Color32::WHITE);
        painter.image(art.side_right.id(), right_bounds, uv, Color32::WHITE);
    }

    // 2. Side labels + Cubic Bezier quarter-ellipse trigger travel arcs (LT/RT or L2/R2)
    let (lt_lbl, rt_lbl) = if art_kind == ControllerArtKind::DualShock4 {
        ("LATERAL IZQ · L2", "LATERAL DER · R2")
    } else {
        ("LATERAL IZQ · LT", "LATERAL DER · RT")
    };
    painter.text(
        Pos2::new(left_slot.center().x, left_slot.top() + 3.0),
        Align2::CENTER_TOP,
        format!("{} · {}%", lt_lbl, (slt * 100.0).round() as i32),
        FontId::proportional(8.8),
        if slt > 0.02 { palette.accent_text } else { palette.muted },
    );
    painter.text(
        Pos2::new(right_slot.center().x, right_slot.top() + 3.0),
        Align2::CENTER_TOP,
        format!("{} · {}%", rt_lbl, (srt * 100.0).round() as i32),
        FontId::proportional(8.8),
        if srt > 0.02 { palette.accent_text } else { palette.muted },
    );
    draw_trigger_bezier(&painter, left_bounds, true, slt, palette);
    draw_trigger_bezier(&painter, right_bounds, false, srt, palette);

    // 3. Stick calibration rings + live dots on Front matte artwork
    draw_stick_overlay(&painter, l_stick_center, marker_r, slx, sly, snap.btn_l3, palette);
    draw_stick_overlay(&painter, r_stick_center, marker_r, srx, sry, snap.btn_r3, palette);

    // 4. Button press halos at exact normalized coordinates
    draw_button_overlays(&painter, front_bounds, marker_r, art_kind, &snap, palette);

    // 5. Bottom pressed buttons strip (matching LinuxExInCalibrationView.cs)
    let pressed = format_pressed_buttons(&snap, art_kind);
    painter.text(
        Pos2::new(rect.center().x, rect.bottom() - 4.0),
        Align2::CENTER_BOTTOM,
        if pressed.is_empty() {
            format!(
                "Ningún botón pulsado · L({:+.2},{:+.2}) R({:+.2},{:+.2})",
                slx, sly, srx, sry
            )
        } else {
            format!("Pulsados: {}", pressed)
        },
        FontId::proportional(9.5),
        if pressed.is_empty() { palette.muted } else { palette.accent_text },
    );
}

fn norm_pos(r: Rect, nx: f32, ny: f32) -> Pos2 {
    Pos2::new(r.left() + r.width() * nx, r.top() + r.height() * ny)
}

/// Exact quarter-ellipse cubic Bezier trigger arc from `LinuxExInCalibrationView.cs`.
fn draw_trigger_bezier(
    painter: &egui::Painter,
    bounds: Rect,
    mirrored: bool,
    fraction: f32,
    palette: &ThemePalette,
) {
    let k = 0.552_284_75_f32;
    let cx = bounds.left() + bounds.width() * 0.32;
    let cy = bounds.top() + bounds.height() * 0.49;
    let rx = bounds.width() * 0.32;
    let ry = bounds.height() * 0.39;

    let map_pt = |p: Pos2| {
        if mirrored {
            Pos2::new(bounds.left() + bounds.right() - p.x, p.y)
        } else {
            p
        }
    };

    let p0 = map_pt(Pos2::new(cx - rx, cy));
    let p1 = map_pt(Pos2::new(cx - rx, cy + ry * k));
    let p2 = map_pt(Pos2::new(cx - rx * k, cy + ry));
    let p3 = map_pt(Pos2::new(cx, cy + ry));

    let stroke_w = (bounds.width() * 0.032).clamp(4.0, 9.0);
    let eval = |t: f32| -> Pos2 {
        let u = 1.0 - t;
        let x = u * u * u * p0.x + 3.0 * u * u * t * p1.x + 3.0 * u * t * t * p2.x + t * t * t * p3.x;
        let y = u * u * u * p0.y + 3.0 * u * u * t * p1.y + 3.0 * u * t * t * p2.y + t * t * t * p3.y;
        Pos2::new(x, y)
    };

    let track_pts: Vec<Pos2> = (0..=16).map(|i| eval(i as f32 / 16.0)).collect();
    painter.add(egui::Shape::line(track_pts, Stroke::new(stroke_w, palette.border)));

    let frac = fraction.clamp(0.0, 1.0);
    if frac > 0.01 {
        let active_pts: Vec<Pos2> = (0..=16).map(|i| eval((i as f32 / 16.0) * frac)).collect();
        let tip = *active_pts.last().unwrap_or(&p0);
        painter.add(egui::Shape::line(active_pts, Stroke::new(stroke_w, palette.accent)));
        painter.circle_filled(tip, stroke_w * 0.65, palette.accent);
    }
}

fn draw_stick_overlay(
    painter: &egui::Painter,
    center: Pos2,
    marker_r: f32,
    x: f32,
    y: f32,
    pressed: bool,
    palette: &ThemePalette,
) {
    let ring_r = marker_r * 1.15;
    let ring_stroke = (marker_r * 0.11).clamp(1.6, 3.0);
    let accent_soft = Color32::from_rgba_unmultiplied(0x34, 0x55, 0xFA, 0x48);
    painter.circle_filled(center, ring_r, accent_soft);
    painter.circle_stroke(center, ring_r, Stroke::new(ring_stroke, palette.accent));

    let dot_pos = center + Vec2::new(x, y) * (marker_r * 0.65);
    let dot_r = (marker_r * 0.24).clamp(3.5, 6.5);
    painter.line_segment([center, dot_pos], Stroke::new(1.5_f32, palette.accent));
    painter.circle_filled(dot_pos, dot_r, if pressed { palette.green } else { palette.accent });
    painter.circle_stroke(dot_pos, dot_r, Stroke::new(1.0_f32, Color32::WHITE));
}

fn draw_button_overlays(
    painter: &egui::Painter,
    bounds: Rect,
    marker_r: f32,
    kind: ControllerArtKind,
    snap: &GamepadSnapshot,
    palette: &ThemePalette,
) {
    let r = (marker_r * 0.44).clamp(6.5, 11.5);
    let halo_fill = Color32::from_rgba_unmultiplied(0x34, 0x55, 0xFA, 0x55);

    let items: &[((f32, f32), &str, bool)] = match kind {
        ControllerArtKind::Xbox => &[
            ((0.745, 0.375), "A", snap.btn_a),
            ((0.802, 0.300), "B", snap.btn_b),
            ((0.688, 0.300), "X", snap.btn_x),
            ((0.745, 0.225), "Y", snap.btn_y),
            ((0.365, 0.418), "↑", snap.dpad_up),
            ((0.365, 0.548), "↓", snap.dpad_down),
            ((0.315, 0.483), "←", snap.dpad_left),
            ((0.415, 0.483), "→", snap.dpad_right),
            ((0.235, 0.115), "LB", snap.btn_lb),
            ((0.745, 0.115), "RB", snap.btn_rb),
            ((0.428, 0.305), "BK", snap.btn_select),
            ((0.558, 0.305), "ST", snap.btn_start),
        ],
        ControllerArtKind::DualShock4 => &[
            ((0.765, 0.450), "×", snap.btn_a),
            ((0.825, 0.360), "○", snap.btn_b),
            ((0.705, 0.360), "□", snap.btn_x),
            ((0.765, 0.270), "△", snap.btn_y),
            ((0.215, 0.285), "↑", snap.dpad_up),
            ((0.215, 0.435), "↓", snap.dpad_down),
            ((0.155, 0.360), "←", snap.dpad_left),
            ((0.275, 0.360), "→", snap.dpad_right),
            ((0.215, 0.110), "L1", snap.btn_lb),
            ((0.765, 0.110), "R1", snap.btn_rb),
            ((0.300, 0.210), "SH", snap.btn_select),
            ((0.680, 0.210), "OP", snap.btn_start),
        ],
    };

    for &((nx, ny), label, active) in items {
        if !active {
            continue;
        }
        let pos = norm_pos(bounds, nx, ny);
        painter.circle_filled(pos, r * 1.28, halo_fill);
        painter.circle_stroke(pos, r * 1.28, Stroke::new(1.8_f32, palette.accent));
        painter.circle_filled(pos, r * 0.78, palette.accent);
        painter.text(
            pos,
            Align2::CENTER_CENTER,
            label,
            FontId::proportional((r * 0.92).clamp(8.0, 11.0)),
            palette.primary_btn_text,
        );
    }
}

fn format_pressed_buttons(snap: &GamepadSnapshot, kind: ControllerArtKind) -> String {
    let ds4 = kind == ControllerArtKind::DualShock4;
    let mut out = Vec::new();
    if snap.btn_a { out.push(if ds4 { "×" } else { "A" }); }
    if snap.btn_b { out.push(if ds4 { "○" } else { "B" }); }
    if snap.btn_x { out.push(if ds4 { "□" } else { "X" }); }
    if snap.btn_y { out.push(if ds4 { "△" } else { "Y" }); }
    if snap.btn_lb { out.push(if ds4 { "L1" } else { "LB" }); }
    if snap.btn_rb { out.push(if ds4 { "R1" } else { "RB" }); }
    if snap.btn_l3 { out.push("L3"); }
    if snap.btn_r3 { out.push("R3"); }
    if snap.dpad_up { out.push("↑"); }
    if snap.dpad_down { out.push("↓"); }
    if snap.dpad_left { out.push("←"); }
    if snap.dpad_right { out.push("→"); }
    if snap.btn_select { out.push(if ds4 { "Share" } else { "Back" }); }
    if snap.btn_start { out.push(if ds4 { "Options" } else { "Start" }); }
    out.join(" · ")
}

#[allow(clippy::too_many_arguments)]
fn handle_pointer_interaction(
    response: &egui::Response,
    switch_rect: Rect,
    virt: &mut GamepadSnapshot,
    left_slot: Rect,
    right_slot: Rect,
    front_bounds: Rect,
    kind: ControllerArtKind,
    l_stick: Pos2,
    r_stick: Pos2,
    marker_r: f32,
) {
    let down = response.is_pointer_button_down_on() || response.dragged();
    if !down {
        virt.lx *= 0.6;
        virt.ly *= 0.6;
        virt.rx *= 0.6;
        virt.ry *= 0.6;
        virt.lt *= 0.6;
        virt.rt *= 0.6;
        if virt.lx.abs() < 0.02 { virt.lx = 0.0; }
        if virt.ly.abs() < 0.02 { virt.ly = 0.0; }
        if virt.rx.abs() < 0.02 { virt.rx = 0.0; }
        if virt.ry.abs() < 0.02 { virt.ry = 0.0; }
        if virt.lt < 0.02 { virt.lt = 0.0; }
        if virt.rt < 0.02 { virt.rt = 0.0; }
        virt.btn_a = false;
        virt.btn_b = false;
        virt.btn_x = false;
        virt.btn_y = false;
        virt.btn_lb = false;
        virt.btn_rb = false;
        virt.dpad_up = false;
        virt.dpad_down = false;
        virt.dpad_left = false;
        virt.dpad_right = false;
        return;
    }

    let Some(pos) = response.interact_pointer_pos() else {
        return;
    };
    if switch_rect.contains(pos) {
        return;
    }

    if left_slot.contains(pos) {
        virt.lt = ((pos.y - left_slot.top()) / left_slot.height().max(1.0)).clamp(0.0, 1.0);
        return;
    }
    if right_slot.contains(pos) {
        virt.rt = ((pos.y - right_slot.top()) / right_slot.height().max(1.0)).clamp(0.0, 1.0);
        return;
    }

    let dl = pos - l_stick;
    if dl.length() <= marker_r * 1.65 {
        let clamped = if dl.length() > marker_r { dl.normalized() * marker_r } else { dl };
        virt.lx = (clamped.x / marker_r).clamp(-1.0, 1.0);
        virt.ly = (clamped.y / marker_r).clamp(-1.0, 1.0);
        return;
    }

    let dr = pos - r_stick;
    if dr.length() <= marker_r * 1.65 {
        let clamped = if dr.length() > marker_r { dr.normalized() * marker_r } else { dr };
        virt.rx = (clamped.x / marker_r).clamp(-1.0, 1.0);
        virt.ry = (clamped.y / marker_r).clamp(-1.0, 1.0);
        return;
    }

    if front_bounds.contains(pos) {
        let nx = (pos.x - front_bounds.left()) / front_bounds.width().max(1.0);
        let ny = (pos.y - front_bounds.top()) / front_bounds.height().max(1.0);
        let (face_cx, face_cy, dpad_cx, dpad_cy) = match kind {
            ControllerArtKind::Xbox => (0.745_f32, 0.300_f32, 0.365_f32, 0.483_f32),
            ControllerArtKind::DualShock4 => (0.765_f32, 0.360_f32, 0.215_f32, 0.360_f32),
        };
        if ny < 0.17 {
            if nx < 0.45 {
                virt.btn_lb = true;
            } else {
                virt.btn_rb = true;
            }
        } else if (nx - face_cx).abs() < 0.14 && (ny - face_cy).abs() < 0.16 {
            let dx = nx - face_cx;
            let dy = ny - face_cy;
            if dy.abs() > dx.abs() {
                if dy < 0.0 { virt.btn_y = true; } else { virt.btn_a = true; }
            } else if dx > 0.0 {
                virt.btn_b = true;
            } else {
                virt.btn_x = true;
            }
        } else if (nx - dpad_cx).abs() < 0.12 && (ny - dpad_cy).abs() < 0.14 {
            let dx = nx - dpad_cx;
            let dy = ny - dpad_cy;
            if dy.abs() > dx.abs() {
                if dy < 0.0 { virt.dpad_up = true; } else { virt.dpad_down = true; }
            } else if dx > 0.0 {
                virt.dpad_right = true;
            } else {
                virt.dpad_left = true;
            }
        }
    }
}
