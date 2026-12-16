# HedronTelnet.psm1 — reusable telnet session core for agent walks against a local Hedron Server.
#
# Connect, log in (authenticate, or register on first run), pick or create a character, send a
# line and wait for an expected reply. Standard library only (System.Net.Sockets); runs on Windows
# PowerShell 5.1 and pwsh 7. Used by apply.ps1 (prose apply) and by any scripted walk (e.g. a
# content drop's D27 smoke walk). See README.md in this folder.
#
# Secrets: a line sent with -Secret is recorded in the transcript as '********'. Nothing in this
# module writes a password anywhere.

Set-StrictMode -Version 2.0

$script:Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$script:AnsiPattern = [regex]'\x1B\[[0-9;?]*[ -/]*[@-~]'

function Remove-HedronAnsi {
    [CmdletBinding()]
    param([Parameter(Mandatory)][AllowEmptyString()][string]$Text)
    # The server's StreamWriter opens with a UTF-8 BOM; drop it with the ANSI escapes and CRs.
    return ($script:AnsiPattern.Replace($Text, '')).Replace("`r", '').Replace([string][char]0xFEFF, '')
}

function Test-HedronLoopback {
    <# True when every address $HostName resolves to is a loopback address. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$HostName)
    if ($HostName -eq 'localhost') { return $true }
    $ip = $null
    if ([System.Net.IPAddress]::TryParse($HostName, [ref]$ip)) {
        return [System.Net.IPAddress]::IsLoopback($ip)
    }
    try { $addresses = [System.Net.Dns]::GetHostAddresses($HostName) } catch { return $false }
    if ($addresses.Count -eq 0) { return $false }
    foreach ($a in $addresses) { if (-not [System.Net.IPAddress]::IsLoopback($a)) { return $false } }
    return $true
}

function Test-HedronPortListening {
    <# True when something accepts a TCP connection on $HostName:$Port within $TimeoutMs. #>
    [CmdletBinding()]
    param([string]$HostName = '127.0.0.1', [Parameter(Mandatory)][int]$Port, [int]$TimeoutMs = 500)
    $client = New-Object System.Net.Sockets.TcpClient
    try {
        $async = $client.BeginConnect($HostName, $Port, $null, $null)
        if (-not $async.AsyncWaitHandle.WaitOne($TimeoutMs)) { return $false }
        try { $client.EndConnect($async) } catch { return $false }
        return $client.Connected
    } finally { $client.Close() }
}

function Connect-HedronSession {
    <#
    .SYNOPSIS
    Opens a telnet session to a Hedron Server. Refuses a non-loopback host unless -AllowRemote:
    telnet is cleartext and the bootstrap admin name is privileged on any host.
    #>
    [CmdletBinding()]
    param(
        [string]$HostName = 'localhost',
        [int]$Port = 4000,
        [switch]$AllowRemote,
        [int]$ConnectTimeoutMs = 5000
    )
    if (-not $AllowRemote -and -not (Test-HedronLoopback -HostName $HostName)) {
        throw "Refusing non-loopback host '$HostName': telnet is cleartext. Pass -AllowRemote to override."
    }
    $client = New-Object System.Net.Sockets.TcpClient
    $async = $client.BeginConnect($HostName, $Port, $null, $null)
    if (-not $async.AsyncWaitHandle.WaitOne($ConnectTimeoutMs)) {
        $client.Close()
        throw "No Hedron Server answered on ${HostName}:$Port within $ConnectTimeoutMs ms. Is 'dotnet run --project Server' running?"
    }
    $client.EndConnect($async)
    $client.NoDelay = $true
    $stream = $client.GetStream()
    return [pscustomobject]@{
        Client     = $client
        Stream     = $stream
        Decoder    = $script:Utf8NoBom.GetDecoder()
        Pending    = New-Object System.Text.StringBuilder
        Transcript = New-Object System.Collections.Generic.List[string]
        HostName   = $HostName
        Port       = $Port
    }
}

