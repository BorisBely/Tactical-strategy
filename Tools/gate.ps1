[CmdletBinding()]
param(
    [switch]$EditModeOnly,
    [switch]$PlayModeOnly,
    [ValidateSet("full", "quick")]
    [string]$Tier = "quick",
    [string]$Filter = "",
    [string]$UnityPath = "",
    [string]$ProjectPath = "",
    [string]$BaseRef = ""
)

$ErrorActionPreference = "Stop"

if ($EditModeOnly -and $PlayModeOnly) {
    throw "Use either -EditModeOnly or -PlayModeOnly, not both."
}
if ($Filter -and $PSBoundParameters.ContainsKey("Tier") -and $Tier -eq "quick") {
    throw "Use -Filter for a targeted run (Long is not excluded); -Tier quick cannot be combined with -Filter."
}
$effectiveTier = if ($Filter) { "targeted" } else { $Tier }
$isPartial = [bool]($EditModeOnly -or $PlayModeOnly)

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

function Convert-ToSeconds {
    param($Value)
    if ($null -eq $Value) { return 0.0 }
    $text = ([string]$Value).Trim().Replace(",", ".")
    $parsed = 0.0
    if ([double]::TryParse($text, [System.Globalization.NumberStyles]::Float, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$parsed)) {
        return $parsed
    }
    return 0.0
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
        durationSeconds = 0.0
        failedTests = @()
        skippedTests = @()
        testCases = @()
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
            $result.durationSeconds = Convert-ToSeconds ($root.GetAttribute("duration"))
            $failedNodes = $doc.SelectNodes("//test-case[@result='Failed']")
            if ($failedNodes) {
                $result.failedTests = @($failedNodes | ForEach-Object { $_.GetAttribute("name") } | Select-Object -First 50)
            }
            $skippedNodes = $doc.SelectNodes("//test-case[@result='Skipped']")
            if ($skippedNodes) {
                $result.skippedTests = @($skippedNodes | ForEach-Object { $_.GetAttribute("name") } | Select-Object -First 50)
            }
            $cases = $doc.SelectNodes("//test-case")
            $list = New-Object System.Collections.Generic.List[object]
            if ($cases) {
                foreach ($node in $cases) {
                    $list.Add([pscustomobject]@{
                        name = $node.GetAttribute("name")
                        fullname = $node.GetAttribute("fullname")
                        classname = $node.GetAttribute("classname")
                        methodname = $node.GetAttribute("methodname")
                        durationSeconds = Convert-ToSeconds ($node.GetAttribute("duration"))
                        result = $node.GetAttribute("result")
                    })
                }
            }
            $result.testCases = $list.ToArray()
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

function Get-LongMarkupFromFile {
    param([string]$Path)
    $fixtures = New-Object System.Collections.Generic.List[string]
    $tests = New-Object System.Collections.Generic.List[string]
    if (-not (Test-Path -LiteralPath $Path)) {
        return @{ fixtures = @(); tests = @() }
    }
    $lines = Get-Content -LiteralPath $Path -Encoding UTF8
    $currentClass = $null
    $pendingLong = $false
    foreach ($line in $lines) {
        $trim = $line.Trim()
        if ($trim -eq "") { continue }
        if ($trim.StartsWith("//")) { continue }
        if ($trim -match '\[Category\(\s*"Long"\s*\)\]') {
            $pendingLong = $true
            continue
        }
        if ($trim -match '\bclass\s+([A-Za-z_][A-Za-z0-9_]*)') {
            $className = $Matches[1]
            if ($pendingLong) {
                if (-not $fixtures.Contains($className)) { $fixtures.Add($className) }
                $pendingLong = $false
            }
            $currentClass = $className
            continue
        }
        if ($pendingLong -and $currentClass -and $trim -match '\b(?:public|private|protected|internal)\s+(?:static\s+|async\s+)?(?:IEnumerator|void|Task|IEnumerator<[^>]+>)\s+([A-Za-z_][A-Za-z0-9_]*)\s*\(') {
            $fullName = $currentClass + "." + $Matches[1]
            if (-not $tests.Contains($fullName)) { $tests.Add($fullName) }
            $pendingLong = $false
            continue
        }
        if ($pendingLong -and -not $trim.StartsWith("[")) {
            $pendingLong = $false
        }
    }
    return @{ fixtures = @($fixtures); tests = @($tests) }
}

function Get-LongMarkupInfo {
    param([string]$Root)
    $fixtures = New-Object System.Collections.Generic.List[string]
    $tests = New-Object System.Collections.Generic.List[string]
    $editLong = New-Object System.Collections.Generic.List[string]
    $playDir = Join-Path $Root "Assets\_Tests\PlayMode"
    if (Test-Path -LiteralPath $playDir) {
        $files = Get-ChildItem -LiteralPath $playDir -Filter "*.cs" -File -Recurse | Sort-Object FullName
        foreach ($file in $files) {
            $info = Get-LongMarkupFromFile -Path $file.FullName
            foreach ($f in @($info.fixtures)) {
                if (-not $fixtures.Contains([string]$f)) { $fixtures.Add([string]$f) }
            }
            foreach ($t in @($info.tests)) {
                if (-not $tests.Contains([string]$t)) { $tests.Add([string]$t) }
            }
        }
    }
    $editDir = Join-Path $Root "Assets\_Tests\EditMode"
    if (Test-Path -LiteralPath $editDir) {
        $files = Get-ChildItem -LiteralPath $editDir -Filter "*.cs" -File -Recurse
        foreach ($file in $files) {
            $matches = Select-String -LiteralPath $file.FullName -Pattern '\[Category\(\s*"Long"\s*\)\]' -ErrorAction SilentlyContinue
            if ($matches) { $editLong.Add($file.FullName) }
        }
    }
    return @{
        fixtures = @($fixtures)
        tests = @($tests)
        editLong = @($editLong)
    }
}

function Test-GlobMatch {
    param([string]$Pattern, [string]$Path)
    $normPattern = $Pattern.Replace("\", "/")
    $normPath = $Path.Replace("\", "/")
    $escaped = [regex]::Escape($normPattern)
    $regex = $escaped.Replace('\*\*', '.*').Replace('\*', '[^/]*').Replace('\?', '[^/]')
    return [regex]::IsMatch($normPath, '^' + $regex + '$', [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
}

function Get-IntProperty {
    param($Obj, [string]$Name)
    if ($null -eq $Obj) { return $null }
    $prop = $Obj.PSObject.Properties[$Name]
    if ($null -eq $prop) { return $null }
    try { return [int]$prop.Value } catch { return $null }
}

function Read-TierMap {
    param([string]$Root)
    $errors = New-Object System.Collections.Generic.List[string]
    $mapPath = Join-Path $Root "Tools\test-tiers.json"
    if (-not (Test-Path -LiteralPath $mapPath)) {
        return @{ ok = $false; errors = @("Tools/test-tiers.json not found"); map = $null; longFixtures = @(); longTests = @(); mapPath = $mapPath }
    }
    try {
        $map = Get-Content -LiteralPath $mapPath -Raw -Encoding UTF8 | ConvertFrom-Json
    }
    catch {
        return @{ ok = $false; errors = @("Tools/test-tiers.json parse error: " + $_.Exception.Message); map = $null; longFixtures = @(); longTests = @(); mapPath = $mapPath }
    }

    $longFixtures = @($map.longFixtures | ForEach-Object { [string]$_ } | Where-Object { $_ })
    $longTests = @($map.longTests | ForEach-Object { [string]$_ } | Where-Object { $_ })
    $markup = Get-LongMarkupInfo -Root $Root

    foreach ($f in $longFixtures) {
        if ($markup.fixtures -notcontains $f) { $errors.Add("map longFixtures entry has no [Category(""Long"")] fixture in PlayMode tests: $f") }
    }
    foreach ($f in @($markup.fixtures)) {
        if ($longFixtures -notcontains [string]$f) { $errors.Add("Long fixture missing from map longFixtures: $f") }
    }
    foreach ($t in $longTests) {
        if ($markup.tests -notcontains $t) { $errors.Add("map longTests entry has no [Category(""Long"")] test in PlayMode tests: $t") }
    }
    foreach ($t in @($markup.tests)) {
        if ($longTests -notcontains [string]$t) { $errors.Add("Long test missing from map longTests: $t") }
    }
    if ($map.editModeLongAllowed -ne $true -and @($markup.editLong).Count -gt 0) {
        $errors.Add("EditMode Long is not allowed, found [Category(""Long"")] in: " + ((@($markup.editLong)) -join ", "))
    }

    $areaTests = New-Object System.Collections.Generic.List[string]
    $areas = @($map.areas)
    if ($areas.Count -eq 0) { $errors.Add("map areas must not be empty") }
    foreach ($area in $areas) {
        $areaName = [string]$area.name
        if (-not $areaName) { $errors.Add("map area without name") }
        $paths = @($area.paths)
        $areaLong = @($area.longTests)
        if ($paths.Count -eq 0) { $errors.Add("map area '$areaName' has no paths") }
        if ($areaLong.Count -eq 0) { $errors.Add("map area '$areaName' has no longTests") }
        foreach ($p in $paths) {
            $pattern = [string]$p
            if (-not $pattern.StartsWith("Assets/")) { $errors.Add("map area '$areaName' path must start with Assets/: $pattern") }
            $prefix = $pattern.Split("*")[0].Split("?")[0].TrimEnd("/")
            if ($prefix -and -not (Test-Path -LiteralPath (Join-Path $Root ($prefix.Replace("/", "\"))))) {
                $errors.Add("map area '$areaName' path prefix not found: $prefix")
            }
        }
        foreach ($lt in $areaLong) {
            $name = [string]$lt
            if (-not ($longFixtures -contains $name -or $longTests -contains $name)) {
                $errors.Add("map area '$areaName' references unknown Long test: $name")
            }
            if (-not $areaTests.Contains($name)) { $areaTests.Add($name) }
        }
    }
    foreach ($f in $longFixtures) {
        if (-not $areaTests.Contains($f)) { $errors.Add("Long fixture is not referenced by any area: $f") }
    }
    foreach ($t in $longTests) {
        if (-not $areaTests.Contains($t)) { $errors.Add("Long test is not referenced by any area: $t") }
    }

    $expected = $map.expectedCounts
    foreach ($platform in @("editmode", "playmode")) {
        $full = Get-IntProperty $expected.full $platform
        $quick = Get-IntProperty $expected.quick $platform
        $long = Get-IntProperty $expected.long $platform
        if ($null -eq $full -or $null -eq $quick -or $null -eq $long) {
            $errors.Add("expectedCounts missing or invalid for platform $platform")
        }
        elseif (($quick + $long) -ne $full) {
            $errors.Add("expectedCounts integrity failed for $platform`: quick($quick) + long($long) != full($full)")
        }
    }
    $threshold = $map.maxUnmarkedTestSeconds
    if ($null -eq $threshold -or [double]$threshold -le 0) { $errors.Add("maxUnmarkedTestSeconds must be positive") }
    $cadence = $map.cadencePackages
    if ($null -eq $cadence -or [int]$cadence -lt 1) { $errors.Add("cadencePackages must be >= 1") }

    return @{
        ok = ($errors.Count -eq 0)
        errors = @($errors)
        map = $map
        longFixtures = $longFixtures
        longTests = $longTests
        mapPath = $mapPath
    }
}

function Test-IsLongTestCase {
    param($TestCase, [string[]]$LongFixtures, [string[]]$LongTests)
    if ($null -eq $TestCase) { return $false }
    if ($LongFixtures -contains [string]$TestCase.classname) { return $true }
    foreach ($t in $LongTests) {
        if ($TestCase.fullname -eq $t -or $TestCase.fullname.StartsWith($t + "(")) { return $true }
    }
    return $false
}

function Count-LongTestCases {
    param($TestCases, [string[]]$LongFixtures, [string[]]$LongTests)
    $count = 0
    foreach ($tc in @($TestCases)) {
        if (Test-IsLongTestCase -TestCase $tc -LongFixtures $LongFixtures -LongTests $LongTests) { $count++ }
    }
    return $count
}

function Invoke-TestPlatform {
    param(
        [string]$UnityExe,
        [string]$Platform,
        [string]$PlatformArg,
        [string]$OutputDir,
        [string]$Filter,
        [string]$Category,
        [string]$OutputBaseName,
        [string[]]$LongFixtures,
        [string[]]$LongTests,
        [double]$UnmarkedThreshold = 15.0
    )

    if (-not $OutputBaseName) { $OutputBaseName = $Platform }
    $xmlPath = Join-Path $OutputDir ("{0}.xml" -f $OutputBaseName)
    $logPath = Join-Path $OutputDir ("{0}.log" -f $OutputBaseName)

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
    if ($Category) {
        $unityArgs += @("-testCategory", $Category)
    }

    Write-Host ("[{0}] Running: {1} {2}" -f $Platform, $UnityExe, ($unityArgs -join " "))
    & $UnityExe @unityArgs | Out-Null
    $exitCode = $LASTEXITCODE

    $parsed = Read-TestXml -Path $xmlPath
    $ok = ($exitCode -eq 0) -and $parsed.exists -and (-not $parsed.parseError) -and ($parsed.total -gt 0) -and ($parsed.failed -eq 0) -and ($parsed.skipped -eq 0) -and ($parsed.inconclusive -eq 0) -and ($parsed.result -eq "Passed")

    $longCount = Count-LongTestCases -TestCases $parsed.testCases -LongFixtures $LongFixtures -LongTests $LongTests
    $unmarked = @($parsed.testCases |
        Where-Object { -not (Test-IsLongTestCase -TestCase $_ -LongFixtures $LongFixtures -LongTests $LongTests) })
    $slowest = @($unmarked |
        Sort-Object { $_.durationSeconds } -Descending |
        Select-Object -First 10 |
        ForEach-Object {
            [ordered]@{
                name = $_.name
                fullname = $_.fullname
                classname = $_.classname
                durationSeconds = [math]::Round([double]$_.durationSeconds, 3)
            }
        })
    $overThreshold = @($unmarked |
        Where-Object { [double]$_.durationSeconds -ge $UnmarkedThreshold } |
        Sort-Object { $_.durationSeconds } -Descending |
        ForEach-Object {
            [ordered]@{
                name = $_.name
                fullname = $_.fullname
                durationSeconds = [math]::Round([double]$_.durationSeconds, 3)
            }
        })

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
        durationSeconds = [math]::Round([double]$parsed.durationSeconds, 3)
        longTestCount = $longCount
        failedTests = $parsed.failedTests
        skippedTests = $parsed.skippedTests
        slowestUnmarkedTests = $slowest
        unmarkedOverThreshold = $overThreshold
        success = $ok
    }
}

function Get-ChangedFilesInfo {
    param([string]$Root, [string]$Base)
    if ($Base) {
        $previousCheck = $ErrorActionPreference
        $ErrorActionPreference = "Continue"
        try {
            & git -C $Root rev-parse --verify --quiet ("{0}^{{commit}}" -f $Base) 2>$null | Out-Null
            $refOk = ($LASTEXITCODE -eq 0)
        }
        finally {
            $ErrorActionPreference = $previousCheck
        }
        if (-not $refOk) {
            throw ("BaseRef not found or invalid: {0}" -f $Base)
        }
    }
    $previous = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try {
        $all = @()
        if ($Base) {
            $committed = @(& git -C $Root diff --name-only ("{0}..HEAD" -f $Base) 2>$null)
            $all += $committed
        }
        $work = @(& git -C $Root diff --name-only HEAD 2>$null)
        $untracked = @(& git -C $Root ls-files --others --exclude-standard 2>$null)
        $all += $work
        $all += $untracked
    }
    finally {
        $ErrorActionPreference = $previous
    }
    $clean = @($all | Where-Object { $_ -is [string] } | ForEach-Object { $_.Trim().Replace("\", "/") } | Where-Object { $_ } | Sort-Object -Unique)
    $tests = @($clean | Where-Object { $_ -like "Assets/_Tests/*" })
    return @{ all = $clean; tests = $tests }
}

function Get-AutoTargetedPlan {
    param([string]$Root, [string[]]$ChangedFiles, $MapInfo)
    $targets = New-Object System.Collections.Generic.HashSet[string]
    $reasons = New-Object System.Collections.Generic.List[string]
    $map = $MapInfo.map
    foreach ($area in @($map.areas)) {
        $areaName = [string]$area.name
        $matched = New-Object System.Collections.Generic.List[string]
        foreach ($file in $ChangedFiles) {
            foreach ($pattern in @($area.paths)) {
                if (Test-GlobMatch -Pattern ([string]$pattern) -Path $file) {
                    if (-not $matched.Contains($file)) { $matched.Add($file) }
                    break
                }
            }
        }
        if ($matched.Count -gt 0) {
            foreach ($lt in @($area.longTests)) { [void]$targets.Add([string]$lt) }
            $sample = ($matched | Select-Object -First 3) -join ", "
            if ($matched.Count -gt 3) { $sample += ", ..." }
            $reasons.Add(("map area '{0}': {1}" -f $areaName, $sample))
        }
    }
    foreach ($file in $ChangedFiles) {
        if ($file -notlike "Assets/_Tests/PlayMode/*.cs") { continue }
        $fullPath = Join-Path $Root ($file.Replace("/", "\"))
        if (-not (Test-Path -LiteralPath $fullPath)) { continue }
        $info = Get-LongMarkupFromFile -Path $fullPath
        $found = @()
        foreach ($f in @($info.fixtures)) {
            [void]$targets.Add([string]$f)
            $found += [string]$f
        }
        foreach ($t in @($info.tests)) {
            [void]$targets.Add([string]$t)
            $found += [string]$t
        }
        if ($found.Count -gt 0) {
            $reasons.Add(("changed Long test file '{0}': {1}" -f $file, (($found | Select-Object -Unique) -join ", ")))
        }
    }
    return @{ targets = @($targets | Sort-Object); reasons = @($reasons) }
}

function Find-PreviousSummaryForTier {
    param([string]$GateRoot, [string]$OutputDir, [string]$TierName, [string]$FilterText)
    if (-not (Test-Path -LiteralPath $GateRoot)) { return $null }
    $dirs = Get-ChildItem -LiteralPath $GateRoot -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -ne $OutputDir } |
        Sort-Object LastWriteTime -Descending
    foreach ($dir in $dirs) {
        $candidate = Join-Path $dir.FullName "summary.json"
        if (-not (Test-Path -LiteralPath $candidate)) { continue }
        try {
            $summary = Get-Content -LiteralPath $candidate -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($summary.partial -eq $true) { continue }
            if ($summary.tier -eq $TierName -and ([string]$summary.filter) -eq ([string]$FilterText)) {
                return @{ summary = $summary; path = $candidate }
            }
        }
        catch { }
    }
    return $null
}

function Find-LastFullGate {
    param([string]$Root, [string]$GateRoot, [string]$OutputDir)
    if (Test-Path -LiteralPath $GateRoot) {
        $dirs = Get-ChildItem -LiteralPath $GateRoot -Directory -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -ne $OutputDir } |
            Sort-Object LastWriteTime -Descending
        foreach ($dir in $dirs) {
            $candidate = Join-Path $dir.FullName "summary.json"
            if (-not (Test-Path -LiteralPath $candidate)) { continue }
            try {
                $summary = Get-Content -LiteralPath $candidate -Raw -Encoding UTF8 | ConvertFrom-Json
                if ($summary.partial -eq $true) { continue }
                if ($summary.tier -eq "full") {
                    $editTotal = $null
                    $playTotal = $null
                    if ($summary.platforms -and $summary.platforms.editmode -and $summary.platforms.editmode.ran) { $editTotal = [int]$summary.platforms.editmode.total }
                    if ($summary.platforms -and $summary.platforms.playmode -and $summary.platforms.playmode.ran) { $playTotal = [int]$summary.platforms.playmode.total }
                    return [ordered]@{
                        date = [string]$summary.timestamp
                        commit = [string]$summary.headCommit
                        artifact = $candidate
                        editmodeTotal = $editTotal
                        playmodeTotal = $playTotal
                        success = [bool]$summary.success
                    }
                }
            }
            catch { }
        }
    }
    $fallback = Join-Path $Root "_Docs\Metrics\tiers\last-full-gate.json"
    if (Test-Path -LiteralPath $fallback) {
        try {
            $obj = Get-Content -LiteralPath $fallback -Raw -Encoding UTF8 | ConvertFrom-Json
            return [ordered]@{
                date = [string]$obj.date
                commit = [string]$obj.commit
                artifact = [string]$obj.artifact
                editmodeTotal = Get-IntProperty $obj "editmodeTotal"
                playmodeTotal = Get-IntProperty $obj "playmodeTotal"
                success = [bool]$obj.success
            }
        }
        catch { }
    }
    return $null
}

function New-TierIntegrity {
    param([string]$TierName, $Platforms, $MapInfo, [string]$OutputDir, [switch]$Partial)
    $expected = $MapInfo.map.expectedCounts
    $checks = [ordered]@{}
    $verified = $true
    if ($TierName -eq "targeted") {
        return [ordered]@{
            applicable = $false
            verified = $false
            quickPlusLongEqualsFull = $false
            checks = $checks
            note = "targeted run (-Filter) does not verify tier counts"
        }
    }
    if ($Partial) {
        return [ordered]@{
            applicable = $false
            verified = $false
            partial = $true
            quickPlusLongEqualsFull = $false
            checks = $checks
            note = "partial run (-EditModeOnly/-PlayModeOnly): not a full quick/full tier verification"
        }
    }
    foreach ($platform in @("editmode", "playmode")) {
        $p = $Platforms[$platform]
        if ($null -eq $p -or -not $p.ran) { continue }
        $expFull = Get-IntProperty $expected.full $platform
        $expQuick = Get-IntProperty $expected.quick $platform
        $expLong = Get-IntProperty $expected.long $platform
        $total = [int]$p.total
        $longCount = [int]$p["longTestCount"]
        if ($TierName -eq "full") {
            $quickCount = $total - $longCount
            $match = ($total -eq $expFull) -and ($longCount -eq $expLong) -and ($quickCount -eq $expQuick)
            if (-not $match) { $verified = $false }
            $checks[$platform] = [ordered]@{
                total = $total
                quick = $quickCount
                long = $longCount
                expectedFull = $expFull
                expectedQuick = $expQuick
                expectedLong = $expLong
                quickPlusLong = $quickCount + $longCount
                quickPlusLongEqualsFull = (($quickCount + $longCount) -eq $expFull)
                match = $match
            }
        }
        else {
            $quickPlusLong = $total + $expLong
            $match = ($total -eq $expQuick) -and ($longCount -eq 0) -and ($quickPlusLong -eq $expFull)
            if (-not $match) { $verified = $false }
            $checks[$platform] = [ordered]@{
                total = $total
                quick = $total
                long = 0
                expectedFull = $expFull
                expectedQuick = $expQuick
                expectedLong = $expLong
                quickPlusLong = $quickPlusLong
                quickPlusLongEqualsFull = ($quickPlusLong -eq $expFull)
                longInQuickCount = $longCount
                match = $match
            }
        }
    }
    return [ordered]@{
        applicable = $true
        verified = $verified
        quickPlusLongEqualsFull = $verified
        checks = $checks
    }
}

# --- Validate map before touching Unity ---
$mapInfo = Read-TierMap -Root $ProjectPath
if (-not $mapInfo.ok) {
    Write-Host "test-tiers map validation failed:"
    foreach ($e in @($mapInfo.errors)) { Write-Host ("  - " + $e) }
    exit 1
}
$tierMap = $mapInfo.map
$longFixtures = @($mapInfo.longFixtures)
$longTests = @($mapInfo.longTests)

$version = Get-ProjectUnityVersion
$resolvedUnity = Find-UnityExe -ExplicitPath $UnityPath -Version $version
if (-not $resolvedUnity) {
    throw ("Unity executable not found. Pass -UnityPath or set UNITY_PATH. Project version: {0}" -f $version)
}

$startedAt = Get-Date
$timestamp = $startedAt.ToString("yyyyMMdd-HHmmss")
$outputDir = Join-Path $ProjectPath ("TestResults\gate\{0}" -f $timestamp)
New-Item -ItemType Directory -Force -Path $outputDir | Out-Null

$headCommit = ""
$previousErrorAction = $ErrorActionPreference
try {
    $ErrorActionPreference = "Continue"
    $headCommit = ([string](& git -C $ProjectPath rev-parse --short HEAD 2>$null)).Trim()
}
catch { }
finally { $ErrorActionPreference = $previousErrorAction }

$changedInfo = Get-ChangedFilesInfo -Root $ProjectPath -Base $BaseRef
$changedFiles = @($changedInfo.all)
$changedTestFiles = @($changedInfo.tests)
$dirty = $changedFiles.Count -gt 0

$platforms = [ordered]@{}
$categoryForMain = if ($effectiveTier -eq "quick") { "!Long" } else { "" }
$unmarkedThreshold = [double]$tierMap.maxUnmarkedTestSeconds

if (-not $PlayModeOnly) {
    $platforms.editmode = Invoke-TestPlatform -UnityExe $resolvedUnity -Platform "editmode" -PlatformArg "EditMode" -OutputDir $outputDir -Filter $Filter -Category $categoryForMain -OutputBaseName "editmode" -LongFixtures $longFixtures -LongTests $longTests -UnmarkedThreshold $unmarkedThreshold
}
else {
    $platforms.editmode = [ordered]@{ platform = "editmode"; ran = $false; success = $true; total = 0; longTestCount = 0; slowestUnmarkedTests = @(); unmarkedOverThreshold = @() }
}

if (-not $EditModeOnly) {
    $platforms.playmode = Invoke-TestPlatform -UnityExe $resolvedUnity -Platform "playmode" -PlatformArg "PlayMode" -OutputDir $outputDir -Filter $Filter -Category $categoryForMain -OutputBaseName "playmode" -LongFixtures $longFixtures -LongTests $longTests -UnmarkedThreshold $unmarkedThreshold
}
else {
    $platforms.playmode = [ordered]@{ platform = "playmode"; ran = $false; success = $true; total = 0; longTestCount = 0; slowestUnmarkedTests = @(); unmarkedOverThreshold = @() }
}

$autoTargeted = [ordered]@{
    required = $false
    reasons = @()
    targets = @()
    ran = $false
    filter = ""
    success = $true
    total = 0
    passed = 0
    failed = 0
    skipped = 0
    durationSeconds = 0.0
    xml = ""
    log = ""
    note = ""
}
if ($effectiveTier -eq "quick") {
    $plan = Get-AutoTargetedPlan -Root $ProjectPath -ChangedFiles $changedFiles -MapInfo $mapInfo
    if (@($plan.targets).Count -gt 0) {
        $autoTargeted.required = $true
        $autoTargeted.reasons = @($plan.reasons)
        $autoTargeted.targets = @($plan.targets)
        if ($EditModeOnly) {
            $autoTargeted.note = "skipped: EditModeOnly quick run (required Long targeted not run)"
            $autoTargeted.success = $false
        }
        else {
            $targetFilter = (@($plan.targets) -join ";")
            $autoResult = Invoke-TestPlatform -UnityExe $resolvedUnity -Platform "playmode" -PlatformArg "PlayMode" -OutputDir $outputDir -Filter $targetFilter -Category "" -OutputBaseName "playmode-targeted" -LongFixtures $longFixtures -LongTests $longTests -UnmarkedThreshold $unmarkedThreshold
            $autoTargeted.ran = $true
            $autoTargeted.filter = $targetFilter
            $autoTargeted.success = [bool]$autoResult.success
            $autoTargeted.total = [int]$autoResult.total
            $autoTargeted.passed = [int]$autoResult.passed
            $autoTargeted.failed = [int]$autoResult.failed
            $autoTargeted.skipped = [int]$autoResult.skipped
            $autoTargeted.durationSeconds = [double]$autoResult.durationSeconds
            $autoTargeted.xml = [string]$autoResult.xml
            $autoTargeted.log = [string]$autoResult.log
            $autoTargeted["exitCode"] = [int]$autoResult.exitCode
            $autoTargeted["result"] = [string]$autoResult.result
            $autoTargeted["diagnostic"] = [string]$autoResult.parseError
        }
    }
}

$gateRoot = Join-Path $ProjectPath "TestResults\gate"
$previousSummary = $null
$previousSummaryPath = $null
$prevMatch = Find-PreviousSummaryForTier -GateRoot $gateRoot -OutputDir $outputDir -TierName $effectiveTier -FilterText $Filter
if ($prevMatch) {
    $previousSummary = $prevMatch.summary
    $previousSummaryPath = $prevMatch.path
}

$decreased = $false
foreach ($name in @("editmode", "playmode")) {
    $current = $platforms[$name]
    if (-not $current.ran) { continue }
    $prevTotal = $null
    if ($previousSummary -and $previousSummary.platforms -and $previousSummary.platforms.$name -and $previousSummary.platforms.$name.ran) {
        $prevTotal = [int]$previousSummary.platforms.$name.total
    }
    elseif (-not $Filter -and ($effectiveTier -eq "full" -or $effectiveTier -eq "quick")) {
        $expRoot = $tierMap.expectedCounts
        $expTier = $expRoot.$effectiveTier
        $prevTotal = Get-IntProperty $expTier $name
    }
    $current["previousTotal"] = $prevTotal
    if ($null -ne $prevTotal -and $current.total -lt $prevTotal) { $decreased = $true }
}

$tierIntegrity = New-TierIntegrity -TierName $effectiveTier -Platforms $platforms -MapInfo $mapInfo -OutputDir $outputDir -Partial:$isPartial

$lastFullGate = Find-LastFullGate -Root $ProjectPath -GateRoot $gateRoot -OutputDir $outputDir
$commitsSinceLastFull = -1
$currentFullInfo = $null
if ($effectiveTier -eq "full" -and -not $isPartial) {
    $currentFullInfo = [ordered]@{
        date = $startedAt.ToString("o")
        commit = $headCommit
        dirty = $dirty
        artifact = (Join-Path $outputDir "summary.json")
        editmodeTotal = if ($platforms.editmode.ran) { [int]$platforms.editmode.total } else { $null }
        playmodeTotal = if ($platforms.playmode.ran) { [int]$platforms.playmode.total } else { $null }
        success = $false
    }
    $lastFullGate = $currentFullInfo
    $commitsSinceLastFull = 0
}
elseif ($lastFullGate -and $lastFullGate.commit) {
    $previousErrorAction = $ErrorActionPreference
    try {
        $ErrorActionPreference = "Continue"
        $countText = ([string](& git -C $ProjectPath rev-list --count ("{0}..HEAD" -f $lastFullGate.commit) 2>$null)).Trim()
        if ($countText -match '^\d+$') { $commitsSinceLastFull = [int]$countText }
    }
    catch { }
    finally { $ErrorActionPreference = $previousErrorAction }
}
$cadencePackages = [int]$tierMap.cadencePackages
$fullGateDue = if ($commitsSinceLastFull -lt 0) { $true } else { $commitsSinceLastFull -ge $cadencePackages }

$slowestRoot = @()
$playSlow = $platforms.playmode["slowestUnmarkedTests"]
if ($null -ne $playSlow -and @($playSlow).Count -gt 0) { $slowestRoot = @($playSlow) }
else {
    $editSlow = $platforms.editmode["slowestUnmarkedTests"]
    if ($null -ne $editSlow) { $slowestRoot = @($editSlow) }
}
$overThresholdRoot = @()
$playOver = $platforms.playmode["unmarkedOverThreshold"]
if ($null -ne $playOver -and @($playOver).Count -gt 0) { $overThresholdRoot = @($playOver) }
else {
    $editOver = $platforms.editmode["unmarkedOverThreshold"]
    if ($null -ne $editOver) { $overThresholdRoot = @($editOver) }
}

$tierOk = if ($effectiveTier -eq "targeted") { $true } else { $tierIntegrity.verified -eq $true }
$autoOk = $true
if ($autoTargeted.required -and (-not ($autoTargeted.ran -and $autoTargeted.success))) { $autoOk = $false }
$overallSuccess = ($platforms.editmode.success -and $platforms.playmode.success) -and (-not $decreased) -and $tierOk -and $autoOk
if ($currentFullInfo) { $currentFullInfo.success = $overallSuccess }

$totalDuration = [double]$autoTargeted.durationSeconds
if ($platforms.editmode.ran) { $totalDuration += [double]$platforms.editmode["durationSeconds"] }
if ($platforms.playmode.ran) { $totalDuration += [double]$platforms.playmode["durationSeconds"] }
$wallDuration = [math]::Round(((Get-Date) - $startedAt).TotalSeconds, 3)

$summary = [ordered]@{
    timestamp = $startedAt.ToString("o")
    tier = $effectiveTier
    requestedTier = $Tier
    partial = $isPartial
    excludedCategory = if ($effectiveTier -eq "quick") { "Long" } else { "" }
    projectPath = $ProjectPath
    unityPath = $resolvedUnity
    unityVersion = $version
    headCommit = $headCommit
    dirty = $dirty
    filter = $Filter
    baseRef = $BaseRef
    changedFiles = $changedFiles
    changedTestFiles = $changedTestFiles
    outputDir = $outputDir
    durationSeconds = $wallDuration
    testsDurationSeconds = [math]::Round($totalDuration, 3)
    platforms = $platforms
    autoTargeted = $autoTargeted
    tierIntegrity = $tierIntegrity
    expectedCounts = $tierMap.expectedCounts
    unmarkedThresholdSeconds = [double]$tierMap.maxUnmarkedTestSeconds
    slowestUnmarkedTests = $slowestRoot
    unmarkedOverThreshold = $overThresholdRoot
    lastFullGate = $lastFullGate
    commitsSinceLastFull = $commitsSinceLastFull
    fullGateDue = $fullGateDue
    previousSummary = $previousSummaryPath
    testsDecreased = $decreased
    success = $overallSuccess
}

$summaryPath = Join-Path $outputDir "summary.json"
$json = $summary | ConvertTo-Json -Depth 12
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText($summaryPath, $json, $utf8NoBom)

Write-Host ""
Write-Host ("Gate summary: {0}" -f $summaryPath)
Write-Host ("Tier: {0}; partial: {1}; excludedCategory: '{2}'; head: {3}; commitsSinceLastFull: {4}; fullGateDue: {5}" -f $effectiveTier, $isPartial, $summary.excludedCategory, $headCommit, $commitsSinceLastFull, $fullGateDue)
foreach ($name in @("editmode", "playmode")) {
    $p = $platforms[$name]
    if (-not $p.ran) { Write-Host ("[{0}] not run" -f $name); continue }
    Write-Host ("[{0}] exit={1} total={2} passed={3} failed={4} skipped={5} long={6} duration={7}s result='{8}' success={9}" -f $name, $p.exitCode, $p.total, $p.passed, $p.failed, $p.skipped, $p.longTestCount, $p.durationSeconds, $p.result, $p.success)
    if ($p.parseError) { Write-Host ("[{0}] parseError: {1}" -f $name, $p.parseError) }
    if ($p.failedTests -and $p.failedTests.Count -gt 0) {
        Write-Host ("[{0}] failed tests: {1}" -f $name, ($p.failedTests -join ", "))
    }
    if ($p.skippedTests -and $p.skippedTests.Count -gt 0) {
        Write-Host ("[{0}] skipped tests: {1}" -f $name, ($p.skippedTests -join ", "))
    }
}
if ($autoTargeted.required) {
    Write-Host ("Auto-targeted Long: ran={0} targets=[{1}] result={2}/{3}/{4} success={5}" -f $autoTargeted.ran, ($autoTargeted.targets -join ";"), $autoTargeted.total, $autoTargeted.passed, $autoTargeted.failed, $autoTargeted.success)
}
Write-Host ("Tier integrity: applicable={0} verified={1}" -f $tierIntegrity.applicable, $tierIntegrity.verified)
if ($changedTestFiles.Count -gt 0) {
    Write-Host ("Changed test files vs HEAD ({0}): {1}" -f $changedTestFiles.Count, ($changedTestFiles -join ", "))
}
else {
    Write-Host "Changed test files vs HEAD: none"
}
if ($decreased) { Write-Host "FAIL: test count decreased compared with previous summary/baseline of the same tier" }

if ($overallSuccess) {
    exit 0
}
else {
    exit 1
}
