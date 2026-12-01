# grim-space — Agent Guide

## IMPORTANT
This file is manually edited!

## README changes

The root `README.md` is for the generic simulation kernel and major architecture only. Do not add gameplay-feature documentation, routine implementation notes, or feature-by-feature updates there. Change it only when the user explicitly asks, or when a code change materially changes the kernel or major architecture documented there and the relevant existing section needs updating. Do not create README sections for individual features.

## What this is

**grim-space** is a 3D roguelike space game with **tactical RPG (TRPG)** combat — turn-based squad fights on grid-like battle spaces, wrapped in a procedural run structure (rooms/sectors, permadeath or run-based progression, meta unlocks TBD).

The near-term goal is **gameplay systems in code**, not polish. Use primitive/placeholder visuals (colored meshes, CSG, debug draws, UI labels) and skip bespoke art and sound until core loops are fun.

## Tech stack

| Layer | Choice |
|-------|--------|
| Engine | Godot **4.7.1** (Forward Plus renderer) |
| Language | **C#** (`net10.0`, `Godot.NET.Sdk/4.7.1`) |
| Physics | Jolt (3D) |
| Dev OS | macOS primary; Linux secondary |
| Editor | Godot .NET build (`godot-mono`); Cursor/VS Code + C# extension for scripting |

### Prerequisites (local machine)

- `dotnet` SDK 10+
- `godot-mono` (not the standard Godot build — C# requires the .NET edition)
- Open this repo root in Cursor; Godot generates `grim-space.sln` / `grim-space.csproj`

### Build & run

1. Open repo root in Godot (`project.godot` lives at top level).
2. After changing exported properties, signals, or tool scripts: **Build** (top-right) or `dotnet build`.
3. Set **Project → Project Settings → Application → Run → Main Scene** once `main.tscn` exists.

## Game design pillars (for implementation decisions)

1. **Roguelike run** — procedural sectors/rooms, escalating difficulty, run-scoped resources.
2. **TRPG combat** — turn order, action points or move+action economy, positioning matters, LoS/cover TBD.
3. **Space setting** — ships, stations, sectors, vacuum/terrain as mechanics (not just theme).
4. **Code-first prototyping** — if a system can be proven with primitives and logs, do that before assets.

Defer until later: final art, animation, VFX, music, SFX, narrative writing, balancing pass.

## Architecture and agent instructions

[`README.md`](README.md#game-architecture-and-boundaries) is the source of truth for system ownership, state authority, dependency direction, and cross-layer flow. Its [generic simulation kernel](README.md#generic-simulation-kernel) section defines the action, effect, simulation, execution-agent, timeline, and listener contracts.

Before changing code:

1. Identify the system that owns the state and invariant being changed.
2. Trace the existing read and write paths through that owner's public boundary.
3. Extend that owner instead of creating parallel state, services, registries, or rule implementations.
4. Keep generic code domain-agnostic and Godot-free; specialize in the consuming system.
5. Keep presentation derived from authoritative world, runtime, simulation, and timeline state. UI-local state must not become gameplay truth.
6. If you write an entire class just to put one function in it, or a one line function that all it does is a passthrough to another one line function, you will be shot and killed! 

If the requested change conflicts with an established boundary, stop and explain the conflict before implementing it. Do not preserve a leak merely because nearby code already does it, and do not use an architectural issue as permission to refactor unrelated code.

TODO comments identify known rework or boundary debt. When touching a file or flow with a TODO, either address it within scope or call it out to the user; do not silently build new dependencies on top of it.

### Tests
- Tests must not test GODOT framework, this has caused previous segmentation faults in project. We assume GODOT works properly. We should test our c# code or use fixtures.
- Run tests with `dotnet test grim-space.Tests/grim-space.Tests.csproj`; in Cursor, use host filesystem access because the .NET test runner requires named-pipe IPC.
- See README for test instructions

## Coding conventions

### Godot + C#

- Scripts: `public partial class Foo : Node` (or appropriate base); **class name must match `.cs` filename**.
- Godot API is **PascalCase** in C# (`GetNode`, `Position`, `GD.Print`).
- Stringly calls to engine APIs use **snake_case** names: `CallDeferred(MethodName.AddChild)` or `PropertyName` constants — not C# PascalCase strings.
- Prefer **composition** (scene tree of small nodes) over deep inheritance.
- Rebuild after adding `[Export]` fields or new signals so the editor sees them.

### Percent stacking (provisional)

When stacking percent modifiers on the same stat:

- **Growth / bonuses** (more damage, scrap, credits, XP, etc.): **additive** — sum the percents, then apply once against the base (`100 + a + b`).
- **Reductions / less-of** (less heat gain, less damage taken, etc.): **multiplicative** — apply each retain factor in turn so values diminish but do not bottom out at zero from stacking (`×0.8 ×0.8…`). A single source must stay strictly under 100% reduction.

Reactive Shields already follows the reduction rule; Pod Racer heat gain does too. Prefer this over inventing one-off stacking math.

### Placeholder assets

assets are mostly for debugging purposes waiting for real artist if game turns out to be any good

## References

- [Godot 4 C# basics](https://docs.godotengine.org/en/stable/tutorials/scripting/c_sharp/c_sharp_basics.html)
- [Godot 4 C# API differences from GDScript](https://docs.godotengine.org/en/stable/tutorials/scripting/c_sharp/c_sharp_differences.html)

## Developer Communication
- The main developer for this project is a corporate software engineer unfamiliar with gaming development, so any gaming specific changes should be challenged, slowed down, and explained.
- Only ask for confimation if plan is complex or poorly articulated, otherwise proceed to implemenation. Constant "Proceed?" are just as bad as over implementing.
- Do not invoke brainstorming, writing-plans, or test-driven-development unless I explicitly ask (e.g. "create a plan", "use TDD", "brainstorm").
