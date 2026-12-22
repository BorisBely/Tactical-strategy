<#
.SYNOPSIS
  Performance audit helper: light registry checks (-Check), later standalone
  PerfBench build/run/aggregation (stage 2).

.DESCRIPTION
  -Check (default when no build/profile is requested) is light, runs without
  Unity and validates:
    * _Docs/PERFORMANCE_AUDIT.md structure (sections 1..7, UTF-8, no BOM);
    * MECH-* registry rows: columns, unique IDs, all subsystem groups present,
      recognized status tokens, evidence for measured rows;
    * file references inside the registry;
    * ticking components (Update/LateUpdate/FixedUpdate) enabled on active
      objects in Unit.prefab and the active/test scenes are mentioned in the
      registry;
    * warnings for stale rows (stale token, or measured row whose active path
      changed in git after its recorded commit).
  Exit code is non-zero only for structural failures. Warnings do not fail.

  Heavy build/run options are reserved for stage 2 and fail explicitly now.
#>
[CmdletBinding()]
param(
    [switch]$Check,
    [switch]$Build,
    [switch]$SkipBuild,
    [ValidateSet("Smoke", "Early", "Full", "Alloc")]
    [string]$Profile = "",
    [string]$Scenario = "All",
    [string]$Units = "",
    [int]$Repeats = 3,
    [double]$WarmupSeconds = 5,
    [double]$MeasureSeconds = 20,
    [ValidateSet("On", "Off")]
    [string]$CpuSampler = "Off",
    [ValidateSet("On", "Off")]
    [string]$AllocSampler = "Off",
    [string]$Tag = "",
    [string]$Root = ""
)

$ErrorActionPreference = "Stop"

if (-not $Root) {
    $Root = Split-Path -Parent $PSScriptRoot
}
$Root = (Resolve-Path -LiteralPath $Root).Path

if (-not $Check -and ($Build -or $SkipBuild -or $Profile -or $Tag)) {
    Write-Host "perf-audit: build/run profiles are implemented in stage 2 of the PerformanceAudit plan."
    exit 2
}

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
    $statusCounts = @{}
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
        $group = ""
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
                if (-not $statusCounts.ContainsKey($s)) { $statusCounts[$s] = 0 }
                $statusCounts[$s]++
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
            $measuredRows.Add([pscustomobject]@{ Id = $id; StatusCell = $statusCell; ActivePath = $cells[2]; Trigger = $cells[3] }) | Out-Null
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

    $gitAvailable = $false
    try {
        $null = & git -C $Root rev-parse --is-inside-work-tree 2>$null
        $gitAvailable = ($LASTEXITCODE -eq 0)
    }
    catch { $gitAvailable = $false }

    if ($gitAvailable) {
        foreach ($row in $measuredRows) {
            $hashMatch = [regex]::Match($row.StatusCell, "\b[0-9a-f]{7,40}\b")
            if (-not $hashMatch.Success) { continue }
            $hash = $hashMatch.Value
            $paths = [regex]::Matches($row.ActivePath, "Assets/[A-Za-z0-9_./-]+\.(?:cs|prefab|unity|asset|anim|mat)") |
                ForEach-Object { $_.Value } | Sort-Object -Unique
            foreach ($p in $paths) {
                $log = & git -C $Root log --oneline "$hash..HEAD" -- $p 2>$null
                if ($log) {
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

Invoke-RegistryCheck
exit 0
