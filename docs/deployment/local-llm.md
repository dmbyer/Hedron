# Using a local LLM (optional)

> Nothing in Hedron needs an LLM: the game, the tests, CI and the scripted playtest bots all run without one. This page is for contributors who want to run the repo's **agent tooling** on a model on their own machine instead of a paid subscription. It is a setup guide, not a supported configuration.
>
> Checked on 2026-12-31 on Windows with a 24 GB NVIDIA GPU, Ollama 0.40.26 and Claude Code 2.1.358. Other runtimes and platforms are untested.

## What works today

| Use | Local model? |
|---|---|
| Claude Code on this repo: finding things, explaining code, small edits | Yes, [below](#claude-code-on-a-local-model) |
| An agent playing the game over telnet | Yes, [below](#an-agent-playing-over-telnet) |
| Planning, architecture, multi-file changes | Possible, but expect weaker results; prefer a frontier model |
| The pre-merge review gates | No. They are [pinned to Opus](../../.claude/README.md#subagents-agents) on purpose. The mapping below makes them run on the local model instead, so an approval from such a session does not count: rerun them on Opus |
| LLM playtest personas, a playtest MCP server | Not built; [paused on the roadmap](../roadmap/plan.md) |
| NPC dialogue from an LLM | Not built, and no plan exists. No code calls an LLM, so there is no setting for one |

## Set up a model

The examples use [Ollama](https://ollama.com). Any server works if it offers the API your tool speaks: Claude Code needs the **Anthropic Messages** format (`/v1/messages`), and an OpenAI-only server needs a translating proxy in front of it.

Pick a model that supports tool calling and fits **entirely** in GPU memory with its context. Spilling into system RAM makes it many times slower; `ollama ps` should say `100% GPU`.

| GPU memory | Model tried | Result |
|---|---|---|
| 24 GB | `qwen3.8:27b` | About 65 tokens/s; well-formed tool calls; recovers from refused commands |
| 12–16 GB | `gemma4:12b` | About 108 tokens/s on the same 24 GB card, using about 11 GB in total at 32K context; weaker at recovering from mistakes |

Claude Code needs a long context, so make a 64K variant (it shares the original's weights on disk). Save this as `Modelfile`, outside the repo:

```text
FROM qwen3.8:27b
PARAMETER num_ctx 65536
```

```bash
ollama pull qwen3.8:27b
ollama create qwen3.8-64k -f Modelfile
```

At 64K the 27B model fills a 24 GB card. If it does not fit, set `OLLAMA_FLASH_ATTENTION=1` and `OLLAMA_KV_CACHE_TYPE=q8_0` for the Ollama server and restart it; the results above used both.

**Keep the server on loopback.** Ollama has no password, so do not set `OLLAMA_HOST` to `0.0.0.0`.

## Claude Code on a local model

Set the variables in one terminal only. Do not put them in the committed `.claude/settings.json`: that would redirect every contributor.

PowerShell:

```powershell
$env:ANTHROPIC_BASE_URL = 'http://127.0.0.1:11434'
$env:ANTHROPIC_AUTH_TOKEN = 'ollama'
$env:ANTHROPIC_API_KEY = ''
$env:ANTHROPIC_DEFAULT_OPUS_MODEL = 'qwen3.8-64k'
$env:ANTHROPIC_DEFAULT_SONNET_MODEL = 'qwen3.8-64k'
$env:ANTHROPIC_DEFAULT_HAIKU_MODEL = 'qwen3.8-64k'
$env:CLAUDE_CODE_MAX_CONTEXT_TOKENS = '65536'
claude --model qwen3.8-64k
```

Bash:

```bash
export ANTHROPIC_BASE_URL=http://127.0.0.1:11434 ANTHROPIC_AUTH_TOKEN=ollama ANTHROPIC_API_KEY=
export ANTHROPIC_DEFAULT_OPUS_MODEL=qwen3.8-64k ANTHROPIC_DEFAULT_SONNET_MODEL=qwen3.8-64k ANTHROPIC_DEFAULT_HAIKU_MODEL=qwen3.8-64k
export CLAUDE_CODE_MAX_CONTEXT_TOKENS=65536
claude --model qwen3.8-64k
```

Close the terminal to go back to your normal account.

Two settings are easy to miss:

- **`ANTHROPIC_DEFAULT_*_MODEL`**: this repo's subagents ask for `opus` or `sonnet` by name. Without the mapping they fail with a 404 for a model the local server does not have. An old Claude Code ignores the mapping (1.0.81 does), so run `claude update` if you still see the 404.
- **`CLAUDE_CODE_MAX_CONTEXT_TOKENS`**: set it to the model's `num_ctx`. Claude Code otherwise assumes a far larger window for a model it does not know, so it never compacts in time and the server drops the start of the conversation.

## An agent playing over telnet

Start a throwaway server on its own port, so the agent never touches your saved characters. The world is still the committed one: play as an ordinary character, never `Admin`, whose builder verbs write to `content/world/`.

PowerShell:

```powershell
$env:HEDRON_Paths__DataDirectory = "$env:TEMP\hedron-bot-data"
$env:HEDRON_Persistence__DatabasePath = "$env:TEMP\hedron-bot-data\hedron.db"
$env:HEDRON_Server__Port = '4100'
$env:HEDRON_Server__BindAddress = '127.0.0.1'
dotnet run --project Server
```

Bash:

```bash
HEDRON_Paths__DataDirectory=/tmp/hedron-bot-data HEDRON_Persistence__DatabasePath=/tmp/hedron-bot-data/hedron.db \
  HEDRON_Server__Port=4100 HEDRON_Server__BindAddress=127.0.0.1 dotnet run --project Server
```

The database path is set as well because a machine-wide `HEDRON_Persistence__DatabasePath` would otherwise win and open your real database. In PowerShell the variables last until you close the terminal.

Then drive it with the [shipped telnet module](../../.claude/skills/write-world-prose/apply/README.md#walking-the-game-with-the-module) (PowerShell 5.1 or 7). Pass `-Port 4100` to `Connect-HedronSession`, and always pass `-CharacterName` to `Enter-HedronWorld`, which defaults to `Admin`. The loop is: read the room, ask the model for **one** command, send it, feed back the reply.

What helped in trial runs:

- **Ask for the command as a tool call**, not free text. Neither model missed a call in 25 turns.
- **Turn off the model's reasoning** (`"think": false` in Ollama's API). Decisions then took about a second.
- **Raise the context** (`num_ctx`) and trim old turns. When it overflows, the bot silently forgets the start.
- **Say "do not repeat a refused command"** in the prompt. The smaller model still did.
- **The live server does not wait.** Combat rounds continue while the model thinks. The [scripted playtest harness](../features/playtest/playtest-run.md) steps time instead, but it has no LLM driver.

Treat what a bot reports as a lead to check, not a finding. Both models mislabelled a room with no exits when asked to classify it.