function Disconnect-HedronSession {
    [CmdletBinding()]
    param([Parameter(Mandatory)]$Session)
    try { $Session.Stream.Close() } catch { }
    try { $Session.Client.Close() } catch { }
}

function Send-HedronLine {
    <# Sends one line. -Secret records '********' in the transcript instead of the text. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)][AllowEmptyString()][string]$Line, [switch]$Secret)
    if ($Line -match "[`r`n]") { throw 'A line sent to the server must not contain a line break.' }
    $bytes = $script:Utf8NoBom.GetBytes($Line + "`r`n")
    $Session.Stream.Write($bytes, 0, $bytes.Length)
    $Session.Stream.Flush()
    if ($Secret) { $Session.Transcript.Add('> ********') } else { $Session.Transcript.Add("> $Line") }
}

function Read-HedronOutput {
    <#
    .SYNOPSIS
    Reads server output (ANSI stripped) until -Pattern matches, until -QuietMs of silence after some
    output arrived, or until -TimeoutMs. Returns @{ Text; Matched; Match }. Text runs up to the end
    of the match; output after it stays pending for the next read.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]$Session,
        [regex]$Pattern,
        [int]$TimeoutMs = 10000,
        [int]$QuietMs = 0
    )
    $buffer = New-Object byte[] 8192
    $chars = New-Object char[] 8192
    $deadline = [DateTime]::UtcNow.AddMilliseconds($TimeoutMs)
    $lastData = $null
    while ($true) {
        $text = Remove-HedronAnsi -Text $Session.Pending.ToString()
        if ($Pattern) {
            $m = $Pattern.Match($text)
            if ($m.Success) {
                $end = $m.Index + $m.Length
                $consumed = $text.Substring(0, $end)
                $Session.Pending.Clear() | Out-Null
                $Session.Pending.Append($text.Substring($end)) | Out-Null
                Add-HedronTranscript -Session $Session -Text $consumed
                return [pscustomobject]@{ Text = $consumed; Matched = $true; Match = $m }
            }
        }
        $now = [DateTime]::UtcNow
        $quietElapsed = ($QuietMs -gt 0 -and $null -ne $lastData -and ($now - $lastData).TotalMilliseconds -ge $QuietMs)
        if ($quietElapsed -or $now -ge $deadline) {
            $Session.Pending.Clear() | Out-Null
            Add-HedronTranscript -Session $Session -Text $text
            return [pscustomobject]@{ Text = $text; Matched = $false; Match = $null }
        }
        if ($Session.Stream.DataAvailable) {
            $n = $Session.Stream.Read($buffer, 0, $buffer.Length)
            if ($n -le 0) { throw 'The server closed the connection.' }
            $c = $Session.Decoder.GetChars($buffer, 0, $n, $chars, 0)
            $Session.Pending.Append($chars, 0, $c) | Out-Null
            $lastData = [DateTime]::UtcNow
        } elseif (-not $Session.Client.Connected) {
            throw 'The server closed the connection.'
        } else {
            Start-Sleep -Milliseconds 25
        }
    }
}

function Add-HedronTranscript {
    param($Session, [string]$Text)
    foreach ($line in ($Text -split "`n")) { if ($line.Length -gt 0) { $Session.Transcript.Add("< $line") } }
}

function Invoke-HedronCommand {
    <#
    .SYNOPSIS
    Sends a command and waits for a reply matching -Expect. Without a match, returns after -QuietMs
    of silence (the reply was something else, e.g. a refusal). Returns @{ Ok; Reply; Match }.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]$Session,
        [Parameter(Mandatory)][string]$Command,
        [Parameter(Mandatory)][regex]$Expect,
        [int]$TimeoutMs = 10000,
        [int]$QuietMs = 1500
    )
    # Drop output that arrived before this command (prompts, late room views), so Reply is this command's.
    $null = Read-HedronOutput -Session $Session -TimeoutMs 150 -QuietMs 75
    Send-HedronLine -Session $Session -Line $Command
    $r = Read-HedronOutput -Session $Session -Pattern $Expect -TimeoutMs $TimeoutMs -QuietMs $QuietMs
    return [pscustomobject]@{ Ok = $r.Matched; Reply = $r.Text.Trim(); Match = $r.Match }
}

