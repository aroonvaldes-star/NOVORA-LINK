use crate::control::{ControlInvitation, TunnelBootstrap};
use crate::platform::{adb_binary, tokio_command_no_window};
use base64::Engine;
use std::path::Path;

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct AdbDevice {
    pub serial: String,
    pub state: String,
    pub model: String,
    pub is_usb: bool,
}

impl AdbDevice {
    pub fn display_name(&self) -> String {
        let base = if self.model.is_empty() {
            self.serial.clone()
        } else {
            format!("{} · {}", self.model, self.serial)
        };
        format!(
            "{} · {} · {}",
            base,
            if self.is_usb { "USB" } else { "Wi-Fi" },
            self.state
        )
    }
}

#[derive(Debug, Clone, Default)]
pub struct AndroidDeviceMetrics {
    pub cpu_percent: f32,
    pub ram_percent: f32,
    pub battery_percent: u8,
    pub is_charging: bool,
    pub temperature_c: f32,
    pub temperature_percent: u8,
    pub android_version: String,
    #[allow(dead_code)]
    pub updated_at: String,
}

async fn run_adb(args: &[&str]) -> Result<(i32, String, String), String> {
    let output = tokio_command_no_window(adb_binary())
        .args(args)
        .output()
        .await
        .map_err(|e| format!("No se encontró ADB ({}): {}", adb_binary(), e))?;
    let code = output.status.code().unwrap_or(-1);
    let stdout = String::from_utf8_lossy(&output.stdout).to_string();
    let stderr = String::from_utf8_lossy(&output.stderr).to_string();
    Ok((code, stdout, stderr))
}

async fn run_adb_device(serial: &str, args: &[&str]) -> Result<(i32, String, String), String> {
    let mut full = Vec::with_capacity(args.len() + 2);
    full.push("-s");
    full.push(serial);
    full.extend_from_slice(args);
    run_adb(&full).await
}

pub async fn get_devices() -> Result<Vec<AdbDevice>, String> {
    let (code, stdout, stderr) = run_adb(&["devices", "-l"]).await?;
    if code != 0 {
        return Err(format!("ADB falló al listar dispositivos: {}", stderr.trim()));
    }
    let mut list = Vec::new();
    for line in stdout.lines().skip(1) {
        if let Some(dev) = parse_device_line(line) {
            list.push(dev);
        }
    }
    Ok(list)
}

pub fn parse_device_line(line: &str) -> Option<AdbDevice> {
    let cols: Vec<&str> = line.split_whitespace().collect();
    if cols.len() < 2 {
        return None;
    }
    let serial = cols[0].to_string();
    let state = cols[1].to_string();
    let model = cols[2..]
        .iter()
        .find_map(|c| c.strip_prefix("model:"))
        .map(|m| m.replace('_', " "))
        .unwrap_or_default();
    let is_usb = cols[2..].iter().any(|c| c.starts_with("usb:"));
    Some(AdbDevice {
        serial,
        state,
        model,
        is_usb,
    })
}

/// Mirrors `AdbBridge.PrepareUsbControlAsync`: verifies LINK Control, binds `adb reverse tcp:27214`,
/// and launches `com.linkcontrol.novora/.UsbBootstrapActivity` with Base64 TunnelBootstrap JSON.
pub async fn prepare_usb_control(
    serial: &str,
    invitation: &ControlInvitation,
) -> Result<String, String> {
    let devices = get_devices().await?;
    let current = devices
        .into_iter()
        .find(|d| d.serial == serial)
        .ok_or_else(|| "El teléfono se desconectó de ADB.".to_string())?;
    if current.state != "device" {
        return Err(if current.state == "unauthorized" {
            "Autoriza la depuración USB en el teléfono y vuelve a buscar.".to_string()
        } else {
            format!("ADB informa el estado «{}» para este teléfono.", current.state)
        });
    }

    let (pkg_code, pkg_out, _) =
        run_adb_device(serial, &["shell", "pm", "path", "com.linkcontrol.novora"]).await?;
    if pkg_code != 0 || !pkg_out.contains("package:") {
        return Err("LINK Control no está instalado en el teléfono.".to_string());
    }

    let (rev_code, _, rev_err) =
        run_adb_device(serial, &["reverse", "tcp:27214", "tcp:27214"]).await?;
    if rev_code != 0 {
        return Err(format!(
            "ADB no pudo crear la ruta USB tcp:27214: {}",
            rev_err.trim()
        ));
    }

    let bootstrap = TunnelBootstrap {
        invitation: invitation.clone(),
        transport: "USB".to_string(),
    };
    let json = serde_json::to_vec(&bootstrap).map_err(|e| e.to_string())?;
    let encoded = base64::engine::general_purpose::STANDARD.encode(json);
    let (launch_code, launch_out, launch_err) = run_adb_device(
        serial,
        &[
            "shell",
            "am",
            "start",
            "-n",
            "com.linkcontrol.novora/.UsbBootstrapActivity",
            "--es",
            "novora.usb",
            &encoded,
        ],
    )
    .await?;

    if launch_code != 0
        || launch_out.contains("Permission Denial")
        || launch_out.contains("SecurityException")
    {
        return Err(format!(
            "Android rechazó UsbBootstrapActivity: {} {}",
            launch_out.trim(),
            launch_err.trim()
        ));
    }

    Ok(format!(
        "Ruta USB preparada en {} (tcp:27214 → LINK Control).",
        current.display_name()
    ))
}

