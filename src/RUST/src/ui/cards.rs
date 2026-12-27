use crate::exin::PADDLE_ACTIONS;
use crate::layout::CardSpec;
use crate::platform;
use crate::state::{AppState, StatusKind};
use crate::streaming::{StreamDestination, StreamInputSource, STREAM_ENCODERS};
use crate::theme::ThemePalette;
use crate::ui::gamepad_canvas::{draw_gamepad_calibration, GamepadArtworkTextures};
use crate::ui::icons::paint_nav_icon;
use crate::ui::qr::paint_qr_code;
use crate::vision::{VISION_BITRATES, VISION_FPS, VISION_PROFILES, VISION_RESOLUTIONS};
use egui::{Align2, Color32, ComboBox, CornerRadius, FontId, Pos2, Rect, RichText, Slider, Stroke, StrokeKind, Ui, Vec2};

pub fn render_card_contents(
    ui: &mut Ui,
    card: &CardSpec,
    app: &mut AppState,
    palette: &ThemePalette,
    artwork: &GamepadArtworkTextures,
    link_control_logo: Option<&egui::TextureHandle>,
    live_stream_tex: Option<&egui::TextureHandle>,
    scale: f32,
) {
    let base_fs = card.font_size.unwrap_or(11.5) * scale.clamp(0.85, 1.18);
    let eyebrow_fs = (9.5 * scale).clamp(8.5, 11.5);
    let title_fs = (base_fs + 2.5).clamp(11.5, 17.0);
    let body_fs = base_fs.clamp(9.5, 13.5);

    // Header row: eyebrow + optional top-right primary action button for compact cards
    if !card.eyebrow.is_empty() {
        ui.horizontal(|ui| {
            let icon_tab = match card.kind.as_str() {
                "home-conn" | "ve-session" => Some("VisionEngine"),
                "home-link-prep" | "le-status" => Some("LinkEngine"),
                "exin-cal" | "exin-state" => Some("ExInEngine"),
                "str-ctrl" => Some("Streaming"),
                _ => None,
            };
            if let Some(tab_icon) = icon_tab {
                let (ir, _) = ui.allocate_exact_size(Vec2::splat(16.0), egui::Sense::hover());
                paint_nav_icon(ui.painter(), ir.center(), 15.0, tab_icon, palette.accent);
            }
            ui.label(
                RichText::new(&card.eyebrow)
                    .size(eyebrow_fs)
                    .strong()
                    .color(palette.accent_text),
            );
            ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                if card.kind == "ve-session" {
                    let lbl = if app.vision.running {
                        "DETENER VE"
                    } else if !card.button.is_empty() {
                        card.button.as_str()
                    } else {
                        "INICIAR VE"
                    };
                    if primary_pill_button(ui, lbl, app.vision.running, palette).clicked() {
                        app.toggle_vision_session();
                    }
                } else if card.kind == "str-ctrl" {
                    let lbl = if app.streaming.is_active() {
                        "DETENER"
                    } else if !card.button.is_empty() {
                        card.button.as_str()
                    } else {
                        "LIVE / REC"
                    };
                    if primary_pill_button(ui, lbl, app.streaming.is_active(), palette).clicked() {
                        app.toggle_streaming_session();
                    }
                }
            });
        });
    }

    if !card.title.is_empty() {
        ui.add_space(2.0);
        ui.label(
            RichText::new(&card.title)
                .size(title_fs)
                .strong()
                .color(palette.text),
        );
    }

    if !card.body.is_empty() && card.kind != "exin-cal" {
        ui.add_space(2.0);
        ui.label(
            RichText::new(&card.body)
                .size(body_fs)
                .color(palette.muted),
        );
    }

    ui.add_space(4.0);

    match card.kind.as_str() {
        "home-conn" => render_home_conn(ui, card, app, palette, body_fs),
        "home-link-prep" => render_home_link_prep(ui, card, app, palette, body_fs),
        "exin-cal" => {
            let avail = ui.available_size();
            draw_gamepad_calibration(ui, app, palette, artwork, avail);
        }
        "exin-state" => render_exin_state(ui, card, app, palette, body_fs),
        "exin-mode" => render_exin_mode(ui, app, palette, body_fs),
        "exin-paddles" => render_exin_paddles(ui, app, palette, body_fs),
        "ve-session" => render_ve_session(ui, app, palette, body_fs),
        "ve-profile" => render_ve_profile(ui, app, palette, body_fs),
        "ve-quality" => render_ve_quality(ui, app, palette, body_fs),
        "ve-outputs" => render_ve_outputs(ui, card, app, palette, body_fs),
        "ve-diag" => render_ve_diag(ui, card, app, palette, body_fs),
        "str-preview" => render_stream_preview(ui, app, live_stream_tex, palette),
        "str-ctrl" => render_stream_ctrl(ui, app, palette, body_fs),
        "str-monitor" => render_stream_monitor(ui, card, app, palette, body_fs),
        "str-config" => render_stream_config(ui, app, palette, body_fs),
        "le-status" => render_le_status(ui, card, app, palette, body_fs),
        "le-metrics" => render_le_metrics(ui, app, palette, body_fs),
        "le-tests" => render_le_tests(ui, card, app, palette, body_fs),
        "le-exp" => render_le_exp(ui, app, palette, body_fs),
        "int-summary" => render_int_summary(ui, card, app, palette, body_fs),
        "int-clip" => render_int_clip(ui, card, app, palette, body_fs),
        "int-files" => render_int_files(ui, card, app, palette, body_fs),
        "int-mic" => render_int_mic(ui, app, palette, body_fs),
        "cfg-upd" => render_cfg_upd(ui, card, app, palette, body_fs),
        "cfg-and" => render_cfg_android(ui, card, app, palette, link_control_logo, body_fs),
        "perf-bat" => render_perf_battery(ui, card, app, palette, body_fs),
        "perf-met" => render_perf_metrics(ui, app, palette, body_fs),
        _ => render_custom_card(ui, card, app, palette, body_fs),
    }
}

fn render_home_conn(
    ui: &mut Ui,
    card: &CardSpec,
    app: &mut AppState,
    palette: &ThemePalette,
    fs: f32,
) {
    ui.horizontal(|ui| {
        status_badge(
            ui,
            if app.is_connected() {
                "CONECTADO"
            } else {
                "EN ESPERA"
            },
            if app.is_connected() {
                palette.green
            } else {
                palette.orange
            },
            palette,
        );
        ui.label(
            RichText::new(app.active_device_label())
                .size(fs)
                .strong()
                .color(palette.text),
        );
    });
    ui.add_space(4.0);
    ui.horizontal(|ui| {
        let selected_text = app
            .adb_devices
            .get(app.selected_adb_idx)
            .map(|d| d.display_name())
            .unwrap_or_else(|| app.adb_status.clone());
        ComboBox::from_id_salt("home_adb_combo")
            .width((ui.available_width() - 95.0).max(120.0))
            .selected_text(RichText::new(selected_text).size(fs))
            .show_ui(ui, |ui| {
                if app.adb_devices.is_empty() {
                    ui.label("Sin dispositivos ADB");
                } else {
                    for (idx, dev) in app.adb_devices.iter().enumerate() {
                        ui.selectable_value(&mut app.selected_adb_idx, idx, dev.display_name());
                    }
                }
            });
        if secondary_button(ui, "Buscar", palette).clicked() {
            app.refresh_adb_devices();
        }
    });
    ui.add_space(6.0);
    ui.horizontal(|ui| {
        let btn_lbl = if app.vision.running {
            "DETENER PANTALLA"
        } else if !card.button.is_empty() {
            card.button.as_str()
        } else {
            "VER PANTALLA"
        };
        if primary_pill_button(ui, btn_lbl, app.vision.running, palette).clicked() {
            app.toggle_vision_session();
            if app.vision.running {
                app.switch_tab("VisionEngine");
            }
        }
        if secondary_button(ui, "Control LAN", palette).clicked() {
            app.start_lan_control();
        }
    });
}

