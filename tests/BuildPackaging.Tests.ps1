#Requires -Version 7.0
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$testRoot = Join-Path ([IO.Path]::GetTempPath()) ('nei-build-test-' + [guid]::NewGuid().ToString('N'))
$fixtureLayoutPath = 'assets/notenoughitems/screens/nei/nei_gui.json'
$texturePath = 'assets/notenoughitems/textures/gui/sprites/button.png'
$darkPack = 'resourcepacks/modernity_dark'
$fixtureLayout = '{"images":{"button":{"texture":"notenoughitems:textures/gui/sprites/button.png","srcRect":[0,0,200,20]}}}'
$buildState = @{ Calls = 0; StagedPackage = $null }

function Write-FixtureFile([string]$root, [string]$path, [string]$content) {
    $file = Join-Path $root $path
    New-Item -ItemType Directory -Path (Split-Path -Parent $file) -Force | Out-Null
    Set-Content -LiteralPath $file -Value $content
}

# Simulate a successful compiler that omitted a referenced texture from its output.
function dotnet {
    if ($args[0] -ne 'build') { throw "Unexpected dotnet invocation: $args" }
    $outputIndex = [array]::IndexOf($args, '-o')
    if ($outputIndex -lt 0) { throw 'Expected a staged build output path.' }
    $buildState.Calls++
    $output = $args[$outputIndex + 1]
    $buildState.StagedPackage = $output
    Write-FixtureFile $output 'NotEnoughItems.dll' 'fixture DLL'
    foreach ($pack in 'default', 'modernity_dark') {
        Write-FixtureFile $output "resourcepacks/$pack/pack.json" '{}'
        Write-FixtureFile $output "resourcepacks/$pack/$fixtureLayoutPath" $fixtureLayout
    }
    Write-FixtureFile $output "resourcepacks/default/$texturePath" 'fixture texture'
    Write-FixtureFile $output "$darkPack/NOTICE.md" 'fixture notice'
    $global:LASTEXITCODE = 0
}

function Assert-BuildFailure([string]$expectedPath) {
    try {
        & $buildScript -GameRoot $testRoot
        throw 'Build unexpectedly succeeded.'
    } catch {
        if ($_.Exception.Message -ne "Missing built-in UI pack file: $expectedPath") { throw }
    }
}

New-Item -ItemType Directory -Path $testRoot | Out-Null
try {
    $buildScript = Join-Path $testRoot 'scripts/Build.ps1'
    New-Item -ItemType Directory -Path (Split-Path -Parent $buildScript) | Out-Null
    Copy-Item -LiteralPath (Join-Path $projectRoot 'scripts/Build.ps1') -Destination $buildScript
    foreach ($pack in 'default', 'modernity_dark') {
        Write-FixtureFile $testRoot "resourcepacks/$pack/$fixtureLayoutPath" $fixtureLayout
    }
    Write-FixtureFile $testRoot 'resourcepacks/default/pack.json' '{}'
    Write-FixtureFile $testRoot "resourcepacks/default/$texturePath" 'fixture texture'
    Write-FixtureFile $testRoot "$darkPack/NOTICE.md" 'fixture notice'

    $dist = Join-Path $testRoot 'dist'
    $oldPackage = Join-Path $dist 'NotEnoughItems'
    Write-FixtureFile $oldPackage "$darkPack/pack.json" '{}'
    Write-FixtureFile $oldPackage "$darkPack/$texturePath" 'old texture'

    Assert-BuildFailure (Join-Path $testRoot "$darkPack/pack.json")
    Write-FixtureFile $testRoot "$darkPack/pack.json" '{}'
    Assert-BuildFailure (Join-Path $testRoot "$darkPack/$texturePath")
    if ($buildState.Calls -ne 0 -or (Get-ChildItem -LiteralPath $dist -Filter '.staging-*' -Force)) {
        throw 'Missing source files should fail before compilation or staging.'
    }

    Write-FixtureFile $testRoot "$darkPack/$texturePath" 'fixture texture'
    try {
        & $buildScript -GameRoot $testRoot
        throw 'Build unexpectedly succeeded without the staged texture.'
    } catch {
        if (!$buildState.StagedPackage) { throw }
        $missing = Join-Path $buildState.StagedPackage "$darkPack/$texturePath"
        if ($_.Exception.Message -ne "Missing built-in UI pack file: $missing") { throw }
    }
    if ($buildState.Calls -ne 1 -or (Get-ChildItem -LiteralPath $dist -Filter '.staging-*' -Force)) {
        throw 'The failed build should remove its staging directory.'
    }
    if ((Get-Content -LiteralPath (Join-Path $oldPackage "$darkPack/$texturePath")) -ne 'old texture') {
        throw 'An incomplete build should not replace the previous package.'
    }
    Write-Output 'PASS built-in pack preflight, staged file validation, and staging cleanup'
} finally {
    $resolved = Get-Item -LiteralPath $testRoot -Force
    if ($resolved.FullName -ne $testRoot -or ($resolved.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Refusing to remove unexpected test directory: $($resolved.FullName)"
    }
    Remove-Item -LiteralPath $resolved.FullName -Recurse -Force
}
