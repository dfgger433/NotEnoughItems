#Requires -Version 7.0
<#
.SYNOPSIS
Prepares the current version's GitHub Release and publishes it as a public release.

.DESCRIPTION
Reads the version from src/Directory.Build.props and the release notes from
docs/CHANGELOG.md, validates the built ZIP and its checksum, then creates or
updates a public Pre-release (-dev) or explicitly requested Latest release.
Stable publication is denied unless the caller explicitly supplies -AllowStable.
Use -PrepareOnly to validate and inspect the release payload
without contacting GitHub.
#>
[CmdletBinding()]
param(
    [string]$ProjectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path,
    [string]$Target = $env:GITHUB_SHA,
    [string]$OutputDirectory,
    [switch]$PrepareOnly,
    [switch]$AllowStable,
    [string]$Repository = $env:GH_REPO
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ReleaseVersion.ps1')
$ProjectRoot = (Resolve-Path -LiteralPath $ProjectRoot).Path

function Get-ProjectVersion {
    $propsPath = Join-Path $ProjectRoot 'src/Directory.Build.props'
    if (-not (Test-Path -LiteralPath $propsPath -PathType Leaf)) {
        throw "Version source not found: $propsPath"
    }
    return Get-ReleaseVersion (Get-Content -LiteralPath $propsPath -Raw)
}

function Get-ReleaseNotes([string]$version) {
    $changelogPath = Join-Path $ProjectRoot 'docs/CHANGELOG.md'
    if (-not (Test-Path -LiteralPath $changelogPath -PathType Leaf)) {
        throw "Project changelog not found: $changelogPath"
    }
    $text = Get-Content -LiteralPath $changelogPath -Raw
    $pattern = '(?ms)^##[ \t]+' + [regex]::Escape($version) + '[ \t]*\r?\n(?<body>.*?)(?=^##[ \t]+|\z)'
    $match = [regex]::Match($text, $pattern)
    if (-not $match.Success) {
        throw "docs/CHANGELOG.md has no '## $version' release section."
    }
    $notes = $match.Groups['body'].Value.Trim()
    if (-not $notes -or $notes -notmatch '(?m)^[ \t]*[-*+][ \t]+\S') {
        throw "docs/CHANGELOG.md has no release notes under '## $version'."
    }
    return (($notes -replace "`r`n", "`n") + "`n")
}

function Get-ReleaseAssets([string]$version) {
    $distPath = Join-Path $ProjectRoot 'dist'
    $zipName = "NotEnoughItems-$version.zip"
    $zipPath = Join-Path $distPath $zipName
    $checksumPath = "$zipPath.sha256"
    if (-not (Test-Path -LiteralPath $zipPath -PathType Leaf)) {
        throw "Release archive not found: $zipPath. Run scripts/Release.ps1 before publishing."
    }
    if (-not (Test-Path -LiteralPath $checksumPath -PathType Leaf)) {
        throw "Release checksum not found: $checksumPath. Run scripts/Release.ps1 before publishing."
    }

    $checksumLines = @(Get-Content -LiteralPath $checksumPath)
    if ($checksumLines.Count -ne 1 -or $checksumLines[0] -notmatch '^(?<hash>[0-9a-fA-F]{64})  (?<file>[^\\/]+)$') {
        throw "Invalid checksum format in $checksumPath. Expected '<sha256>  $zipName'."
    }
    $expectedHash = $Matches['hash'].ToLowerInvariant()
    $checksumFile = $Matches['file']
    if ($checksumFile -cne $zipName) {
        throw "The checksum in $checksumPath names '$checksumFile', not '$zipName'."
    }
    $actualHash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actualHash -ne $expectedHash) {
        throw "SHA-256 mismatch for $zipPath. Rebuild the archive instead of publishing it."
    }
    return @($zipPath, $checksumPath)
}

function Assert-PublishPrerequisites {
    if ([string]::IsNullOrWhiteSpace($Target) -or $Target -notmatch '^[0-9a-fA-F]{40}$') {
        throw 'A full 40-character commit SHA is required in -Target or GITHUB_SHA.'
    }
    if ($Repository -notmatch '^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$') {
        throw "Invalid GitHub repository '$Repository'. Set GH_REPO to owner/repository."
    }
    if ([string]::IsNullOrWhiteSpace($env:GH_TOKEN)) {
        throw 'GH_TOKEN is required to create or update the GitHub Release.'
    }
    if (-not (Get-Command gh -ErrorAction SilentlyContinue)) {
        throw 'GitHub CLI (gh) is required to publish the release and must be available on PATH.'
    }
    if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
        throw 'git is required to verify that an existing release tag points at the built commit.'
    }
}