fn render_home_link_prep(
    ui: &mut Ui,
    card: &CardSpec,
    app: &mut AppState,
    palette: &ThemePalette,
    fs: f32,
) {
    ui.horizontal(|ui| {
        status_badge(
            ui,
            &app.link.state_label,
            if app.link.active {
                palette.green
            } else {
                palette.accent
            },
            palette,
        );
        ui.label(
            RichText::new(format!(
                "Ruta: {} · Código LAN: {}",
                app.link.route, app.control_status.pairing_code
            ))
            .size(fs)
            .color(palette.text),
        );
    });
    ui.add_space(4.0);
    ui.horizontal(|ui| {
        ui.label(RichText::new("IP LAN:").size(fs).color(palette.muted));
        let cur_ip = app
            .lan_ips
            .get(app.selected_lan_ip)
            .map(|ip| ip.to_string())
            .unwrap_or_else(|| "127.0.0.1".to_string());
        ComboBox::from_id_salt("home_lan_ip")
            .width(140.0)
            .selected_text(RichText::new(cur_ip).size(fs))
            .show_ui(ui, |ui| {
                for (i, ip) in app.lan_ips.iter().enumerate() {
                    ui.selectable_value(&mut app.selected_lan_ip, i, ip.to_string());
                }
            });
        if secondary_button(ui, "Código nuevo", palette).clicked() {
            app.renew_pairing_code();
        }
    });
    ui.add_space(6.0);
    ui.horizontal(|ui| {
        let lbl = if !card.button.is_empty() {
            card.button.as_str()
        } else {
            "PREPARAR RUTA"
        };
        if primary_pill_button(ui, lbl, false, palette).clicked() {
            if !app.adb_devices.is_empty() {
                app.prepare_usb_route();
            } else {
                app.start_lan_control();
            }
        }
        if secondary_button(ui, "Ver LinkEngine", palette).clicked() {
            app.switch_tab("LinkEngine");
        }
    });
}

fn render_exin_state(
    ui: &mut Ui,
    card: &CardSpec,
    app: &mut AppState,
    palette: &ThemePalette,
    fs: f32,
) {
    let connected = app.gamepad_poller.physical.connected;
    ui.horizontal(|ui| {
        status_badge(
            ui,
            if connected { "DETECTADO" } else { "EN ESPERA" },
            if connected {
                palette.green
            } else {
                palette.orange
            },
            palette,
        );
        ui.label(
            RichText::new(if connected {
                app.gamepad_poller.physical.device_name.as_str()
            } else {
                app.gamepad_poller.physical.backend_name.as_str()
            })
            .size(fs)
            .color(palette.text),
        );
    });
    ui.add_space(6.0);
    let lbl = if app.exin_settings.enabled {
        "Mando activo (desactivar)"
    } else if !card.button.is_empty() {
        card.button.as_str()
    } else {
        "Activar mando"
    };
    if primary_pill_button(ui, lbl, app.exin_settings.enabled, palette).clicked() {
        app.exin_settings.enabled = !app.exin_settings.enabled;
        app.exin_settings.save();
        let st = if app.exin_settings.enabled {
            "ExInEngine activado para Android."
        } else {
            "ExInEngine pausado."
        };
        app.set_status(st, StatusKind::Info);
    }
}

fn render_exin_mode(ui: &mut Ui, app: &mut AppState, palette: &ThemePalette, fs: f32) {
    let mut changed = false;
    ui.horizontal(|ui| {
        ui.label(RichText::new("Modo:").size(fs).color(palette.muted));
        for mode in ["Juego", "UI", "Híbrido"] {
            let active = app.exin_settings.mode == mode;
            if ui
                .selectable_label(active, RichText::new(mode).size(fs))
                .clicked()
            {
                app.exin_settings.mode = mode.to_string();
                changed = true;
            }
        }
    });
    ui.horizontal(|ui| {
        ui.label(RichText::new("Stick:").size(fs).color(palette.muted));
        if ui
            .add(Slider::new(&mut app.exin_settings.game_stick_sensitivity, 25..=150).suffix("%"))
            .changed()
        {
            changed = true;
        }
    });
    ui.horizontal(|ui| {
        ui.label(RichText::new("Gatillo:").size(fs).color(palette.muted));
        if ui
            .add(Slider::new(&mut app.exin_settings.game_trigger_sensitivity, 25..=200).suffix("%"))
            .changed()
        {
            changed = true;
        }
    });
    if changed {
        app.exin_settings.save();
    }
}

fn render_exin_paddles(ui: &mut Ui, app: &mut AppState, _palette: &ThemePalette, fs: f32) {
    let mut changed = false;
    egui::Grid::new("exin_paddles_grid")
        .num_columns(2)
        .spacing([8.0, 4.0])
        .show(ui, |ui| {
            for idx in 0..4 {
                let label = format!("P{}", idx + 1);
                ui.horizontal(|ui| {
                    ui.label(RichText::new(&label).size(fs).strong());
                    ComboBox::from_id_salt(format!("paddle_{}", idx))
                        .width(92.0)
                        .selected_text(RichText::new(&app.exin_settings.paddles[idx]).size(fs))
                        .show_ui(ui, |ui| {
                            for act in PADDLE_ACTIONS {
                                if ui
                                    .selectable_label(app.exin_settings.paddles[idx] == *act, *act)
                                    .clicked()
                                {
                                    app.exin_settings.paddles[idx] = (*act).to_string();
                                    changed = true;
                                }
                            }
                        });
                });
                if idx % 2 == 1 {
                    ui.end_row();
                }
            }
        });
    if changed {
        app.exin_settings.save();
    }
}

fn render_ve_session(ui: &mut Ui, app: &mut AppState, palette: &ThemePalette, fs: f32) {
    ui.horizontal(|ui| {
        status_badge(
            ui,
            &app.vision.state_label,
            if app.vision.running {
                palette.green
            } else {
                palette.accent
            },
            palette,
        );
        ui.label(
            RichText::new(&app.vision.message)
                .size(fs)
                .color(palette.text),
        );
    });
    if app.vision.running {
        ui.add_space(4.0);
        ui.horizontal(|ui| {
            metric_chip(ui, "FPS", &format!("{:.1}", app.vision.live_fps), palette);
            metric_chip(
                ui,
                "Bitrate",
                &format!("{:.1} Mbps", app.vision.live_bitrate_mbps),
                palette,
            );
            metric_chip(
                ui,
                "Latencia",
                &format!("{:.1} ms", app.vision.latency_ms),
                palette,
            );
            metric_chip(ui, "Decode", &app.vision.active_decoder, palette);
        });
    }
}

