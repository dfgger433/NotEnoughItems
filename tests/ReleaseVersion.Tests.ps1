#Requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ('nei-version-test-' + [guid]::NewGuid().ToString('N'))
$nexus = Join-Path $root 'docs/release/nexus'
$projectLog = Join-Path $root 'docs/CHANGELOG.md'
$nexusLog = Join-Path $nexus 'CHANGELOG_NEXUS.md'
$props = Join-Path $root 'src/Directory.Build.props'
$release = Join-Path $root 'scripts/Release.ps1'
. (Join-Path $PSScriptRoot '../scripts/ReleaseVersion.ps1')

function Add-Notes([string]$label) {
    $project = Get-Content -LiteralPath $projectLog -Raw
    $both = Get-Content -LiteralPath $nexusLog -Raw
    Set-Content -LiteralPath $projectLog -Value "## 未发布`n`n- 中文 $label`n`n$project"
    Set-Content -LiteralPath $nexusLog -Value "## 未发布`n`n### English`n`n- English $label`n`n### 中文`n`n- 中文 $label`n`n---`n`n$both"
}

function Test-Bump([string]$expected, [string]$kind, [switch]$Stable) {
    & $release -Bump $kind -Stable:$Stable | Out-Null
    if ((Get-ReleaseVersion (Get-Content -LiteralPath $props -Raw)) -cne $expected) { throw "Expected $expected." }
    & git -C $root add src docs scripts
    & git -C $root commit --quiet -m "fixture $expected"
    if ($LASTEXITCODE -ne 0) { throw 'Could not commit fixture.' }
    & $release | Out-Null
}

function Assert-Rejected([scriptblock]$action, [string]$pattern) {
    try { & $action; throw 'Unexpected acceptance.' }
    catch { if ($_.Exception.Message -notmatch $pattern) { throw } }
}

try {
    New-Item -ItemType Directory -Path $nexus, (Join-Path $root 'src'), (Join-Path $root 'scripts') -Force | Out-Null
    foreach ($name in 'Release.ps1', 'ReleaseVersion.ps1') {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot "../scripts/$name") -Destination (Join-Path $root 'scripts')
    }
    Set-Content -LiteralPath (Join-Path $root 'scripts/Build.ps1') -Value '# Metadata fixture only.'
    Set-Content -LiteralPath $props -Value '<Project><PropertyGroup><Version>1.0.0</Version></PropertyGroup></Project>'
    Set-Content -LiteralPath $projectLog -Value "## 1.0.0`n`n- Baseline"
    Set-Content -LiteralPath $nexusLog -Value "## 1.0.0`n`n### English`n- Baseline`n### 中文`n- 基线"
    Set-Content -LiteralPath (Join-Path $nexus 'CHANGELOG_NEXUS_PLAIN.txt') -Value @('English text', '中文文本')
    Set-Content -LiteralPath (Join-Path $nexus 'NEXUS_METADATA.md') -Value @('dist/NotEnoughItems-1.0.0.zip', 'Not Enough Items 1.0.0 (Mono)', '| **Version** | `1.0.0` |', '| **Version** | `1.0.0` |')
    & git -C $root init --quiet
    & git -C $root config user.name 'Release Test'
    & git -C $root config user.email 'release-test@example.invalid'
    & git -C $root add src docs scripts
    & git -C $root commit --quiet -m 'baseline 1.0.0'
    foreach ($invalid in '01.2.3','1.2','1.2.3.0','1.2.3-DEV','1.2.3-rc','1.2.3-dev-dev') {
        Assert-Rejected { Get-ReleaseNumber $invalid } 'Invalid release version'
    }
    Add-Notes 'one'
    Assert-Rejected { & $release -Bump major } 'AllowMajor'
    Assert-Rejected { & $release -Bump 2.0.0 -Stable } 'AllowMajor'
    Assert-Rejected { Assert-ReleaseIntent '1.0.0' '2.0.0' @('Release-Latest: 2.0.0') } 'Release-Major:'
    Assert-ReleaseIntent '1.0.0' '1.0.1' @('Release-Latest: 1.0.1')
    Assert-Rejected { Assert-ReleaseStep '1.0.0' '1.0.0-dev' '1.0.0' } 'must be higher'
    Assert-Rejected { Assert-ReleaseStep '1.0.0' '3.0.0-dev' '1.0.0' } 'exactly one major'
    Assert-Rejected { Assert-ReleaseStep '1.0.0' '3.0.0' '1.0.0' } 'exactly one major'
    Test-Bump '1.0.1-dev' 'patch'
    Add-Notes 'two'
    Test-Bump '1.0.2-dev' 'patch'
    Test-Bump '1.0.1' '' -Stable
    foreach ($path in $projectLog, $nexusLog) {
        $notes = ((Get-Content -LiteralPath $path -Raw) -split '(?m)^## ')[1]
        if ($notes -notmatch '中文 one' -or $notes -notmatch '中文 two' -or $notes -match 'Baseline|基线|-dev') { throw "Bad stable notes: $notes" }
        if ($path -eq $nexusLog -and ($notes -notmatch '(?s)English two.*English one.*### 中文' -or [regex]::Matches($notes, '### English').Count -ne 1)) { throw 'Bad Nexus grouping.' }
    }
    Add-Notes 'three'
    Test-Bump '1.0.3-dev' 'patch'
    Add-Notes 'four'
    Test-Bump '1.1.0-dev' 'minor'
    Add-Notes 'five'
    Test-Bump '1.1.1-dev' 'patch'
    Add-Notes 'six'
    Test-Bump '1.1.0' 'patch' -Stable
    $notes = ((Get-Content -LiteralPath $projectLog -Raw) -split '(?m)^## ')[1]
    if ($notes -notmatch '(?s)six.*five.*four.*three' -or $notes -match 'one|two') { throw "Bad minor notes: $notes" }
    Write-Output 'PASS development increments, stable rollups, tag reuse prevention, major and format guards'
} finally {
    $resolved = Get-Item -LiteralPath $root -Force
    if ($resolved.FullName -ne $root -or ($resolved.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected fixture path.' }
    Remove-Item -LiteralPath $resolved.FullName -Recurse -Force
}
