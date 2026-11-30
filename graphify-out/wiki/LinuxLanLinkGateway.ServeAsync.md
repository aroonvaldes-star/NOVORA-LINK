# LinuxLanLinkGateway.ServeAsync

> 8 nodes · cohesion 0.50

## Key Concepts

- **LinuxLanLinkGateway.ServeAsync()** (12 connections) — `src/LINUX/Control/LinuxLanLinkGateway.cs`
- **LinuxLinkProtocol.ReadFrameAsync()** (7 connections) — `src/LINUX/Control/LinuxLinkProtocol.cs`
- **LinuxLinkProtocol.WriteFrameAsync()** (7 connections) — `src/LINUX/Control/LinuxLinkProtocol.cs`
- **LinkChecks.OpenDataSessionAsync()** (7 connections) — `src/LINUX/tests/LinkChecks.cs`
- **LinuxLinkProtocol** (6 connections) — `src/LINUX/Control/LinuxLinkProtocol.cs`
- **LinuxLinkProtocol.IsToken()** (6 connections) — `src/LINUX/Control/LinuxLinkProtocol.cs`
- **LinuxLinkProtocol.CreateDataAuthentication()** (4 connections) — `src/LINUX/Control/LinuxLinkProtocol.cs`
- **LinuxLinkProtocol.IsDataAuthenticationAck()** (2 connections) — `src/LINUX/Control/LinuxLinkProtocol.cs`

## Relationships

- [Task](Task.md) (6 shared connections)
- [IPAddress](IPAddress.md) (3 shared connections)
- [Stream](Stream.md) (3 shared connections)
- [LinuxLinkEngine](LinuxLinkEngine.md) (3 shared connections)
- [LinuxLinkRelay](LinuxLinkRelay.md) (3 shared connections)
- [system_text_json](system_text_json.md) (2 shared connections)
- [LETransportManager](LETransportManager.md) (2 shared connections)
- [Action](Action.md) (1 shared connections)

## Source Files

- `src/LINUX/Control/LinuxLanLinkGateway.cs`
- `src/LINUX/Control/LinuxLinkProtocol.cs`
- `src/LINUX/tests/LinkChecks.cs`

## Audit Trail

- EXTRACTED: 37 (100%)
- INFERRED: 0 (0%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*