fn render_ve_profile(ui: &mut Ui, app: &mut AppState, _palette: &ThemePalette, fs: f32) {
    let mut selected = app.vision.settings.profile.clone();
    ComboBox::from_id_salt("ve_profile_combo")
        .width((ui.available_width() - 8.0).max(160.0))
        .selected_text(RichText::new(&selected).size(fs))
        .show_ui(ui, |ui| {
            for p in VISION_PROFILES {
                if ui.selectable_label(selected == *p, *p).clicked() {
                    selected = (*p).to_string();
                }
            }
        });
    if selected != app.vision.settings.profile {
        app.vision.apply_profile_preset(&selected);
        app.save_app_settings();
        app.push_vision_settings_to_control(None);
        app.set_status(
            format!(
                "Perfil VE «{}» ({}p · {} FPS · {}).",
                selected,
                app.vision.settings.resolution,
                app.vision.settings.fps,
                app.vision.settings.bitrate
            ),
            StatusKind::Info,
        );
    }
    ui.add_space(4.0);
    ui.label(
        RichText::new(format!(
            "Objetivo: {}p · {} FPS · {}",
            app.vision.settings.resolution,
            app.vision.settings.fps,
            app.vision.settings.bitrate
        ))
        .size(fs)
        .strong(),
    );
}

fn render_ve_quality(ui: &mut Ui, app: &mut AppState, _palette: &ThemePalette, fs: f32) {
    let mut changed = false;
    egui::Grid::new("ve_quality_grid")
        .num_columns(2)
        .spacing([8.0, 4.0])
        .show(ui, |ui| {
            ui.label(RichText::new("Resolución").size(fs));
            ComboBox::from_id_salt("ve_res_combo")
                .width(110.0)
                .selected_text(RichText::new(format!("{} px", app.vision.settings.resolution)).size(fs))
                .show_ui(ui, |ui| {
                    for r in VISION_RESOLUTIONS {
                        changed |= ui.selectable_value(&mut app.vision.settings.resolution, *r, format!("{} px", r)).changed();
                    }
                });
            ui.end_row();

            ui.label(RichText::new("Bitrate").size(fs));
            ComboBox::from_id_salt("ve_br_combo")
                .width(110.0)
                .selected_text(RichText::new(&app.vision.settings.bitrate).size(fs))
                .show_ui(ui, |ui| {
                    for b in VISION_BITRATES {
                        changed |= ui.selectable_value(&mut app.vision.settings.bitrate, (*b).to_string(), *b).changed();
                    }
                });
            ui.end_row();

            ui.label(RichText::new("FPS").size(fs));
            ComboBox::from_id_salt("ve_fps_combo")
                .width(110.0)
                .selected_text(RichText::new(format!("{} FPS", app.vision.settings.fps)).size(fs))
                .show_ui(ui, |ui| {
                    for f in VISION_FPS {
                        changed |= ui.selectable_value(&mut app.vision.settings.fps, *f, format!("{} FPS", f)).changed();
                    }
                });
            ui.end_row();
        });
    if changed {
        app.save_app_settings();
        app.push_vision_settings_to_control(None);
    }
}

fn render_ve_outputs(
    ui: &mut Ui,
    card: &CardSpec,
    app: &mut AppState,
    palette: &ThemePalette,
    fs: f32,
) {
    let monitors = app.vision.available_monitors.clone();
    let audios = app.vision.available_audio_outputs.clone();
    ui.horizontal(|ui| {
        ui.label(RichText::new("Monitor:").size(fs));
        ComboBox::from_id_salt("ve_mon_combo")
            .width(155.0)
            .selected_text(RichText::new(&app.vision.settings.monitor).size(fs))
            .show_ui(ui, |ui| {
                for m in &monitors {
                    ui.selectable_value(&mut app.vision.settings.monitor, m.clone(), m);
                }
            });
    });
    ui.horizontal(|ui| {
        ui.label(RichText::new("Audio:   ").size(fs));
        ComboBox::from_id_salt("ve_aud_combo")
            .width(155.0)
            .selected_text(RichText::new(&app.vision.settings.audio_output).size(fs))
            .show_ui(ui, |ui| {
                for a in &audios {
                    ui.selectable_value(&mut app.vision.settings.audio_output, a.clone(), a);
                }
            });
    });
    ui.add_space(4.0);
    let lbl = if !card.button.is_empty() {
        card.button.as_str()
    } else {
        "Actualizar"
    };
    if secondary_button(ui, lbl, palette).clicked() {
        app.set_status("Salidas de monitor y audio verificadas.", StatusKind::Info);
    }
}

fn render_ve_diag(
    ui: &mut Ui,
    card: &CardSpec,
    app: &mut AppState,
    palette: &ThemePalette,
    fs: f32,
) {
    ui.horizontal(|ui| {
        let modes = if cfg!(target_os = "windows") {
            ["Automático", "D3D11VA", "DXVA2", "CUDA", "QSV", "Software"]
        } else {
            ["Automático", "VAAPI", "CUDA", "QSV", "VULKAN", "Software"]
        };
        for m in modes {
            let active = app.vision.settings.hw_accel_mode == m;
            if ui
                .selectable_label(active, RichText::new(m).size(fs))
                .clicked()
            {
                app.vision.settings.hw_accel_mode = m.to_string();
                app.save_app_settings();
                app.push_vision_settings_to_control(None);
            }
        }
        ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
            let lbl = if !card.button.is_empty() {
                card.button.as_str()
            } else {
                "Comprobar real"
            };
            if primary_pill_button(ui, lbl, false, palette).clicked() {
                app.probe_vision_hwaccel();
            }
        });
    });
    ui.add_space(4.0);
    ui.label(
        RichText::new(&app.vision.hw_probe.summary)
            .size(fs)
            .color(if app.vision.hw_probe.ffmpeg_found {
                palette.green
            } else {
                palette.muted
            }),
    );
}

