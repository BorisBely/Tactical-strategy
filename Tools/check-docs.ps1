[CmdletBinding()]
param(
    [string]$Root = ""
)

$ErrorActionPreference = "Stop"

if (-not $Root) {
    $Root = Split-Path -Parent $PSScriptRoot
}
$Root = (Resolve-Path -LiteralPath $Root).Path

$failures = New-Object System.Collections.Generic.List[string]
$warnings = New-Object System.Collections.Generic.List[string]

function Add-Failure { param([string]$Message) $failures.Add($Message) | Out-Null }
function Add-Warning { param([string]$Message) $warnings.Add($Message) | Out-Null }

function Test-PathExactCase {
    param([string]$RelativePath)
    $segments = $RelativePath -split "[\\/]"
    $current = $Root
    foreach ($seg in $segments) {
        if (-not $seg) { continue }
        if (-not (Test-Path -LiteralPath $current -PathType Container)) { return $false }
        $match = Get-ChildItem -LiteralPath $current -Force -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -ceq $seg } |
            Select-Object -First 1
        if (-not $match) { return $false }
        $current = $match.FullName
    }
    return (Test-Path -LiteralPath $current)
}

$requiredFiles = @(
    "AGENTS.md",
    "README.md",
    "opencode.json",
    ".opencode\agents\reviewer.md",
    ".opencode\commands\start.md",
    ".opencode\commands\gate.md",
    ".opencode\commands\review.md",
    ".opencode\commands\handoff.md",
    ".opencode\commands\audit.md",
    "_Docs\README.md",
    "_Docs\CURRENT_STATE.md",
    "_Docs\DECISIONS.md",
    "_Docs\OPEN_ITEMS.md",
    "_Docs\TROUBLESHOOTING.md",
    "_Docs\PERF_LOG.md",
    "_Docs\GLOSSARY.md",
    "_Docs\SESSION_LOG.md",
    "_Docs\ProjectVersions.md",
    "_Docs\process\PlanExecutionPolicy.md",
    "_Docs\process\TestTierPolicy.md",
    "_Docs\process\PerformancePolicy.md",
    "_Docs\process\ProjectCoordination.md",
    "_Docs\process\Navigation.md",
    "_Docs\ideas\ideas.md",
    "_Docs\Metrics\README.md",
    "Tools\gate.ps1",
    "Tools\check-docs.ps1"
)

foreach ($rel in $requiredFiles) {
    if (-not (Test-PathExactCase -RelativePath $rel)) {
        Add-Failure ("Missing required file: {0}" -f $rel)
    }
}

$agentsPath = Join-Path $Root "AGENTS.md"
if (Test-Path -LiteralPath $agentsPath) {
    $agentsBytes = (Get-Item -LiteralPath $agentsPath).Length
    $agentsLines = @(Get-Content -LiteralPath $agentsPath -Encoding UTF8).Count
    if ($agentsLines -gt 220) { Add-Failure ("AGENTS.md too long: {0} lines (limit 220)" -f $agentsLines) }
    if ($agentsBytes -gt 22000) { Add-Failure ("AGENTS.md too large: {0} bytes (limit 22000)" -f $agentsBytes) }
}

$currentStatePath = Join-Path $Root "_Docs\CURRENT_STATE.md"
if (Test-Path -LiteralPath $currentStatePath) {
    $currentStateBytes = (Get-Item -LiteralPath $currentStatePath).Length
    if ($currentStateBytes -gt 12000) { Add-Warning ("CURRENT_STATE.md too large: {0} bytes (target 12000)" -f $currentStateBytes) }
}

$scanFiles = New-Object System.Collections.Generic.List[string]

foreach ($rel in @("AGENTS.md", "README.md", "opencode.json")) {
    $full = Join-Path $Root $rel
    if (Test-Path -LiteralPath $full) { $scanFiles.Add($full) | Out-Null }
}

$opencodeDir = Join-Path $Root ".opencode"
foreach ($sub in @("agents", "commands")) {
    $subDir = Join-Path $opencodeDir $sub
    if (Test-Path -LiteralPath $subDir) {
        Get-ChildItem -LiteralPath $subDir -Recurse -File -ErrorAction SilentlyContinue |
            Where-Object { $_.Extension -in ".md", ".json" } |
            ForEach-Object { $scanFiles.Add($_.FullName) | Out-Null }
    }
}

$docsDir = Join-Path $Root "_Docs"
if (Test-Path -LiteralPath $docsDir) {
    Get-ChildItem -LiteralPath $docsDir -Recurse -File -ErrorAction SilentlyContinue |
        Where-Object {
            ($_.Extension -eq ".md" -or $_.Extension -eq ".txt") -and
            (-not ($_.FullName -match "\\_Docs\\Metrics\\") -or ($_.Name -eq "README.md" -and $_.FullName -match "\\_Docs\\Metrics\\README\.md$"))
        } |
        ForEach-Object { $scanFiles.Add($_.FullName) | Out-Null }
}

