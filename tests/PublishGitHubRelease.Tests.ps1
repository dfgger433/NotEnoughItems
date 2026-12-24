#Requires -Version 7.0
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$publishScript = Join-Path $projectRoot 'scripts/Publish-GitHubRelease.ps1'
$testRoot = Join-Path ([IO.Path]::GetTempPath()) ('nei-publish-test-' + [guid]::NewGuid().ToString('N'))
$fixtureOutput = Join-Path $testRoot 'prepared'
$fixtureSucceeded = $false
$savedToken = $env:GH_TOKEN
$savedRepo = $env:GH_REPO

function Write-FixtureFile([string]$root, [string]$path, [string]$content) {
    $file = Join-Path $root $path
    New-Item -ItemType Directory -Path (Split-Path -Parent $file) -Force | Out-Null
    Set-Content -LiteralPath $file -Value $content -Encoding utf8NoBOM -NoNewline
}

function Set-FixtureChecksum([string]$root) {
    $zip = Join-Path $root 'dist/NotEnoughItems-1.2.3.zip'
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    Write-FixtureFile $root 'dist/NotEnoughItems-1.2.3.zip.sha256' "$hash  NotEnoughItems-1.2.3.zip"
}

try {
    New-Item -ItemType Directory -Path $testRoot | Out-Null
    Write-FixtureFile $testRoot 'src/Directory.Build.props' '<Project><PropertyGroup><Version>1.2.3</Version></PropertyGroup></Project>'
    Write-FixtureFile $testRoot 'docs/CHANGELOG.md' "# 更新记录`n`n## 未发布`n`n- Future change.`n`n## 1.2.3`n`n- Publish releases automatically.`n- Keep release notes from the project changelog.`n`n## 1.2.2`n`n- Previous change.`n"
    $zip = Join-Path $testRoot 'dist/NotEnoughItems-1.2.3.zip'
    New-Item -ItemType Directory -Path (Split-Path -Parent $zip) -Force | Out-Null
    [IO.File]::WriteAllBytes($zip, [Text.UTF8Encoding]::new($false).GetBytes('fixture release archive'))
    Set-FixtureChecksum $testRoot

    $prepared = (& $publishScript -ProjectRoot $testRoot -PrepareOnly -OutputDirectory $fixtureOutput) -join "`n" | ConvertFrom-Json
    if ($prepared.version -ne '1.2.3' -or $prepared.tag -ne 'v1.2.3' -or $prepared.title -ne 'Not Enough Items 1.2.3') {
        throw 'Prepared release identity does not match the version source.'
    }
    $expectedNotes = "- Publish releases automatically.`n- Keep release notes from the project changelog.`n"
    if ($prepared.notes -ne $expectedNotes -or $prepared.notes -match '未发布|Future change|Previous change') {
        throw 'Prepared notes did not isolate the current version section.'
    }
    if ((Get-Content -LiteralPath $prepared.notesFile -Raw) -ne $expectedNotes) {
        throw 'Prepared notes file does not match the release notes.'
    }
    if (@($prepared.assets).Count -ne 2 -or $prepared.public -ne $true) {
        throw 'Prepared release must list both assets and be public.'
    }

    Set-Content -LiteralPath "$zip.sha256" -Value (('0' * 64) + '  NotEnoughItems-1.2.3.zip') -Encoding ascii -NoNewline
    try {
        & $publishScript -ProjectRoot $testRoot -PrepareOnly -OutputDirectory $fixtureOutput | Out-Null
        throw 'A mismatched checksum unexpectedly published.'
    } catch {
        if ($_.Exception.Message -notmatch 'SHA-256 mismatch') { throw }
    }
    Set-FixtureChecksum $testRoot

    Write-FixtureFile $testRoot 'docs/CHANGELOG.md' "# 更新记录`n`n## 1.2.2`n`n- Previous change.`n"
    try {
        & $publishScript -ProjectRoot $testRoot -PrepareOnly -OutputDirectory $fixtureOutput | Out-Null
        throw 'Missing release notes unexpectedly published.'
    } catch {
        if ($_.Exception.Message -notmatch "no '## 1.2.3' release section") { throw }
    }
    Write-FixtureFile $testRoot 'docs/CHANGELOG.md' "# 更新记录`n`n## 1.2.3`n`n- Publish releases automatically.`n- Keep release notes from the project changelog.`n"
    Write-Output 'PASS release metadata extraction and archive checksum validation'

    # Simulate GitHub CLI responses to exercise public create/update requests without network access.
    & git -C $testRoot init --quiet
    & git -C $testRoot config user.name 'Release Test'
    & git -C $testRoot config user.email 'release-test@example.invalid'
    & git -C $testRoot add src docs
    & git -C $testRoot commit --quiet -m 'fixture release'
    if ($LASTEXITCODE -ne 0) { throw 'Could not create the fixture Git commit.' }
    $target = (& git -C $testRoot rev-parse HEAD).Trim()

    $env:GH_TOKEN = 'fixture-token'
    $env:GH_REPO = 'example/not-enough-items'
    $fakeState = @{ Existing = $false; Payload = $null; Uploads = @(); Calls = [System.Collections.Generic.List[string]]::new() }
    function global:gh {
        $ghArgs = @($args | ForEach-Object { [string]$_ })
        $joined = $ghArgs -join ' '
        $fakeState.Calls.Add($joined)
        $global:LASTEXITCODE = 0
        if ($joined -eq 'api repos/example/not-enough-items/releases/tags/v1.2.3') {
            if ($fakeState.Existing) {
                return (@{ id = 77; tag_name = 'v1.2.3'; name = 'Not Enough Items 1.2.3'; draft = $true; body = 'old' } | ConvertTo-Json -Compress)
            }
            $global:LASTEXITCODE = 1
            return 'gh: Not Found (HTTP 404)'
        }
        if ($joined -match '^api --method (POST|PATCH) repos/example/not-enough-items/releases(?:/\d+)? --input (.+)$') {
            $fakeState.Payload = Get-Content -LiteralPath $Matches[2] -Raw | ConvertFrom-Json
            $state = @{ id = 77; tag_name = 'v1.2.3'; name = $fakeState.Payload.name; draft = $fakeState.Payload.draft; prerelease = $fakeState.Payload.prerelease; body = $fakeState.Payload.body; html_url = 'https://example.invalid/release' }
            return ($state | ConvertTo-Json -Compress)
        }
        if ($ghArgs[0] -eq 'release' -and $ghArgs[1] -eq 'upload') {
            $fakeState.Uploads = @($ghArgs)
            return 'uploaded'
        }
        if ($joined -eq 'api repos/example/not-enough-items/releases/77') {
            $state = @{
                id = 77; tag_name = 'v1.2.3'; name = $fakeState.Payload.name; draft = $fakeState.Payload.draft
                prerelease = $fakeState.Payload.prerelease; body = $fakeState.Payload.body; html_url = 'https://example.invalid/release'
                assets = @(
                    @{ name = 'NotEnoughItems-1.2.3.zip' },
                    @{ name = 'NotEnoughItems-1.2.3.zip.sha256' }
                )
            }
            return ($state | ConvertTo-Json -Depth 4 -Compress)
        }
        throw "Unexpected gh invocation: $joined"
    }

    & $publishScript -ProjectRoot $testRoot -Target $target -OutputDirectory $fixtureOutput | Out-Null
    if ($fakeState.Payload.draft -ne $false -or $fakeState.Payload.name -ne 'Not Enough Items 1.2.3' -or $fakeState.Payload.tag_name -ne 'v1.2.3' -or $fakeState.Payload.make_latest -ne 'true') {
        throw 'New releases must be public, latest, and use the expected tag and title.'
    }
    if ($fakeState.Payload.target_commitish -ne $target -or $fakeState.Payload.body -notmatch 'Publish releases automatically') {
        throw 'New release payload is missing the target commit or changelog notes.'
    }
    if (($fakeState.Uploads -join '|') -notmatch 'release\|upload\|v1\.2\.3\|.*NotEnoughItems-1\.2\.3\.zip\|.*\.sha256\|--repo\|example/not-enough-items\|--clobber') {
        throw 'Release assets were not uploaded with overwrite enabled.'
    }

    $fakeState.Existing = $true
    $fakeState.Calls.Clear()
    & $publishScript -ProjectRoot $testRoot -Target $target -OutputDirectory $fixtureOutput | Out-Null
    if ($fakeState.Payload.PSObject.Properties.Name -contains 'tag_name') {
        throw 'Updating an existing release must not try to recreate its tag.'
    }
    if ($fakeState.Payload.draft -or -not $fakeState.Payload.make_latest -or -not ($fakeState.Calls -match '^api --method PATCH ')) {
        throw 'Existing releases must be updated in place, made public and marked latest.'
    }
    Write-Output 'PASS public release create and update payloads'
    $fixtureSucceeded = $true
} finally {
    $env:GH_TOKEN = $savedToken
    $env:GH_REPO = $savedRepo
    Remove-Item Function:\gh -ErrorAction SilentlyContinue
    $resolved = Get-Item -LiteralPath $testRoot -Force
    if ($resolved.FullName -ne $testRoot -or ($resolved.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Refusing to remove unexpected test directory: $($resolved.FullName)"
    }
    Remove-Item -LiteralPath $resolved.FullName -Recurse -Force
    if (-not $fixtureSucceeded -and $Error.Count -eq 0) { throw 'Release publishing tests did not complete.' }
}