function Enter-HedronWorld {
    <#
    .SYNOPSIS
    Drives the login flow to world entry. Authenticates $UserName; if that fails, reconnects and
    registers it (first run). Then selects $CharacterName from the roster, or creates it.
    Returns the (possibly reconnected) session. Throws with an operator-facing message on failure.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]$Session,
        [Parameter(Mandatory)][string]$UserName,
        [Parameter(Mandatory)][string]$Password,
        [string]$CharacterName = 'Admin',
        [switch]$AllowRemote
    )
    if ($UserName -notmatch '^[A-Za-z0-9_]{3,20}$') { throw 'The username must be 3-20 letters, digits or underscores.' }
    if ($Password.Length -lt 6) { throw 'The password must be at least 6 characters.' }
    if ($CharacterName -notmatch '^[A-Za-z]{2,16}$') { throw 'The character name must be 2-16 letters.' }

    $welcome = [regex]'existing account\? \(yes/no\)'
    $r = Read-HedronOutput -Session $Session -Pattern $welcome
    if (-not $r.Matched) { throw "No login banner from the server. Got: $($r.Text)" }

    # 1. Try to authenticate.
    Send-HedronLine -Session $Session -Line 'yes'
    $null = Expect-HedronPrompt -Session $Session -Pattern 'Username:'
    Send-HedronLine -Session $Session -Line $UserName
    $null = Expect-HedronPrompt -Session $Session -Pattern 'Password:'
    Send-HedronLine -Session $Session -Line $Password -Secret
    $r = Read-HedronOutput -Session $Session `
        -Pattern ([regex]'(Enter a number to play, or ''new'' to create a character\.|Enter a name for your character[^\n]*:|Invalid username or password)')

    if (-not $r.Matched) { throw "Unexpected reply after login: $($r.Text)" }

    if ($r.Match.Value -like 'Invalid username or password*') {
        # 2. First run: register. Reconnect, because the auth loop would keep asking.
        Disconnect-HedronSession -Session $Session
        $Session = Connect-HedronSession -HostName $Session.HostName -Port $Session.Port -AllowRemote:$AllowRemote
        $null = Read-HedronOutput -Session $Session -Pattern $welcome
        Send-HedronLine -Session $Session -Line 'no'
        $null = Expect-HedronPrompt -Session $Session -Pattern 'Username:'
        Send-HedronLine -Session $Session -Line $UserName
        $r = Read-HedronOutput -Session $Session -Pattern ([regex]'(Choose a password:|That username is already taken\.)')
        if ($r.Match.Value -eq 'That username is already taken.') {
            throw "Account '$UserName' exists but the password was refused. Fix HEDRON_PROSE_ADMIN_PASSWORD (local-dev account; never reuse a real password)."
        }
        if (-not $r.Matched) { throw "Unexpected reply during registration: $($r.Text)" }
        Send-HedronLine -Session $Session -Line $Password -Secret
        $null = Expect-HedronPrompt -Session $Session -Pattern 'Confirm password:'
        Send-HedronLine -Session $Session -Line $Password -Secret
        $null = Expect-HedronPrompt -Session $Session -Pattern 'Enter a name for your character[^\n]*:'
        New-HedronCharacter -Session $Session -CharacterName $CharacterName
        return $Session
    }

    if ($r.Match.Value -like 'Enter a name for your character*') {
        New-HedronCharacter -Session $Session -CharacterName $CharacterName
        return $Session
    }

    # 3. Roster: pick the character, or create it.
    $index = $null
    foreach ($line in ($r.Text -split "`n")) {
        if ($line -match '^\s*(\d+)\.\s+(\S+)\s*$' -and $Matches[2] -ieq $CharacterName) { $index = $Matches[1] }
    }
    if ($null -ne $index) {
        Send-HedronLine -Session $Session -Line $index
    } else {
        Send-HedronLine -Session $Session -Line 'new'
        $r = Read-HedronOutput -Session $Session -Pattern ([regex]'(Enter a name for your character[^\n]*:|You have reached the maximum of \d+ characters\.)')
        if (-not $r.Matched -or $r.Match.Value -like 'You have reached*') {
            throw "Account '$UserName' has no '$CharacterName' character and no free character slot."
        }
        New-HedronCharacter -Session $Session -CharacterName $CharacterName
    }
    $null = Read-HedronOutput -Session $Session -Pattern ([regex]'Exits:[^\n]*') -TimeoutMs 5000
    return $Session
}

