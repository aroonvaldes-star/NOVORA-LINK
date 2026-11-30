# ExInOutputGeneration

> 47 nodes · cohesion 0.09

## Key Concepts

- **ExInOutputGeneration** (22 connections) — `src/WINDOWS/ExInEngine/ExInOutputGeneration.cs`
- **ExInInputMode** (20 connections) — `src/WINDOWS/ExInEngine/ExInInputMode.cs`
- **INLInputOutput** (19 connections) — `src/WINDOWS/Contracts/Input/NLInputOutput.cs`
- **INLInputOutput.SendAsync()** (16 connections) — `src/WINDOWS/Contracts/Input/NLInputOutput.cs`
- **ExInOutputRouter** (14 connections) — `src/WINDOWS/ExInEngine/ExInOutput.cs`
- **INLInputOutput.DestroyAsync()** (13 connections) — `src/WINDOWS/Contracts/Input/NLInputOutput.cs`
- **ExInManager.ReportOutputIssueVE()** (12 connections) — `src/WINDOWS/ExInEngine/ExInManager.cs`
- **ExInCoreEngine.AttachOutputAsync()** (11 connections) — `src/WINDOWS/ExInEngine/ExInCoreEngine.cs`
- **ExInManager.SetModeVEAsync()** (11 connections) — `src/WINDOWS/ExInEngine/ExInManager.cs`
- **ExInManager.SetSlotModeVEAsync()** (11 connections) — `src/WINDOWS/ExInEngine/ExInManager.cs`
- **ExInOutputGeneration.DetachAsync()** (10 connections) — `src/WINDOWS/ExInEngine/ExInOutputGeneration.cs`
- **ExInOutputGeneration.SetModeAsync()** (10 connections) — `src/WINDOWS/ExInEngine/ExInOutputGeneration.cs`
- **ExInOutputGeneration.SynchronizeAsync()** (10 connections) — `src/WINDOWS/ExInEngine/ExInOutputGeneration.cs`
- **ExInManager.BindOutputAsync()** (9 connections) — `src/WINDOWS/ExInEngine/ExInManager.cs`
- **ExInModeResult** (9 connections) — `src/WINDOWS/ExInEngine/ExInModeResult.cs`
- **ExInManager.SetModeAsync()** (8 connections) — `src/WINDOWS/ExInEngine/ExInManager.cs`
- **ExInManager.UnbindOutputAsync()** (8 connections) — `src/WINDOWS/ExInEngine/ExInManager.cs`
- **ExInOutputGeneration.CreateAsync()** (8 connections) — `src/WINDOWS/ExInEngine/ExInOutputGeneration.cs`
- **ExInSlot** (7 connections)
- **ExInManager.RollbackModeVEAsync()** (7 connections) — `src/WINDOWS/ExInEngine/ExInManager.cs`
- **ExInOutputGeneration.DisposeAsync()** (7 connections) — `src/WINDOWS/ExInEngine/ExInOutputGeneration.cs`
- **ExInOutputRouter.RequireTargetVE()** (6 connections) — `src/WINDOWS/ExInEngine/ExInOutput.cs`
- **ExInOutputGeneration.ToContractVE()** (6 connections) — `src/WINDOWS/ExInEngine/ExInOutputGeneration.cs`
- **ExInManager.DestroyOutputDevicesAsync()** (5 connections) — `src/WINDOWS/ExInEngine/ExInManager.cs`
- **ExInOutputRouter.DestroyAsync()** (5 connections) — `src/WINDOWS/ExInEngine/ExInOutput.cs`
- *... and 22 more nodes in this community*

## Relationships

- [Task](Task.md) (45 shared connections)
- [ExInManager](ExInManager.md) (21 shared connections)
- [ExInState](ExInState.md) (12 shared connections)
- [NLServiceADB](NLServiceADB.md) (11 shared connections)
- [VEControlManager](VEControlManager.md) (7 shared connections)
- [ExInCoreEngine](ExInCoreEngine.md) (5 shared connections)
- [NOVORA.ExInEngine](NOVORA.ExInEngine.md) (5 shared connections)
- [ExInManager.OpenDeviceCoreVE](ExInManager.OpenDeviceCoreVE.md) (3 shared connections)
- [NLControlReply](NLControlReply.md) (2 shared connections)
- [MainWindow.InitializeExInVE](MainWindow.InitializeExInVE.md) (2 shared connections)
- [MainWindow](MainWindow.md) (2 shared connections)
- [Action](Action.md) (2 shared connections)

## Source Files

- `src/WINDOWS/Contracts/Input/NLInputOutput.cs`
- `src/WINDOWS/ExInEngine/ExInCoreEngine.cs`
- `src/WINDOWS/ExInEngine/ExInInputMode.cs`
- `src/WINDOWS/ExInEngine/ExInManager.cs`
- `src/WINDOWS/ExInEngine/ExInModeResult.cs`
- `src/WINDOWS/ExInEngine/ExInOutput.cs`
- `src/WINDOWS/ExInEngine/ExInOutputGeneration.cs`
- `src/WINDOWS/ExInEngine/ExInStatus.cs`
- `tests/NOVORA.ExInSession.Tests/BoundaryFixtures.cs`

## Audit Trail

- EXTRACTED: 174 (78%)
- INFERRED: 49 (22%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*