pub async fn add_usb_reverse(serial: &str, port: u16) -> Result<(), String> {
    add_usb_reverse_mapping(serial, port, port).await
}

pub async fn add_usb_reverse_mapping(
    serial: &str,
    device_port: u16,
    host_port: u16,
) -> Result<(), String> {
    let dev_spec = format!("tcp:{}", device_port);
    let host_spec = format!("tcp:{}", host_port);
    let (code, _, stderr) = run_adb_device(serial, &["reverse", &dev_spec, &host_spec]).await?;
    if code != 0 {
        return Err(format!(
            "ADB reverse {} -> {} falló: {}",
            dev_spec,
            host_spec,
            stderr.trim()
        ));
    }
    Ok(())
}

pub async fn remove_usb_reverse(serial: &str, port: u16) -> Result<(), String> {
    let spec = format!("tcp:{}", port);
    let _ = run_adb_device(serial, &["reverse", "--remove", &spec]).await?;
    Ok(())
}

/// Polls real Android battery, thermal, RAM, CPU, and Android OS version over ADB.
pub async fn poll_device_metrics(serial: &str) -> Result<AndroidDeviceMetrics, String> {
    let script = concat!(
        "grep -m1 'MemTotal:' /proc/meminfo; ",
        "grep -m1 'MemAvailable:' /proc/meminfo; ",
        "dumpsys battery | grep -E 'level:|temperature:|status:|AC powered:|USB powered:|Wireless powered:'; ",
        "echo '__VER__'; getprop ro.build.version.release; ",
        "echo '__CPU__'; top -n 1 -b 2>/dev/null | head -n 6"
    );
    let (code, stdout, stderr) = run_adb_device(serial, &["shell", script]).await?;
    if code != 0 {
        return Err(format!("Error leyendo telemetría ADB: {}", stderr.trim()));
    }

    let mut total_kb = 0u64;
    let mut avail_kb = 0u64;
    let mut battery_percent = 0u8;
    let mut temp_raw = 0f32;
    let mut is_charging = false;
    let mut android_version = String::new();
    let mut in_ver = false;
    let mut in_cpu = false;
    let mut cpu_lines = Vec::new();

    for line in stdout.lines() {
        let trimmed = line.trim();
        if trimmed == "__VER__" {
            in_ver = true;
            in_cpu = false;
            continue;
        }
        if trimmed == "__CPU__" {
            in_ver = false;
            in_cpu = true;
            continue;
        }
        if in_ver {
            if android_version.is_empty() && !trimmed.is_empty() {
                android_version = format!("Android {}", trimmed);
            }
            continue;
        }
        if in_cpu {
            cpu_lines.push(trimmed);
            continue;
        }
        if let Some(rest) = trimmed.strip_prefix("MemTotal:") {
            total_kb = rest
                .split_whitespace()
                .next()
                .and_then(|v| v.parse().ok())
                .unwrap_or(0);
        } else if let Some(rest) = trimmed.strip_prefix("MemAvailable:") {
            avail_kb = rest
                .split_whitespace()
                .next()
                .and_then(|v| v.parse().ok())
                .unwrap_or(0);
        } else if let Some(rest) = trimmed.strip_prefix("level:") {
            battery_percent = rest.trim().parse::<u8>().unwrap_or(0).min(100);
        } else if let Some(rest) = trimmed.strip_prefix("temperature:") {
            temp_raw = rest.trim().parse::<f32>().unwrap_or(0.0);
        } else if trimmed.eq_ignore_ascii_case("AC powered: true")
            || trimmed.eq_ignore_ascii_case("USB powered: true")
            || trimmed.eq_ignore_ascii_case("Wireless powered: true")
            || trimmed == "status: 2"
        {
            is_charging = true;
        }
    }

    let ram_percent = if total_kb > 0 {
        ((total_kb.saturating_sub(avail_kb)) as f32 * 100.0 / total_kb as f32).clamp(0.0, 100.0)
    } else {
        0.0
    };
    let temperature_c = temp_raw / 10.0;
    let temperature_percent = (((temperature_c - 20.0) * 100.0 / 40.0).round()).clamp(0.0, 100.0) as u8;
    let cpu_percent = parse_cpu_from_top(&cpu_lines);

    Ok(AndroidDeviceMetrics {
        cpu_percent,
        ram_percent,
        battery_percent,
        is_charging,
        temperature_c,
        temperature_percent,
        android_version: if android_version.is_empty() {
            "Android".to_string()
        } else {
            android_version
        },
        updated_at: chrono::Local::now().format("%H:%M:%S").to_string(),
    })
}

