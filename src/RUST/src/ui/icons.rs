use egui::{Color32, CornerRadius, Painter, Pos2, Rect, Stroke, StrokeKind, Vec2};
use std::f32::consts::PI;

/// Draws crisp vector icons matching the original NOVORA-LINK Avalonia/WPF navigation bar.
pub fn paint_nav_icon(painter: &Painter, center: Pos2, size: f32, tab_id: &str, color: Color32) {
    let s = size * 0.5;
    let stroke = Stroke::new((size * 0.088).clamp(1.6, 2.3), color);

    match tab_id {
        "Streaming" => {
            // Broadcast center dot + left/right signal arcs
            painter.circle_stroke(center, s * 0.28, stroke);
            for sign in [-1.0_f32, 1.0_f32] {
                for r_mult in [0.62_f32, 0.96_f32] {
                    let r = s * r_mult;
                    let mut pts = Vec::with_capacity(9);
                    for i in 0..=8 {
                        let a = (-0.36 * PI) + (0.72 * PI) * (i as f32 / 8.0);
                        let dx = a.cos() * r * sign;
                        let dy = a.sin() * r;
                        pts.push(Pos2::new(center.x + dx, center.y + dy));
                    }
                    painter.add(egui::Shape::line(pts, stroke));
                }
            }
        }
        "ExInEngine" => {
            // Original gamepad silhouette + D-pad + face buttons
            let body = Rect::from_center_size(center, Vec2::new(size * 0.92, size * 0.58));
            painter.rect_stroke(body, CornerRadius::same((size * 0.22) as u8), stroke, StrokeKind::Inside);
            // D-pad on left
            let dp = Pos2::new(center.x - s * 0.42, center.y);
            painter.line_segment([dp - Vec2::new(s * 0.18, 0.0), dp + Vec2::new(s * 0.18, 0.0)], stroke);
            painter.line_segment([dp - Vec2::new(0.0, s * 0.18), dp + Vec2::new(0.0, s * 0.18)], stroke);
            // Two face dots on right
            painter.circle_filled(Pos2::new(center.x + s * 0.34, center.y - s * 0.10), s * 0.11, color);
            painter.circle_filled(Pos2::new(center.x + s * 0.52, center.y + s * 0.10), s * 0.11, color);
        }
        "VisionEngine" => {
            // Monitor + stand + play triangle
            let mon = Rect::from_center_size(
                center - Vec2::new(0.0, s * 0.14),
                Vec2::new(size * 0.88, size * 0.62),
            );
            painter.rect_stroke(mon, CornerRadius::same(3), stroke, StrokeKind::Inside);
            // Stand
            painter.line_segment(
                [Pos2::new(center.x, mon.bottom()), Pos2::new(center.x, center.y + s * 0.84)],
                stroke,
            );
            painter.line_segment(
                [Pos2::new(center.x - s * 0.42, center.y + s * 0.84), Pos2::new(center.x + s * 0.42, center.y + s * 0.84)],
                stroke,
            );
            // Play triangle inside monitor
            let mc = mon.center();
            let tri = vec![
                Pos2::new(mc.x - s * 0.16, mc.y - s * 0.22),
                Pos2::new(mc.x + s * 0.26, mc.y),
                Pos2::new(mc.x - s * 0.16, mc.y + s * 0.22),
            ];
            painter.add(egui::Shape::convex_polygon(tri, color, Stroke::NONE));
        }
        "LinkEngine" => {
            // Globe + meridian + chain link badge
            let r = s * 0.78;
            let gc = center - Vec2::new(s * 0.10, s * 0.06);
            painter.circle_stroke(gc, r, stroke);
            painter.line_segment([Pos2::new(gc.x - r, gc.y), Pos2::new(gc.x + r, gc.y)], stroke);
            painter.line_segment([Pos2::new(gc.x - r * 0.78, gc.y - r * 0.45), Pos2::new(gc.x + r * 0.78, gc.y - r * 0.45)], stroke);
            painter.line_segment([Pos2::new(gc.x, gc.y - r), Pos2::new(gc.x, gc.y + r)], stroke);
            // Chain link accent bottom-right
            let link_r = Rect::from_center_size(
                center + Vec2::new(s * 0.46, s * 0.44),
                Vec2::new(s * 0.62, s * 0.36),
            );
            painter.rect_stroke(link_r, CornerRadius::same(4), stroke, StrokeKind::Inside);
        }
        "Integración" => {
            // Top hub box connected to two bottom nodes
            let top = Rect::from_center_size(center - Vec2::new(0.0, s * 0.50), Vec2::new(size * 0.52, size * 0.30));
            let bl = Rect::from_center_size(center + Vec2::new(-s * 0.46, s * 0.46), Vec2::new(size * 0.34, size * 0.32));
            let br = Rect::from_center_size(center + Vec2::new(s * 0.46, s * 0.46), Vec2::new(size * 0.34, size * 0.32));
            painter.rect_stroke(top, CornerRadius::same(2), stroke, StrokeKind::Inside);
            painter.rect_stroke(bl, CornerRadius::same(2), stroke, StrokeKind::Inside);
            painter.rect_stroke(br, CornerRadius::same(2), stroke, StrokeKind::Inside);
            let mid_y = center.y + s * 0.02;
            painter.line_segment([Pos2::new(center.x, top.bottom()), Pos2::new(center.x, mid_y)], stroke);
            painter.line_segment([Pos2::new(bl.center().x, mid_y), Pos2::new(br.center().x, mid_y)], stroke);
            painter.line_segment([Pos2::new(bl.center().x, mid_y), Pos2::new(bl.center().x, bl.top())], stroke);
            painter.line_segment([Pos2::new(br.center().x, mid_y), Pos2::new(br.center().x, br.top())], stroke);
        }
        "Configuración" => {
            // Circle + center cross matching original Settings icon
            painter.circle_stroke(center, s * 0.80, stroke);
            painter.line_segment([center - Vec2::new(0.0, s * 0.42), center + Vec2::new(0.0, s * 0.42)], stroke);
            painter.line_segment([center - Vec2::new(s * 0.42, 0.0), center + Vec2::new(s * 0.42, 0.0)], stroke);
        }
        _ => {
            painter.circle_stroke(center, s * 0.6, stroke);
        }
    }
}

