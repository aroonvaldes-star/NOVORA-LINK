#![cfg_attr(target_os = "windows", windows_subsystem = "windows")]

mod adb;
mod control;
mod exin;
mod files_v2;
mod integration;
mod layout;
mod link_engine;
mod obs_ws;
mod platform;
mod state;
mod storage;
mod streaming;
mod theme;
mod ui;
mod vision;
mod vision_engine;

use layout::UiLayoutSpec;
use ui::NovoraUniversalApp;

fn load_window_icon() -> Option<egui::IconData> {
    let img = image::load_from_memory(include_bytes!("../assets/logo.png"))
        .ok()?
        .resize(64, 64, image::imageops::FilterType::Lanczos3)
        .to_rgba8();
    Some(egui::IconData {
        rgba: img.into_raw(),
        width: 64,
        height: 64,
    })
}

fn main() -> eframe::Result<()> {
    // Initialize rustls ring CryptoProvider once for TLS 1.2/1.3 ControlProtocol server
    // (ring is used instead of aws-lc-rs to keep Linux/Windows cross-compilation C-dependency free).
    #[allow(deprecated)]
    let _ = rustls::crypto::ring::default_provider().install_default();

    let spec = UiLayoutSpec::load_embedded();
    let (frame_w, frame_h) = spec.frame_size();

    let mut viewport = egui::ViewportBuilder::default()
        .with_title("NOVORA-LINK 1.4")
        .with_decorations(false)
        .with_inner_size([frame_w.max(1080.0), frame_h.max(660.0)])
        .with_min_inner_size([920.0, 580.0]);

    if let Some(icon) = load_window_icon() {
        viewport = viewport.with_icon(icon);
    }

    let native_options = eframe::NativeOptions {
        viewport,
        ..Default::default()
    };

    eframe::run_native(
        "NOVORA-LINK 1.4",
        native_options,
        Box::new(|cc| Ok(Box::new(NovoraUniversalApp::new(cc)))),
    )
}
