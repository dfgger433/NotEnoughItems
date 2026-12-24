#Requires -Version 7.0
<#
.SYNOPSIS
Prepares the current version's GitHub Release and publishes it as a public release.

.DESCRIPTION
Reads the version from src/Directory.Build.props and the release notes from
docs/CHANGELOG.md, validates the built ZIP and its checksum, then creates or
updates the GitHub Release through the GitHub CLI. The release is always public
and marked latest. Use -PrepareOnly to validate and inspect the release payload
without contacting GitHub.
#>
[CmdletBinding()]
param(
    [string]$ProjectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path,
    [string]$Target = $env:GITHUB_SHA,
    [string]$OutputDirectory,
    [switch]$PrepareOnly,
    [string]$Repository = $env:GH_REPO
)

$ErrorActionPreference = 'Stop'
$ProjectRoot = (Resolve-Path -LiteralPath $ProjectRoot).Path

function Get-ProjectVersion {
    $propsPath = Join-Path $ProjectRoot 'src/Directory.Build.props'
    if (-not (Test-Path -LiteralPath $propsPath -PathType Leaf)) {
        throw "Version source not found: $propsPath"
    }
    [xml]$props = Get-Content -LiteralPath $propsPath -Raw
    $version = [string]$props.Project.PropertyGroup.Version
    if ($version -notmatch '^\d+\.\d+\.\d+$') {
        throw "Invalid <Version> '$version' in $propsPath. Expected MAJOR.MINOR.PATCH."
    }
    return $version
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

function Get-ExistingRelease([string]$repo, [string]$tag) {
    $output = & gh api "repos/$repo/releases/tags/$tag" 2>&1
    if ($LASTEXITCODE -ne 0) {
        $message = ($output | ForEach-Object { [string]$_ }) -join "`n"
        if ($message -match 'HTTP 404|Not Found') {
            return $null
        }
        throw "Could not read the existing GitHub Release $tag.`n$message"
    }
    return (($output | ForEach-Object { [string]$_ }) -join "`n") | ConvertFrom-Json
}

$version = Get-ProjectVersion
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
}
if ($PrepareOnly) {
    Write-Output ($summary | ConvertTo-Json -Depth 6)
    return
}

Assert-PublishPrerequisites
$Target = $Target.ToLowerInvariant()

$tagCommit = & git -C $ProjectRoot rev-parse --verify --quiet "refs/tags/$tag^{commit}" 2>$null
if ($LASTEXITCODE -eq 0) {
    $tagCommit = ($tagCommit | Select-Object -First 1).Trim().ToLowerInvariant()
    if ($tagCommit -ne $Target) {
        throw "Tag $tag already points to $tagCommit, not $Target. Bump the version instead of moving a published release tag."
    }
}

$existing = Get-ExistingRelease $Repository $tag
$payloadPath = Join-Path $OutputDirectory 'release-payload.json'

if ($null -eq $existing) {
    $payload = [ordered]@{
        tag_name         = $tag
        target_commitish = $Target
        name             = $title
        body             = $notes
        draft            = $false
        prerelease       = $false
        make_latest      = 'true'
    }
    $payload | ConvertTo-Json -Depth 5 -Compress | Set-Content -LiteralPath $payloadPath -Encoding utf8NoBOM -NoNewline
    $createdOutput = & gh api --method POST "repos/$Repository/releases" --input $payloadPath 2>&1
    if ($LASTEXITCODE -ne 0) {
        throw "Could not create the public GitHub Release $tag.`n$(($createdOutput | ForEach-Object { [string]$_ }) -join "`n")"
    }
    $release = (($createdOutput | ForEach-Object { [string]$_ }) -join "`n") | ConvertFrom-Json
    $action = 'Created'
} else {
    $release = $existing
    $payload = [ordered]@{
        name        = $title
        body        = $notes
        draft       = $false
        prerelease  = $false
        make_latest = 'true'
    }
    $payload | ConvertTo-Json -Depth 5 -Compress | Set-Content -LiteralPath $payloadPath -Encoding utf8NoBOM -NoNewline
    $updatedOutput = & gh api --method PATCH "repos/$Repository/releases/$($release.id)" --input $payloadPath 2>&1
    if ($LASTEXITCODE -ne 0) {
        throw "Could not update the public GitHub Release $tag.`n$(($updatedOutput | ForEach-Object { [string]$_ }) -join "`n")"
    }
    $release = (($updatedOutput | ForEach-Object { [string]$_ }) -join "`n") | ConvertFrom-Json
    $action = 'Updated'
}

$releaseId = [string]$release.id
if ($releaseId -notmatch '^\d+$') {
    throw 'GitHub did not return a numeric release id.'
}

$uploadArgs = @('release', 'upload', $tag) + $assets + @('--repo', $Repository, '--clobber')
$uploadOutput = & gh @uploadArgs 2>&1
if ($LASTEXITCODE -ne 0) {
    throw "Could not upload the release assets.`n$(($uploadOutput | ForEach-Object { [string]$_ }) -join "`n")"
}

$verificationOutput = & gh api "repos/$Repository/releases/$releaseId" 2>&1
if ($LASTEXITCODE -ne 0) {
    throw "Could not verify the published GitHub Release $tag.`n$(($verificationOutput | ForEach-Object { [string]$_ }) -join "`n")"
}
$published = (($verificationOutput | ForEach-Object { [string]$_ }) -join "`n") | ConvertFrom-Json
if ($published.tag_name -ne $tag -or $published.name -ne $title -or $published.draft -ne $false -or $published.prerelease -ne $false) {
    throw "GitHub Release $tag was not saved as the expected public, non-prerelease release."
}
if ((([string]$published.body).TrimEnd()) -ne $notes.TrimEnd()) {
    throw "GitHub Release $tag does not contain the expected release notes from docs/CHANGELOG.md."
}
$assetNames = @($published.assets | ForEach-Object { $_.name })
foreach ($asset in $assets) {
    if ((Split-Path -Leaf $asset) -cnotin $assetNames) {
        throw "GitHub Release $tag is missing the uploaded asset $(Split-Path -Leaf $asset)."
    }
}

Write-Output "$action public GitHub Release: $title ($tag)"
Write-Output "URL: $($published.html_url)"
Write-Output "Assets: $((($assets | ForEach-Object { Split-Path -Leaf $_ }) -join ', '))"
