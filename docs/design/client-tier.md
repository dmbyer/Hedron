# Client Tier — Blazor vs. React + SignalR

> **Status: the editor is decided — it stays on Blazor Server (2026-12-22). The player client is
> still open.** This is a cross-cutting forward design model in the sense of
> [`09-documentation.md`](../architecture/09-documentation.md). The *current* web tier's as-built design is
> [`../architecture/08-blazor.md`](../architecture/08-blazor.md).
>
> The question was analyzed adversarially on 2026-08-05 (positions argued separately, then refereed
> against the code). The [evidence](#evidence-base) is that snapshot, verified at `40e3ff9`; the
> repairs it asked for have since shipped, so read it as history, not as the current tree.

---

## The question

The Blazor Server authoring editor ([`Hedron.Web/`](../../Hedron.Web/)) was clunky for content creation.
That prompted a larger one: the [three-suite end-state](../architecture/08-blazor.md#the-three-suite-end-state-forward-design)
puts the eventual **player client** on this same Blazor host. Should the project move to a React SPA over
SignalR, for the client and for the editor that would otherwise be a second stack?

## The decision

**The authoring editor stays on Blazor Server.** The maintainer's call, 2026-12-22, after the content
baseline was authored through it:

- The editor is fine for what it does. Its remaining friction looks like design problems more than
  stack problems.
- Something critical that Blazor serves badly, such as a more visually focused editor, may be built in
  React and mounted in a Blazor page through JS interop (a [scoped island](#react-islands)).
- The editor's rewrite is revisited when the later client-side interfaces are built.

**The player client is not decided by this.** The 2026-08 analysis leaned React for it, because a Blazor
circuit is a server-side render tree per connection and a MUD client is an append-only stream with
client-owned scrollback. That lean stays on record and is weighed when the client is framed (Phase 7).
The single game loop it waited on has shipped; a web client posts its world
work to it ([threading model](../architecture/04-pitfalls.md#threading-model--cross-thread-state), `INV-31`).

**The gate closed without its measurement.** A one-page bakeoff (`MobEditor` ported to React) had been
scheduled for the Phase 5 → 6 boundary; it was not run. The maintainer also waived their own
authoring-friction note, the last open precondition. The drops' friction logs are in the
[B1](../roadmap/completed/phase-5-content-drop-b1.md),
[B2](../roadmap/completed/phase-5-content-drop-b2.md) and
[B3](../roadmap/completed/phase-5-content-drop-b3.md) records.

## React islands

An island is an exception for one feature, not a second stack (`INV-19`).

- It is justified by something critical that the Blazor page cannot reasonably do, not by preference.
- The first one brings its own costs, and its implementation plan carries them: a front-end toolchain
  in the build and CI, a front-end skill (`INV-20`) and a test tier for the island
  ([`07-testing.md`](../architecture/07-testing.md), `INV-25`).
- Authoring logic stays in `Core/` systems. The island is a thin surface, like a component (`INV-8`).
  Whether it talks to them through JS interop or the
  [authoring API](../architecture/08-blazor.md#the-authoring-http-surface-api) is that plan's choice.

## What the decision leaves in place

- **Both no-regret slices stay:** the catalog index cache and editor repairs
  ([`authoring-editor-repair`](../roadmap/completed/authoring-editor-repair.md)), and the logic
  extraction plus JSON surface ([`authoring-api-surface`](../roadmap/completed/authoring-api-surface.md)).
- **The JSON surface has lost the consumer it was built for** (the bakeoff page). It stays, tested and
  drift-gated; widening it needs a consumer of its own ([backlog](../roadmap/backlog.md)).
- **Blazor's own remedies** (`EditForm` and data annotations, `@key`, `Virtualize`, debounce) are
  adopted when a slice touches a page that wants them.

## Evidence base

Findings both analyses reached independently, verified at referee:

| Finding | Evidence | Bearing |
|---|---|---|
| The dominant latency source is an uncached catalog, not the framework | [`ContentDefinitionCatalog.cs:91`](../../Core/Modules/Authoring/Systems/ContentDefinitionCatalog.cs) — `List(kind)` scans + deserializes every file per call, plus a second full room scan via `BuildRoomAreaMap()`; called from inside a render loop at [`Browser.razor:163`](../../Hedron.Web/Components/Pages/Browser.razor) | An HTTP layer in front of this is **slower**, not faster. Fix it either way. |
| Blazor's own remedies were never reached for | `@key`, `Virtualize`, debounce, `EditForm`/`DataAnnotationsValidator`, `IJSRuntime`: **0 usages each** across 4,790 LOC / 17 touching slices | The framework was not tried before being blamed — but the *reason* it wasn't is itself signal (see [agent fluency](#agent-fluency)). |
| Logic has leaked into components | [`AreaGridEditor.razor:400`](../../Hedron.Web/Components/Pages/AreaGridEditor.razor) does direction math and picks a write policy; [`Standards.razor:383`](../../Hedron.Web/Components/Pages/Standards.razor) constructs a `PowerBudgetSystem` inside a render loop; [`MobEditor.razor:409`](../../Hedron.Web/Components/Pages/MobEditor.razor) does read-modify-write tuple surgery on `CurrencyLoot` | `INV-8` violations. Combined with presentation skip-tier ([`07-testing.md`](../architecture/07-testing.md)), they are **unverifiable** — a genuine hole. |
| A data-loss defect, in all four editors | [`MobEditor.razor:433`](../../Hedron.Web/Components/Pages/MobEditor.razor), [`ItemEditor.razor:336`](../../Hedron.Web/Components/Pages/ItemEditor.razor), [`AreaEditor.razor:176`](../../Hedron.Web/Components/Pages/AreaEditor.razor), [`RoomEditor.razor:127`](../../Hedron.Web/Components/Pages/RoomEditor.razor) — changing the blueprint id rebuilds the template from defaults, silently discarding every other field | Framework-independent. Ports to React verbatim if not fixed. |
| "Apply to live" cannot reach the running game | [`Apply.razor:15-19`](../../Hedron.Web/Components/Pages/Apply.razor) states it: the reload runs in the authoring host's own preview world | The zero-DTO shortcut already cost the editor its headline feature. Fixing it needs a **transport**, not React. |
| The SignalR seam is thinner than claimed | [`IOutputFormatter.cs:18`](../../Core/Output/IOutputFormatter.cs) returns `string`; `ISession.SendLineAsync` takes `string` | `TransportKey` buys another *text* transport, not a structured client protocol. Correction applied to [`08-blazor.md`](../architecture/08-blazor.md). |
| `LoginFlow` is close to transport-ready | [`LoginFlow.cs:287`](../../Server/Sessions/LoginFlow.cs) is the sole `StreamReader` touch | An `ILineReader` extraction (~20 LOC) unlocks the whole login state machine for any transport. |

**Rejected on the evidence:** *xterm.js as the web-client target.* Hedron's output framework is a set
of **typed message records** rendered per transport ([`TelnetOutputFormatter.cs`](../../Core/Output/TelnetOutputFormatter.cs)
pattern-matches message type and emits ANSI). Piping that through a terminal emulator serializes
structure away and asks the client to re-parse it. The correct target is a structured formatter
emitting JSON message DTOs to a component-rendered client.

**Rejected on the evidence:** *`@rendermode InteractiveAuto` / WebAssembly as a Blazor escape hatch.*
WASM runs in the browser and cannot inject `IContentDefinitionCatalog`; it would require exactly the
HTTP layer it is meant to avoid. The in-process DI design and client-side render modes are mutually
exclusive. `InteractiveServer` is the only correct Blazor mode for this host.

## Related

- [`../architecture/08-blazor.md`](../architecture/08-blazor.md) — the current web tier as built; the three-suite end-state.
- [`../architecture/checklist.md`](../architecture/checklist.md) — `INV-8`, `INV-19`, `INV-20`, `INV-25`, `INV-31`.
- [`../architecture/07-testing.md`](../architecture/07-testing.md) — why Blazor components are presentation skip-tier.
- [`../roadmap/plan.md`](../roadmap/plan.md) — the phase plan.
- [`../roadmap/backlog.md`](../roadmap/backlog.md) — Web / SignalR dual client; REST / public content API; full-featured content editor; world-state threading model.