fn render_stream_preview(
    ui: &mut Ui,
    app: &mut AppState,
    live_stream_tex: Option<&egui::TextureHandle>,
    palette: &ThemePalette,
) {
    let avail = ui.available_size();
    let (rect, _) = ui.allocate_exact_size(Vec2::new(avail.x, (avail.y - 4.0).max(160.0)), egui::Sense::hover());
    let painter = ui.painter_at(rect);

    painter.rect_filled(rect, CornerRadius::same(8), palette.console_bg);
    painter.rect_stroke(
        rect,
        CornerRadius::same(8),
        Stroke::new(1.0_f32, palette.border),
        StrokeKind::Inside,
    );

    // Subtle studio grid
    let step = 28.0;
    let grid_col = palette.border.linear_multiply(0.28);
    let mut x = rect.left() + step;
    while x < rect.right() {
        painter.line_segment([Pos2::new(x, rect.top()), Pos2::new(x, rect.bottom())], Stroke::new(0.6_f32, grid_col));
        x += step;
    }
    let mut y = rect.top() + step;
    while y < rect.bottom() {
        painter.line_segment([Pos2::new(rect.left(), y), Pos2::new(rect.right(), y)], Stroke::new(0.6_f32, grid_col));
        y += step;
    }

    // Render REAL live VisionEngine RGBA frame when streaming, otherwise crisp standby monitor
    if let Some(tex) = live_stream_tex {
        let tsize = tex.size_vec2();
        let aspect = if tsize.y > 0.0 { tsize.x / tsize.y } else { 0.5 };
        let inner = rect.shrink(10.0);
        let i_aspect = inner.width() / inner.height().max(1.0);
        let (dw, dh) = if i_aspect > aspect {
            (inner.height() * aspect, inner.height())
        } else {
            (inner.width(), inner.width() / aspect.max(0.01))
        };
        let vid_rect = Rect::from_center_size(inner.center(), Vec2::new(dw, dh));
        painter.image(
            tex.id(),
            vid_rect,
            Rect::from_min_max(Pos2::ZERO, Pos2::new(1.0, 1.0)),
            Color32::WHITE,
        );
    } else {
        // Center phone frame standby monitor
        let phone_h = (rect.height() * 0.72).min(290.0);
        let phone_w = phone_h * 0.50;
        let phone_rect = Rect::from_center_size(rect.center(), Vec2::new(phone_w, phone_h));
        painter.rect_filled(
            phone_rect,
            CornerRadius::same(14),
            if app.vision.running || app.streaming.is_active() {
                palette.accent_soft
            } else {
                palette.card_sub_bg
            },
        );
        painter.rect_stroke(
            phone_rect,
            CornerRadius::same(14),
            Stroke::new(
                1.6_f32,
                if app.streaming.is_active() {
                    palette.green
                } else if app.vision.running {
                    palette.accent
                } else {
                    palette.border
                },
            ),
            StrokeKind::Inside,
        );

        let title = if app.streaming.is_active() {
            "● EN EMISIÓN / GRABACIÓN"
        } else if app.vision.running {
            "● ESPERANDO FLUJO VE"
        } else {
            "SEÑAL EN ESPERA"
        };
        painter.text(
            phone_rect.center() - Vec2::new(0.0, 14.0),
            Align2::CENTER_CENTER,
            title,
            FontId::proportional(11.0),
            if app.streaming.is_active() {
                palette.green
            } else {
                palette.text
            },
        );
        painter.text(
            phone_rect.center() + Vec2::new(0.0, 10.0),
            Align2::CENTER_CENTER,
            format!(
                "{}p · {} FPS · {}",
                app.vision.settings.resolution,
                app.vision.settings.fps,
                app.vision.settings.bitrate
            ),
            FontId::proportional(10.0),
            palette.muted,
        );
    }

    // Top-right mute pill overlay (matching MainWindow.Streaming.cs)
    let vm = app.vision_bridge.snapshot_metrics();
    let mute_pill = Rect::from_min_size(
        Pos2::new(rect.right() - 86.0, rect.top() + 10.0),
        Vec2::new(76.0, 22.0),
    );
    painter.rect_filled(mute_pill, CornerRadius::same(6), Color32::from_rgba_unmultiplied(0x0B, 0x12, 0x20, 0xCC));
    painter.rect_stroke(mute_pill, CornerRadius::same(6), Stroke::new(1.0_f32, Color32::from_rgb(0x33, 0x41, 0x55)), StrokeKind::Inside);
    painter.text(
        mute_pill.center(),
        Align2::CENTER_CENTER,
        if vm.audio_muted { "🔇 Mute" } else { "🔊 Audio" },
        FontId::proportional(10.0),
        Color32::WHITE,
    );
    let mute_resp = ui.interact(mute_pill, ui.id().with("str_preview_mute"), egui::Sense::click());
    if mute_resp.clicked() {
        app.vision_bridge.set_muted(!vm.audio_muted);
    }

    // Top-left live pill overlay
    let pill = Rect::from_min_size(rect.min + Vec2::new(10.0, 10.0), Vec2::new(124.0, 22.0));
    painter.rect_filled(
        pill,
        CornerRadius::same(6),
        if app.streaming.is_active() {
            palette.danger
        } else {
            Color32::from_rgba_unmultiplied(0x0B, 0x12, 0x20, 0xCC)
        },
    );
    painter.text(
        pill.center(),
        Align2::CENTER_CENTER,
        if app.streaming.live_active {
            format!("● LIVE · {}", app.streaming.elapsed_text())
        } else if app.streaming.recording_active {
            format!("● REC · {}", app.streaming.elapsed_text())
        } else if live_stream_tex.is_some() {
            format!("VE · {:.0} FPS", vm.fps)
        } else {
            "STANDBY".to_string()
        },
        FontId::proportional(10.0),
        Color32::WHITE,
    );
}

fn render_stream_ctrl(ui: &mut Ui, app: &mut AppState, palette: &ThemePalette, fs: f32) {
    let mut changed = false;
    ui.horizontal(|ui| {
        changed |= ui
            .selectable_value(
                &mut app.streaming.destination,
                StreamDestination::LocalRecord,
                RichText::new("REC MKV").size(fs),
            )
            .changed();
        changed |= ui
            .selectable_value(
                &mut app.streaming.destination,
                StreamDestination::RtmpDirect,
                RichText::new("RTMP").size(fs),
            )
            .changed();
        changed |= ui
            .selectable_value(
                &mut app.streaming.destination,
                StreamDestination::ObsWebSocketV5,
                RichText::new("OBS WS v5").size(fs),
            )
            .changed();
        ui.separator();
        changed |= ui
            .selectable_value(
                &mut app.streaming.source,
                StreamInputSource::VisionEngine,
                RichText::new("Fuente: VE").size(fs - 0.5),
            )
            .changed();
        changed |= ui
            .selectable_value(
                &mut app.streaming.source,
                StreamInputSource::DesktopCapture,
                RichText::new("Escritorio").size(fs - 0.5),
            )
            .changed();
    });
    if changed {
        app.streaming.save_config();
    }
    ui.add_space(3.0);
    ui.label(
        RichText::new(&app.streaming.status_note)
            .size(fs - 0.5)
            .color(palette.muted),
    );
}

