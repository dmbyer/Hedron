<#
.SYNOPSIS
Applies an approved prose plan (apply.json) to the game world through the builder verbs, over a
telnet admin session to a local Hedron Server (drop rule D19: real tooling only).

.DESCRIPTION
For each room: teleport, then 'set name|description', then 'look' to confirm. For areas:
'areaset <id> name|description'. For mobs and items: 'setmob|setitem <id> name|description|keywords'.
Each verb updates the template and the live instances and writes the YAML through the content
writers. Writes <plan>.result.json and <plan>.transcript.txt beside the plan, and exits non-zero on
any failure.

Credentials come only from the environment: HEDRON_PROSE_ADMIN_USER and HEDRON_PROSE_ADMIN_PASSWORD
(a local-dev account; never reuse a real password). The password is never printed or written.

See README.md in this folder for the full procedure.

.EXAMPLE
.\apply.ps1 -Plan ..\..\..\..\data\prose-drafts\area.east_fields-20261216-1405.apply.json -DryRun
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Plan,
    [string]$HostName = 'localhost',
    [int]$Port = 4000,
    [int]$WebPort = 5050,
    [string]$CharacterName = 'Admin',
    [switch]$DryRun,
    [switch]$AllowRemote,
    [int]$TimeoutSeconds = 10
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'HedronTelnet.psm1') -Force

$verbFor = @{ room = 'set'; area = 'areaset'; mob = 'setmob'; item = 'setitem' }
$fieldsFor = @{
    room = @('name', 'description')
    area = @('name', 'description')
    mob  = @('name', 'description', 'keywords')
    item = @('name', 'description', 'keywords')
}

function Fail-Usage([string]$Message) {
    [Console]::Error.WriteLine("apply.ps1: $Message")
    exit 2
}

# ── Load and validate the plan ────────────────────────────────────────────────────────────────
if (-not (Test-Path -LiteralPath $Plan)) { Fail-Usage "Plan file not found: $Plan" }
$planPath = (Resolve-Path -LiteralPath $Plan).Path
$raw = [System.IO.File]::ReadAllText($planPath)
try { $rows = @($raw | ConvertFrom-Json) } catch { Fail-Usage "Plan is not valid JSON: $($_.Exception.Message)" }
if ($rows.Count -eq 1 -and $rows[0] -is [System.Array]) { $rows = @($rows[0]) }
if ($rows.Count -eq 0) { Fail-Usage 'Plan has no rows.' }

$problems = New-Object System.Collections.Generic.List[string]
for ($i = 0; $i -lt $rows.Count; $i++) {
    $r = $rows[$i]
    $n = $i + 1
    foreach ($p in 'kind', 'id', 'field', 'value') {
        if (-not ($r.PSObject.Properties.Name -contains $p)) { $problems.Add("row ${n}: missing '$p'"); continue }
    }
    if ($problems.Count -gt 0 -and $problems[$problems.Count - 1] -like "row ${n}:*") { continue }
    if (-not $fieldsFor.ContainsKey([string]$r.kind)) { $problems.Add("row ${n}: unknown kind '$($r.kind)'"); continue }
    if ($fieldsFor[[string]$r.kind] -notcontains [string]$r.field) { $problems.Add("row ${n}: field '$($r.field)' is not settable on a $($r.kind)") }
    if ([string]$r.id -notmatch '^[A-Za-z0-9_.\-]+$') { $problems.Add("row ${n}: id '$($r.id)' is not a blueprint id") }
    $v = [string]$r.value
    if ($v.Trim().Length -eq 0) { $problems.Add("row ${n}: empty value") }
    if ($v -match "[`r`n]") { $problems.Add("row ${n}: value contains a line break (values are single-line)") }
    if ($v -ne $v.Trim()) { $problems.Add("row ${n}: value has leading or trailing whitespace (the server trims it)") }
}
if ($problems.Count -gt 0) { Fail-Usage ("Plan rejected:`n  " + ($problems -join "`n  ")) }

# ── Build the command stream ──────────────────────────────────────────────────────────────────
# Rooms are grouped so each needs one teleport; each room ends with a 'look' check.
$steps = New-Object System.Collections.Generic.List[object]
$roomOrder = New-Object System.Collections.Generic.List[string]
foreach ($r in $rows) { if ($r.kind -eq 'room' -and -not $roomOrder.Contains([string]$r.id)) { $roomOrder.Add([string]$r.id) } }