pub fn paint_moon_icon(painter: &Painter, center: Pos2, size: f32) {
    let r = size * 0.44;
    let col = Color32::from_rgb(0x6B, 0x85, 0xFF);
    painter.circle_filled(center, r, col);
    painter.circle_filled(
        center + Vec2::new(r * 0.46, -r * 0.28),
        r * 0.82,
        Color32::from_rgb(0x11, 0x18, 0x2E),
    );
}

pub fn paint_sun_icon(painter: &Painter, center: Pos2, size: f32) {
    let r = size * 0.26;
    let fill = Color32::from_rgb(0xF5, 0x9E, 0x0B);
    let ray_col = Color32::from_rgb(0xD9, 0x77, 0x06);
    painter.circle_filled(center, r, fill);
    let ray_stroke = Stroke::new(1.5_f32, ray_col);
    for i in 0..8 {
        let a = i as f32 * (PI * 0.25);
        let dir = Vec2::new(a.cos(), a.sin());
        painter.line_segment([center + dir * (r * 1.45), center + dir * (r * 2.0)], ray_stroke);
    }
}

pub fn paint_window_control_icon(painter: &Painter, center: Pos2, kind: &str, color: Color32) {
    let stroke = Stroke::new(1.2_f32, color);
    let h = 4.5;
    match kind {
        "min" => {
            painter.line_segment(
                [Pos2::new(center.x - h, center.y + 0.5), Pos2::new(center.x + h, center.y + 0.5)],
                stroke,
            );
        }
        "max" => {
            let r = Rect::from_center_size(center, Vec2::splat(9.0));
            painter.rect_stroke(r, CornerRadius::ZERO, stroke, StrokeKind::Inside);
        }
        "close" => {
            painter.line_segment(
                [Pos2::new(center.x - h, center.y - h), Pos2::new(center.x + h, center.y + h)],
                stroke,
            );
            painter.line_segment(
                [Pos2::new(center.x + h, center.y - h), Pos2::new(center.x - h, center.y + h)],
                stroke,
            );
        }
        _ => {}
    }
}
