#Requires -Version 7.0
[CmdletBinding()]
param([switch]$Preview)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ReleaseVersion.ps1')
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$propsPath = 'src/Directory.Build.props'

function Invoke-ReleaseGit([string[]]$GitArguments) {
    $result = & git -C $root @GitArguments
    if ($LASTEXITCODE -ne 0) { throw "git $($GitArguments[0]) failed with exit code $LASTEXITCODE." }
    return $result
}

function Get-VersionAt([string]$Commit) {
    [xml]$props = (Invoke-ReleaseGit @('show', "${Commit}:$propsPath")) -join "`n"
    return Get-ReleaseVersion $props
}

if ((Invoke-ReleaseGit @('branch', '--show-current')) -cne 'master' -or
    (Invoke-ReleaseGit @('rev-parse', '--symbolic-full-name', '@{upstream}')) -cne 'refs/remotes/origin/master') {
    throw 'Run this script from local master tracking origin/master.'
}
if (Invoke-ReleaseGit @('status', '--porcelain=v1')) {
    throw 'Commit the validated release changes and start with a clean worktree.'
}

$head = Invoke-ReleaseGit @('rev-parse', 'HEAD')
$upstream = Invoke-ReleaseGit @('ls-remote', '--exit-code', 'origin', 'refs/heads/master')
$remoteHead = ($upstream -split '\s+')[0]
Invoke-ReleaseGit @('merge-base', '--is-ancestor', $remoteHead, $head)
$remoteVersion = Get-VersionAt $remoteHead
$target = $null
foreach ($commit in (Invoke-ReleaseGit @('rev-list', '--first-parent', '--reverse', "$remoteHead..$head"))) {
    $version = Get-VersionAt $commit
    if ($version -ne $remoteVersion) {
        $log = (Invoke-ReleaseGit @('show', "${remoteHead}:docs/CHANGELOG.md")) -join "`n"
        Assert-ReleaseStep $remoteVersion $version (Get-StableBaseline $remoteVersion $log)
        Assert-ReleaseIntent $remoteVersion $version (Invoke-ReleaseGit @('show', '-s', '--format=%B', $commit))
        $target = $commit
        break
    }
}
if (-not $target) {
    Write-Output 'No version bump is waiting to be pushed.'
    return
}
Write-Output "Next release: v$version at $target"
if ($Preview) { return }

$githubUrlPattern = '^(?:https://github\.com/|git@github\.com:|ssh://git@github\.com/)(?<repo>[\w.-]+/[\w.-]+?)(?:\.git)?/?$'
$originUrl = Invoke-ReleaseGit @('remote', 'get-url', 'origin')
if ($originUrl -notmatch $githubUrlPattern) {
    throw 'origin must have a GitHub URL for public release verification.'
}
$repository = $Matches.repo
$pushUrls = @(Invoke-ReleaseGit @('remote', 'get-url', '--all', '--push', 'origin'))
if ($pushUrls.Count -ne 1 -or $pushUrls[0] -notmatch $githubUrlPattern -or $Matches.repo -ne $repository) {
    throw 'The origin push URL must point to the GitHub repository being verified.'
}
$tag = "v$remoteVersion"
$tagLines = @(Invoke-ReleaseGit @('ls-remote', 'origin', "refs/tags/$tag", "refs/tags/$tag^{}"))
if ($tagLines.Count -eq 0) { throw "Wait for the v$remoteVersion release workflow to create its tag." }
$tagRef = $tagLines | Where-Object { $_.EndsWith("refs/tags/$tag^{}") } | Select-Object -First 1
if (-not $tagRef) { $tagRef = $tagLines[0] }
$tagCommit = ($tagRef -split '\s+')[0]
Invoke-ReleaseGit @('merge-base', '--is-ancestor', $tagCommit, $remoteHead)
if ((Get-VersionAt $tagCommit) -ne $remoteVersion) { throw "The current release tag $tag has the wrong version." }
$release = Invoke-RestMethod -Uri "https://api.github.com/repos/$repository/releases/tags/$tag" -TimeoutSec 20
$requiredAssets = @("NotEnoughItems-$remoteVersion.zip", "NotEnoughItems-$remoteVersion.zip.sha256")
$uploadedAssets = @($release.assets | Where-Object { $_.state -eq 'uploaded' -and $_.size -gt 0 } | ForEach-Object { $_.name })
if ($release.tag_name -cne $tag -or $release.draft -ne $false -or $release.prerelease -ne $remoteVersion.EndsWith('-dev') -or
    ($requiredAssets | Where-Object { $_ -cnotin $uploadedAssets })) {
    throw "Wait for the public release $tag and both attachments before pushing $version."
}

$zip = Join-Path $root "dist/NotEnoughItems-$version.zip"
$digest = ((Get-Content -LiteralPath "$zip.sha256" -Raw).Trim() -split '\s+')[0]
if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $digest) {
    throw "Release ZIP checksum failed for $version. Rebuild and verify the package before pushing."
}
$nextTag = "v$version"
$nextTagLines = @(Invoke-ReleaseGit @('ls-remote', 'origin', "refs/tags/$nextTag", "refs/tags/$nextTag^{}"))
if ($nextTagLines.Count -gt 0) {
    $nextTagRef = $nextTagLines | Where-Object { $_.EndsWith("refs/tags/$nextTag^{}") } | Select-Object -First 1
    if (-not $nextTagRef) { $nextTagRef = $nextTagLines[0] }
    if (($nextTagRef -split '\s+')[0] -cne $target) { throw "The existing tag $nextTag points to a different commit." }
}
$liveHead = Invoke-ReleaseGit @('ls-remote', '--exit-code', 'origin', 'refs/heads/master')
if (($liveHead -split '\s+')[0] -cne $remoteHead) { throw 'Remote master changed. Run this command again.' }
Invoke-ReleaseGit @('-c', 'push.followTags=false', 'push', 'origin', "${target}:refs/heads/master")
$pushedHead = Invoke-ReleaseGit @('ls-remote', '--exit-code', 'origin', 'refs/heads/master')
if (($pushedHead -split '\s+')[0] -cne $target) { throw "Could not verify the remote master at $target." }
Write-Output "Pushed v$version ($target). Check https://github.com/$repository/actions/workflows/release.yml and https://github.com/$repository/releases/tag/v$version"