fn render_stream_monitor(
    ui: &mut Ui,
    card: &CardSpec,
    app: &mut AppState,
    palette: &ThemePalette,
    fs: f32,
) {
    ui.horizontal(|ui| {
        metric_chip(ui, "FPS", &format!("{:.1}", app.streaming.fps), palette);
        metric_chip(
            ui,
            "Bitrate",
            &format!("{:.0} kbps", app.streaming.bitrate_kbps),
            palette,
        );
        metric_chip(ui, "Duración", &app.streaming.elapsed_text(), palette);
        metric_chip(ui, "Salud", &app.streaming.health_label, palette);
    });
    ui.add_space(4.0);
    ui.horizontal(|ui| {
        // Real FPS sparkline from FFmpeg `-progress pipe:1` / OBS `GetStats`
        let spark_w = (ui.available_width() - 96.0).max(120.0);
        let (rect, _) = ui.allocate_exact_size(Vec2::new(spark_w, 26.0), egui::Sense::hover());
        let painter = ui.painter_at(rect);
        painter.rect_filled(rect, CornerRadius::same(4), palette.card_sub_bg);
        let max_fps = (app.streaming.target_fps as f32).max(60.0);
        let len = app.streaming.fps_history.len();
        if len >= 2 {
            let pts: Vec<Pos2> = app
                .streaming
                .fps_history
                .iter()
                .enumerate()
                .map(|(i, v)| {
                    let x = rect.left() + (i as f32 / (len - 1) as f32) * rect.width();
                    let y = rect.bottom() - (v / max_fps).clamp(0.0, 1.0) * (rect.height() - 4.0) - 2.0;
                    Pos2::new(x, y)
                })
                .collect();
            painter.add(egui::Shape::line(pts, Stroke::new(1.5_f32, palette.accent)));
        }
        let lbl = if !card.button.is_empty() {
            card.button.as_str()
        } else {
            "Actualizar"
        };
        if secondary_button(ui, lbl, palette).clicked() {
            if app.streaming.destination == StreamDestination::ObsWebSocketV5 {
                app.probe_obs_now();
            } else {
                app.set_status(
                    format!(
                        "Monitor verificado · {:.1} FPS · {:.0} kbps · {} · Drops: {}",
                        app.streaming.fps,
                        app.streaming.bitrate_kbps,
                        app.streaming.health_label,
                        app.streaming.dropped_frames
                    ),
                    StatusKind::Info,
                );
            }
        }
    });
    let _ = fs;
}

fn render_stream_config(ui: &mut Ui, app: &mut AppState, palette: &ThemePalette, fs: f32) {
    let mut changed = false;
    match app.streaming.destination {
        StreamDestination::LocalRecord => {
            ui.horizontal(|ui| {
                ui.label(RichText::new("Carpeta MKV:").size(fs));
                changed |= ui.text_edit_singleline(&mut app.streaming.output_folder).changed();
            });
            ui.horizontal(|ui| {
                ui.label(RichText::new("Encoder:").size(fs));
                ComboBox::from_id_salt("str_enc_rec")
                    .width(96.0)
                    .selected_text(RichText::new(&app.streaming.encoder).size(fs))
                    .show_ui(ui, |ui| {
                        for e in STREAM_ENCODERS {
                            changed |= ui.selectable_value(&mut app.streaming.encoder, (*e).to_string(), *e).changed();
                        }
                    });
                ui.label(RichText::new("FPS:").size(fs));
                changed |= ui.add(egui::DragValue::new(&mut app.streaming.target_fps).range(15..=120)).changed();
                ui.label(RichText::new("kbps:").size(fs));
                changed |= ui.add(egui::DragValue::new(&mut app.streaming.target_bitrate_kbps).range(500..=50000)).changed();
            });
        }
        StreamDestination::RtmpDirect => {
            ui.horizontal(|ui| {
                ui.label(RichText::new("RTMP:").size(fs));
                changed |= ui.text_edit_singleline(&mut app.streaming.rtmp_url).changed();
            });
            ui.horizontal(|ui| {
                ui.label(RichText::new("Clave:").size(fs));
                changed |= ui
                    .add(egui::TextEdit::singleline(&mut app.streaming.stream_key).password(true).desired_width(120.0))
                    .changed();
                ui.label(RichText::new("kbps:").size(fs));
                changed |= ui.add(egui::DragValue::new(&mut app.streaming.target_bitrate_kbps).range(500..=30000)).changed();
                changed |= ui
                    .checkbox(&mut app.streaming.remember_credentials, RichText::new("Guardar").size(fs - 0.5))
                    .changed();
            });
        }
        StreamDestination::ObsWebSocketV5 => {
            ui.horizontal(|ui| {
                ui.label(RichText::new("Host:").size(fs));
                changed |= ui.add(egui::TextEdit::singleline(&mut app.streaming.obs_host).desired_width(96.0)).changed();
                ui.label(RichText::new("Puerto:").size(fs));
                changed |= ui.add(egui::DragValue::new(&mut app.streaming.obs_port).range(1..=65535)).changed();
                if secondary_button(ui, "Probar OBS", palette).clicked() {
                    app.probe_obs_now();
                }
            });
            ui.horizontal(|ui| {
                ui.label(RichText::new("Pass:").size(fs));
                changed |= ui
                    .add(egui::TextEdit::singleline(&mut app.streaming.obs_password).password(true).desired_width(92.0))
                    .changed();
                ui.label(RichText::new("Escena:").size(fs));
                changed |= ui.add(egui::TextEdit::singleline(&mut app.streaming.obs_scene).desired_width(88.0)).changed();
                changed |= ui
                    .checkbox(&mut app.streaming.remember_credentials, RichText::new("Guardar").size(fs - 0.5))
                    .changed();
            });
        }
    }
    if changed {
        app.streaming.save_config();
    }
}

fn render_le_status(
    ui: &mut Ui,
    card: &CardSpec,
    app: &mut AppState,
    palette: &ThemePalette,
    fs: f32,
) {
    ui.horizontal(|ui| {
        status_badge(
            ui,
            &app.link.state_label,
            if app.link.active {
                palette.green
            } else {
                palette.orange
            },
            palette,
        );
        ui.label(
            RichText::new(format!("Enlace activo: {}", app.link.route))
                .size(fs)
                .strong(),
        );
    });
    ui.label(
        RichText::new(format!(
            "Servidor: {}:{} · Código: {}",
            app.control_status.bind_ip, app.control_status.port, app.control_status.pairing_code
        ))
        .size(fs)
        .color(palette.muted),
    );
    if app.link.show_tech_details {
        let fp = if app.control_status.fingerprint.len() >= 24 {
            format!("{}…", &app.control_status.fingerprint[..24])
        } else {
            app.control_status.fingerprint.clone()
        };
        ui.label(
            RichText::new(format!("TLS SHA-256: {}", fp))
                .size(fs - 1.0)
                .monospace()
                .color(palette.accent_text),
        );
    }
    ui.add_space(4.0);
    ui.horizontal(|ui| {
        let lbl = if app.link.show_tech_details {
            "OCULTAR DETALLES"
        } else if !card.button.is_empty() {
            card.button.as_str()
        } else {
            "MOSTRAR DETALLES TÉCNICOS"
        };
        if secondary_button(ui, lbl, palette).clicked() {
            app.link.show_tech_details = !app.link.show_tech_details;
        }
        if primary_pill_button(
            ui,
            if app.control_status.running {
                "Detener"
            } else {
                "Iniciar LAN"
            },
            app.control_status.running,
            palette,
        )
        .clicked()
        {
            if app.control_status.running {
                app.link_bridge.stop();
                app.stop_control_server();
                app.link.active = false;
                app.link.state_label = "Detenida".to_string();
                app.link.reset_session_metrics();
            } else {
                app.start_lan_control();
            }
        }
    });
}

