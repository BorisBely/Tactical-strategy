<#
.SYNOPSIS
  Performance audit helper: light registry checks (-Check) and standalone
  PerfBench build/run/aggregation (-Build/-SkipBuild -Profile ...).

.DESCRIPTION
  -Check is light, runs without Unity and validates:
    * _Docs/PERFORMANCE_AUDIT.md structure (sections 1..7, UTF-8, no BOM);
    * MECH-* registry rows: columns, unique IDs, all subsystem groups present,
      recognized status tokens, evidence for measured rows;
    * file references inside the registry;
    * ticking components (Update/LateUpdate/FixedUpdate) enabled on active
      objects in Unit.prefab and the active/test scenes are mentioned;
    * warnings for stale rows (stale token, measured commit/path drift).
  Exit code is non-zero only for structural failures. Warnings do not fail.

  Heavy (-Build or -SkipBuild with -Profile/-Scenario/-Units/-Tag):
    * takes machine lock D:\UnityProjects\.opencode-lock\owner.json, updates
      heartbeat and releases it in finally;
    * builds standalone Development PerfBench into TestResults/perf-audit/build;
    * runs PerfBench.exe sequentially, validates per-run JSON (units, frames,
      loadout/armed, shots/AI work, sampler flags);
    * aggregates medians into summary.json + summary.md and copies them to
      _Docs/Metrics/PerformanceAudit/<tag>/ (existing tag directory is never
      overwritten).
  Profiles: Smoke, Early, Overhead, Full, Alloc. Without -Profile and explicit
  -Scenario/-Units, an ad-hoc run uses Scenario=All (4 core modes), Units=24.
#>
[CmdletBinding()]
param(
    [switch]$Check,
    [switch]$Build,
    [switch]$SkipBuild,
    [ValidateSet("Smoke", "Early", "Overhead", "Full", "Alloc")]
    [string]$Profile = "",
    [string]$Scenario = "",
    [string]$Units = "",
    [int]$Repeats = 0,
    [double]$WarmupSeconds = -1,
    [double]$MeasureSeconds = -1,
    [ValidateSet("", "On", "Off")]
    [string]$CpuSampler = "",
    [ValidateSet("", "On", "Off")]
    [string]$AllocSampler = "",
    [string]$Tag = "",
    [switch]$NoCopy,
    [string]$Root = ""
)

$ErrorActionPreference = "Stop"

if (-not $Root) {
    $Root = Split-Path -Parent $PSScriptRoot
}
$Root = (Resolve-Path -LiteralPath $Root).Path

# ---------------------------------------------------------------------------
# Registry check (light)
# ---------------------------------------------------------------------------

$failures = New-Object System.Collections.Generic.List[string]
$warnings = New-Object System.Collections.Generic.List[string]

function Add-Failure { param([string]$Message) $failures.Add($Message) | Out-Null }
function Add-Warning { param([string]$Message) $warnings.Add($Message) | Out-Null }

function Test-RelativeFile {
    param([string]$RelativePath)
    $candidate = $RelativePath -replace "/", "\"
    return (Test-Path -LiteralPath (Join-Path $Root $candidate) -PathType Leaf)
}

function Read-Utf8Strict {
    param([string]$Path)
    $bytes = [System.IO.File]::ReadAllBytes($Path)
    if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) {
        return [pscustomobject]@{ Ok = $false; Error = "UTF-8 BOM found"; Text = "" }
    }
    $strict = New-Object System.Text.UTF8Encoding($false, $true)
    try {
        $text = $strict.GetString($bytes)
        return [pscustomobject]@{ Ok = $true; Error = ""; Text = $text }
    }
    catch {
        return [pscustomobject]@{ Ok = $false; Error = "invalid UTF-8"; Text = "" }
    }
}

function Get-TickingClasses {
    param([string]$ScriptsRoot)
    $map = @{}
    $ticking = @{}
    if (-not (Test-Path -LiteralPath $ScriptsRoot -PathType Container)) {
        return @{ ByGuid = $map; Ticking = $ticking }
    }
    Get-ChildItem -LiteralPath $ScriptsRoot -Recurse -Filter "*.cs.meta" -File | ForEach-Object {
        $metaText = [System.IO.File]::ReadAllText($_.FullName)
        $gm = [regex]::Match($metaText, "(?m)^guid:\s*([0-9a-f]+)")
        if (-not $gm.Success) { return }
        $guid = $gm.Groups[1].Value
        $class = $_.Name -replace "\.cs\.meta$", ""
        $map[$guid] = $class
        $src = $_.FullName -replace "\.meta$", ""
        if (Test-Path -LiteralPath $src -PathType Leaf) {
            $srcText = [System.IO.File]::ReadAllText($src)
            if ($srcText -match "(?m)^\s*(?:private |protected |public |internal )?(?:override |virtual |sealed |new )*void\s+(?:Update|LateUpdate|FixedUpdate)\s*\(") {
                $ticking[$class] = $true
            }
        }
    }
    return @{ ByGuid = $map; Ticking = $ticking }
}

function Get-YamlBlocks {
    param([string]$Path)
    $lines = [System.IO.File]::ReadAllLines($Path)
    $blocks = New-Object System.Collections.Generic.List[object]
    $cur = $null
    foreach ($line in $lines) {
        if ($line -match "^--- !u!(\d+) &(\d+)") {
            if ($cur) { $blocks.Add($cur) }
            $cur = [pscustomobject]@{
                Type = [int]$Matches[1]
                Id = $Matches[2]
                Lines = New-Object System.Collections.Generic.List[string]
            }
        }
        elseif ($cur) {
            $cur.Lines.Add($line)
        }
    }
    if ($cur) { $blocks.Add($cur) }
    return $blocks
}

