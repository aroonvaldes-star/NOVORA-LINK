# Duration

> 23 nodes · cohesion 0.13

## Key Concepts

- **Duration** (13 connections)
- **RateLimiter** (9 connections) — `src/LINUX/LinkRelay/src/rate_limit.rs`
- **RateLimiter** (9 connections) — `src/WINDOWS/LinkEngine/Network/Native/NovoraRelay/src/rate_limit.rs`
- **.refill()** (4 connections) — `src/LINUX/LinkRelay/src/rate_limit.rs`
- **.refill()** (4 connections) — `src/WINDOWS/LinkEngine/Network/Native/NovoraRelay/src/rate_limit.rs`
- **LinkRelay/src/rate_limit.rs** (3 connections) — `src/LINUX/LinkRelay/src/rate_limit.rs`
- **.debt_wait()** (3 connections) — `src/LINUX/LinkRelay/src/rate_limit.rs`
- **.ready_in()** (3 connections) — `src/LINUX/LinkRelay/src/rate_limit.rs`
- **.reserve()** (3 connections) — `src/LINUX/LinkRelay/src/rate_limit.rs`
- **NovoraRelay/src/rate_limit.rs** (3 connections) — `src/WINDOWS/LinkEngine/Network/Native/NovoraRelay/src/rate_limit.rs`
- **.debt_wait()** (3 connections) — `src/WINDOWS/LinkEngine/Network/Native/NovoraRelay/src/rate_limit.rs`
- **.ready_in()** (3 connections) — `src/WINDOWS/LinkEngine/Network/Native/NovoraRelay/src/rate_limit.rs`
- **.reserve()** (3 connections) — `src/WINDOWS/LinkEngine/Network/Native/NovoraRelay/src/rate_limit.rs`
- **.update()** (2 connections) — `src/LINUX/LinkRelay/src/rate_limit.rs`
- **.update()** (2 connections) — `src/WINDOWS/LinkEngine/Network/Native/NovoraRelay/src/rate_limit.rs`
- **.burst()** (1 connections) — `src/LINUX/LinkRelay/src/rate_limit.rs`
- **.new()** (1 connections) — `src/LINUX/LinkRelay/src/rate_limit.rs`
- **.refund()** (1 connections) — `src/LINUX/LinkRelay/src/rate_limit.rs`
- **SCALE** (1 connections) — `src/LINUX/LinkRelay/src/rate_limit.rs`
- **.burst()** (1 connections) — `src/WINDOWS/LinkEngine/Network/Native/NovoraRelay/src/rate_limit.rs`
- **.new()** (1 connections) — `src/WINDOWS/LinkEngine/Network/Native/NovoraRelay/src/rate_limit.rs`
- **.refund()** (1 connections) — `src/WINDOWS/LinkEngine/Network/Native/NovoraRelay/src/rate_limit.rs`
- **SCALE** (1 connections) — `src/WINDOWS/LinkEngine/Network/Native/NovoraRelay/src/rate_limit.rs`

## Relationships

- [LinkRelay/src/qos_tests.rs](LinkRelay-src-qos_tests.rs.md) (2 shared connections)
- [NLUIWindowMain](NLUIWindowMain.md) (1 shared connections)
- [LinkRelay/src/flow_scheduler.rs](LinkRelay-src-flow_scheduler.rs.md) (1 shared connections)
- [LinkRelay/src/main.rs](LinkRelay-src-main.rs.md) (1 shared connections)
- [LinkRelay/src/policy.rs](LinkRelay-src-policy.rs.md) (1 shared connections)
- [LinkRelay/src/telemetry.rs](LinkRelay-src-telemetry.rs.md) (1 shared connections)
- [NovoraRelay/src/flow_scheduler.rs](NovoraRelay-src-flow_scheduler.rs.md) (1 shared connections)
- [NovoraRelay/src/main.rs](NovoraRelay-src-main.rs.md) (1 shared connections)
- [NovoraRelay/src/policy.rs](NovoraRelay-src-policy.rs.md) (1 shared connections)
- [NovoraRelay/src/telemetry.rs](NovoraRelay-src-telemetry.rs.md) (1 shared connections)

## Source Files

- `src/LINUX/LinkRelay/src/rate_limit.rs`
- `src/WINDOWS/LinkEngine/Network/Native/NovoraRelay/src/rate_limit.rs`

## Audit Trail

- EXTRACTED: 43 (100%)
- INFERRED: 0 (0%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*