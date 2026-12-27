use crate::theme::ThemePalette;
use egui::{Color32, CornerRadius, Pos2, Rect, Stroke, Ui, Vec2};
use qrcode::QrCode;

pub fn paint_qr_code(ui: &mut Ui, payload: &str, size: f32, palette: &ThemePalette) {
    let (rect, _) = ui.allocate_exact_size(Vec2::splat(size), egui::Sense::hover());
    let painter = ui.painter();

    // Crisp white quiet-zone container so Android cameras scan effortlessly in both Dark & Light themes.
    painter.rect_filled(rect, CornerRadius::same(8), Color32::WHITE);
    painter.rect_stroke(
        rect,
        CornerRadius::same(8),
        Stroke::new(1.0_f32, palette.border),
        egui::StrokeKind::Inside,
    );

    let Ok(code) = QrCode::new(payload.as_bytes()) else {
        return;
    };

    let width = code.width();
    let quiet = 2usize;
    let total_modules = width + quiet * 2;
    let pad = 8.0;
    let inner = rect.shrink(pad);
    let cell = (inner.width().min(inner.height())) / total_modules as f32;
    let start_x = inner.left() + (inner.width() - cell * total_modules as f32) * 0.5;
    let start_y = inner.top() + (inner.height() - cell * total_modules as f32) * 0.5;

    for y in 0..width {
        for x in 0..width {
            if code[(x, y)] == qrcode::Color::Dark {
                let min = Pos2::new(
                    start_x + (x + quiet) as f32 * cell,
                    start_y + (y + quiet) as f32 * cell,
                );
                let max = Pos2::new(min.x + cell + 0.35, min.y + cell + 0.35);
                painter.rect_filled(
                    Rect::from_min_max(min, max),
                    CornerRadius::ZERO,
                    Color32::from_rgb(0x0D, 0x13, 0x20),
                );
            }
        }
    }
}
