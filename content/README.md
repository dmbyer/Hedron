# `content/` — the game world and its companions

Hedron is one game. This folder holds its committed content:

| Path | Purpose |
|---|---|
| [`world/`](world/) | **The game world**: what a plain `dotnet run --project Server` boots, and what acceptance tests, CI goldens, playtest automation and the editor run on. Lore and setting are allowed. Its sim scenarios, playtest scenarios, balance standards and band targets live beside it. |
| [`help/`](help/) | General how-to-play `help <topic>` articles (one `<id>.yaml` per topic), shipped with the binaries. `world/help/` layers world and lore topics over them. Bodies stay qualitative about tunables (no numbers). See [help topics](../docs/features/help/help-topics.md). |
| [`profiles/`](profiles/) | Example profiles for the headless `generate` run mode. |

Runtime state (the database, run reports) lives under `data/`, which is gitignored. The full policy is in [content ownership](../docs/features/world/world-content.md#content-ownership--one-game-world).