foreach ($roomId in $roomOrder) {
    $steps.Add([pscustomobject]@{ Type = 'teleport'; Row = $null; Command = "teleport $roomId"; RoomId = $roomId
        Expect = [regex]'Teleported to entity #\d+\.' })
    $expectName = $null; $expectDesc = $null
    foreach ($r in ($rows | Where-Object { $_.kind -eq 'room' -and $_.id -eq $roomId })) {
        $steps.Add([pscustomobject]@{ Type = 'set'; Row = $r; Command = "set $($r.field) $($r.value)"; RoomId = $roomId
            Expect = [regex]("Room $([regex]::Escape([string]$r.field)) set to '[^\n]*") })
        if ($r.field -eq 'name') { $expectName = [string]$r.value } else { $expectDesc = [string]$r.value }
    }
    $steps.Add([pscustomobject]@{ Type = 'look'; Row = $null; Command = 'look'; RoomId = $roomId
        Expect = $null; ExpectName = $expectName; ExpectDescription = $expectDesc })
}
foreach ($kind in 'area', 'mob', 'item') {
    foreach ($r in ($rows | Where-Object { $_.kind -eq $kind })) {
        $f = [regex]::Escape([string]$r.field)
        $expect = switch ($kind) {
            'area' { [regex]("Area '$([regex]::Escape([string]$r.id))' $f set to [^\n]*") }
            'mob'  { [regex]("Mob $f set to '[^\n]*") }
            'item' { [regex]("Item $f set to '[^\n]*") }
        }
        $steps.Add([pscustomobject]@{ Type = 'set'; Row = $r; Command = "$($verbFor[$kind]) $($r.id) $($r.field) $($r.value)"
            RoomId = $null; Expect = $expect })
    }
}

$loopback = Test-HedronLoopback -HostName $HostName
if ($DryRun) {
    Write-Output "# connect ${HostName}:$Port ($(if ($loopback) { 'loopback' } else { 'REMOTE' }))"
    Write-Output "# login: user <HEDRON_PROSE_ADMIN_USER>, password ********, character $CharacterName"
    foreach ($s in $steps) {
        if ($s.Type -eq 'look') { Write-Output "look    # check $($s.RoomId)" } else { Write-Output $s.Command }
    }
    Write-Output "# $($rows.Count) row(s), $($roomOrder.Count) room(s), $($steps.Count) command(s)"
    exit 0
}

# ── Preflight ─────────────────────────────────────────────────────────────────────────────────
if (-not $loopback -and -not $AllowRemote) { Fail-Usage "Refusing non-loopback host '$HostName' (telnet is cleartext). Pass -AllowRemote to override." }
$user = [Environment]::GetEnvironmentVariable('HEDRON_PROSE_ADMIN_USER')
$password = [Environment]::GetEnvironmentVariable('HEDRON_PROSE_ADMIN_PASSWORD')
if ([string]::IsNullOrEmpty($user) -or [string]::IsNullOrEmpty($password)) {
    Fail-Usage 'Set HEDRON_PROSE_ADMIN_USER and HEDRON_PROSE_ADMIN_PASSWORD (a local-dev account) first.'
}
if (Test-HedronPortListening -Port $WebPort) {
    Fail-Usage "The Hedron.Web host is listening on port $WebPort. Stop it first: its catalog is a second writer of the same YAML."
}

# ── Run ───────────────────────────────────────────────────────────────────────────────────────
$results = New-Object System.Collections.Generic.List[object]
$looks = New-Object System.Collections.Generic.List[object]
$fatal = $null
$session = $null
$started = [DateTime]::UtcNow.ToString('o')
$skipRoom = $null

