<#
.SYNOPSIS
Structural field guard: proves a prose apply changed nothing in content/world except the top-level
'name', 'description' and 'keywords' of existing room, area, mob and item files.

.DESCRIPTION
For every world-data file (content/world/{rooms,areas,mobs,items}/*.yaml) that differs from -Base
(default HEAD), the guard removes the top-level name/description/keywords entries, together with
their whole value block (indented continuation lines of a long or multi-line scalar, and the
'- item' lines of a block sequence), from both versions. The remainder must be identical. That
is stricter than a deep-equal of the parsed documents: ids, exits, spawn rules, stats and even
the formatting outside the three prose keys must be byte-for-byte unchanged.

It fails on:
- a world-data file added, deleted or renamed;
- any other changed .yaml under content/world (world.yaml, sim/, playtest/, help/ ...), unless the
  change is to comments only (such a file is listed as info);
- any remainder difference.

Non-YAML changes under content/world (README.md, style/*.md) are listed but allowed.
Exits 0 when clean, 1 on a violation, 2 on a usage error.

.EXAMPLE
.\FieldGuard.ps1                  # from anywhere inside the checkout being re-themed
.\FieldGuard.ps1 -Base master
#>
[CmdletBinding()]
param(
    [string]$Base = 'HEAD',
    [string]$RepoRoot
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'
# Native output (git show) is decoded with the console encoding; force UTF-8 so non-ASCII prose compares exactly.
$previousEncoding = [Console]::OutputEncoding
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)

if (-not $RepoRoot) {
    $RepoRoot = (& git rev-parse --show-toplevel 2>$null)
    if ($LASTEXITCODE -ne 0 -or -not $RepoRoot) { Write-Error 'Not inside a git checkout; pass -RepoRoot.' -ErrorAction Continue; exit 2 }
}
$RepoRoot = $RepoRoot.Trim()
$proseKeys = @('name', 'description', 'keywords')
$kindPattern = '^content/world/(rooms|areas|mobs|items)/[^/]+\.yaml$'

function Get-Remainder([string[]]$Lines) {
    # Drop each top-level prose key and its value block; keep everything else verbatim.
    $out = New-Object System.Collections.Generic.List[string]
    $skipping = $false
    foreach ($line in $Lines) {
        $topLevelKey = $null
        if ($line -match '^([A-Za-z_][A-Za-z0-9_]*):(\s|$)') { $topLevelKey = $Matches[1] }
        if ($null -ne $topLevelKey) {
            $skipping = $proseKeys -contains $topLevelKey
            if (-not $skipping) { $out.Add($line) }
            continue
        }
        # A continuation line (indented, or a top-level '- ' sequence item) belongs to the current key.
        if ($skipping -and ($line -match '^(\s|- |-$)' -or $line.Length -eq 0)) { continue }
        $skipping = $false
        $out.Add($line)
    }
    return , $out.ToArray()
}

function Remove-YamlComments([string[]]$Lines) {
    # Drop full-line comments and trailing ' # ...' comments that sit outside quotes; keep the rest verbatim.
    $out = New-Object System.Collections.Generic.List[string]
    foreach ($line in $Lines) {
        if ($line -match '^\s*#') { continue }
        $kept = $line
        foreach ($m in [regex]::Matches($line, '\s+#')) {
            $before = $line.Substring(0, $m.Index)
            if ((($before.Split([char]39).Count - 1) % 2 -eq 0) -and (($before.Split([char]34).Count - 1) % 2 -eq 0)) { $kept = $before; break }
        }
        $out.Add($kept.TrimEnd())
    }
    return , $out.ToArray()
}

function Split-Lines([string]$Text) {
    return , ($Text.Replace("`r`n", "`n").TrimEnd("`n") -split "`n")
}

Push-Location $RepoRoot
try {
    & git rev-parse --verify --quiet "$Base^{commit}" > $null
    if ($LASTEXITCODE -ne 0) { Write-Error "Unknown base '$Base'." -ErrorAction Continue; exit 2 }

    $changes = @(& git -c core.quotepath=off diff --name-status --no-renames $Base -- content/world)
    $untracked = @(& git -c core.quotepath=off ls-files --others --exclude-standard -- content/world)
    $entries = New-Object System.Collections.Generic.List[object]
    foreach ($c in $changes) { if ($c) { $parts = $c -split "`t"; $entries.Add([pscustomobject]@{ Status = $parts[0]; Path = $parts[1] }) } }
    foreach ($u in $untracked) { if ($u) { $entries.Add([pscustomobject]@{ Status = 'A'; Path = $u }) } }

    $violations = New-Object System.Collections.Generic.List[string]
    $proseChanged = New-Object System.Collections.Generic.List[string]
    $allowed = New-Object System.Collections.Generic.List[string]

    foreach ($e in $entries) {
        $path = $e.Path
        if ($path -match $kindPattern) {
            if ($e.Status -ne 'M') { $violations.Add("$path : world-data file $(if ($e.Status -eq 'A') { 'added' } elseif ($e.Status -eq 'D') { 'deleted' } else { "status $($e.Status)" })"); continue }
            $old = Split-Lines ((& git show "${Base}:$path") -join "`n")
            $new = Split-Lines ([System.IO.File]::ReadAllText((Join-Path $RepoRoot $path)))
            $a = Get-Remainder $old
            $b = Get-Remainder $new
            $same = $a.Count -eq $b.Count
            $firstDiff = $null
            for ($i = 0; $i -lt [Math]::Max($a.Count, $b.Count); $i++) {
                $x = if ($i -lt $a.Count) { $a[$i] } else { '<missing>' }
                $y = if ($i -lt $b.Count) { $b[$i] } else { '<missing>' }
                if ($x -cne $y) { $same = $false; $firstDiff = "base '$x' vs now '$y'"; break }
            }
            if ($same) { $proseChanged.Add($path) } else { $violations.Add("$path : non-prose change ($firstDiff)") }
        } elseif ($path -like '*.yaml' -or $path -like '*.yml') {
            if ($e.Status -eq 'M') {
                $oldC = (Remove-YamlComments (Split-Lines ((& git show "${Base}:$path") -join "`n"))) -join "`n"
                $newC = (Remove-YamlComments (Split-Lines ([System.IO.File]::ReadAllText((Join-Path $RepoRoot $path))))) -join "`n"
                if ($oldC -ceq $newC) { $allowed.Add("$path (comments only)"); continue }
            }
            $violations.Add("$path : non-prose world file changed")
        } else {
            $allowed.Add($path)
        }
    }

    Write-Output "Field guard vs $Base : $($proseChanged.Count) world-data file(s) changed in prose only."
    foreach ($p in $proseChanged) { Write-Output "  ok    $p" }
    foreach ($p in $allowed) { Write-Output "  info  $p (not world data; allowed)" }
    if ($violations.Count -gt 0) {
        foreach ($v in $violations) { Write-Output "  FAIL  $v" }
        exit 1
    }
    exit 0
} finally {
    Pop-Location
    [Console]::OutputEncoding = $previousEncoding
}
