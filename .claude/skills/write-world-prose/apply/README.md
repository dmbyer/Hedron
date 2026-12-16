# Apply driver: prose to the world through the builder verbs

Three scripts. They run on Windows PowerShell 5.1 or pwsh 7, using the standard library only.

| File | What it is |
|---|---|
| [`HedronTelnet.psm1`](HedronTelnet.psm1) | **The shared telnet session module for any agent walk** against a local Server: connect (loopback guard), log in or register, select or create a character, send a line and wait for an expected reply, parse the room view, strip ANSI, keep a redacted transcript. Use it for scripted walks too, such as a content drop's D27 smoke walk, instead of writing another throwaway client. |
| [`apply.ps1`](apply.ps1) | Applies an approved `apply.json` ([schema](../draft-format.md#applyjson)) through `teleport` + `set`, `areaset`, `setmob` and `setitem`, and checks each room with `look`. |
| [`FieldGuard.ps1`](FieldGuard.ps1) | Proves that nothing changed except top-level `name`, `description` and `keywords` in existing world-data files. |

Scripted **builder verbs** are real tooling under drop rule D19: each verb updates the template and
the live instances (INV-21), writes the YAML through the content writers, and is audited
(`*PropertySetByAdminEvent` → `AdminAuditHandler`). What D19 rules out is hand-written YAML.

## The admin account: local-dev only

The driver logs in through the normal login flow as the character **`Admin`**. `Admin` is
privileged because `Server/appsettings.json` ships `Admin:PrivilegedNames: ["admin"]`.

- Credentials come **only** from the environment:

  ```powershell
  $env:HEDRON_PROSE_ADMIN_USER = 'prose_admin'
  $env:HEDRON_PROSE_ADMIN_PASSWORD = '<a throwaway local password>'
  ```

- The account lives in your gitignored `data/hedron.db`. **Never reuse a real password**: telnet is
  cleartext.
- The first run registers the account and creates `Admin`; later runs authenticate and select it.
- Character names are global. If another local account already owns `Admin`, the driver stops and
  tells you to point the variables at that account.
- The password is never printed, and never written to `result.json`, the transcript or the
  `-DryRun` stream. The transcript shows `********`.
- The driver refuses a non-loopback `-HostName` unless you pass `-AllowRemote`, because `Admin` is
  privileged on any host that ships that config.

## Procedure

1. **Only the Server host may run.** Stop `Hedron.Web` if it's running: its catalog is a second
   writer of the same YAML. The driver refuses to start while port `5050` (`-WebPort`) is
   listening.
2. **Start the Server from the checkout you are re-theming.** The Server resolves `content/world`
   next to its own binaries, so a host started from another checkout or worktree writes there
   instead.

   ```powershell
   dotnet run --project Server
   ```

3. **Dry run**, and read the command stream:

   ```powershell
   .\.claude\skills\write-world-prose\apply\apply.ps1 -Plan data\prose-drafts\<area>-<stamp>.apply.json -DryRun
   ```

4. **Apply:**

   ```powershell
   .\.claude\skills\write-world-prose\apply\apply.ps1 -Plan data\prose-drafts\<area>-<stamp>.apply.json
   ```

   It must exit 0. Exit 1 means a row or a room check failed (see the report); exit 2 means a usage
   or preflight refusal.
5. **Stop the Server host.**
6. **Field guard:**

   ```powershell
   .\.claude\skills\write-world-prose\apply\FieldGuard.ps1
   ```

7. Run `dotnet test Hedron.sln`, then boot the Server once more to confirm a clean load. Check
   `git status` in this checkout: the changes must be here, not in another tree.

## Result report

`apply.ps1` writes two files next to the plan:

- `<plan>.result.json`: `ok`, `error`, one `rows[]` entry per plan row (`kind`, `id`, `field`, `ok`,
  and the server's `reply`), and one `looks[]` entry per room (`nameOk`, `descriptionOk`, and the
  name and description as shown). A row counts as `ok` only when the verb's own confirmation
  (`… set to …`) came back.
- `<plan>.transcript.txt`: the session, with the password redacted. Attach it to the PR as the
  apply record.

## Sending rules

- Values are sent **unquoted** on one line: the verbs take the rest of the line verbatim
  (`CommandArgumentKind.RestOfLine`, pinned by `CommandArgumentParserTests`). A wrapping quote
  would be stored literally.
- The driver rejects a value containing a line break, or with leading or trailing whitespace,
  which the server would trim.
- `keywords` is space-separated and replaces the whole list.
- Each room needs one `teleport`, so its rows are grouped.

## Field guard: what "unchanged" means

The guard compares each changed world-data file against `HEAD` (or `-Base`). It removes the
top-level `name`, `description` and `keywords` entries with their whole value block, so it
covers keyword list items and long descriptions that wrap onto continuation lines. Everything
left must match byte for byte. That is stricter than a parsed deep-equal: ids, exits, spawn rules,
stats and even the formatting are pinned. It fails if a world-data file was added, deleted or
renamed, or if any other `.yaml` under `content/world` changed. Markdown (`README.md`, `style/`)
is listed but allowed.

## Walking the game with the module

```powershell
Import-Module .\.claude\skills\write-world-prose\apply\HedronTelnet.psm1
$s = Connect-HedronSession
$s = Enter-HedronWorld -Session $s -UserName $env:HEDRON_PROSE_ADMIN_USER -Password $env:HEDRON_PROSE_ADMIN_PASSWORD -CharacterName Walker
(Invoke-HedronCommand -Session $s -Command 'north' -Expect '(?m)^Exits:[^\n]*').Reply
Get-HedronRoomView -Session $s
Disconnect-HedronSession -Session $s
```

A player walk uses a non-privileged character name. Only `Admin` is on the bootstrap allowlist.
