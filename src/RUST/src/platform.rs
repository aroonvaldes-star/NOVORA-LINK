use std::net::{IpAddr, Ipv4Addr, UdpSocket};
use std::path::PathBuf;
use std::process::Command;

#[derive(Debug, Clone, Default)]
pub struct HostSystemMetrics {
    pub os_name: String,
    #[allow(dead_code)]
    pub arch: String,
    pub hostname: String,
    pub ram_used_percent: f32,
    pub ram_total_gb: f32,
    pub cpu_percent: f32,
}

pub fn os_label() -> &'static str {
    #[cfg(target_os = "windows")]
    {
        "Windows"
    }
    #[cfg(target_os = "linux")]
    {
        "Linux"
    }
    #[cfg(not(any(target_os = "windows", target_os = "linux")))]
    {
        std::env::consts::OS
    }
}

pub fn config_dir() -> PathBuf {
    #[cfg(target_os = "windows")]
    {
        if let Ok(appdata) = std::env::var("APPDATA") {
            return PathBuf::from(appdata).join("NOVORA-LINK");
        }
    }
    #[cfg(target_os = "linux")]
    {
        if let Ok(xdg) = std::env::var("XDG_CONFIG_HOME") {
            if !xdg.trim().is_empty() {
                return PathBuf::from(xdg).join("novora-link");
            }
        }
        if let Ok(home) = std::env::var("HOME") {
            return PathBuf::from(home).join(".config").join("novora-link");
        }
    }
    std::env::temp_dir().join("novora-link")
}

pub fn recordings_dir() -> PathBuf {
    #[cfg(target_os = "windows")]
    {
        if let Ok(profile) = std::env::var("USERPROFILE") {
            return PathBuf::from(profile).join("Videos").join("NOVORA-LINK");
        }
    }
    #[cfg(target_os = "linux")]
    {
        if let Ok(home) = std::env::var("HOME") {
            let videos = PathBuf::from(&home).join("Videos");
            let base = if videos.exists() {
                videos
            } else {
                PathBuf::from(&home).join("Vídeos")
            };
            return base.join("NOVORA-LINK");
        }
    }
    config_dir().join("Recordings")
}

pub fn hostname() -> String {
    if let Ok(name) = std::env::var("COMPUTERNAME") {
        if !name.trim().is_empty() {
            return name;
        }
    }
    if let Ok(name) = std::env::var("HOSTNAME") {
        if !name.trim().is_empty() {
            return name;
        }
    }
    #[cfg(target_os = "linux")]
    if let Ok(raw) = std::fs::read_to_string("/etc/hostname") {
        let trimmed = raw.trim();
        if !trimmed.is_empty() {
            return trimmed.to_string();
        }
    }
    format!("NOVORA-{}", os_label())
}

/// Spawns a subprocess without flashing a console window on Windows.
#[allow(unused_mut)]
pub fn command_no_window(program: &str) -> Command {
    let mut cmd = Command::new(program);
    #[cfg(target_os = "windows")]
    {
        use std::os::windows::process::CommandExt;
        const CREATE_NO_WINDOW: u32 = 0x08000000;
        cmd.creation_flags(CREATE_NO_WINDOW);
    }
    cmd
}

#[allow(unused_mut)]
pub fn tokio_command_no_window(program: &str) -> tokio::process::Command {
    let mut cmd = tokio::process::Command::new(program);
    #[cfg(target_os = "windows")]
    {
        const CREATE_NO_WINDOW: u32 = 0x08000000;
        cmd.creation_flags(CREATE_NO_WINDOW);
    }
    cmd
}

pub fn adb_binary() -> &'static str {
    #[cfg(target_os = "windows")]
    {
        "adb.exe"
    }
    #[cfg(not(target_os = "windows"))]
    {
        "adb"
    }
}

pub fn ffmpeg_binary() -> &'static str {
    #[cfg(target_os = "windows")]
    {
        "ffmpeg.exe"
    }
    #[cfg(not(target_os = "windows"))]
    {
        "ffmpeg"
    }
}

pub fn is_private_ipv4(ip: Ipv4Addr) -> bool {
    if ip.is_loopback() {
        return false;
    }
    let o = ip.octets();
    o[0] == 10
        || (o[0] == 172 && (16..=31).contains(&o[1]))
        || (o[0] == 192 && o[1] == 168)
        || (o[0] == 100 && (64..=127).contains(&o[1]))
}