try {
    $session = Connect-HedronSession -HostName $HostName -Port $Port -AllowRemote:$AllowRemote
    $session = Enter-HedronWorld -Session $session -UserName $user -Password $password -CharacterName $CharacterName -AllowRemote:$AllowRemote
    $password = $null

    foreach ($s in $steps) {
        if ($null -ne $skipRoom -and $s.RoomId -eq $skipRoom) {
            if ($s.Type -eq 'set') {
                $results.Add([pscustomobject]@{ kind = $s.Row.kind; id = $s.Row.id; field = $s.Row.field; ok = $false
                    reply = "skipped: teleport to $skipRoom failed" })
            }
            continue
        }
        switch ($s.Type) {
            'teleport' {
                $r = Invoke-HedronCommand -Session $session -Command $s.Command -Expect $s.Expect -TimeoutMs ($TimeoutSeconds * 1000)
                if (-not $r.Ok) {
                    $skipRoom = $s.RoomId
                    $looks.Add([pscustomobject]@{ roomId = $s.RoomId; ok = $false; reply = "teleport failed: $($r.Reply)" })
                    if ($r.Reply -match 'not authorized') { throw "Character '$CharacterName' is not privileged. Check Admin:PrivilegedNames in Server/appsettings.json." }
                }
            }
            'set' {
                $r = Invoke-HedronCommand -Session $session -Command $s.Command -Expect $s.Expect -TimeoutMs ($TimeoutSeconds * 1000)
                $results.Add([pscustomobject]@{ kind = $s.Row.kind; id = $s.Row.id; field = $s.Row.field; ok = $r.Ok; reply = $r.Reply })
                if (-not $r.Ok -and $r.Reply -match 'not authorized') { throw "Character '$CharacterName' is not privileged. Check Admin:PrivilegedNames in Server/appsettings.json." }
            }
            'look' {
                $view = Get-HedronRoomView -Session $session
                $norm = { param($t) if ($null -eq $t) { $null } else { ($t -replace '\s+', ' ').Trim() } }
                $nameOk = ($null -eq $s.ExpectName) -or ($view.Ok -and (& $norm $view.Name) -ceq (& $norm $s.ExpectName))
                $descOk = ($null -eq $s.ExpectDescription) -or ($view.Ok -and (& $norm $view.Description) -ceq (& $norm $s.ExpectDescription))
                $looks.Add([pscustomobject]@{ roomId = $s.RoomId; ok = ($view.Ok -and $nameOk -and $descOk)
                    nameOk = $nameOk; descriptionOk = $descOk; shownName = $view.Name; shownDescription = $view.Description })
            }
        }
    }
} catch {
    $fatal = $_.Exception.Message
} finally {
    $password = $null
    if ($null -ne $session) { Disconnect-HedronSession -Session $session }
}

# Rows never reached (fatal error) are reported as not applied.
$done = @{}
foreach ($x in $results) { $done["$($x.kind)|$($x.id)|$($x.field)"] = $true }
foreach ($r in $rows) {
    if (-not $done.ContainsKey("$($r.kind)|$($r.id)|$($r.field)")) {
        $results.Add([pscustomobject]@{ kind = $r.kind; id = $r.id; field = $r.field; ok = $false; reply = 'not applied (run stopped)' })
    }
}

$allOk = ($null -eq $fatal) -and (@($results | Where-Object { -not $_.ok }).Count -eq 0) -and (@($looks | Where-Object { -not $_.ok }).Count -eq 0)
$report = [pscustomobject]@{
    plan       = $planPath
    host       = "${HostName}:$Port"
    character  = $CharacterName
    startedAt  = $started
    finishedAt = [DateTime]::UtcNow.ToString('o')
    ok         = $allOk
    error      = $fatal
    rows       = $results
    looks      = $looks
}
$base = [System.IO.Path]::ChangeExtension($planPath, $null).TrimEnd('.')
$utf8 = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText("$base.result.json", ($report | ConvertTo-Json -Depth 6), $utf8)
if ($null -ne $session) { [System.IO.File]::WriteAllLines("$base.transcript.txt", $session.Transcript, $utf8) }

$failed = @($results | Where-Object { -not $_.ok }).Count
$badLooks = @($looks | Where-Object { -not $_.ok }).Count
Write-Output "Applied $($results.Count - $failed)/$($results.Count) row(s); room checks failed: $badLooks. Report: $base.result.json"
if ($fatal) { Write-Output "Stopped: $fatal" }
if ($allOk) { exit 0 } else { exit 1 }