$toolsDir = Join-Path $Root "Tools"
if (Test-Path -LiteralPath $toolsDir) {
    Get-ChildItem -LiteralPath $toolsDir -File -Filter "*.ps1" -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -ne "check-docs.ps1" } |
        ForEach-Object { $scanFiles.Add($_.FullName) | Out-Null }
}

$utf8Strict = New-Object System.Text.UTF8Encoding($false, $true)
$mojibakeRegex = '(?-i:\u0420[\u00b0\u00b1\u00b5\u0455\u0451]|\u0421\u0403|\u0421\u201a|\u0432\u0402|\ufffd|\u00d0|\u00d1)'
$oldPathRegex = "(Assets/_Docs/plans|design-sources|_Docs/(DesignDocuments|Plans|Review|design-sources|\u0437\u0430\u043c\u0435\u0442\u043a\u0438|\u0441\u043a\u0440\u0438\u043d\u044b))(/|\b)"
$refRegex = '(?<![A-Za-z0-9_./-])(_Docs/[^\s\x60")\]}]+|Tools/[^\s\x60")\]}]+\.ps1)'
$unqualifiedRefRegex = '(?<![A-Za-z0-9_./-])(process|design|plans|reports|runbooks|controls|reviews|ideas|sources|architecture|Metrics|metrics)/(?:[A-Za-z0-9_.-]+/)*[A-Za-z0-9_.-]+\.(?:md|txt|json|ps1)'

$refsChecked = 0
$filesScanned = 0

foreach ($file in $scanFiles) {
    $filesScanned++
    $bytes = [System.IO.File]::ReadAllBytes($file)
    $relPath = $file.Substring($Root.Length + 1)
    if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) {
        Add-Failure ("UTF-8 BOM found: {0}" -f $relPath)
    }
    $text = ""
    try {
        $text = $utf8Strict.GetString($bytes)
    }
    catch {
        Add-Failure ("Invalid UTF-8: {0}" -f $relPath)
        continue
    }
    if ([regex]::IsMatch($text, $mojibakeRegex, [System.Text.RegularExpressions.RegexOptions]::None)) {
        Add-Failure ("Possible mojibake/broken encoding: {0}" -f $relPath)
    }
    $isHistorical = ($relPath -match "^_Docs\\plans\\archive\\") -or ($relPath -eq "_Docs\DECISIONS.md") -or ($relPath -eq "_Docs\TROUBLESHOOTING.md")
    if (-not $isHistorical -and [regex]::IsMatch($text, $oldPathRegex, [System.Text.RegularExpressions.RegexOptions]::None)) {
        Add-Failure ("Old moved path reference in {0}" -f $relPath)
    }
    if ([regex]::IsMatch($text, $unqualifiedRefRegex, [System.Text.RegularExpressions.RegexOptions]::None)) {
        Add-Failure ("Unqualified doc path reference (prefix with _Docs/) in {0}" -f $relPath)
    }

    $lines = $text -split "`r?`n"
    for ($i = 0; $i -lt $lines.Length; $i++) {
        $line = $lines[$i]
        $matches = [regex]::Matches($line, $refRegex)
        foreach ($m in $matches) {
            $token = $m.Value
            $token = $token -replace "[\x60.,;:'`")\]}]+$", ""
            $token = $token -replace ":\d.*$", ""
            if (-not $token) { continue }
            if ($token -match "[*<>{}]") { continue }
            if ($token -match "\.\.") { continue }
            $refsChecked++
            $candidate = $token -replace "/", "\"
            if (-not (Test-PathExactCase -RelativePath $candidate)) {
                Add-Failure ("Broken path reference in {0}:{1}: {2}" -f $relPath, ($i + 1), $token)
            }
        }
    }
}

$previousErrorAction = $ErrorActionPreference
try {
    $ErrorActionPreference = "Continue"
    $gitLines = @(& git -C $Root status --porcelain 2>$null)
    $gitLines = @($gitLines | Where-Object { $_ -is [string] })
    $assetsChanged = @($gitLines | Where-Object { $_ -match "\sAssets/" })
    $docsChanged = @($gitLines | Where-Object { $_ -match "\s(_Docs/|AGENTS\.md|README\.md)" })
    if ($assetsChanged.Count -gt 0 -and $docsChanged.Count -eq 0) {
        Add-Warning "Assets/ changed without changes in _Docs/, AGENTS.md or README.md"
    }
}
catch { }
finally { $ErrorActionPreference = $previousErrorAction }

Write-Host ("Scanned files: {0}; path references checked: {1}" -f $filesScanned, $refsChecked)
if ($warnings.Count -gt 0) {
    Write-Host ("Warnings ({0}):" -f $warnings.Count)
    foreach ($w in $warnings) { Write-Host ("  WARN: {0}" -f $w) }
}
if ($failures.Count -gt 0) {
    Write-Host ("Failures ({0}):" -f $failures.Count)
    foreach ($f in $failures) { Write-Host ("  FAIL: {0}" -f $f) }
    exit 1
}
Write-Host "check-docs: OK"
exit 0