/// Detects primary private LAN IPv4 addresses without platform-specific C libraries.
/// Probes `8.8.8.8:80` first so the true default-gateway Wi-Fi/Ethernet IP comes before Docker/VPN subnets.
pub fn detect_lan_ipv4s() -> Vec<Ipv4Addr> {
    let mut found = Vec::new();
    for probe in ["8.8.8.8:80", "1.1.1.1:80", "192.168.1.1:80", "192.168.0.1:80", "10.0.0.1:80", "172.16.0.1:80"] {
        if let Ok(sock) = UdpSocket::bind("0.0.0.0:0") {
            if sock.connect(probe).is_ok() {
                if let Ok(local) = sock.local_addr() {
                    if let IpAddr::V4(v4) = local.ip() {
                        if is_private_ipv4(v4) && !found.contains(&v4) {
                            found.push(v4);
                        }
                    }
                }
            }
        }
    }
    if found.is_empty() {
        found.push(Ipv4Addr::LOCALHOST);
    }
    found
}

/// Returns the exact local IPv4 address used to route UDP/TCP packets to `dest` (matches `LinuxLanDiscovery.GetRouteAddress`).
pub fn route_ipv4_for(dest: std::net::SocketAddr) -> Option<Ipv4Addr> {
    let sock = UdpSocket::bind("0.0.0.0:0").ok()?;
    sock.connect(dest).ok()?;
    match sock.local_addr().ok()?.ip() {
        IpAddr::V4(v4) if is_private_ipv4(v4) => Some(v4),
        _ => None,
    }
}

pub fn open_external_url(url: &str) {
    #[cfg(target_os = "windows")]
    {
        let _ = command_no_window("cmd").args(["/C", "start", "", url]).spawn();
    }
    #[cfg(target_os = "linux")]
    {
        let _ = Command::new("xdg-open").arg(url).spawn();
    }
}

pub fn sample_host_metrics() -> HostSystemMetrics {
    let mut m = HostSystemMetrics {
        os_name: os_label().to_string(),
        arch: std::env::consts::ARCH.to_string(),
        hostname: hostname(),
        ..Default::default()
    };

    #[cfg(target_os = "linux")]
    {
        if let Ok(meminfo) = std::fs::read_to_string("/proc/meminfo") {
            let mut total_kb = 0u64;
            let mut avail_kb = 0u64;
            for line in meminfo.lines() {
                if let Some(rest) = line.strip_prefix("MemTotal:") {
                    total_kb = rest
                        .split_whitespace()
                        .next()
                        .and_then(|v| v.parse().ok())
                        .unwrap_or(0);
                } else if let Some(rest) = line.strip_prefix("MemAvailable:") {
                    avail_kb = rest
                        .split_whitespace()
                        .next()
                        .and_then(|v| v.parse().ok())
                        .unwrap_or(0);
                }
            }
            if total_kb > 0 {
                m.ram_total_gb = total_kb as f32 / (1024.0 * 1024.0);
                m.ram_used_percent =
                    ((total_kb.saturating_sub(avail_kb)) as f32 * 100.0 / total_kb as f32)
                        .clamp(0.0, 100.0);
            }
        }
        if let Ok(load) = std::fs::read_to_string("/proc/loadavg") {
            if let Some(one_min) = load.split_whitespace().next().and_then(|v| v.parse::<f32>().ok()) {
                let cpus = std::thread::available_parallelism()
                    .map(|n| n.get() as f32)
                    .unwrap_or(4.0);
                m.cpu_percent = ((one_min / cpus) * 100.0).clamp(0.0, 100.0);
            }
        }
    }

    #[cfg(target_os = "windows")]
    {
        #[repr(C)]
        struct MemoryStatusEx {
            dw_length: u32,
            dw_memory_load: u32,
            ull_total_phys: u64,
            ull_avail_phys: u64,
            ull_total_page_file: u64,
            ull_avail_page_file: u64,
            ull_total_virtual: u64,
            ull_avail_virtual: u64,
            ull_avail_extended_virtual: u64,
        }
        extern "system" {
            fn GlobalMemoryStatusEx(lp_buffer: *mut MemoryStatusEx) -> i32;
        }
        let mut status = MemoryStatusEx {
            dw_length: std::mem::size_of::<MemoryStatusEx>() as u32,
            dw_memory_load: 0,
            ull_total_phys: 0,
            ull_avail_phys: 0,
            ull_total_page_file: 0,
            ull_avail_page_file: 0,
            ull_total_virtual: 0,
            ull_avail_virtual: 0,
            ull_avail_extended_virtual: 0,
        };
        unsafe {
            if GlobalMemoryStatusEx(&mut status) != 0 {
                m.ram_used_percent = status.dw_memory_load as f32;
                m.ram_total_gb = status.ull_total_phys as f32 / (1024.0 * 1024.0 * 1024.0);
            }
        }
    }

    m
}
