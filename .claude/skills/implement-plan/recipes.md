# Recipes and gotchas

Environment traps that cost recent slices from 5 to 25 turns each, and the fix for each one. Check
here before debugging shell, encoding, test-harness or smoke-run trouble. Add a line when a trap
costs you more than a couple of turns. Keep each entry to the trap and the fix.

## Tests

- **Run the full suite: `dotnet test Hedron.sln`.** It takes about 30 s including the build. Use `--filter` while iterating,
  but never as the check before a commit. A filtered run once hid a cross-project break (a
  `Hedron.Web` profile test) for 157 turns.
- **Admin `spawn` places only mobs.** It puts a spawned mob in your room. A spawned item is created
  unplaced, so `look` won't show it (`Core/Modules/Admin/Commands/SpawnCommand.cs`). A test that
  needs an item on the floor or in an inventory must place it itself.
- **Capture before you assert.** Before writing assertions on player-visible output (`consider`
  wording, capitalisation, refusal kinds, fact order), run the flow once and copy the real
  observation line. Assertions guessed from memory were each wrong on first run.

## Config and smoke runs

- **`HEDRON_`-prefixed environment variables override `appsettings*.json`** in both `Server` and
  `Hedron.Web` (`AddEnvironmentVariables("HEDRON_")`). The key form is `HEDRON_<Section>__<Key>`,
  for example `HEDRON_World__ContentDirectory`. A bare `Server__Port` is not read. If a preview or
  smoke boots the wrong world or database, run `env | grep ^HEDRON_` before anything else; a
  leftover variable is the usual cause.
- **Telnet walks use the committed driver**,
  [`HedronTelnet.psm1`](../write-world-prose/apply/HedronTelnet.psm1). Read its
  [README](../write-world-prose/apply/README.md) first. `Invoke-HedronCommand` requires
  `-Expect <regex>`. Don't write a throwaway socket client.

## Shell (Windows PowerShell 5.1 and Git Bash)

- **Read the exit code of the check itself.** Piping a guard or test through `head` or
  `Select-Object -First` reports the pipe's status, not the check's. That has produced a false
  "clean". Run the check unpiped, or capture `$LASTEXITCODE` / `$?` straight after it.
- **Multi-line messages go through a file.** Use `git commit -F <file>` and
  `gh pr create --body-file <file>`. Inline here-strings and heredocs inside PowerShell break on
  quoting.
- **Don't write files with PowerShell 5.1 `Set-Content` / `Out-File`.** They write ANSI or a BOM.
  Use the Edit or Write tools.

## Editing files

- **Working-tree files are CRLF** (`* text=auto` on a Windows checkout). The Edit tool preserves
  line endings, so prefer it for exact replacements. A scripted bulk edit must keep them: in Python,
  `open(p, encoding='utf-8', newline='')`. Then check `git diff` shows only the lines you meant to
  change. Python heredoc patching cost one slice more than 25 turns and added BOMs to 4 files.
- **In a worktree, build every path from the worktree root.** A path built from the main checkout
  silently writes there. Check `git status` in both trees after any scripted write.

## Git and PRs

- **`gh pr create` says "you must first push" after a successful push:** check `git remote -v` for a
  second remote with the same URL as `origin`. `gh` looks for the branch on a remote named `upstream`
  first and stops when it isn't there. Remove the duplicate with `git remote remove upstream`; if it
  is a real fork parent, keep it and pass `--head <branch>`.