fn render_le_metrics(ui: &mut Ui, app: &mut AppState, palette: &ThemePalette, fs: f32) {
    egui::Grid::new("le_metrics_grid")
        .num_columns(2)
        .spacing([12.0, 8.0])
        .show(ui, |ui| {
            metric_box(ui, "SUBIDA ↑", &format!("{:.2} Mbps", app.link.up_mbps), palette);
            metric_box(ui, "BAJADA ↓", &format!("{:.2} Mbps", app.link.down_mbps), palette);
            ui.end_row();
            metric_box(ui, "TRÁFICO RELAY", &format!("{:.2} MB", app.link.relay_mb), palette);
            let rtt = app
                .link
                .tunnel_rtt_ms
                .map(|v| format!("{:.1} ms", v))
                .unwrap_or_else(|| "—".to_string());
            metric_box(ui, "TÚNEL PC ↔ AND", &rtt, palette);
            ui.end_row();
        });
    let _ = fs;
}

fn render_le_tests(
    ui: &mut Ui,
    card: &CardSpec,
    app: &mut AppState,
    palette: &ThemePalette,
    fs: f32,
) {
    ui.label(
        RichText::new(&app.link.internet_status)
            .size(fs)
            .color(if app.link.internet_rtt_ms.is_some() {
                palette.green
            } else {
                palette.muted
            }),
    );
    if let Some(ref url) = app.link.speedtest_url {
        let extra = match (app.link.tunnel_down_mbps, app.link.tunnel_up_mbps) {
            (Some(d), Some(u)) => format!(" · ↓ {:.1} / ↑ {:.1} Mbps", d, u),
            _ => String::new(),
        };
        ui.label(
            RichText::new(format!("SpeedTest: {}{}", url, extra))
                .size(fs - 0.5)
                .monospace()
                .color(palette.accent_text),
        );
    }
    ui.add_space(6.0);
    ui.horizontal(|ui| {
        let lbl = if app.link.testing_internet {
            "MIDIENDO..."
        } else if !card.button.is_empty() {
            card.button.as_str()
        } else {
            "PROBAR INTERNET DESDE PC"
        };
        if primary_pill_button(ui, lbl, false, palette).clicked() {
            app.probe_pc_internet();
        }
        if secondary_button(ui, "Medir túnel", palette).clicked() {
            app.start_tunnel_speedtest_now();
        }
        if secondary_button(ui, "Reiniciar", palette).clicked() {
            app.link_bridge.reset_metrics();
            app.link.reset_session_metrics();
            app.set_status("Mediciones de sesión reiniciadas.", StatusKind::Info);
        }
    });
}

fn render_le_exp(ui: &mut Ui, app: &mut AppState, _palette: &ThemePalette, fs: f32) {
    let mut changed = ui
        .checkbox(
            &mut app.link.experimental.enabled,
            RichText::new("Activar límites explícitos de red experimental").size(fs),
        )
        .changed();
    ui.add_enabled_ui(app.link.experimental.enabled, |ui| {
        ui.horizontal(|ui| {
            ui.label(RichText::new("LE:").size(fs));
            changed |= ui.add(egui::DragValue::new(&mut app.link.experimental.le_cap_mbps).suffix(" Mb/s").range(5..=1000)).changed();
            ui.label(RichText::new("VE:").size(fs));
            changed |= ui.add(egui::DragValue::new(&mut app.link.experimental.ve_cap_mbps).suffix(" Mb/s").range(1..=200)).changed();
            ui.label(RichText::new("Files:").size(fs));
            changed |= ui.add(egui::DragValue::new(&mut app.link.experimental.files_cap_mbps).suffix(" Mb/s").range(5..=500)).changed();
        });
    });
    if changed {
        app.save_app_settings();
    }
}

fn render_int_summary(
    ui: &mut Ui,
    card: &CardSpec,
    app: &mut AppState,
    palette: &ThemePalette,
    fs: f32,
) {
    ui.horizontal(|ui| {
        metric_chip(ui, "Enviados", &app.integration.sent_summary_text(), palette);
        metric_chip(ui, "Recibidos", &app.integration.received_summary_text(), palette);
        metric_chip(
            ui,
            "En cola",
            &app.integration.staged_drop_files.len().to_string(),
            palette,
        );
        ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
            if secondary_button(ui, "Abrir carpeta", palette).clicked() {
                app.integration.open_receive_folder();
            }
            let lbl = if !card.button.is_empty() {
                card.button.as_str()
            } else {
                "Sincronizar"
            };
            if primary_pill_button(ui, lbl, false, palette).clicked() {
                app.sync_staged_files_to_android();
            }
        });
    });
    if let Some(last) = app.integration.recent_transfers.first() {
        let sha = if last.sha256_short.is_empty() {
            String::new()
        } else {
            format!(" · sha:{}", last.sha256_short)
        };
        ui.label(
            RichText::new(format!(
                "Último: {} ({} · {}{}) · {}",
                last.file_name,
                last.direction,
                crate::integration::format_count_and_bytes(1, last.bytes),
                sha,
                last.timestamp
            ))
            .size(fs)
            .color(palette.muted),
        );
    }
}

fn render_int_clip(
    ui: &mut Ui,
    card: &CardSpec,
    app: &mut AppState,
    palette: &ThemePalette,
    fs: f32,
) {
    ui.horizontal(|ui| {
        if ui
            .checkbox(
                &mut app.integration.clipboard_sync_enabled,
                RichText::new("Sincronizar portapapeles").size(fs),
            )
            .changed()
        {
            app.save_app_settings();
        }
        ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
            let lbl = if !card.button.is_empty() {
                card.button.as_str()
            } else {
                "Probar copia"
            };
            if secondary_button(ui, lbl, palette).clicked() {
                let msg = app.integration.test_clipboard_copy();
                app.set_status(msg, StatusKind::Success);
            }
            if secondary_button(ui, "Enviar a Android", palette).clicked() {
                app.send_clipboard_to_android_now();
            }
        });
    });
    ui.label(
        RichText::new(&app.integration.last_clipboard_status)
            .size(fs - 0.5)
            .color(palette.muted),
    );
}

fn render_int_files(
    ui: &mut Ui,
    card: &CardSpec,
    app: &mut AppState,
    palette: &ThemePalette,
    fs: f32,
) {
    ui.horizontal(|ui| {
        let count = app.integration.staged_drop_files.len();
        let txt = if count == 0 {
            format!(
                "Arrastra archivos a la ventana · /sdcard/NOVORA ({})",
                app.integration.android_novora_files.len()
            )
        } else {
            format!("{} archivo(s) listos para enviar a /sdcard/NOVORA", count)
        };
        ui.label(RichText::new(txt).size(fs).color(palette.text));
        ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
            let lbl = if !card.button.is_empty() {
                card.button.as_str()
            } else {
                "Sincronizar"
            };
            if primary_pill_button(ui, lbl, false, palette).clicked() {
                app.sync_staged_files_to_android();
            }
        });
    });
}

