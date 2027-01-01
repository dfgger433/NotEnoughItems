#Requires -Version 7.0
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$publishScript = Join-Path $projectRoot 'scripts/Publish-GitHubRelease.ps1'
$testRoot = Join-Path ([IO.Path]::GetTempPath()) ('nei-publish-test-' + [guid]::NewGuid().ToString('N'))
$fixtureOutput = Join-Path $testRoot 'prepared'
$fixtureSucceeded = $false
$savedToken = $env:GH_TOKEN
$savedRepo = $env:GH_REPO
$savedExitCode = $global:LASTEXITCODE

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
    if (@($prepared.assets).Count -ne 2 -or $prepared.public -ne $true -or $prepared.prerelease -ne $false -or $prepared.make_latest -cne 'true') {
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
    Write-FixtureFile $testRoot 'src/Directory.Build.props' '<Project><PropertyGroup><Version>1.2.2</Version></PropertyGroup></Project>'
    & git -C $testRoot add src docs
    & git -C $testRoot commit --quiet -m 'previous fixture release'
    Write-FixtureFile $testRoot 'src/Directory.Build.props' '<Project><PropertyGroup><Version>1.2.3</Version></PropertyGroup></Project>'
    & git -C $testRoot commit --quiet -am 'fixture release' -m 'Release-Latest: 1.2.3'
    if ($LASTEXITCODE -ne 0) { throw 'Could not create the fixture Git commit.' }
    $target = (& git -C $testRoot rev-parse HEAD).Trim()

    $env:GH_TOKEN = 'fixture-token'
    $env:GH_REPO = 'example/not-enough-items'
    $fakeState = @{
        Existing = $false; Payload = $null; Uploads = @(); Calls = [System.Collections.Generic.List[string]]::new()
        Failures = @{}; Delays = [System.Collections.Generic.List[int]]::new(); LoseCreateResponse = $false
        TagCommit = $target; Tag = 'v1.2.3'; Latest = 'v1.2.3'; Uploaded = @{}; LoseUploadResponse = $false
    }
    function Start-Sleep([int]$Seconds) {
        $fakeState.Delays.Add($Seconds)
    }
    function global:gh {
        $ghArgs = @($args | ForEach-Object { [string]$_ })
        $joined = $ghArgs -join ' '
        $fakeState.Calls.Add($joined)
        $global:LASTEXITCODE = 0
        $operation = switch -Regex ($joined) {
            '^api repos/.+/git/ref/tags/' { 'tag' }
            '^api repos/.+/releases/tags/' { 'lookup' }
            '^api repos/.+/releases/latest$' { 'latest' }
            '^api --method POST ' { 'create' }
            '^api --method PATCH ' { 'update' }
            '^release upload ' { 'upload' }
            '^api repos/.+/releases/\d+$' { 'verify' }
        }
        if ($fakeState.Failures.ContainsKey($operation) -and $fakeState.Failures[$operation].Count -gt 0) {
            $global:LASTEXITCODE = 1
            return $fakeState.Failures[$operation].Dequeue()
        }
        if ($operation -eq 'tag') {
            if (-not $fakeState.Existing) {
                $global:LASTEXITCODE = 1
                return 'gh: Not Found (HTTP 404)'
            }
            return (@{ object = @{ type = 'commit'; sha = $fakeState.TagCommit } } | ConvertTo-Json -Compress)
        }
        if ($operation -eq 'latest') { return (@{ tag_name = $fakeState.Latest } | ConvertTo-Json -Compress) }
        if ($joined -eq "api repos/example/not-enough-items/releases/tags/$($fakeState.Tag)") {
            if ($fakeState.Existing) {
                if ($fakeState.LoseCreateResponse -and $fakeState.Payload) {
                    return (@{ id = 77; tag_name = 'v1.2.3' } | ConvertTo-Json -Compress)
                }
                return (@{ id = 77; tag_name = 'v1.2.3'; name = 'Not Enough Items 1.2.3'; draft = $true; body = 'old' } | ConvertTo-Json -Compress)
            }
            $global:LASTEXITCODE = 1
            return 'gh: Not Found (HTTP 404)'
        }
        if ($joined -match '^api --method (POST|PATCH) repos/example/not-enough-items/releases(?:/\d+)? --input (.+)$') {
            $fakeState.Payload = Get-Content -LiteralPath $Matches[2] -Raw | ConvertFrom-Json
            if ($Matches[1] -eq 'POST') {
                $fakeState.Existing = $true
                if ($fakeState.LoseCreateResponse) {
                    $global:LASTEXITCODE = 1
                    return 'Post "https://api.github.com/repos/example/not-enough-items/releases": EOF'
                }
            }
            $state = @{ id = 77; tag_name = 'v1.2.3'; name = $fakeState.Payload.name; draft = $fakeState.Payload.draft; prerelease = $fakeState.Payload.prerelease; body = $fakeState.Payload.body; html_url = 'https://example.invalid/release' }
            return ($state | ConvertTo-Json -Compress)
        }
        if ($ghArgs[0] -eq 'release' -and $ghArgs[1] -eq 'upload') {
            $fakeState.Uploads += ,$ghArgs
            $file = Get-Item -LiteralPath $ghArgs[3]
            $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
            $fakeState.Uploaded[$file.Name] = @{ name = $file.Name; size = $file.Length; state = 'uploaded'; digest = "sha256:$hash" }
            if ($fakeState.LoseUploadResponse) {
                $fakeState.LoseUploadResponse = $false
                $global:LASTEXITCODE = 1
                return 'Post: EOF'
            }
            return 'uploaded'
        }
        if ($joined -eq 'api repos/example/not-enough-items/releases/77') {
            $state = @{
                id = 77; tag_name = $fakeState.Tag; name = $fakeState.Payload.name; draft = $fakeState.Payload.draft
                prerelease = $fakeState.Payload.prerelease; body = $fakeState.Payload.body; html_url = 'https://example.invalid/release'
                assets = @($fakeState.Uploaded.Values)
            }
            return ($state | ConvertTo-Json -Depth 4 -Compress)
        }
        throw "Unexpected gh invocation: $joined"
    }

    & $publishScript -ProjectRoot $testRoot -Target $target -AllowStable -OutputDirectory $fixtureOutput | Out-Null
    if ($fakeState.Payload.draft -ne $false -or $fakeState.Payload.name -ne 'Not Enough Items 1.2.3' -or $fakeState.Payload.tag_name -ne 'v1.2.3' -or $fakeState.Payload.make_latest -ne 'true') {
        throw 'New releases must be public, latest, and use the expected tag and title.'
    }
    if ($fakeState.Payload.target_commitish -ne $target -or $fakeState.Payload.body -notmatch 'Publish releases automatically') {
        throw 'New release payload is missing the target commit or changelog notes.'
    }
    if ($fakeState.Uploads.Count -ne 2 -or $fakeState.Uploaded.Count -ne 2 -or
        @($fakeState.Uploads | Where-Object { $_.Count -eq 7 -and $_[-1] -eq '--clobber' }).Count -ne 2) {
        throw 'Release assets must be uploaded separately with overwrite enabled.'
    }

    $fakeState.Existing = $true
    $fakeState.Calls.Clear()
    & $publishScript -ProjectRoot $testRoot -Target $target -AllowStable -OutputDirectory $fixtureOutput | Out-Null
    if ($fakeState.Payload.PSObject.Properties.Name -contains 'tag_name') {
        throw 'Updating an existing release must not try to recreate its tag.'
    }
    if ($fakeState.Payload.draft -or $fakeState.Payload.prerelease -ne $false -or $fakeState.Payload.make_latest -cne 'true' -or -not ($fakeState.Calls -match '^api --method PATCH ')) {
        throw 'Existing releases must be updated in place, made public and marked latest.'
    }
    if ($fakeState.Calls -match '^release upload ') { throw 'An intact upload must not be replaced on rerun.' }
    Write-Output 'PASS public release create and update payloads'

    $lookupEof = 'Get "https://api.github.com/repos/example/not-enough-items/releases/tags/v1.2.3": EOF'
    $fakeState.Existing = $false
    $fakeState.Uploaded.Clear()
    $fakeState.Calls.Clear()
    $fakeState.Failures = @{
        lookup = [Collections.Generic.Queue[string]]::new([string[]]@($lookupEof, 'unexpected EOF'))
        create = [Collections.Generic.Queue[string]]::new([string[]]@('Post: EOF'))
        upload = [Collections.Generic.Queue[string]]::new([string[]]@('Post: EOF'))
        verify = [Collections.Generic.Queue[string]]::new([string[]]@('gh: Service Unavailable (HTTP 503)'))
    }
    & $publishScript -ProjectRoot $testRoot -Target $target -AllowStable -OutputDirectory $fixtureOutput 3>$null | Out-Null
    if (($fakeState.Delays -join ',') -ne '2,4,2,2,2' -or @($fakeState.Calls -match '^api --method POST ').Count -ne 2) {
        throw 'Transient lookup, create, upload and verification EOFs must retry with bounded backoff.'
    }

    $fakeState.LoseCreateResponse = $true
    $fakeState.Existing = $false
    $fakeState.Delays.Clear()
    $fakeState.Calls.Clear()
    & $publishScript -ProjectRoot $testRoot -Target $target -AllowStable -OutputDirectory $fixtureOutput 3>$null | Out-Null
    if (($fakeState.Delays -join ',') -ne '2' -or @($fakeState.Calls -match '^api --method POST ').Count -ne 1 -or
        @($fakeState.Calls -match '^api repos/.+/releases/tags/').Count -ne 2) {
        throw 'A lost creation response must recover the release by tag, without a second POST.'
    }
    $fakeState.LoseCreateResponse = $false

    $fakeState.Uploaded['NotEnoughItems-1.2.3.zip'].state = 'starter'
    $fakeState.LoseUploadResponse = $true
    $fakeState.Delays.Clear()
    $fakeState.Calls.Clear()
    & $publishScript -ProjectRoot $testRoot -Target $target -AllowStable -OutputDirectory $fixtureOutput 3>$null | Out-Null
    if (($fakeState.Delays -join ',') -ne '2' -or @($fakeState.Calls -match '^release upload ').Count -ne 1) {
        throw 'A partial upload must be repaired; a lost upload response must not replace the successful asset.'
    }

    $fakeState.TagCommit = '0' * 40
    $fakeState.Calls.Clear()
    try {
        & $publishScript -ProjectRoot $testRoot -Target $target -AllowStable -OutputDirectory $fixtureOutput | Out-Null
        throw 'A release targeting a different commit unexpectedly proceeded.'
    } catch {
        if ($_.Exception.Message -notlike 'Remote tag * does not point at *') { throw }
    }
    if ($fakeState.Calls.Count -ne 1) { throw 'A mismatched remote tag must fail before any release changes.' }
    $fakeState.TagCommit = $target

    $fakeState.Delays.Clear()
    $fakeState.Failures.update = [Collections.Generic.Queue[string]]::new([string[]]@('Patch: EOF'))
    & $publishScript -ProjectRoot $testRoot -Target $target -AllowStable -OutputDirectory $fixtureOutput 3>$null | Out-Null
    if (($fakeState.Delays -join ',') -ne '2') { throw 'An idempotent PATCH must retry on EOF.' }

    $fakeState.Delays.Clear()
    $fakeState.Calls.Clear()
    $fakeState.Failures.lookup = [Collections.Generic.Queue[string]]::new([string[]](@($lookupEof) * 4))
    try {
        & $publishScript -ProjectRoot $testRoot -Target $target -AllowStable -OutputDirectory $fixtureOutput 3>$null | Out-Null
        throw 'A persistent EOF unexpectedly succeeded.'
    } catch {
        if ($_.Exception.Message -notlike "*Could not read the existing GitHub Release*${lookupEof}") { throw }
    }
    if (($fakeState.Delays -join ',') -ne '2,4,8' -or @($fakeState.Calls -match '^api repos/.+/releases/tags/').Count -ne 4) {
        throw 'Persistent EOF must fail after exactly three retries.'
    }

    $fakeState.Delays.Clear()
    $fakeState.Calls.Clear()
    $fakeState.Failures.lookup.Enqueue('gh: Bad credentials (HTTP 401)')
    try {
        & $publishScript -ProjectRoot $testRoot -Target $target -AllowStable -OutputDirectory $fixtureOutput | Out-Null
        throw 'An authentication failure unexpectedly succeeded.'
    } catch {
        if ($_.Exception.Message -notmatch 'HTTP 401') { throw }
    }
    if ($fakeState.Delays.Count -ne 0 -or @($fakeState.Calls -match '^api repos/.+/releases/tags/').Count -ne 1) { throw 'HTTP 401 must fail without retries.' }
    Write-Output 'PASS network retry, remote tag guarding, and recovery after lost create/upload responses'

    $fakeState.Latest = 'v1.2.4'
    $fakeState.Calls.Clear()
    try {
        & $publishScript -ProjectRoot $testRoot -Target $target -AllowStable -OutputDirectory $fixtureOutput | Out-Null
        throw 'Stale release was allowed to replace Latest.'
    } catch {
        if ($_.Exception.Message -notmatch 'newer Latest' -or $fakeState.Calls -match '--method|release upload') { throw }
    }
    $fakeState.Latest = 'v1.2.3'
    $fakeState.Existing = $false
    $fakeState.Uploaded.Clear()
    $fakeState.Tag = 'v1.2.4-dev'
    Write-FixtureFile $testRoot 'src/Directory.Build.props' '<Project><PropertyGroup><Version>1.2.4-dev</Version></PropertyGroup></Project>'
    Write-FixtureFile $testRoot 'docs/CHANGELOG.md' "## 1.2.4-dev`n`n- Preview change.`n`n## 1.2.3`n`n- Stable change.`n"
    $devZip = 'NotEnoughItems-1.2.4-dev.zip'
    Copy-Item -LiteralPath $zip -Destination (Join-Path $testRoot "dist/$devZip")
    Write-FixtureFile $testRoot "dist/$devZip.sha256" "$((Get-FileHash -LiteralPath $zip).Hash)  $devZip"
    & git -C $testRoot commit --quiet -am 'development build'
    $fakeState.TagCommit = (& git -C $testRoot rev-parse HEAD).Trim()
    foreach ($method in 'POST', 'PATCH') {
        $fakeState.Calls.Clear()
        & $publishScript -ProjectRoot $testRoot -Target $fakeState.TagCommit -OutputDirectory $fixtureOutput | Out-Null
        $payload = $fakeState.Payload
        if (!($fakeState.Calls -match "^api --method $method ") -or $payload.prerelease -ne $true -or $payload.make_latest -cne 'false' -or
            $payload.draft -ne $false -or $payload.name -cne 'Not Enough Items 1.2.4-dev' -or $payload.body.Trim() -cne '- Preview change.' -or
            !$fakeState.Uploaded.ContainsKey($devZip) -or !$fakeState.Uploaded.ContainsKey("$devZip.sha256")) {
            throw "Invalid Pre-release $method request."
        }
    }
    Write-Output 'PASS development create and update preserve Pre-release, assets and notes'

    Write-FixtureFile $testRoot 'src/Directory.Build.props' '<Project><PropertyGroup><Version>1.2.4</Version></PropertyGroup></Project>'
    Write-FixtureFile $testRoot 'docs/CHANGELOG.md' "## 1.2.4`n`n- Unapproved release.`n"
    $stableZip = 'NotEnoughItems-1.2.4.zip'
    Copy-Item -LiteralPath $zip -Destination (Join-Path $testRoot "dist/$stableZip")
    Write-FixtureFile $testRoot "dist/$stableZip.sha256" "$((Get-FileHash -LiteralPath $zip).Hash)  $stableZip"
    & git -C $testRoot commit --quiet -am 'Release-Latest: 1.2.4'
    $fakeState.Calls.Clear()
    try {
        & $publishScript -ProjectRoot $testRoot -Target (& git -C $testRoot rev-parse HEAD) -AllowStable -OutputDirectory $fixtureOutput | Out-Null
        throw 'A subject-only stable release was accepted.'
    } catch {
        if ($_.Exception.Message -notmatch 'standalone body line' -or $fakeState.Calls.Count) { throw }
    }
    Write-FixtureFile $testRoot 'docs/CHANGELOG.md' "## 1.2.4`n`n- Explicitly authorized release.`n"
    & git -C $testRoot commit --amend --quiet -am 'stable fixture release' -m 'Release-Latest: 1.2.4'
    $fakeState.Calls.Clear()
    try {
        & $publishScript -ProjectRoot $testRoot -Target (& git -C $testRoot rev-parse HEAD) -OutputDirectory $fixtureOutput | Out-Null
        throw 'A stable release without -AllowStable was accepted.'
    } catch {
        if ($_.Exception.Message -notmatch 'disabled by default' -or $fakeState.Calls.Count) { throw }
    }
    $fakeState.Tag = 'v1.2.4'
    $fakeState.Latest = 'v1.2.4'
    $fakeState.Existing = $false
    $fakeState.TagCommit = (& git -C $testRoot rev-parse HEAD).Trim()
    $fakeState.Uploaded.Clear()
    $fakeState.Calls.Clear()
    & $publishScript -ProjectRoot $testRoot -Target $fakeState.TagCommit -AllowStable -OutputDirectory $fixtureOutput | Out-Null
    if ($fakeState.Payload.prerelease -ne $false -or $fakeState.Payload.make_latest -cne 'true' -or
        $fakeState.Payload.tag_name -cne 'v1.2.4') {
        throw 'An explicitly approved stable release did not publish as Latest.'
    }
    Write-Output 'PASS stable publication requires explicit intent and explicit stable channel'
    $fixtureSucceeded = $true
} finally {
    $env:GH_TOKEN = $savedToken
    $env:GH_REPO = $savedRepo
    # The CLI double deliberately returns nonzero for injected failures. Do not
    # let its last result become the GitHub Actions pwsh step's exit status.
    $global:LASTEXITCODE = $savedExitCode
    Remove-Item Function:\gh -ErrorAction SilentlyContinue
    $resolved = Get-Item -LiteralPath $testRoot -Force
    if ($resolved.FullName -ne $testRoot -or ($resolved.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Refusing to remove unexpected test directory: $($resolved.FullName)"
    }
    Remove-Item -LiteralPath $resolved.FullName -Recurse -Force
    if (-not $fixtureSucceeded -and $Error.Count -eq 0) { throw 'Release publishing tests did not complete.' }
}