function Invoke-PublishCommand {
    param(
        [string]$FailureMessage,
        [string[]]$Arguments,
        [switch]$AllowNotFound,
        [scriptblock]$CheckBeforeRetry
    )

    # Inspect CLI exit codes ourselves, even if the host turns native failures into errors.
    $PSNativeCommandUseErrorActionPreference = $false
    $retryDelays = @(2, 4, 8)
    for ($attempt = 0; ; $attempt++) {
        $output = & gh @Arguments 2>&1
        $exitCode = $LASTEXITCODE
        $message = ($output | ForEach-Object { [string]$_ }) -join "`n"
        if ($exitCode -eq 0) { return $message }
        if ($AllowNotFound -and $message -match '\bHTTP 404\b') {
            return $null
        }
        $transient = $message -match '\bHTTP (?:408|429|500|502|503|504)\b|(?m)(?:^|[ :\t])(?:unexpected[ \t]+)?EOF[ \t]*\r?$|connection reset|connection timed out|i/o timeout|TLS handshake timeout|context deadline exceeded'
        if ($transient -and $attempt -lt $retryDelays.Count) {
            $delay = $retryDelays[$attempt]
            Write-Warning "$FailureMessage (temporary network or GitHub API failure). Retrying in $delay seconds."
            Start-Sleep -Seconds $delay
        }
        if ($CheckBeforeRetry -and ($transient -or $message -match '\bHTTP 422\b')) {
            $recovered = & $CheckBeforeRetry
            if ($null -ne $recovered) { return $recovered }
        }
        if (-not $transient -or $attempt -ge $retryDelays.Count) {
            throw "$FailureMessage (gh exit $exitCode).`n$message"
        }
    }
}

function Get-ExistingReleaseJson([string]$repo, [string]$tag) {
    Invoke-PublishCommand -FailureMessage "Could not read the existing GitHub Release $tag" `
        -Arguments @('api', "repos/$repo/releases/tags/$tag") -AllowNotFound
}

function Assert-RemoteTag([switch]$AllowMissing) {
    $json = Invoke-PublishCommand -FailureMessage "Could not read the remote tag $tag" `
        -Arguments @('api', "repos/$Repository/git/ref/tags/$tag") -AllowNotFound:$AllowMissing
    if ($null -eq $json -and $AllowMissing) { return }
    $object = (ConvertFrom-Json -InputObject $json).object
    for ($depth = 0; $object.type -eq 'tag' -and $depth -lt 5; $depth++) {
        if ($object.sha -notmatch '^[0-9a-f]{40}$') { throw "Invalid tag object for $tag." }
        $annotated = Invoke-PublishCommand -FailureMessage "Could not resolve the annotated tag $tag" `
            -Arguments @('api', "repos/$Repository/git/tags/$($object.sha)") | ConvertFrom-Json
        $object = $annotated.object
    }
    if ($object.type -ne 'commit' -or $object.sha -ne $Target) {
        throw "Remote tag $tag does not point at $Target. Refusing to publish or replace assets for another commit."
    }
}

function Get-ReleaseById {
    Invoke-PublishCommand -FailureMessage "Could not read GitHub Release $tag ($releaseId)" `
        -Arguments @('api', "repos/$Repository/releases/$releaseId") | ConvertFrom-Json
}

function Test-UploadedAsset($Release, [string]$Name, [long]$Size, [string]$Digest) {
    return @($Release.assets | Where-Object {
        $_.name -ceq $Name -and $_.state -eq 'uploaded' -and $_.size -eq $Size -and $_.digest -eq $Digest
    }).Count -eq 1
}

$version = Get-ProjectVersion
$prerelease = $version.EndsWith('-dev')
if (!$prerelease -and !$AllowStable -and !$PrepareOnly) {
    throw "Stable publication of $version is disabled by default. Run the explicitly approved stable workflow with -AllowStable."
}
$makeLatest = if ($prerelease) { 'false' } else { 'true' }
$tag = "v$version"
$title = "Not Enough Items $version"
$notes = Get-ReleaseNotes $version
$assets = @(Get-ReleaseAssets $version)

if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path ([IO.Path]::GetTempPath()) ('nei-release-' + [guid]::NewGuid().ToString('N'))
}
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$notesPath = Join-Path $OutputDirectory 'notes.md'
Set-Content -LiteralPath $notesPath -Value $notes -Encoding utf8NoBOM -NoNewline

$summary = [ordered]@{
    version    = $version
    tag        = $tag
    title      = $title
    notes      = $notes
    notesFile  = $notesPath
    assets     = @($assets)
    target     = $Target
    repository = $Repository
    public     = $true
    prerelease = $prerelease
    make_latest = $makeLatest
}
if ($PrepareOnly) {
    Write-Output ($summary | ConvertTo-Json -Depth 6)
    return
}

Assert-PublishPrerequisites
$Target = $Target.ToLowerInvariant()

$checkout = & git -C $ProjectRoot rev-parse --verify HEAD
if ($LASTEXITCODE -ne 0 -or $checkout -ne $Target) {
    throw "The release checkout does not match the target commit $Target."
}