fn render_int_mic(ui: &mut Ui, app: &mut AppState, palette: &ThemePalette, fs: f32) {
    let active = app.integration.mic_bridge.active;
    let lbl = if active {
        "Desactivar micrófono"
    } else {
        "Activar micrófono"
    };
    if primary_pill_button(ui, lbl, active, palette).clicked() {
        app.toggle_virtual_mic();
    }
    ui.label(
        RichText::new(&app.integration.mic_bridge.status)
            .size(fs - 0.5)
            .color(if active { palette.green } else { palette.muted }),
    );
}

fn render_cfg_upd(
    ui: &mut Ui,
    card: &CardSpec,
    app: &mut AppState,
    palette: &ThemePalette,
    fs: f32,
) {
    ui.add_space(4.0);
    // Language + Theme controls (matching MainWindow.System.cs)
    let mut changed = false;
    ui.horizontal(|ui| {
        ui.label(RichText::new("Idioma:").size(fs).color(palette.muted));
        changed |= ui
            .selectable_value(&mut app.language, "es".to_string(), RichText::new("Español").size(fs))
            .changed();
        changed |= ui
            .selectable_value(&mut app.language, "en".to_string(), RichText::new("English").size(fs))
            .changed();
    });
    ui.horizontal(|ui| {
        ui.label(RichText::new("Tema:  ").size(fs).color(palette.muted));
        changed |= ui
            .selectable_value(&mut app.dark, false, RichText::new("Claro · Light").size(fs))
            .changed();
        changed |= ui
            .selectable_value(&mut app.dark, true, RichText::new("Oscuro · Dark").size(fs))
            .changed();
    });
    if changed {
        app.save_app_settings();
        let msg = if app.language == "en" {
            "Settings saved."
        } else {
            "Preferencias guardadas en disco."
        };
        app.set_status(msg, StatusKind::Success);
    }

    ui.add_space(6.0);
    metric_box(
        ui,
        "VERSIÓN INSTALADA",
        &format!("NOVORA-LINK 1.4.13 · {}", platform::os_label()),
        palette,
    );
    ui.add_space(6.0);
    ui.horizontal(|ui| {
        let lbl = if !card.button.is_empty() {
            card.button.as_str()
        } else {
            "Comprobar"
        };
        if primary_pill_button(ui, lbl, false, palette).clicked() {
            platform::open_external_url("https://github.com/aroonvaldes-star/NOVORA-LINK/releases/latest");
            app.set_status("Abriendo lanzamientos oficiales de NOVORA-LINK en GitHub.", StatusKind::Info);
        }
        if secondary_button(ui, "APK GitHub", palette).clicked() {
            platform::open_external_url("https://github.com/aroonvaldes-star/LINK-CONTROL/releases/latest");
            app.set_status("Abriendo lanzamientos oficiales de LINK Control APK.", StatusKind::Info);
        }
    });
    ui.add_space(6.0);
    if secondary_button(ui, "Sistema Android · Rendimiento", palette).clicked() {
        app.switch_tab("Rendimiento");
    }
    ui.add_space(6.0);
    let trusted_n = app
        .identity
        .as_ref()
        .map(|i| i.trusted_count_blocking())
        .unwrap_or(0);
    ui.horizontal(|ui| {
        if secondary_button(ui, "Carpeta datos", palette).clicked() {
            let dir = platform::config_dir();
            let _ = std::fs::create_dir_all(&dir);
            platform::open_external_url(&dir.to_string_lossy());
        }
        if secondary_button(ui, &format!("Revocar ({})", trusted_n), palette).clicked() {
            app.revoke_all_trusted_devices();
        }
    });
}

fn render_cfg_android(
    ui: &mut Ui,
    card: &CardSpec,
    app: &mut AppState,
    palette: &ThemePalette,
    link_control_logo: Option<&egui::TextureHandle>,
    fs: f32,
) {
    const APK_RELEASE_URL: &str = "https://github.com/aroonvaldes-star/LINK-CONTROL/releases/latest";
    let qr_payload = if app.qr_mode_pairing {
        format!(
            "novora://pair?host={}&port={}&code={}&fp={}",
            app.control_status.bind_ip,
            app.control_status.port,
            app.control_status.pairing_code,
            &app.control_status.fingerprint[..app.control_status.fingerprint.len().min(16)]
        )
    } else {
        APK_RELEASE_URL.to_string()
    };

    ui.vertical_centered(|ui| {
        if let Some(tex) = link_control_logo {
            let s = tex.size_vec2();
            let aspect = if s.y > 0.0 { s.x / s.y } else { 2.5 };
            let h = 22.0;
            let tint = if palette.dark {
                Color32::WHITE
            } else {
                Color32::from_rgb(0x10, 0x16, 0x22)
            };
            ui.add(
                egui::Image::new(egui::load::SizedTexture::new(tex.id(), Vec2::new((h * aspect).min(124.0), h)))
                    .tint(tint),
            );
            ui.add_space(4.0);
        }
        ui.horizontal(|ui| {
            ui.selectable_value(&mut app.qr_mode_pairing, false, RichText::new("QR APK").size(fs - 0.5));
            ui.selectable_value(&mut app.qr_mode_pairing, true, RichText::new("QR Enlace LAN").size(fs - 0.5));
        });
        paint_qr_code(ui, &qr_payload, 134.0, palette);
        ui.add_space(6.0);
        ui.horizontal(|ui| {
            let lbl = if !card.button.is_empty() {
                card.button.as_str()
            } else {
                "Descargar APK"
            };
            if primary_pill_button(ui, lbl, false, palette).clicked() {
                platform::open_external_url(APK_RELEASE_URL);
                app.set_status("Abriendo descarga oficial de LINK Control APK.", StatusKind::Info);
            }
            if secondary_button(ui, "Copiar enlace", palette).clicked() {
                app.copy_text_to_clipboard(APK_RELEASE_URL, "Enlace de LINK Control copiado al portapapeles.");
            }
        });
    });
}

fn render_perf_battery(
    ui: &mut Ui,
    card: &CardSpec,
    app: &mut AppState,
    palette: &ThemePalette,
    fs: f32,
) {
    let (bat, chg, temp_c, temp_pct) = app
        .android_metrics
        .as_ref()
        .map(|m| (m.battery_percent, m.is_charging, m.temperature_c, m.temperature_percent))
        .unwrap_or((0, false, 0.0, 0));

    let bat_text = if app.android_metrics.is_some() {
        format!("{}% {}", bat, if chg { "⚡" } else { "" })
    } else {
        "Sin teléfono ADB".to_string()
    };
    let temp_text = if app.android_metrics.is_some() {
        format!("{:.1}°C ({}%)", temp_c, temp_pct)
    } else {
        "— °C".to_string()
    };

    ui.horizontal(|ui| {
        metric_box(ui, "BATERÍA ANDROID", &bat_text, palette);
        metric_box(ui, "TEMPERATURA", &temp_text, palette);
    });
    ui.add_space(8.0);
    ui.horizontal(|ui| {
        let lbl = if !card.button.is_empty() {
            card.button.as_str()
        } else {
            "Volver a Config"
        };
        if secondary_button(ui, lbl, palette).clicked() {
            app.switch_tab("Configuración");
        }
        if primary_pill_button(ui, "Actualizar telemetría", false, palette).clicked() {
            app.poll_android_metrics_now();
            app.set_status("Consultando batería y sensores del teléfono...", StatusKind::Info);
        }
    });
    let _ = fs;
}