fn parse_cpu_from_top(lines: &[&str]) -> f32 {
    for line in lines {
        let lower = line.to_lowercase();
        if lower.contains("%cpu") && lower.contains("%idle") {
            let mut total = None;
            let mut idle = None;
            for tok in lower.split_whitespace() {
                if let Some(v) = tok.strip_suffix("%cpu") {
                    total = v.parse::<f32>().ok();
                } else if let Some(v) = tok.strip_suffix("%idle") {
                    idle = v.parse::<f32>().ok();
                }
            }
            if let (Some(t), Some(i)) = (total, idle) {
                if t > 0.0 {
                    return ((t - i) * 100.0 / t).clamp(0.0, 100.0);
                }
            }
        }
    }
    0.0
}

pub async fn push_file_to_novora(serial: &str, local_path: &Path) -> Result<(String, u64, String), String> {
    let file_name = local_path
        .file_name()
        .and_then(|s| s.to_str())
        .ok_or_else(|| "Nombre de archivo no válido.".to_string())?;
    let cat = crate::integration::novora_file_category(file_name);
    let remote_dir = format!("/sdcard/NOVORA/{}", cat);
    let _ = run_adb_device(serial, &["shell", "mkdir", "-p", &remote_dir]).await;
    let dest = format!("{}/{}", remote_dir, file_name);
    let src = local_path.to_string_lossy().to_string();
    let (bytes, sha_short) = crate::integration::file_size_and_sha256_short(local_path);
    let (code, _, stderr) = run_adb_device(serial, &["push", &src, &dest]).await?;
    if code != 0 {
        return Err(format!("ADB push falló: {}", stderr.trim()));
    }
    Ok((dest, bytes, sha_short))
}

pub async fn pull_novora_folder(serial: &str, local_dir: &Path) -> Result<(u64, u64, Vec<String>), String> {
    std::fs::create_dir_all(local_dir).map_err(|e| e.to_string())?;
    let dest = local_dir.to_string_lossy().to_string();
    let (code, _, stderr) = run_adb_device(serial, &["pull", "/sdcard/NOVORA/.", &dest]).await?;
    if code != 0 {
        return Err(format!("No se pudo sincronizar desde /sdcard/NOVORA: {}", stderr.trim()));
    }
    let mut count = 0u64;
    let mut bytes = 0u64;
    let mut names = Vec::new();
    fn walk(dir: &Path, count: &mut u64, bytes: &mut u64, names: &mut Vec<String>) {
        if let Ok(entries) = std::fs::read_dir(dir) {
            for entry in entries.flatten() {
                let p = entry.path();
                if p.is_dir() {
                    walk(&p, count, bytes, names);
                } else if p.is_file() {
                    *count += 1;
                    *bytes += entry.metadata().map(|m| m.len()).unwrap_or(0);
                    if let Some(n) = p.file_name().and_then(|s| s.to_str()) {
                        names.push(n.to_string());
                    }
                }
            }
        }
    }
    walk(local_dir, &mut count, &mut bytes, &mut names);
    Ok((count, bytes, names))
}

pub async fn list_novora_folder(serial: &str) -> Result<Vec<String>, String> {
    let (code, stdout, stderr) =
        run_adb_device(serial, &["shell", "ls", "-1", "/sdcard/NOVORA"]).await?;
    if code != 0 {
        return Err(format!("No se pudo leer /sdcard/NOVORA: {}", stderr.trim()));
    }
    Ok(stdout
        .lines()
        .map(str::trim)
        .filter(|l| !l.is_empty() && !l.contains("No such file"))
        .map(ToString::to_string)
        .collect())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn parses_adb_device_line() {
        let dev = parse_device_line("R58M123456 device usb:1-2 product:beyond1 model:SM_G973F transport_id:4").unwrap();
        assert_eq!(dev.serial, "R58M123456");
        assert_eq!(dev.state, "device");
        assert_eq!(dev.model, "SM G973F");
        assert!(dev.is_usb);
    }

    #[test]
    fn parses_toybox_top_cpu() {
        let cpu = parse_cpu_from_top(&["400%cpu  42%user  0%nice  28%sys  330%idle"]);
        assert!((cpu - 17.5).abs() < 0.1);
    }
}
