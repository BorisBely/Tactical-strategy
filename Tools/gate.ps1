[CmdletBinding()]
param(
    [switch]$EditModeOnly,
    [switch]$PlayModeOnly,
    [string]$Filter = "",
    [string]$UnityPath = "",
    [string]$ProjectPath = "",
    [string]$BaseRef = ""
)

$ErrorActionPreference = "Stop"

if ($EditModeOnly -and $PlayModeOnly) {
    throw "Use either -EditModeOnly or -PlayModeOnly, not both."
}
if (-not $ProjectPath) {
    $ProjectPath = Split-Path -Parent $PSScriptRoot
}
$ProjectPath = (Resolve-Path -LiteralPath $ProjectPath).Path

function Get-ProjectUnityVersion {
    $versionFile = Join-Path $ProjectPath "ProjectSettings\ProjectVersion.txt"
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
            $direct = Join-Path $root "Editor\Unity.exe"
            $candidates.Add($direct)
        }
    }

    foreach ($c in $candidates) {
        if ($c -and (Test-Path -LiteralPath $c)) {
            return (Resolve-Path -LiteralPath $c).Path
        }
    }
    return $null
}

function Read-TestXml {
    param([string]$Path)
    $result = [ordered]@{
        exists = $false
        parseError = ""
        total = 0
        passed = 0
        failed = 0
        skipped = 0
        inconclusive = 0
        result = ""
        failedTests = @()
        skippedTests = @()
    }
    if (-not (Test-Path -LiteralPath $Path)) {
        $result.parseError = "test result XML not found"
        return $result
    }
    $result.exists = $true
    try {
        $doc = New-Object System.Xml.XmlDocument
        $doc.Load($Path)
        $root = $doc.DocumentElement
        if ($root -and $root.Name -eq "test-run") {
            $total = $root.GetAttribute("total")
            $passed = $root.GetAttribute("passed")
            $failed = $root.GetAttribute("failed")
            $skipped = $root.GetAttribute("skipped")
            $inconclusive = $root.GetAttribute("inconclusive")
            $overall = $root.GetAttribute("result")
            if ($total -ne "") { $result.total = [int]$total }
            if ($passed -ne "") { $result.passed = [int]$passed }
            if ($failed -ne "") { $result.failed = [int]$failed }
            if ($skipped -ne "") { $result.skipped = [int]$skipped }
            if ($inconclusive -ne "") { $result.inconclusive = [int]$inconclusive }
            $result.result = $overall
            $failedNodes = $doc.SelectNodes("//test-case[@result='Failed']")
            if ($failedNodes) {
                $result.failedTests = @($failedNodes | ForEach-Object { $_.GetAttribute("name") } | Select-Object -First 50)
            }
            $skippedNodes = $doc.SelectNodes("//test-case[@result='Skipped']")
            if ($skippedNodes) {
                $result.skippedTests = @($skippedNodes | ForEach-Object { $_.GetAttribute("name") } | Select-Object -First 50)
            }
        }
        else {
            $result.parseError = "unexpected XML root element"
        }
    }
    catch {
        $result.parseError = $_.Exception.Message
    }
    return $result
}

function Invoke-TestPlatform {
    param(
        [string]$UnityExe,
        [string]$Platform,
        [string]$PlatformArg,
        [string]$OutputDir,
        [string]$Filter
    )

    $xmlPath = Join-Path $OutputDir ("{0}.xml" -f $Platform)
    $logPath = Join-Path $OutputDir ("{0}.log" -f $Platform)

    $unityArgs = @("-batchmode")
    if ($Platform -eq "editmode") {
        $unityArgs += "-nographics"
    }
    else {
        $unityArgs += "-force-d3d11"
    }
    $unityArgs += @(
        "-projectPath", $ProjectPath,
        "-runTests",
        "-testPlatform", $PlatformArg,
        "-testResults", $xmlPath,
        "-logFile", $logPath
    )
    if ($Filter) {
        $unityArgs += @("-testFilter", $Filter)
    }

    Write-Host ("[{0}] Running: {1} {2}" -f $Platform, $UnityExe, ($unityArgs -join " "))
    & $UnityExe @unityArgs | Out-Null
    $exitCode = $LASTEXITCODE

    $parsed = Read-TestXml -Path $xmlPath
    $ok = ($exitCode -eq 0) -and $parsed.exists -and (-not $parsed.parseError) -and ($parsed.total -gt 0) -and ($parsed.failed -eq 0) -and ($parsed.skipped -eq 0) -and ($parsed.inconclusive -eq 0) -and ($parsed.result -eq "Passed")

    return [ordered]@{
        platform = $Platform
        ran = $true
        command = ("{0} {1}" -f $UnityExe, ($unityArgs -join " "))
        exitCode = $exitCode
        xml = $xmlPath
        log = $logPath
        exists = $parsed.exists
        parseError = $parsed.parseError
        total = $parsed.total
        passed = $parsed.passed
        failed = $parsed.failed
        skipped = $parsed.skipped
        inconclusive = $parsed.inconclusive
        result = $parsed.result
        failedTests = $parsed.failedTests
        skippedTests = $parsed.skippedTests
        success = $ok
    }
}

$version = Get-ProjectUnityVersion
$resolvedUnity = Find-UnityExe -ExplicitPath $UnityPath -Version $version
if (-not $resolvedUnity) {
    throw ("Unity executable not found. Pass -UnityPath or set UNITY_PATH. Project version: {0}" -f $version)
}

$timestamp = Get-Date -Format "yyyyMMdd-HHmmss"
$outputDir = Join-Path $ProjectPath ("TestResults\gate\{0}" -f $timestamp)
New-Item -ItemType Directory -Force -Path $outputDir | Out-Null

