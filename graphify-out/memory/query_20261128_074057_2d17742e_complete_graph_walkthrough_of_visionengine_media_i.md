---
type: "query"
date: "2026-11-28T07:40:57.061790+00:00"
question: "Complete graph walkthrough of VisionEngine media/input, Rust LinkRelay vs NovoraRelay, ExInEngine sharing, and MVVM isolated bindings"
contributor: "graphify"
outcome: "useful"
source_nodes: ["LinuxSdlVideoRenderer", "VEVideoDecoder", "VEAudioDecoder", "VEAudioPlayer", "VERendererDevice", "NLAndroidVideoService", "NLAndroidControlAccessibilityService", "NLAndroidVpnService", "LENetworkRelay", "LinuxLinkRelay"]
---

# Q: Complete graph walkthrough of VisionEngine media/input, Rust LinkRelay vs NovoraRelay, ExInEngine sharing, and MVVM isolated bindings

## Answer

Expanded from original query via vocab: [video, decoder, audio, renderer, sdl, ffmpeg, relay, vpn, policy, qos, gamepad, hid]. 1) Rust Relays: src/LINUX/LinkRelay and src/WINDOWS/LinkEngine/NovoraRelay have 207 symbols each with identical AST degree distribution (main.rs 83, policy.rs 39, qos_tests.rs 36, PolicyState 23, telemetry.rs 21, proxy_copy.rs 16, packet_queue.rs 16), supervised on PC by LENetworkRelay and LinuxLinkRelay and paired on Android with NLAndroidVpnService. 2) VisionEngine shares wire framing (VEProtocolSession/VEProtocolWriter across ANDROID+WINDOWS) while diverging on decode/render: Windows uses P/Invoke FFmpeg + D3D11/SDL3 (VEVideoDecoder 72, VEAudioDecoder 60, VEAudioPlayer 64, VERendererDevice 72), Linux/Apple uses ffmpeg subprocess + SDL3 (LinuxFfmpegVideoDecoder 23, LinuxSdlVideoRenderer 141), Android captures in NLAndroidVideoService (39) and injects input via NLAndroidControlAccessibilityService (44). 3) ExInEngine shares 107 C# nodes across WINDOWS and LINUX around ExInCoreEngine and ExInManager (104), swapping only ExInSdl.cs vs LinuxExInSdl.cs + LinuxExInPlatform.cs. 4) Weakly connected properties like AndroidControlAuthorized have degree 1 in AST because WPF XAML reflection bindings ({Binding AndroidControlAuthorized}) are runtime string lookups rather than static C# call sites.

## Outcome

- Signal: useful

## Source Nodes

- LinuxSdlVideoRenderer
- VEVideoDecoder
- VEAudioDecoder
- VEAudioPlayer
- VERendererDevice
- NLAndroidVideoService
- NLAndroidControlAccessibilityService
- NLAndroidVpnService
- LENetworkRelay
- LinuxLinkRelay
- ExInManager
- ExInCoreEngine
- AndroidControlAuthorized