function New-HedronCharacter {
    param($Session, [string]$CharacterName)
    Send-HedronLine -Session $Session -Line $CharacterName
    $r = Read-HedronOutput -Session $Session -Pattern ([regex]'(Exits:[^\n]*|That character name is already taken\.)') -TimeoutMs 10000
    if ($r.Matched -and $r.Match.Value -eq 'That character name is already taken.') {
        throw "Another account already owns the character '$CharacterName' (character names are global). Point HEDRON_PROSE_ADMIN_USER/HEDRON_PROSE_ADMIN_PASSWORD at that account."
    }
}

function Expect-HedronPrompt {
    param($Session, [string]$Pattern, [int]$TimeoutMs = 10000)
    $r = Read-HedronOutput -Session $Session -Pattern ([regex]$Pattern) -TimeoutMs $TimeoutMs
    if (-not $r.Matched) { throw "Expected '$Pattern' from the server. Got: $($r.Text)" }
    return $r
}

function Get-HedronRoomView {
    <#
    .SYNOPSIS
    Sends 'look' and parses the A8 room view into @{ Ok; Name; Description; Raw }.
    The description is the lines between the room name and 'Exits:', joined with single spaces.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)]$Session)
    # Drain late output (e.g. the room view a teleport prints after its confirmation) so the
    # parse below can only see this look's view.
    $null = Read-HedronOutput -Session $Session -TimeoutMs 400 -QuietMs 200
    $r = Invoke-HedronCommand -Session $Session -Command 'look' -Expect ([regex]'(?m)^Exits:[^\n]*')
    if (-not $r.Ok) { return [pscustomobject]@{ Ok = $false; Name = $null; Description = $null; Raw = $r.Reply } }
    $lines = @($r.Reply -split "`n")
    $exitsAt = -1
    for ($i = $lines.Count - 1; $i -ge 0; $i--) { if ($lines[$i] -like 'Exits:*') { $exitsAt = $i; break } }
    $blankAt = -1
    for ($i = $exitsAt - 1; $i -ge 0; $i--) { if ($lines[$i].Trim().Length -eq 0) { $blankAt = $i; break } }
    if ($exitsAt -lt 0 -or $exitsAt - $blankAt -lt 2) {
        return [pscustomobject]@{ Ok = $false; Name = $null; Description = $null; Raw = $r.Reply }
    }
    $name = $lines[$blankAt + 1].Trim()
    $desc = ''
    if ($exitsAt - $blankAt -gt 2) {
        $desc = (($lines[($blankAt + 2)..($exitsAt - 1)] | ForEach-Object { $_.Trim() }) -join ' ').Trim()
    }
    return [pscustomobject]@{ Ok = $true; Name = $name; Description = $desc; Raw = $r.Reply }
}

Export-ModuleMember -Function Remove-HedronAnsi, Test-HedronLoopback, Test-HedronPortListening,
    Connect-HedronSession, Disconnect-HedronSession, Send-HedronLine, Read-HedronOutput,
    Invoke-HedronCommand, Enter-HedronWorld, Get-HedronRoomView