$platforms = [ordered]@{}

if (-not $PlayModeOnly) {
    $platforms.editmode = Invoke-TestPlatform -UnityExe $resolvedUnity -Platform "editmode" -PlatformArg "EditMode" -OutputDir $outputDir -Filter $Filter
}
else {
    $platforms.editmode = [ordered]@{ platform = "editmode"; ran = $false; success = $true; total = 0 }
}

if (-not $EditModeOnly) {
    $platforms.playmode = Invoke-TestPlatform -UnityExe $resolvedUnity -Platform "playmode" -PlatformArg "PlayMode" -OutputDir $outputDir -Filter $Filter
}
else {
    $platforms.playmode = [ordered]@{ platform = "playmode"; ran = $false; success = $true; total = 0 }
}

$changedTestFiles = @()
$previousErrorAction = $ErrorActionPreference
try {
    $ErrorActionPreference = "Continue"
    $allTestChanges = @()
    if ($BaseRef) {
        $committed = @(& git -C $ProjectPath diff --name-only ("{0}..HEAD" -f $BaseRef) -- Assets/_Tests 2>$null)
        $allTestChanges += $committed
    }
    $diffFiles = @(& git -C $ProjectPath diff --name-only HEAD -- Assets/_Tests 2>$null)
    $untrackedFiles = @(& git -C $ProjectPath ls-files --others --exclude-standard -- Assets/_Tests 2>$null)
    $allTestChanges += $diffFiles
    $allTestChanges += $untrackedFiles
    $changedTestFiles = @($allTestChanges | Where-Object { $_ -is [string] } | ForEach-Object { $_.Trim() } | Where-Object { $_ } | Sort-Object -Unique)
}
catch { }
finally { $ErrorActionPreference = $previousErrorAction }

$previousSummary = $null
$previousSummaryPath = $null
$gateRoot = Join-Path $ProjectPath "TestResults\gate"
if (Test-Path -LiteralPath $gateRoot) {
    $prevFiles = Get-ChildItem -LiteralPath $gateRoot -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -ne $outputDir } |
        Sort-Object LastWriteTime -Descending
    foreach ($dir in $prevFiles) {
        $candidate = Join-Path $dir.FullName "summary.json"
        if (Test-Path -LiteralPath $candidate) {
            try {
                $previousSummary = Get-Content -LiteralPath $candidate -Raw -Encoding UTF8 | ConvertFrom-Json
                $previousSummaryPath = $candidate
                break
            }
            catch { }
        }
    }
}

$decreased = $false
foreach ($name in @("editmode", "playmode")) {
    $current = $platforms[$name]
    if (-not $current.ran) { continue }
    $prevTotal = $null
    if ($previousSummary -and $previousSummary.platforms -and $previousSummary.platforms.$name -and $previousSummary.platforms.$name.ran -and ($previousSummary.filter -eq $Filter)) {
        $prevTotal = [int]$previousSummary.platforms.$name.total
    }
    else {
        $baselineXml = Join-Path $ProjectPath ("_Docs\Metrics\baseline\{0}.xml" -f $name)
        if ((Test-Path -LiteralPath $baselineXml) -and (-not $Filter)) {
            $baseline = Read-TestXml -Path $baselineXml
            if ($baseline.exists -and (-not $baseline.parseError)) { $prevTotal = [int]$baseline.total }
        }
    }
    $current["previousTotal"] = $prevTotal
    if ($null -ne $prevTotal -and $current.total -lt $prevTotal) { $decreased = $true }
}

$overallSuccess = ($platforms.editmode.success -and $platforms.playmode.success) -and (-not $decreased)

$summary = [ordered]@{
    timestamp = (Get-Date).ToString("o")
    projectPath = $ProjectPath
    unityPath = $resolvedUnity
    unityVersion = $version
    filter = $Filter
    baseRef = $BaseRef
    outputDir = $outputDir
    platforms = $platforms
    changedTestFiles = $changedTestFiles
    testsDecreased = $decreased
    previousSummary = $previousSummaryPath
    success = $overallSuccess
}

$summaryPath = Join-Path $outputDir "summary.json"
$json = $summary | ConvertTo-Json -Depth 8
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText($summaryPath, $json, $utf8NoBom)

Write-Host ""
Write-Host ("Gate summary: {0}" -f $summaryPath)
foreach ($name in @("editmode", "playmode")) {
    $p = $platforms[$name]
    if (-not $p.ran) { Write-Host ("[{0}] not run" -f $name); continue }
    Write-Host ("[{0}] exit={1} total={2} passed={3} failed={4} skipped={5} result='{6}' success={7}" -f $name, $p.exitCode, $p.total, $p.passed, $p.failed, $p.skipped, $p.result, $p.success)
    if ($p.parseError) { Write-Host ("[{0}] parseError: {1}" -f $name, $p.parseError) }
    if ($p.failedTests -and $p.failedTests.Count -gt 0) {
        Write-Host ("[{0}] failed tests: {1}" -f $name, ($p.failedTests -join ", "))
    }
    if ($p.skippedTests -and $p.skippedTests.Count -gt 0) {
        Write-Host ("[{0}] skipped tests: {1}" -f $name, ($p.skippedTests -join ", "))
    }
}
if ($changedTestFiles.Count -gt 0) {
    Write-Host ("Changed test files vs HEAD ({0}): {1}" -f $changedTestFiles.Count, ($changedTestFiles -join ", "))
}
else {
    Write-Host "Changed test files vs HEAD: none"
}
if ($decreased) { Write-Host "FAIL: test count decreased compared with previous summary/baseline" }

if ($overallSuccess) {
    exit 0
}
else {
    exit 1
}