fn render_perf_metrics(ui: &mut Ui, app: &mut AppState, palette: &ThemePalette, fs: f32) {
    let (and_cpu, and_ram, and_ver) = app
        .android_metrics
        .as_ref()
        .map(|m| {
            (
                format!("{:.0}%", m.cpu_percent),
                format!("{:.0}%", m.ram_percent),
                m.android_version.clone(),
            )
        })
        .unwrap_or_else(|| ("—".to_string(), "—".to_string(), "Sin ADB".to_string()));

    ui.horizontal(|ui| {
        metric_box(ui, "ANDROID CPU / RAM", &format!("{} / {}", and_cpu, and_ram), palette);
        metric_box(ui, "SISTEMA ANDROID", &and_ver, palette);
    });
    ui.add_space(6.0);
    ui.label(
        RichText::new(format!(
            "PC {} ({}) · CPU {:.0}% · RAM {:.0}% ({:.1} GB)",
            app.host_metrics.os_name,
            app.host_metrics.hostname,
            app.host_metrics.cpu_percent,
            app.host_metrics.ram_used_percent,
            app.host_metrics.ram_total_gb
        ))
        .size(fs)
        .color(palette.muted),
    );
}

fn render_custom_card(
    ui: &mut Ui,
    card: &CardSpec,
    app: &mut AppState,
    palette: &ThemePalette,
    fs: f32,
) {
    if card.id == "cfg-man" {
        ui.add_space(6.0);
        let tip = if cfg!(target_os = "windows") {
            "En Windows: instala los drivers USB del fabricante (o Google USB Driver) y permite TCP 27215 / UDP 27216 en el firewall privado."
        } else {
            "En Linux: instala 99-novora-android.rules en /etc/udev/rules.d/ y recarga udevadm para acceso USB sin root."
        };
        ui.label(RichText::new(tip).size(fs).color(palette.text));
        ui.add_space(10.0);
        ui.horizontal(|ui| {
            if primary_pill_button(ui, "MANUAL ES", false, palette).clicked() {
                platform::open_external_url("https://github.com/aroonvaldes-star/NOVORA-LINK#readme");
                app.set_status("Abriendo manual en Español.", StatusKind::Info);
            }
            if secondary_button(ui, "MANUAL EN", palette).clicked() {
                platform::open_external_url("https://github.com/aroonvaldes-star/NOVORA-LINK/blob/UNIVERSAL/Readme.md");
                app.set_status("Opening English manual.", StatusKind::Info);
            }
        });
        ui.add_space(8.0);
        let lbl = if !card.button.is_empty() {
            card.button.as_str()
        } else {
            "Ver guía"
        };
        if secondary_button(ui, lbl, palette).clicked() {
            app.show_guide_modal = true;
        }
    } else if card.id == "perf-opt" {
        ui.add_space(4.0);
        ui.horizontal(|ui| {
            if primary_pill_button(ui, "Optimizar sesión ahora", false, palette).clicked() {
                app.link.experimental.enabled = false;
                app.save_app_settings();
                app.poll_android_metrics_now();
                app.set_status(
                    "Sesión optimizada: red experimental pausada y telemetría actualizada.",
                    StatusKind::Success,
                );
            }
            if secondary_button(ui, "Volver a Configuración", palette).clicked() {
                app.switch_tab("Configuración");
            }
        });
    } else if !card.button.is_empty() {
        if secondary_button(ui, &card.button, palette).clicked() {
            app.set_status(format!("Acción «{}» ejecutada.", card.button), StatusKind::Info);
        }
    }
}

pub fn primary_pill_button(
    ui: &mut Ui,
    label: &str,
    active_danger: bool,
    palette: &ThemePalette,
) -> egui::Response {
    let fill = if active_danger {
        palette.danger
    } else {
        palette.accent
    };
    let text_col = if active_danger {
        Color32::WHITE
    } else {
        palette.primary_btn_text
    };
    ui.add(
        egui::Button::new(RichText::new(label).size(11.0).strong().color(text_col))
            .fill(fill)
            .stroke(Stroke::new(1.0_f32, fill))
            .corner_radius(CornerRadius::same(14))
            .min_size(Vec2::new(88.0, 28.0)),
    )
}

pub fn secondary_button(ui: &mut Ui, label: &str, palette: &ThemePalette) -> egui::Response {
    ui.add(
        egui::Button::new(RichText::new(label).size(11.0).strong().color(palette.text))
            .fill(palette.card_sub_bg)
            .stroke(Stroke::new(1.0_f32, palette.border))
            .corner_radius(CornerRadius::same(8))
            .min_size(Vec2::new(72.0, 26.0)),
    )
}

fn status_badge(ui: &mut Ui, label: &str, color: Color32, palette: &ThemePalette) {
    egui::Frame::NONE
        .fill(Color32::from_rgba_unmultiplied(color.r(), color.g(), color.b(), 0x26))
        .stroke(Stroke::new(1.0_f32, color))
        .corner_radius(CornerRadius::same(10))
        .inner_margin(egui::Margin::symmetric(8, 2))
        .show(ui, |ui| {
            ui.label(
                RichText::new(format!("● {}", label))
                    .size(9.5)
                    .strong()
                    .color(if palette.dark { color } else { color }),
            );
        });
}

fn metric_chip(ui: &mut Ui, key: &str, val: &str, palette: &ThemePalette) {
    egui::Frame::NONE
        .fill(palette.card_sub_bg)
        .stroke(Stroke::new(1.0_f32, palette.border))
        .corner_radius(CornerRadius::same(6))
        .inner_margin(egui::Margin::symmetric(7, 3))
        .show(ui, |ui| {
            ui.horizontal(|ui| {
                ui.spacing_mut().item_spacing.x = 4.0;
                ui.label(RichText::new(key).size(9.5).color(palette.muted));
                ui.label(RichText::new(val).size(10.5).strong().color(palette.text));
            });
        });
}

fn metric_box(ui: &mut Ui, label: &str, value: &str, palette: &ThemePalette) {
    egui::Frame::NONE
        .fill(palette.card_sub_bg)
        .stroke(Stroke::new(1.0_f32, palette.border))
        .corner_radius(CornerRadius::same(8))
        .inner_margin(egui::Margin::symmetric(10, 6))
        .show(ui, |ui| {
            ui.vertical(|ui| {
                ui.label(RichText::new(label).size(9.0).strong().color(palette.muted));
                ui.label(RichText::new(value).size(13.0).strong().color(palette.text));
            });
        });
}
