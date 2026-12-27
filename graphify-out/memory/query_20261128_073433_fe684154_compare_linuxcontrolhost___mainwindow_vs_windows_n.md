---
type: "query"
date: "2026-11-28T07:34:33.622797+00:00"
question: "Compare LinuxControlHost + MainWindow vs Windows NLUIWindowMain and trace the domain bridge to Android NLAndroidUIActivity"
contributor: "graphify"
outcome: "useful"
source_nodes: ["NLUIWindowMain", "MainWindow", "LinuxControlHost", "LinuxControlServer", "NLAndroidUIActivity", "NLAndroidServiceControl", "NLControlSnapshot", "NLControlLanPeer", "NLControlFileTransferV2"]
---

# Q: Compare LinuxControlHost + MainWindow vs Windows NLUIWindowMain and trace the domain bridge to Android NLAndroidUIActivity

## Answer

Expanded from original query via vocab: [linux, control, host, main, window, android, activity, vpn, video, lan, usb, trust]. Windows NLUIWindowMain (428 edges, 64 communities, 32 partial files) merges UI and session control in one class, whereas Linux/macOS splits UI (MainWindow, 234 edges, 29 communities, 15 partial files) from session/transport orchestration (LinuxControlHost, src/LINUX/Control/LinuxControlHost.cs:L12, 91 edges, 20 communities, single file implementing IAutoConnectTarget + IAsyncDisposable and coordinating LinuxControlServer, LinuxVisionRuntime, LinuxLinkEngine, LinuxLanLinkEngine, LinuxTrustStore, AdbBridge, AdbDeviceTracker). On Android, NLAndroidUIActivity (src/ANDROID/AndroidUI/NLAndroidUIActivity.cs:L18 + UpdateLINK.cs, 194 edges, 25 communities) delegates background session state to NLAndroidServiceControl while sharing compile-linked protocol contracts in src/WINDOWS/Control/ (NLControlSnapshot, NLControlLanPeer, NLControlProtocol, NLControlFileTransferV2) with Windows; Linux reimplements the wire protocol cleanly in LinuxControlServer without sharing C# types with Android.

## Outcome

- Signal: useful

## Source Nodes

- NLUIWindowMain
- MainWindow
- LinuxControlHost
- LinuxControlServer
- NLAndroidUIActivity
- NLAndroidServiceControl
- NLControlSnapshot
- NLControlLanPeer
- NLControlFileTransferV2