$parentProps = (& git -C $ProjectRoot show 'HEAD^:src/Directory.Build.props') -join "`n"
if ($LASTEXITCODE -ne 0) { throw 'Release verification requires the parent commit.' }
$previous = Get-ReleaseVersion $parentProps
$message = & git -C $ProjectRoot show -s --format=%b HEAD
if ($LASTEXITCODE -ne 0) { throw 'Cannot read release intent.' }
Assert-ReleaseIntent $previous $version $message
$parentLog = (& git -C $ProjectRoot show 'HEAD^:docs/CHANGELOG.md') -join "`n"
if ($LASTEXITCODE -ne 0) { throw 'Cannot read previous release history.' }
Assert-ReleaseStep $previous $version (Get-StableBaseline $previous $parentLog)

Assert-RemoteTag -AllowMissing
if (!$prerelease) {
    # A rerun of an older stable commit must not roll back Latest.
    $latestJson = Invoke-PublishCommand -FailureMessage 'Could not read Latest' `
        -Arguments @('api', "repos/$Repository/releases/latest") -AllowNotFound
    if ($latestJson) {
        $latestTag = ($latestJson | ConvertFrom-Json).tag_name
        if ((Get-ReleaseNumber ($latestTag -creplace '^v', '')) -gt (Get-ReleaseNumber $version)) {
            throw "Refusing to replace newer Latest $latestTag with $tag."
        }
    }
}
$existing = Get-ExistingReleaseJson $Repository $tag
if ($null -ne $existing) { $existing = ConvertFrom-Json -InputObject $existing }
$payloadPath = Join-Path $OutputDirectory 'release-payload.json'
$payload = [ordered]@{
    name        = $title
    body        = $notes
    draft       = $false
    prerelease  = $prerelease
    make_latest = $makeLatest
}
if ($null -eq $existing) {
    $payload.tag_name = $tag
    $payload.target_commitish = $Target
}
$payload | ConvertTo-Json -Depth 5 -Compress | Set-Content -LiteralPath $payloadPath -Encoding utf8NoBOM -NoNewline
if ($null -eq $existing) {
    $createdOutput = Invoke-PublishCommand -FailureMessage "Could not create the public GitHub Release $tag" `
        -Arguments @('api', '--method', 'POST', "repos/$Repository/releases", '--input', $payloadPath) `
        -CheckBeforeRetry {
            # The response can be lost after GitHub creates the release. Look it up before repeating POST.
            Get-ExistingReleaseJson $Repository $tag
        }
    $release = $createdOutput | ConvertFrom-Json
    $action = 'Created'
} else {
    Assert-RemoteTag
    $release = $existing
    $release = Invoke-PublishCommand -FailureMessage "Could not update the public GitHub Release $tag" `
        -Arguments @('api', '--method', 'PATCH', "repos/$Repository/releases/$($release.id)", '--input', $payloadPath) |
        ConvertFrom-Json
    $action = 'Updated'
}

$releaseId = [string]$release.id
if ($releaseId -notmatch '^\d+$') {
    throw 'GitHub did not return a numeric release id.'
}

Assert-RemoteTag
$state = Get-ReleaseById
$expectedAssets = foreach ($path in $assets) {
    $file = Get-Item -LiteralPath $path
    $digest = 'sha256:' + (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    [pscustomobject]@{ Path = $path; Name = $file.Name; Size = $file.Length; Digest = $digest }
}
foreach ($asset in $expectedAssets) {
    if (Test-UploadedAsset $state $asset.Name $asset.Size $asset.Digest) { continue }
    $uploadArgs = @('release', 'upload', $tag, $asset.Path, '--repo', $Repository, '--clobber')
    Invoke-PublishCommand -FailureMessage "Could not upload $($asset.Name) for $tag" -Arguments $uploadArgs `
        -CheckBeforeRetry {
            if (Test-UploadedAsset (Get-ReleaseById) $asset.Name $asset.Size $asset.Digest) { return 'Already uploaded' }
        } | Out-Null
}

$published = Get-ReleaseById
if ($published.tag_name -cne $tag -or $published.name -cne $title -or $published.draft -ne $false -or $published.prerelease -ne $prerelease) {
    throw "GitHub Release $tag was not saved as public with prerelease=$prerelease."
}
if (!$prerelease) {
    $latest = Invoke-PublishCommand -FailureMessage 'Could not verify Latest' -Arguments @('api', "repos/$Repository/releases/latest") | ConvertFrom-Json
    if ($latest.tag_name -cne $tag) { throw "GitHub did not mark $tag as Latest." }
}
if ((([string]$published.body).TrimEnd()) -ne $notes.TrimEnd()) {
    throw "GitHub Release $tag does not contain the expected release notes from docs/CHANGELOG.md."
}
foreach ($asset in $expectedAssets) {
    if (-not (Test-UploadedAsset $published $asset.Name $asset.Size $asset.Digest)) {
        throw "GitHub Release $tag is missing a verified upload of $($asset.Name)."
    }
}

Write-Output "$action public GitHub Release: $title ($tag)"
Write-Output "URL: $($published.html_url)"
Write-Output "Assets: $((($assets | ForEach-Object { Split-Path -Leaf $_ }) -join ', '))"