function Get-TickingBindings {
    param([string]$RelativeYaml, $GuidMap, $TickingMap)
    $path = Join-Path $Root ($RelativeYaml -replace "/", "\")
    $blocks = Get-YamlBlocks -Path $path
    $byId = @{}
    $goName = @{}
    $goActive = @{}
    $transformByGo = @{}
    foreach ($b in $blocks) {
        $byId[$b.Id] = $b
        if ($b.Type -eq 1) {
            $name = ""
            $active = $true
            foreach ($l in $b.Lines) {
                if ($l -match "^\s+m_Name: (.*)$") { $name = $Matches[1].Trim() }
                if ($l -match "^\s+m_IsActive: (\d)") { $active = ($Matches[1] -eq "1") }
            }
            $goName[$b.Id] = $name
            $goActive[$b.Id] = $active
        }
        elseif ($b.Type -eq 4 -or $b.Type -eq 224) {
            foreach ($l in $b.Lines) {
                if ($l -match "m_GameObject: \{fileID: (\d+)\}") {
                    $transformByGo[$Matches[1]] = $b.Id
                    break
                }
            }
        }
    }

    $result = New-Object System.Collections.Generic.List[object]
    foreach ($b in $blocks) {
        if ($b.Type -ne 114) { continue }
        $goId = $null
        $enabled = $true
        $guid = $null
        foreach ($l in $b.Lines) {
            if ($l -match "m_GameObject: \{fileID: (\d+)\}") { $goId = $Matches[1] }
            if ($l -match "^\s+m_Enabled: (\d)") { $enabled = ($Matches[1] -eq "1") }
            if ($l -match "m_Script: .*guid: ([0-9a-f]+)") { $guid = $Matches[1] }
        }
        if (-not $enabled -or -not $guid -or -not $GuidMap.ContainsKey($guid)) { continue }
        $class = $GuidMap[$guid]
        if (-not $TickingMap.ContainsKey($class)) { continue }

        $activeInHierarchy = $true
        $curGo = $goId
        $guard = 0
        while ($curGo -and $guard -lt 64) {
            if ($goActive.ContainsKey($curGo) -and -not $goActive[$curGo]) {
                $activeInHierarchy = $false
                break
            }
            if (-not $transformByGo.ContainsKey($curGo)) { break }
            $tr = $byId[$transformByGo[$curGo]]
            $father = $null
            foreach ($l in $tr.Lines) {
                if ($l -match "m_Father: \{fileID: (\d+)\}") { $father = $Matches[1]; break }
            }
            if (-not $father -or $father -eq "0" -or -not $byId.ContainsKey($father)) { break }
            $parentTr = $byId[$father]
            $parentGo = $null
            foreach ($l in $parentTr.Lines) {
                if ($l -match "m_GameObject: \{fileID: (\d+)\}") { $parentGo = $Matches[1]; break }
            }
            $curGo = $parentGo
            $guard++
        }
        if (-not $activeInHierarchy) { continue }

        $result.Add([pscustomobject]@{
            Class = $class
            Object = if ($goId -and $goName.ContainsKey($goId)) { $goName[$goId] } else { "" }
        }) | Out-Null
    }
    return $result
}

function Invoke-GitCapture {
    param([string[]]$GitArgs)
    $previous = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try {
        $output = & git -C $Root @GitArgs 2>$null
        $code = $LASTEXITCODE
        $lines = @($output | ForEach-Object { [string]$_ })
        return [pscustomobject]@{ ExitCode = $code; Lines = $lines }
    }
    finally {
        $ErrorActionPreference = $previous
    }
}

function Invoke-RegistryCheck {
    $registryRel = "_Docs/PERFORMANCE_AUDIT.md"
    $registryPath = Join-Path $Root ($registryRel -replace "/", "\")
    if (-not (Test-Path -LiteralPath $registryPath -PathType Leaf)) {
        Add-Failure "Missing registry: $registryRel"
        return
    }

    $read = Read-Utf8Strict -Path $registryPath
    if (-not $read.Ok) {
        Add-Failure ("Registry ${registryRel}: " + $read.Error)
        return
    }
    $text = $read.Text

    for ($i = 1; $i -le 7; $i++) {
        if ($text -notmatch ("(?m)^##\s+" + $i + "\.\s+\S")) {
            Add-Failure "Registry missing section heading: ## $i."
        }
    }

    $validGroups = @("CORE", "MOVE", "POSE", "VIS", "AI", "FIRE", "HP", "INV", "SQ", "HUD", "CAMP", "VEH", "FX")
    $validStatuses = @("measured", "partially", "not measured", "unknown", "event-only/cold", "dead/legacy", "outside target", "stale")
    $groupSeen = @{}
    $idSeen = @{}
    $rowCount = 0
    $measuredRows = New-Object System.Collections.Generic.List[object]

    $lines = $text -split "`r?`n"
    foreach ($line in $lines) {
        if ($line -notmatch "^\|\s*MECH-") { continue }
        $rowCount++
        $cells = $line.Trim().Trim("|").Split("|") | ForEach-Object { $_.Trim() }
        if ($cells.Count -ne 6) {
            $idGuess = if ($cells.Count -gt 0) { $cells[0] } else { "?" }
            Add-Failure ("Registry row ${idGuess}: expected 6 columns, got " + $cells.Count)
            continue
        }
        $id = $cells[0]
        $idMatch = [regex]::Match($id, "^MECH-([A-Z0-9]+)-(\d{2})$")
        if (-not $idMatch.Success) {
            Add-Failure "Registry row has invalid ID format: $id"
        }
        else {
            $group = $idMatch.Groups[1].Value
            if ($validGroups -notcontains $group) {
                Add-Failure "Registry row ${id}: unknown subsystem group '$group'"
            }
            else {
                $groupSeen[$group] = $true
            }
        }
        if ($idSeen.ContainsKey($id)) {
            Add-Failure "Registry duplicate ID: $id"
        }
        else {
            $idSeen[$id] = $true
        }
        for ($c = 1; $c -le 4; $c++) {
            if (-not $cells[$c]) {
                Add-Failure "Registry row ${id}: required column $c is empty"
            }
        }
        $statusCell = $cells[5]
        $foundStatuses = @()
        foreach ($s in $validStatuses) {
            if ($statusCell -match ("``" + [regex]::Escape($s) + "``")) {
                $foundStatuses += $s
            }
        }
        if ($foundStatuses.Count -eq 0) {
            Add-Failure "Registry row ${id}: no recognized status token in last column"
        }
        if (-not $statusCell) {
            Add-Failure "Registry row ${id}: empty status/evidence column"
        }
        if ($foundStatuses -contains "measured") {
            $hashMatch = [regex]::Match($statusCell, "\b[0-9a-f]{7,40}\b")
            if (-not $hashMatch.Success -and $statusCell -notmatch "_Docs/Metrics/") {
                Add-Failure "Registry row ${id}: measured row needs a commit hash or _Docs/Metrics/ evidence"
            }
            $measuredRows.Add([pscustomobject]@{ Id = $id; StatusCell = $statusCell; ActivePath = $cells[2] }) | Out-Null
        }
        if ($foundStatuses -contains "stale") {
            if ($statusCell -notmatch "\b[0-9a-f]{7,40}\b") {
                Add-Failure "Registry row ${id}: stale row needs the change commit hash"
            }
            Add-Warning "Registry row ${id}: marked stale"
        }
    }

    if ($rowCount -eq 0) {
        Add-Failure "Registry has no MECH-* rows"
    }
    foreach ($g in $validGroups) {
        if (-not $groupSeen.ContainsKey($g)) {
            Add-Failure "Registry covers no rows for subsystem group: $g"
        }
    }

    $refPatterns = @(
        ("_Doc" + "s/[A-Za-z0-9_./-]+\.(?:md|json|ps1|txt)"),
        ("To" + "ols/[A-Za-z0-9_./-]+\.ps1"),
        ("Asse" + "ts/[A-Za-z0-9_./-]+\.(?:cs|prefab|unity|asset|anim|mat)")
    )
    $checkedRefs = 0
    foreach ($pattern in $refPatterns) {
        foreach ($m in [regex]::Matches($text, $pattern)) {
            $token = $m.Value
            if ($token -match "[*<>{}]" -or $token -match "\.\.") { continue }
            $checkedRefs++
            if (-not (Test-RelativeFile -RelativePath $token)) {
                Add-Failure "Registry references missing file: $token"
            }
        }
    }

    $auditInfo = Get-TickingClasses -ScriptsRoot (Join-Path $Root "Assets\_Scripts")
    $targets = @(
        "Assets/Prefabs/Characters/Unit.prefab",
        "Assets/Scenes/SampleScene.unity",
        "Assets/Scenes/BaseCamp.unity",
        "Assets/Scenes/CombatArena.unity",
        "Assets/Scenes/Tests/CoverTestArena.unity",
        "Assets/Scenes/Tests/TestArena.unity"
    )
    $tickingChecked = 0
    foreach ($rel in $targets) {
        if (-not (Test-RelativeFile -RelativePath $rel)) {
            Add-Failure "Coverage target missing: $rel"
            continue
        }
        $bindings = Get-TickingBindings -RelativeYaml $rel -GuidMap $auditInfo.ByGuid -TickingMap $auditInfo.Ticking
        foreach ($binding in $bindings) {
            $tickingChecked++
            $pattern = "(?<![A-Za-z0-9_])" + [regex]::Escape($binding.Class) + "(?![A-Za-z0-9_])"
            if ($text -notmatch $pattern) {
                Add-Failure ("Registry does not mention ticking component {0} ({1}, object '{2}')" -f $binding.Class, $rel, $binding.Object)
            }
        }
    }

    $gitProbe = Invoke-GitCapture -GitArgs @("rev-parse", "--is-inside-work-tree")
    $gitAvailable = ($gitProbe.ExitCode -eq 0)

    if ($gitAvailable) {
        foreach ($row in $measuredRows) {
            $hashMatch = [regex]::Match($row.StatusCell, "\b[0-9a-f]{7,40}\b")
            if (-not $hashMatch.Success) { continue }
            $hash = $hashMatch.Value
            $paths = [regex]::Matches($row.ActivePath, "Assets/[A-Za-z0-9_./-]+\.(?:cs|prefab|unity|asset|anim|mat)") |
                ForEach-Object { $_.Value } | Sort-Object -Unique
            foreach ($p in $paths) {
                $logResult = Invoke-GitCapture -GitArgs @("log", "--oneline", "$hash..HEAD", "--", $p)
                if ($logResult.ExitCode -eq 0 -and $logResult.Lines.Count -gt 0 -and ($logResult.Lines -join "").Trim()) {
                    Add-Warning ("Registry row {0}: active path {1} changed after measured commit {2}" -f $row.Id, $p, $hash)
                }
            }
        }
    }

    if ($warnings.Count -gt 0) {
        Write-Host ("perf-audit warn ({0}):" -f $warnings.Count)
        foreach ($w in $warnings) { Write-Host ("  WARN: " + $w) }
    }
    if ($failures.Count -gt 0) {
        Write-Host ("perf-audit FAIL ({0}):" -f $failures.Count)
        foreach ($f in $failures) { Write-Host ("  FAIL: " + $f) }
        exit 1
    }
    Write-Host ("perf-audit check: OK (rows={0}, groups={1}, refs={2}, tickingChecked={3}, warnings={4})" -f `
        $rowCount, $groupSeen.Count, $checkedRefs, $tickingChecked, $warnings.Count)
}

$heavyRequested = [bool]($Build -or $SkipBuild -or $Profile -or $Scenario -or $Units -or $Tag -or $CpuSampler -or $AllocSampler)
if (-not $heavyRequested) {
    Invoke-RegistryCheck
    exit 0
}

if (-not $Build -and -not $SkipBuild) {
    $SkipBuild = $true
}
if ($Check -and $heavyRequested) {
    Write-Host "perf-audit: -Check cannot be combined with heavy options."
    exit 2
}

# ---------------------------------------------------------------------------
# Heavy helpers: lock, processes, build, run specs, validation, aggregation
# ---------------------------------------------------------------------------

$LockPath = "D:\UnityProjects\.opencode-lock\owner.json"
$ProjectName = Split-Path -Leaf $Root
$ExePath = Join-Path $Root "TestResults\perf-audit\build\PerfBench.exe"
$Invariant = [System.Globalization.CultureInfo]::InvariantCulture
$script:LockSession = $null
$script:LockStarted = $null
$script:LockNote = $null

function Format-Num {
    param([double]$Value)
    return $Value.ToString("0.###", $Invariant)
}

function Quote-ProcessArg {
    param([string]$Value)
    if ($null -eq $Value) { return '""' }
    if ($Value -match '[\s"]') {
        return '"' + ($Value -replace '"', '\"') + '"'
    }
    return $Value
}

function Read-LockFile {
    if (-not (Test-Path -LiteralPath $LockPath -PathType Leaf)) { return $null }
    try {
        return (Get-Content -LiteralPath $LockPath -Raw | ConvertFrom-Json)
    }
    catch { return $null }
}

function Test-LockExpired {
    param($Info)
    if (-not $Info) { return $true }
    $now = Get-Date
    foreach ($field in @("heartbeatAt", "expiresAt")) {
        $value = $Info.$field
        if ($value) {
            try {
                $parsed = [datetime]::Parse([string]$value, $Invariant, [System.Globalization.DateTimeStyles]::RoundtripKind)
                if (($now - $parsed).TotalMinutes -lt 15) { return $false }
            }
            catch { }
        }
    }
    return $true
}

function Write-LockRecord {
    $now = (Get-Date).ToString("o")
    if (-not $script:LockStarted) { $script:LockStarted = $now }
    $record = [ordered]@{
        project = $ProjectName
        session = $script:LockSession
        mode = "heavy"
        note = $script:LockNote
        startedAt = $script:LockStarted
        heartbeatAt = $now
        expiresAt = (Get-Date).AddMinutes(15).ToString("o")
    }
    $dir = Split-Path -Parent $LockPath
    if (-not (Test-Path -LiteralPath $dir)) {
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
    }
    $json = $record | ConvertTo-Json -Depth 4
    $utf8 = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($LockPath, $json, $utf8)
}

function Acquire-HeavyLock {
    param([string]$Note)
    $existing = Read-LockFile
    if ($existing) {
        $ownerProject = [string]$existing.project
        if ($ownerProject -ne $ProjectName -and -not (Test-LockExpired -Info $existing)) {
            return $false
        }
    }
    $script:LockSession = "perf-audit-" + $PID
    $script:LockStarted = (Get-Date).ToString("o")
    $script:LockNote = $Note
    Write-LockRecord
    return $true
}

function Update-HeavyLock {
    if (-not $script:LockSession) { return }
    Write-LockRecord
}

function Release-HeavyLock {
    $existing = Read-LockFile
    if ($existing -and ([string]$existing.session -eq $script:LockSession)) {
        Remove-Item -LiteralPath $LockPath -Force -ErrorAction SilentlyContinue
    }
    $script:LockSession = $null
}

function Get-ProjectUnityVersion {
    $versionFile = Join-Path $Root "ProjectSettings\ProjectVersion.txt"
    if (-not (Test-Path -LiteralPath $versionFile)) { return $null }
    $content = [System.IO.File]::ReadAllText($versionFile)
    if ($content -match "m_EditorVersion:\s*(\S+)") { return $Matches[1] }
    return $null
}

function Find-UnityExe {
    param([string]$ExplicitPath, [string]$Version)
    $candidates = New-Object System.Collections.Generic.List[string]
    if ($ExplicitPath) { $candidates.Add($ExplicitPath) }
    if ($env:UNITY_PATH) { $candidates.Add($env:UNITY_PATH) }
    $roots = @(
        "D:\Unity Hub",
        "D:\Programs\Unity Hub",
        "C:\Unity\Hub\Editor",
        (Join-Path $env:ProgramFiles "Unity\Hub\Editor"),
        (Join-Path $env:LOCALAPPDATA "Unity\Hub\Editor")
    ) | Where-Object { $_ }
    foreach ($root in $roots) {
        if ($Version) {
            $candidates.Add((Join-Path $root ("{0}\Editor\Unity.exe" -f $Version)))
        }
        if (Test-Path -LiteralPath $root) {
            $dirs = Get-ChildItem -LiteralPath $root -Directory -ErrorAction SilentlyContinue | Sort-Object Name -Descending
            foreach ($dir in $dirs) {
                $candidates.Add((Join-Path $dir.FullName "Editor\Unity.exe"))
            }
            $candidates.Add((Join-Path $root "Editor\Unity.exe"))
        }
    }
    foreach ($c in $candidates) {
        if ($c -and (Test-Path -LiteralPath $c -PathType Leaf)) {
            return (Resolve-Path -LiteralPath $c).Path
        }
    }
    return $null
}

function Start-ProcessAndWait {
    param(
        [string]$FilePath,
        [string[]]$Arguments,
        [int]$TimeoutSeconds,
        [string]$WorkingDirectory,
        [string]$StdOutPath = "",
        [string]$StdErrPath = ""
    )
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $FilePath
    $psi.Arguments = (($Arguments | ForEach-Object { Quote-ProcessArg $_ }) -join " ")
    $psi.UseShellExecute = $false
    $psi.WorkingDirectory = $WorkingDirectory
    $redirectOut = [bool]$StdOutPath
    $redirectErr = [bool]$StdErrPath
    if ($redirectOut) { $psi.RedirectStandardOutput = $true }
    if ($redirectErr) { $psi.RedirectStandardError = $true }
    $proc = New-Object System.Diagnostics.Process
    $proc.StartInfo = $psi
    [void]$proc.Start()
    $outTask = if ($redirectOut) { $proc.StandardOutput.ReadToEndAsync() } else { $null }
    $errTask = if ($redirectErr) { $proc.StandardError.ReadToEndAsync() } else { $null }
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    $lastHeartbeat = Get-Date
    $timedOut = $false
    while (-not $proc.WaitForExit(1000)) {
        if ((Get-Date) -gt $deadline) {
            try { $proc.Kill() } catch { }
            $timedOut = $true
            break
        }
        if (((Get-Date) - $lastHeartbeat).TotalSeconds -ge 20) {
            Update-HeavyLock
            $lastHeartbeat = Get-Date
        }
    }
    if (-not $timedOut) {
        $proc.WaitForExit()
    }
    $utf8 = New-Object System.Text.UTF8Encoding($false)
    if ($outTask) {
        try { [System.IO.File]::WriteAllText($StdOutPath, [string]$outTask.Result, $utf8) } catch { }
    }
    if ($errTask) {
        try { [System.IO.File]::WriteAllText($StdErrPath, [string]$errTask.Result, $utf8) } catch { }
    }
    if ($timedOut) {
        return [pscustomobject]@{ Exited = $false; TimedOut = $true; ExitCode = -1 }
    }
    return [pscustomobject]@{ Exited = $true; TimedOut = $false; ExitCode = $proc.ExitCode }
}

function Get-GitText {
    param([string[]]$GitArgs)
    $capture = Invoke-GitCapture -GitArgs $GitArgs
    if ($capture.ExitCode -ne 0) { return "" }
    return (($capture.Lines | ForEach-Object { [string]$_ }) -join "`n").Trim()
}

function Get-GitDirtyFiles {
    $dirty = New-Object System.Collections.Generic.List[string]
    $trackedCapture = Invoke-GitCapture -GitArgs @("diff", "--ignore-cr-at-eol", "--name-only")
    foreach ($f in $trackedCapture.Lines) {
        if ($f -and ([string]$f) -notmatch '^TestResults/' -and ([string]$f) -notmatch '^Builds/') {
            $dirty.Add([string]$f) | Out-Null
        }
    }
    $untrackedCapture = Invoke-GitCapture -GitArgs @("ls-files", "--others", "--exclude-standard")
    foreach ($f in $untrackedCapture.Lines) {
        if ($f -and ([string]$f) -notmatch '^TestResults/' -and ([string]$f) -notmatch '^Builds/') {
            $dirty.Add([string]$f) | Out-Null
        }
    }
    return @($dirty | Sort-Object -Unique)
}

function Parse-IntList {
    param([string]$Text)
    $list = New-Object System.Collections.Generic.List[int]
    foreach ($part in ($Text -split "[,\s]+")) {
        if (-not $part) { continue }
        $n = 0
        if (-not [int]::TryParse($part, [ref]$n) -or $n -lt 1) {
            throw "Invalid positive integer in list: $part"
        }
        $list.Add($n) | Out-Null
    }
    if ($list.Count -eq 0) { throw "Empty integer list" }
    return $list.ToArray()
}

function Parse-ScenarioList {
    param([string]$Text)
    $valid = @("Idle", "Move", "Combat", "AiCombat", "FullFrameCombat")
    if (-not $Text -or $Text -eq "All") { return $valid }
    $list = New-Object System.Collections.Generic.List[string]
    foreach ($part in ($Text -split "[,\s]+")) {
        if (-not $part) { continue }
        $match = $valid | Where-Object { $_ -eq $part } | Select-Object -First 1
        if (-not $match) { throw "Unknown scenario: $part (valid: $($valid -join ', '))" }
        $list.Add($match) | Out-Null
    }
    if ($list.Count -eq 0) { throw "Empty scenario list" }
    return $list.ToArray()
}

function New-RunSpec {
    param(
        [string[]]$Scenarios,
        [int[]]$UnitCounts,
        [int]$RepeatCount,
        [double]$Warmup,
        [double]$Measure,
        [bool]$Cpu,
        [bool]$Alloc
    )
    return [pscustomobject]@{
        Scenarios = $Scenarios
        Units = $UnitCounts
        Repeats = $RepeatCount
        WarmupSeconds = $Warmup
        MeasureSeconds = $Measure
        CpuSampler = $Cpu
        AllocSampler = $Alloc
        PassName = if ($Cpu) { "cpu" } elseif ($Alloc) { "alloc" } else { "clean" }
    }
}

function Get-RunSpecs {
    $profileName = $Profile
    $core = @("Idle", "Move", "Combat", "AiCombat")
    $scenariosOverride = if ($Scenario) { Parse-ScenarioList -Text $Scenario } else { $null }
    $unitsOverride = if ($Units) { Parse-IntList -Text $Units } else { $null }
    $repeats = if ($Repeats -gt 0) { $Repeats } else { 0 }
    $warmup = if ($WarmupSeconds -ge 0) { $WarmupSeconds } else { -1 }
    $measure = if ($MeasureSeconds -ge 0) { $MeasureSeconds } else { -1 }
    $cpuFlag = if ($CpuSampler) { $CpuSampler -eq "On" } else { $null }
    $allocFlag = if ($AllocSampler) { $AllocSampler -eq "On" } else { $null }

    $specs = New-Object System.Collections.Generic.List[object]
    if (-not $profileName) {
        $sc = if ($scenariosOverride) { $scenariosOverride } else { $core }
        $un = if ($unitsOverride) { $unitsOverride } else { @(24) }
        $r = if ($repeats -gt 0) { $repeats } else { 3 }
        $w = if ($warmup -ge 0) { $warmup } else { 5 }
        $m = if ($measure -ge 0) { $measure } else { 20 }
        $c = if ($null -ne $cpuFlag) { $cpuFlag } else { $false }
        $a = if ($null -ne $allocFlag) { $allocFlag } else { $false }
        if ($c -and $a) { throw "CpuSampler and AllocSampler must not both be On in one run (separate passes)." }
        $specs.Add((New-RunSpec -Scenarios $sc -UnitCounts $un -RepeatCount $r -Warmup $w -Measure $m -Cpu $c -Alloc $a)) | Out-Null
        return $specs.ToArray()
    }

    switch ($profileName) {
        "Smoke" {
            $sc = if ($scenariosOverride) { $scenariosOverride } else { $core }
            $un = if ($unitsOverride) { $unitsOverride } else { @(24) }
            $r = if ($repeats -gt 0) { $repeats } else { 1 }
            $w = if ($warmup -ge 0) { $warmup } else { 3 }
            $m = if ($measure -ge 0) { $measure } else { 10 }
            $c = if ($null -ne $cpuFlag) { $cpuFlag } else { $true }
            $a = if ($null -ne $allocFlag) { $allocFlag } else { $false }
            if ($c -and $a) { throw "CpuSampler and AllocSampler must not both be On in one run (separate passes)." }
            $specs.Add((New-RunSpec -Scenarios $sc -UnitCounts $un -RepeatCount $r -Warmup $w -Measure $m -Cpu $c -Alloc $a)) | Out-Null
        }
        "Early" {
            $sc = if ($scenariosOverride) { $scenariosOverride } else { $core }
            $un = if ($unitsOverride) { $unitsOverride } else { @(100, 144) }
            $r = if ($repeats -gt 0) { $repeats } else { 3 }
            $w = if ($warmup -ge 0) { $warmup } else { 5 }
            $m = if ($measure -ge 0) { $measure } else { 20 }
            if ($null -ne $cpuFlag -or $null -ne $allocFlag) {
                $c = if ($null -ne $cpuFlag) { $cpuFlag } else { $false }
                $a = if ($null -ne $allocFlag) { $allocFlag } else { $false }
                if ($c -and $a) { throw "CpuSampler and AllocSampler must not both be On in one run (separate passes)." }
                $specs.Add((New-RunSpec -Scenarios $sc -UnitCounts $un -RepeatCount $r -Warmup $w -Measure $m -Cpu $c -Alloc $a)) | Out-Null
            }
            else {
                $specs.Add((New-RunSpec -Scenarios $sc -UnitCounts $un -RepeatCount $r -Warmup $w -Measure $m -Cpu $true -Alloc $false)) | Out-Null
                $specs.Add((New-RunSpec -Scenarios $sc -UnitCounts $un -RepeatCount $r -Warmup $w -Measure $m -Cpu $false -Alloc $false)) | Out-Null
            }
        }
        "Overhead" {
            $sc = if ($scenariosOverride) { $scenariosOverride } else { @("AiCombat") }
            $un = if ($unitsOverride) { $unitsOverride } else { @(24, 100) }
            $r = if ($repeats -gt 0) { $repeats } else { 3 }
            $w = if ($warmup -ge 0) { $warmup } else { 5 }
            $m = if ($measure -ge 0) { $measure } else { 20 }
            $specs.Add((New-RunSpec -Scenarios $sc -UnitCounts $un -RepeatCount $r -Warmup $w -Measure $m -Cpu $false -Alloc $false)) | Out-Null
            $specs.Add((New-RunSpec -Scenarios $sc -UnitCounts $un -RepeatCount $r -Warmup $w -Measure $m -Cpu $true -Alloc $false)) | Out-Null
        }
        "Full" {
            $sc = if ($scenariosOverride) { $scenariosOverride } else { $core }
            $un = if ($unitsOverride) { $unitsOverride } else { $null }
            $r = if ($repeats -gt 0) { $repeats } else { 3 }
            $w = if ($warmup -ge 0) { $warmup } else { 5 }
            $m = if ($measure -ge 0) { $measure } else { 20 }
            $fullFrame = @("FullFrameCombat")
            if ($null -ne $un) {
                $specs.Add((New-RunSpec -Scenarios $sc -UnitCounts $un -RepeatCount $r -Warmup $w -Measure $m -Cpu $true -Alloc $false)) | Out-Null
            }
            else {
                $nonCombat = @($sc | Where-Object { $_ -eq "Idle" -or $_ -eq "Move" })
                $combatScenarios = @($sc | Where-Object { $_ -eq "Combat" -or $_ -eq "AiCombat" })
                if ($nonCombat.Count -gt 0) {
                    $specs.Add((New-RunSpec -Scenarios $nonCombat -UnitCounts @(1, 24, 48, 100, 144) -RepeatCount $r -Warmup $w -Measure $m -Cpu $true -Alloc $false)) | Out-Null
                }
                if ($combatScenarios.Count -gt 0) {
                    $specs.Add((New-RunSpec -Scenarios $combatScenarios -UnitCounts @(2, 24, 48, 100, 144) -RepeatCount $r -Warmup $w -Measure $m -Cpu $true -Alloc $false)) | Out-Null
                }
                $specs.Add((New-RunSpec -Scenarios $fullFrame -UnitCounts @(100, 144) -RepeatCount $r -Warmup $w -Measure $m -Cpu $true -Alloc $false)) | Out-Null
            }
            $cleanScenarios = @($sc + $fullFrame | Select-Object -Unique)
            $specs.Add((New-RunSpec -Scenarios $cleanScenarios -UnitCounts @(100, 144) -RepeatCount $r -Warmup $w -Measure $m -Cpu $false -Alloc $false)) | Out-Null
        }
        "Alloc" {
            $sc = if ($scenariosOverride) { $scenariosOverride } else { @("Idle", "Combat", "AiCombat") }
            $un = if ($unitsOverride) { $unitsOverride } else { @(24, 100) }
            $r = if ($repeats -gt 0) { $repeats } else { 3 }
            $w = if ($warmup -ge 0) { $warmup } else { 5 }
            $m = if ($measure -ge 0) { $measure } else { 20 }
            $specs.Add((New-RunSpec -Scenarios $sc -UnitCounts $un -RepeatCount $r -Warmup $w -Measure $m -Cpu $false -Alloc $true)) | Out-Null
        }
    }
    return $specs.ToArray()
}

function Invoke-PerfBenchBuild {
    $version = Get-ProjectUnityVersion
    $unity = Find-UnityExe -Version $version
    if (-not $unity) { throw "Unity Editor not found (version $version)" }
    $buildDir = Join-Path $Root "TestResults\perf-audit\build"
    if (-not (Test-Path -LiteralPath $buildDir)) {
        New-Item -ItemType Directory -Path $buildDir -Force | Out-Null
    }
    $stamp = Get-Date -Format "yyyyMMdd-HHmmss"
    $log = Join-Path $buildDir ("build-{0}.log" -f $stamp)
    $unityArgs = @("-batchmode", "-quit", "-projectPath", $Root, "-executeMethod", "PerfBenchBuild.BuildWindows", "-logFile", $log)
    Write-Host ("[perf-audit] build: {0} -batchmode -quit -executeMethod PerfBenchBuild.BuildWindows" -f $unity)
    Update-HeavyLock
    $res = Start-ProcessAndWait -FilePath $unity -Arguments $unityArgs -TimeoutSeconds 2400 -WorkingDirectory $Root -StdOutPath ($log + ".stdout.log") -StdErrPath ($log + ".stderr.log")
    if ($res.TimedOut) { throw "Unity build timed out (log: $log)" }
    if ($res.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $ExePath -PathType Leaf)) {
        if (Test-Path -LiteralPath $log) {
            Write-Host "[perf-audit] build log tail:"
            Get-Content -LiteralPath $log -Tail 40 | ForEach-Object { Write-Host ("  " + $_) }
        }
        throw ("Unity build failed (exit {0}, log: {1})" -f $res.ExitCode, $log)
    }
    $meta = [ordered]@{
        builtAt = (Get-Date).ToString("o")
        buildId = $stamp
        unityPath = $unity
        log = $log
        exe = $ExePath
        scriptHash = ""
    }
    $metaPath = Join-Path $buildDir "build-meta.json"
    $meta | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $metaPath -Encoding UTF8
    Write-Host ("[perf-audit] build OK: {0} (buildId={1})" -f $ExePath, $stamp)
    return $stamp
}

function Get-BuildId {
    $metaPath = Join-Path $Root "TestResults\perf-audit\build\build-meta.json"
    if (Test-Path -LiteralPath $metaPath) {
        try {
            $meta = Get-Content -LiteralPath $metaPath -Raw | ConvertFrom-Json
            if ($meta.buildId) { return [string]$meta.buildId }
        }
        catch { }
    }
    return ""
}

function Test-RunJson {
    param($Json, $Spec, [string]$ScenarioName, [int]$UnitCount)
    $errors = New-Object System.Collections.Generic.List[string]
    if ($null -eq $Json) {
        $errors.Add("JSON is empty or unreadable") | Out-Null
        return $errors
    }
    if ([string]$Json.mode -ne $ScenarioName) { $errors.Add("mode=$($Json.mode), expected $ScenarioName") | Out-Null }
    if ([int]$Json.unitsRequested -ne $UnitCount) { $errors.Add("unitsRequested=$($Json.unitsRequested), expected $UnitCount") | Out-Null }
    if ([int]$Json.unitsSpawned -ne $UnitCount) { $errors.Add("unitsSpawned=$($Json.unitsSpawned), expected $UnitCount") | Out-Null }
    if ([int]$Json.frames -le 0) { $errors.Add("frames=$($Json.frames)") | Out-Null }
    if ([int]$Json.isEditor -eq 1) { $errors.Add("isEditor=1, expected standalone player") | Out-Null }
    $expectedCpu = if ($Spec.CpuSampler) { 1 } else { 0 }
    $expectedAlloc = if ($Spec.AllocSampler) { 1 } else { 0 }
    if ([int]$Json.cpuSampler -ne $expectedCpu) { $errors.Add("cpuSampler=$($Json.cpuSampler), expected $expectedCpu") | Out-Null }
    if ([int]$Json.allocSampler -ne $expectedAlloc) { $errors.Add("allocSampler=$($Json.allocSampler), expected $expectedAlloc") | Out-Null }
    if ([string]$Json.scene -ne "Assets/Scenes/Tests/TestArena.unity") { $errors.Add("scene=$($Json.scene), expected TestArena") | Out-Null }
    if ([int]$Json.loadoutHasWeapon -ne 1) { $errors.Add("loadoutHasWeapon=$($Json.loadoutHasWeapon)") | Out-Null }
    if ([int]$Json.armedUnitsBefore -ne [int]$Json.unitsSpawned) {
        $errors.Add("armedUnitsBefore=$($Json.armedUnitsBefore), unitsSpawned=$($Json.unitsSpawned)") | Out-Null
    }
    if ([int]$Json.aliveUnitsBefore -ne [int]$Json.unitsSpawned) {
        $errors.Add("aliveUnitsBefore=$($Json.aliveUnitsBefore), unitsSpawned=$($Json.unitsSpawned)") | Out-Null
    }
    if ([int]$Json.aliveUnitsAfter -ne [int]$Json.unitsSpawned) {
        $errors.Add("aliveUnitsAfter=$($Json.aliveUnitsAfter), unitsSpawned=$($Json.unitsSpawned)") | Out-Null
    }
    if ($ScenarioName -eq "AiCombat" -or $ScenarioName -eq "FullFrameCombat") {
        if ([int]$Json.invulnerableUnitsBefore -ne [int]$Json.unitsSpawned) {
            $errors.Add("invulnerableUnitsBefore=$($Json.invulnerableUnitsBefore), unitsSpawned=$($Json.unitsSpawned)") | Out-Null
        }
    }
    if ($ScenarioName -eq "FullFrameCombat") {
        if ([int]$Json.hudEnabled -ne 1) { $errors.Add("hudEnabled=$($Json.hudEnabled), expected 1") | Out-Null }
        if ([int]$Json.squadCount -le 0) { $errors.Add("squadCount=$($Json.squadCount), expected >0") | Out-Null }
        if ([int]$Json.squadOverlayInitialized -ne 1) { $errors.Add("squadOverlayInitialized=$($Json.squadOverlayInitialized)") | Out-Null }
        if ([int]$Json.overlayCards -le 0) { $errors.Add("overlayCards=$($Json.overlayCards), expected >0") | Out-Null }
    }
    else {
        if ([int]$Json.hudEnabled -ne 0) { $errors.Add("hudEnabled=$($Json.hudEnabled), expected 0 for $ScenarioName") | Out-Null }
        if ([int]$Json.squadCount -ne 0) { $errors.Add("squadCount=$($Json.squadCount), expected 0 for $ScenarioName") | Out-Null }
    }
    if ([int]$Json.shotsFired -lt 0) { $errors.Add("shotsFired=$($Json.shotsFired)") | Out-Null }
    if ($ScenarioName -eq "Combat" -or $ScenarioName -eq "AiCombat" -or $ScenarioName -eq "FullFrameCombat") {
        if ([int]$Json.shotsFired -le 0) { $errors.Add("shotsFired=$($Json.shotsFired) for $ScenarioName") | Out-Null }
    }
    if ($ScenarioName -eq "Idle" -or $ScenarioName -eq "Move") {
        if ([int]$Json.shotsFired -gt 0) { $errors.Add("shotsFired=$($Json.shotsFired) for $ScenarioName") | Out-Null }
    }
    if ($ScenarioName -eq "AiCombat" -or $ScenarioName -eq "FullFrameCombat") {
        $aiTicks = 0
        $schedTicks = 0
        if ($Json.work) {
            if ($Json.work.AiTicks) { $aiTicks = [double]$Json.work.AiTicks.total }
            if ($Json.work.AiSchedulerTicks) { $schedTicks = [double]$Json.work.AiSchedulerTicks.total }
        }
        if ($aiTicks -le 0) { $errors.Add("work.AiTicks.total=$aiTicks") | Out-Null }
        if ($schedTicks -le 0) { $errors.Add("work.AiSchedulerTicks.total=$schedTicks") | Out-Null }
    }
    if ($Json.frameMs -and ([double]$Json.frameMs.p95 -le 0)) {
        $errors.Add("frameMs.p95=$($Json.frameMs.p95)") | Out-Null
    }
    return $errors
}

function Get-Median {
    param($Values)
    $list = @()
    foreach ($v in $Values) {
        if ($null -ne $v) { $list += [double]$v }
    }
    if ($list.Count -eq 0) { return 0.0 }
    $sorted = @($list | Sort-Object)
    $mid = [int][math]::Floor($sorted.Count / 2)
    if ($sorted.Count % 2 -eq 1) { return [double]$sorted[$mid] }
    return ([double]$sorted[$mid - 1] + [double]$sorted[$mid]) / 2.0
}

function Get-StatsMedians {
    param($Jsons, [string]$StatName)
    $names = @("p50", "p95", "p99", "max", "avg")
    $out = [ordered]@{}
    foreach ($field in $names) {
        $vals = @()
        foreach ($j in $Jsons) {
            $stat = $j.$StatName
            if ($stat -and $null -ne $stat.$field) { $vals += [double]$stat.$field }
        }
        $out[$field] = Get-Median -Values $vals
    }
    return $out
}

function Get-GroupMedians {
    param($Runs)
    $jsons = @($Runs | ForEach-Object { $_.Json })
    $first = $jsons[0]
    $group = [ordered]@{
        scenario = $Runs[0].Scenario
        units = $Runs[0].Units
        pass = $Runs[0].PassName
        repeats = $Runs.Count
        frames = [ordered]@{ p50 = Get-Median -Values @($jsons | ForEach-Object { [double]$_.frames }) }
        frameMs = Get-StatsMedians -Jsons $jsons -StatName "frameMs"
        cpuMs = Get-StatsMedians -Jsons $jsons -StatName "cpuMs"
        gpuMs = Get-StatsMedians -Jsons $jsons -StatName "gpuMs"
        mainThreadMs = Get-StatsMedians -Jsons $jsons -StatName "mainThreadMs"
        renderThreadMs = Get-StatsMedians -Jsons $jsons -StatName "renderThreadMs"
        presentWaitMs = Get-StatsMedians -Jsons $jsons -StatName "presentWaitMs"
        gcDeltaPerFrame = Get-Median -Values @($jsons | ForEach-Object { [double]$_.gcDeltaPerFrame })
        shotsFired = Get-Median -Values @($jsons | ForEach-Object { [double]$_.shotsFired })
        activeShootersAfter = Get-Median -Values @($jsons | ForEach-Object { [double]$_.activeShootersAfter })
        screenWidth = [int]$first.screenWidth
        screenHeight = [int]$first.screenHeight
        qualityLevel = [int]$first.qualityLevel
        vSyncCount = [int]$first.vSyncCount
        targetFrameRate = [int]$first.targetFrameRate
        render = [ordered]@{
            skinnedRenderersBefore = Get-Median -Values @($jsons | ForEach-Object { [double]$_.activeSkinnedRenderersBefore })
            skinnedRenderersAfter = Get-Median -Values @($jsons | ForEach-Object { [double]$_.activeSkinnedRenderersAfter })
            materialsBefore = Get-Median -Values @($jsons | ForEach-Object { [double]$_.activeMaterialsBefore })
            materialsAfter = Get-Median -Values @($jsons | ForEach-Object { [double]$_.activeMaterialsAfter })
            verticesBefore = Get-Median -Values @($jsons | ForEach-Object { [double]$_.activeVerticesBefore })
            verticesAfter = Get-Median -Values @($jsons | ForEach-Object { [double]$_.activeVerticesAfter })
            shadowCastersBefore = Get-Median -Values @($jsons | ForEach-Object { [double]$_.activeShadowCastersBefore })
            shadowCastersAfter = Get-Median -Values @($jsons | ForEach-Object { [double]$_.activeShadowCastersAfter })
        }
    }
    $group.frameMs.perUnitP50 = if ($group.units -gt 0) { $group.frameMs.p50 / [double]$group.units } else { 0.0 }

    $cpuNames = @{}
    $allocNames = @{}
    $workNames = @{}
    foreach ($j in $jsons) {
        if ($j.cpuBuckets) { foreach ($p in $j.cpuBuckets.PSObject.Properties) { $cpuNames[$p.Name] = $true } }
        if ($j.allocBuckets) { foreach ($p in $j.allocBuckets.PSObject.Properties) { $allocNames[$p.Name] = $true } }
        if ($j.work) { foreach ($p in $j.work.PSObject.Properties) { $workNames[$p.Name] = $true } }
    }
    $cpuOut = [ordered]@{}
    foreach ($name in ($cpuNames.Keys | Sort-Object)) {
        $ms = @(); $calls = @(); $perCall = @()
        foreach ($j in $jsons) {
            if ($j.cpuBuckets -and $j.cpuBuckets.$name) {
                $b = $j.cpuBuckets.$name
                $ms += [double]$b.msPerFrame
                $calls += [double]$b.calls
                $perCall += [double]$b.msPerCall
            }
        }
        if ($ms.Count -gt 0) {
            $cpuOut[$name] = [ordered]@{ msPerFrame = Get-Median -Values $ms; calls = Get-Median -Values $calls; msPerCall = Get-Median -Values $perCall }
        }
    }
    $group.cpuBuckets = $cpuOut

    $allocOut = [ordered]@{}
    foreach ($name in ($allocNames.Keys | Sort-Object)) {
        $bpf = @(); $bt = @(); $calls = @(); $events = @()
        foreach ($j in $jsons) {
            if ($j.allocBuckets -and $j.allocBuckets.$name) {
                $b = $j.allocBuckets.$name
                $bpf += [double]$b.bytesPerFrame
                $bt += [double]$b.bytesTotal
                $calls += [double]$b.calls
                $events += [double]$b.events
            }
        }
        if ($calls.Count -gt 0) {
            $allocOut[$name] = [ordered]@{
                bytesPerFrame = Get-Median -Values $bpf
                bytesTotal = Get-Median -Values $bt
                calls = Get-Median -Values $calls
                events = Get-Median -Values $events
            }
        }
    }
    $group.allocBuckets = $allocOut

    $workOut = [ordered]@{}
    foreach ($name in ($workNames.Keys | Sort-Object)) {
        $total = @(); $perFrame = @(); $perSec = @()
        foreach ($j in $jsons) {
            if ($j.work -and $j.work.$name) {
                $w = $j.work.$name
                $total += [double]$w.total
                $perFrame += [double]$w.perFrame
                $perSec += [double]$w.perSec
            }
        }
        $medTotal = Get-Median -Values $total
        if ($medTotal -ne 0) {
            $workOut[$name] = [ordered]@{ total = $medTotal; perFrame = Get-Median -Values $perFrame; perSec = Get-Median -Values $perSec }
        }
    }
    $group.work = $workOut
    return $group
}

function Get-TopString {
    param($Map, [string]$Field, [string]$Suffix, [int]$Limit)
    $items = @()
    foreach ($p in $Map.GetEnumerator()) {
        $val = [double]$p.Value.$Field
        if ($val -gt 0) { $items += [pscustomobject]@{ Name = $p.Key; Value = $val } }
    }
    $sorted = @($items | Sort-Object Value -Descending | Select-Object -First $Limit)
    return (($sorted | ForEach-Object { "{0}={1}{2}" -f $_.Name, $_.Value.ToString("0.###", $Invariant), $Suffix }) -join ", ")
}

function Invoke-PerfBenchRuns {
    param($Specs, [string]$RunRoot, [string]$Commit, [string]$BuildId)
    $runs = New-Object System.Collections.Generic.List[object]
    $runDir = Join-Path $RunRoot "runs"
    if (-not (Test-Path -LiteralPath $runDir)) {
        New-Item -ItemType Directory -Path $runDir -Force | Out-Null
    }
    $totalRuns = 0
    foreach ($spec in $Specs) {
        foreach ($scenario in $spec.Scenarios) {
            foreach ($n in $spec.Units) {
                $totalRuns += $spec.Repeats
            }
        }
    }
    $runIndex = 0
    foreach ($spec in $Specs) {
        foreach ($scenario in $spec.Scenarios) {
            foreach ($n in $spec.Units) {
                for ($repeat = 1; $repeat -le $spec.Repeats; $repeat++) {
                    $runIndex++
                    Update-HeavyLock
                    $runId = "{0}_n{1}_{2}_r{3}" -f $scenario, $n, $spec.PassName, $repeat
                    $jsonPath = Join-Path $runDir ($runId + ".json")
                    $logPath = Join-Path $runDir ($runId + ".log")
                    if (Test-Path -LiteralPath $jsonPath) { Remove-Item -LiteralPath $jsonPath -Force }
                    $argsList = @(
                        "-screen-width", "1024",
                        "-screen-height", "768",
                        "-screen-fullscreen", "0",
                        "-perfBench",
                        "-perfBenchMode", $scenario,
                        "-perfBenchUnits", [string]$n,
                        "-perfBenchWarmup", (Format-Num $spec.WarmupSeconds),
                        "-perfBenchMeasure", (Format-Num $spec.MeasureSeconds),
                        "-perfBenchOutput", $jsonPath,
                        "-perfBenchCpuSampler", $(if ($spec.CpuSampler) { "1" } else { "0" }),
                        "-perfBenchAllocSampler", $(if ($spec.AllocSampler) { "1" } else { "0" }),
                        "-perfBenchCommit", $Commit,
                        "-perfBenchBuildId", $BuildId,
                        "-logFile", $logPath
                    )
                    $timeout = [int]([math]::Ceiling($spec.WarmupSeconds + $spec.MeasureSeconds + 180))
                    Write-Host ("[perf-audit] run {0}/{1}: {2} n={3} pass={4} rep={5}/{6}" -f $runIndex, $totalRuns, $scenario, $n, $spec.PassName, $repeat, $spec.Repeats)
                    $procResult = Start-ProcessAndWait -FilePath $ExePath -Arguments $argsList -TimeoutSeconds $timeout -WorkingDirectory $Root -StdOutPath ($logPath + ".stdout.log") -StdErrPath ($logPath + ".stderr.log")
                    if ($procResult.TimedOut) {
                        throw ("Run {0} timed out after {1}s (log: {2})" -f $runId, $timeout, $logPath)
                    }
                    if ($procResult.ExitCode -ne 0) {
                        if (Test-Path -LiteralPath $logPath) {
                            Get-Content -LiteralPath $logPath -Tail 20 | ForEach-Object { Write-Host ("  " + $_) }
                        }
                        throw ("Run {0} exited with code {1}" -f $runId, $procResult.ExitCode)
                    }
                    if (-not (Test-Path -LiteralPath $jsonPath -PathType Leaf)) {
                        throw ("Run {0} produced no JSON (log: {1})" -f $runId, $logPath)
                    }
                    $json = $null
                    try {
                        $json = Get-Content -LiteralPath $jsonPath -Raw | ConvertFrom-Json
                    }
                    catch {
                        throw ("Run {0} JSON parse failed: {1}" -f $runId, $_.Exception.Message)
                    }
                    $errors = Test-RunJson -Json $json -Spec $spec -ScenarioName $scenario -UnitCount $n
                    if ($errors.Count -gt 0) {
                        if (Test-Path -LiteralPath $logPath) {
                            Get-Content -LiteralPath $logPath -Tail 20 | ForEach-Object { Write-Host ("  " + $_) }
                        }
                        throw ("Run {0} validation failed: {1}" -f $runId, (($errors | ForEach-Object { [string]$_ }) -join "; "))
                    }
                    $runs.Add([pscustomobject]@{
                        RunId = $runId
                        Scenario = $scenario
                        Units = $n
                        PassName = $spec.PassName
                        Repeat = $repeat
                        Json = $json
                        JsonPath = $jsonPath
                        LogPath = $logPath
                        Spec = $spec
                    }) | Out-Null
                    Write-Host ("  frameP50={0}ms frameP95={1}ms gcDelta/frame={2} shots={3} armed={4}/{5}" -f `
                        (Format-Num ([double]$json.frameMs.p50)), (Format-Num ([double]$json.frameMs.p95)), `
                        (Format-Num ([double]$json.gcDeltaPerFrame)), [int]$json.shotsFired, [int]$json.armedUnitsBefore, [int]$json.unitsSpawned)
                }
            }
        }
    }
    return $runs.ToArray()
}

function Write-Outputs {
    param($Runs, $Specs, [string]$RunRoot, [string]$TagResolved, [string]$ProfileName, [string]$Commit, [string]$BuildId, $DirtyFiles)
    $grouped = @{}
    foreach ($run in $Runs) {
        $key = "{0}|{1}|{2}" -f $run.Scenario, $run.Units, $run.PassName
        if (-not $grouped.ContainsKey($key)) { $grouped[$key] = New-Object System.Collections.Generic.List[object] }
        $grouped[$key].Add($run) | Out-Null
    }
    $groups = New-Object System.Collections.Generic.List[object]
    foreach ($key in ($grouped.Keys | Sort-Object)) {
        $groups.Add((Get-GroupMedians -Runs $grouped[$key].ToArray())) | Out-Null
    }
    $first = $Runs[0].Json
    $warningsList = New-Object System.Collections.Generic.List[string]
    foreach ($run in $Runs) {
        $j = $run.Json
        if (([int]$j.screenWidth -ne 1024 -or [int]$j.screenHeight -ne 768)) {
            $warningsList.Add("$($run.RunId): screen=$($j.screenWidth)x$($j.screenHeight) (requested 1024x768)") | Out-Null
        }
        if ([int]$j.armedUnitsAfter -lt [int]$j.unitsSpawned) {
            $warningsList.Add("$($run.RunId): armedUnitsAfter=$($j.armedUnitsAfter)/$($j.unitsSpawned)") | Out-Null
        }
    }

    $runList = New-Object System.Collections.Generic.List[object]
    foreach ($run in $Runs) {
        $runList.Add([ordered]@{
            runId = $run.RunId
            scenario = $run.Scenario
            units = $run.Units
            pass = $run.PassName
            repeat = $run.Repeat
            json = $run.JsonPath.Substring($Root.Length + 1).Replace("\", "/")
            log = $run.LogPath.Substring($Root.Length + 1).Replace("\", "/")
            frameP50 = [double]$run.Json.frameMs.p50
            frameP95 = [double]$run.Json.frameMs.p95
            gcDeltaPerFrame = [double]$run.Json.gcDeltaPerFrame
            shotsFired = [int]$run.Json.shotsFired
            armedUnitsBefore = [int]$run.Json.armedUnitsBefore
            armedUnitsAfter = [int]$run.Json.armedUnitsAfter
        }) | Out-Null
    }

    $dirtyArray = @($DirtyFiles | Where-Object { $_ })
    $summary = [ordered]@{
        tool = "perf-audit"
        schema = 1
        generatedAt = (Get-Date).ToString("o")
        tag = $TagResolved
        profile = $ProfileName
        commit = $Commit
        buildId = $BuildId
        dirtyContentFiles = $dirtyArray
        environment = [ordered]@{
            scene = [string]$first.scene
            unityVersion = [string]$first.unityVersion
            applicationVersion = [string]$first.applicationVersion
            buildGuid = [string]$first.buildGuid
            deviceName = [string]$first.deviceName
            deviceType = [string]$first.deviceType
            processor = [string]$first.processor
            processorCount = [int]$first.processorCount
            systemMemoryMB = [int]$first.systemMemoryMB
            graphicsMemoryMB = [int]$first.graphicsMemoryMB
            operatingSystem = [string]$first.operatingSystem
            screenWidth = [int]$first.screenWidth
            screenHeight = [int]$first.screenHeight
            qualityLevel = [int]$first.qualityLevel
            qualityName = [string]$first.qualityName
            vSyncCount = [int]$first.vSyncCount
            targetFrameRate = [int]$first.targetFrameRate
        }
        parameters = [ordered]@{
            scenarios = @($Specs | ForEach-Object { $_.Scenarios }) | Select-Object -Unique
            units = @($Specs | ForEach-Object { $_.Units }) | Select-Object -Unique
            repeats = @($Specs | ForEach-Object { $_.Repeats }) | Select-Object -Unique
            warmupSeconds = @($Specs | ForEach-Object { $_.WarmupSeconds }) | Select-Object -Unique
            measureSeconds = @($Specs | ForEach-Object { $_.MeasureSeconds }) | Select-Object -Unique
        }
        validation = [ordered]@{ failedRuns = 0; warnings = $warningsList.ToArray() }
        groups = $groups.ToArray()
        runs = $runList.ToArray()
    }
    $summaryJson = $summary | ConvertTo-Json -Depth 14
    $summaryJsonPath = Join-Path $RunRoot "summary.json"
    [System.IO.File]::WriteAllText($summaryJsonPath, $summaryJson, (New-Object System.Text.UTF8Encoding($false)))

    $md = New-Object System.Text.StringBuilder
    [void]$md.AppendLine("# PerformanceAudit summary: $TagResolved")
    [void]$md.AppendLine("")
    [void]$md.AppendLine(("- generatedAt: {0}" -f $summary.generatedAt))
    [void]$md.AppendLine(("- profile: {0}; commit: {1}; buildId: {2}; dirtyContentFiles: {3}" -f $ProfileName, $Commit, $BuildId, $dirtyArray.Count))
    [void]$md.AppendLine(("- stand: {0}; unity {1}; build {2}" -f $first.scene, $first.unityVersion, $first.buildGuid))
    [void]$md.AppendLine(("- machine: {0}; {1} cores; RAM {2} MB; GPU {3} ({4} MB); OS {5}" -f $first.processor, $first.processorCount, $first.systemMemoryMB, $first.deviceName, $first.graphicsMemoryMB, $first.operatingSystem))
    [void]$md.AppendLine(("- screen: {0}x{1}; quality {2} ({3}); vSync {4}; targetFrameRate {5}" -f $first.screenWidth, $first.screenHeight, $first.qualityLevel, $first.qualityName, $first.vSyncCount, $first.targetFrameRate))
    [void]$md.AppendLine("")
    [void]$md.AppendLine("## Groups (medians over repeats)")
    [void]$md.AppendLine("")
    [void]$md.AppendLine("| scenario | N | pass | reps | frame p50/p95/p99/max | cpuMs p95 | gpuMs p95 | mainMs p95 | GC B/frame | shots |")
    [void]$md.AppendLine("|---|---|---|---|---|---|---|---|---|---|")
    foreach ($g in $groups) {
        $line = "| {0} | {1} | {2} | {3} | {4}/{5}/{6}/{7} | {8} | {9} | {10} | {11} | {12} |" -f `
            $g.scenario, $g.units, $g.pass, $g.repeats, `
            (Format-Num $g.frameMs.p50), (Format-Num $g.frameMs.p95), (Format-Num $g.frameMs.p99), (Format-Num $g.frameMs.max), `
            (Format-Num $g.cpuMs.p95), (Format-Num $g.gpuMs.p95), (Format-Num $g.mainThreadMs.p95), `
            (Format-Num $g.gcDeltaPerFrame), (Format-Num $g.shotsFired)
        [void]$md.AppendLine($line)
    }
    [void]$md.AppendLine("")
    [void]$md.AppendLine("## Top CPU buckets (median ms/frame)")
    [void]$md.AppendLine("")
    foreach ($g in $groups) {
        $top = Get-TopString -Map $g.cpuBuckets -Field "msPerFrame" -Suffix "ms" -Limit 8
        if (-not $top) { $top = "(no cpu sampler data)" }
        [void]$md.AppendLine(("- {0} n={1} {2}: {3}" -f $g.scenario, $g.units, $g.pass, $top))
    }
    [void]$md.AppendLine("")
    [void]$md.AppendLine("## Top alloc buckets (median bytes/frame)")
    [void]$md.AppendLine("")
    foreach ($g in $groups) {
        $topAlloc = Get-TopString -Map $g.allocBuckets -Field "bytesPerFrame" -Suffix "B" -Limit 8
        if (-not $topAlloc) { $topAlloc = "(no alloc sampler data)" }
        [void]$md.AppendLine(("- {0} n={1} {2}: {3}" -f $g.scenario, $g.units, $g.pass, $topAlloc))
    }
    [void]$md.AppendLine("")
    [void]$md.AppendLine("## Warnings")
    [void]$md.AppendLine("")
    if ($warningsList.Count -eq 0) {
        [void]$md.AppendLine("- none")
    }
    else {
        foreach ($w in $warningsList) { [void]$md.AppendLine(("- " + $w)) }
    }
    $summaryMdPath = Join-Path $RunRoot "summary.md"
    [System.IO.File]::WriteAllText($summaryMdPath, $md.ToString(), (New-Object System.Text.UTF8Encoding($false)))

    Write-Host ("[perf-audit] summary: " + $summaryJsonPath)
    Write-Host ("[perf-audit] summary: " + $summaryMdPath)
    if ($warningsList.Count -gt 0) {
        Write-Host ("[perf-audit] warnings ({0}):" -f $warningsList.Count)
        foreach ($w in $warningsList) { Write-Host ("  WARN: " + $w) }
    }

    if (-not $NoCopy) {
        $destDir = Join-Path $Root ("_Docs\Metrics\PerformanceAudit\" + $TagResolved)
        if (Test-Path -LiteralPath $destDir) {
            throw ("Summary destination already exists (baseline is never overwritten): " + $destDir)
        }
        New-Item -ItemType Directory -Path $destDir -Force | Out-Null
        Copy-Item -LiteralPath $summaryJsonPath -Destination (Join-Path $destDir "summary.json")
        Copy-Item -LiteralPath $summaryMdPath -Destination (Join-Path $destDir "summary.md")
        Write-Host ("[perf-audit] copied small summaries to " + $destDir.Substring($Root.Length + 1))
    }
    return [pscustomobject]@{
        SummaryJsonPath = $summaryJsonPath
        SummaryMdPath = $summaryMdPath
        GroupCount = $groups.Count
    }
}

# ---------------------------------------------------------------------------
# Heavy main
# ---------------------------------------------------------------------------

$exitCode = 0
$lockTaken = $false
try {
    $profileName = if ($Profile) { $Profile } else { "AdHoc" }
    if (-not $Tag) {
        $Tag = ("{0}-{1}" -f $profileName.ToLower(), (Get-Date -Format "yyyyMMdd-HHmmss"))
    }
    if ($Tag -match '[^A-Za-z0-9._-]' -or $Tag -match '\.\.') {
        throw "Invalid -Tag (use [A-Za-z0-9._-]): $Tag"
    }
    $destCheck = Join-Path $Root ("_Docs\Metrics\PerformanceAudit\" + $Tag)
    if (-not $NoCopy -and (Test-Path -LiteralPath $destCheck)) {
        throw "Summary destination already exists (baseline is never overwritten): $destCheck"
    }

    $specs = @(Get-RunSpecs)
    $commit = Get-GitText -GitArgs @("rev-parse", "HEAD")
    $dirtyFiles = @(Get-GitDirtyFiles | Where-Object { $_ })
    if ($dirtyFiles.Count -gt 0) {
        Write-Host ("[perf-audit] note: worktree content dirty ({0} file(s)); recorded in metadata" -f $dirtyFiles.Count)
        $dirtyFiles | Select-Object -First 20 | ForEach-Object { Write-Host ("  dirty: " + $_) }
    }

    $lockNote = "perf-audit {0} {1}" -f $profileName, $Tag
    if (-not (Acquire-HeavyLock -Note $lockNote)) {
        throw "heavy lock is held by another project (see $LockPath)"
    }
    $lockTaken = $true
    Write-Host ("[perf-audit] lock acquired: {0}" -f $LockPath)

    $timestamp = Get-Date -Format "yyyyMMdd-HHmmss"
    $runRoot = Join-Path $Root ("TestResults\perf-audit\" + $timestamp + "\" + $profileName)
    if (-not (Test-Path -LiteralPath $runRoot)) {
        New-Item -ItemType Directory -Path $runRoot -Force | Out-Null
    }

    $buildId = Get-BuildId
    if ($Build) {
        $buildId = Invoke-PerfBenchBuild
    }
    else {
        if (-not (Test-Path -LiteralPath $ExePath -PathType Leaf)) {
            throw "PerfBench build not found: $ExePath (run with -Build once)"
        }
    }
    Update-HeavyLock

    $runRequested = [bool]($Profile -or $Scenario -or $Units -or ($Repeats -gt 0) -or $CpuSampler -or $AllocSampler)
    if (-not $runRequested) {
        if ($Build) {
            Write-Host "[perf-audit] OK: build only"
        }
        else {
            throw "Nothing to run: pass -Profile/-Scenario/-Units or -Build."
        }
    }
    else {
        Write-Host ("[perf-audit] profile={0} tag={1}; runs root: {2}" -f $profileName, $Tag, $runRoot.Substring($Root.Length + 1))
        foreach ($spec in $specs) {
            Write-Host ("  spec pass={0} scenarios={1} units={2} repeats={3} warmup={4}s measure={5}s" -f `
                $spec.PassName, ($spec.Scenarios -join ","), ($spec.Units -join ","), $spec.Repeats, `
                (Format-Num $spec.WarmupSeconds), (Format-Num $spec.MeasureSeconds))
        }

        $runs = @(Invoke-PerfBenchRuns -Specs $specs -RunRoot $runRoot -Commit $commit -BuildId $buildId)
        if ($runs.Count -eq 0) { throw "No runs were executed" }
        $outInfo = Write-Outputs -Runs $runs -Specs $specs -RunRoot $runRoot -TagResolved $Tag -ProfileName $profileName -Commit $commit -BuildId $buildId -DirtyFiles $dirtyFiles
        Write-Host ("[perf-audit] OK: runs={0} groups={1}" -f $runs.Count, $outInfo.GroupCount)
    }
}
catch {
    Write-Host ("perf-audit FAIL: " + $_.Exception.Message)
    if ($_.ScriptStackTrace) { Write-Host ("  at " + $_.ScriptStackTrace) }
    $exitCode = 1
}
finally {
    if ($lockTaken) {
        Release-HeavyLock
        Write-Host "[perf-audit] lock released"
    }
}
exit $exitCode
