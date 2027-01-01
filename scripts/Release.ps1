#Requires -Version 7.0
param(
    [string]$GameRoot,
    [string]$Bump,
    [switch]$Stable,
    [switch]$AllowMajor
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ReleaseVersion.ps1')
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$propsRelativePath = 'src/Directory.Build.props'
$propsPath = Join-Path $projectRoot $propsRelativePath
$changelogPath = Join-Path $projectRoot 'docs/CHANGELOG.md'
$nexusChangelogPath = Join-Path $projectRoot 'docs/release/nexus/CHANGELOG_NEXUS.md'
$nexusPlainChangelogPath = Join-Path $projectRoot 'docs/release/nexus/CHANGELOG_NEXUS_PLAIN.txt'
$nexusMetadataPath = Join-Path $projectRoot 'docs/release/nexus/NEXUS_METADATA.md'
$changelogs = @(
    @{ Path = $changelogPath; Label = 'docs/CHANGELOG.md'; Languages = @() },
    @{ Path = $nexusChangelogPath; Label = 'docs/release/nexus/CHANGELOG_NEXUS.md'; Languages = @('English', '中文') }
)
$unreleasedTitle = '未发布'
$releaseHeadingPattern = '(?m)^##[ \t]+(?<title>[^\r\n]+?)[ \t]*\r?$'
$changelogBulletPattern = '(?m)^[ \t]*[-*+][ \t]+\S'

function Invoke-ReleaseGit([string[]]$arguments) {
    $result = & git -C $projectRoot @arguments
    if ($LASTEXITCODE -ne 0) {
        throw "Could not check the release baseline (git $($arguments -join ' ')). Run Release.ps1 from a Git checkout with a committed version."
    }
    return $result
}

function Assert-WorkspaceVersion([string]$version) {
    if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
        throw 'Git is required to verify the release version in this checkout.'
    }
    if (Invoke-ReleaseGit @('rev-parse', '--show-prefix')) {
        throw 'The project must be at the root of its Git checkout to verify the release version.'
    }
    $committedProps = (Invoke-ReleaseGit @('show', "HEAD:$propsRelativePath")) -join "`n"
    $headVersion = Get-ReleaseVersion $committedProps
    if ($version -cne $headVersion) {
        $log = (Invoke-ReleaseGit @('show', 'HEAD:docs/CHANGELOG.md')) -join "`n"
        Assert-ReleaseStep $headVersion $version (Get-StableBaseline $headVersion $log)
        return
    }
    # Porcelain status includes staged, unstaged, and non-ignored untracked files.
    $changes = Invoke-ReleaseGit @('status', '--porcelain=v1', '--untracked-files=normal', '--ignore-submodules=none')
    if ($changes) {
        throw "The Git working tree has changes, but the release version is still $headVersion (Git HEAD). Update both changelogs and run Release.ps1 -Bump patch (or use a higher version); do not commit the changes at the old version."
    }
}

function Assert-PlainNexusChangelog([string]$version) {
    if (-not (Test-Path -LiteralPath $nexusPlainChangelogPath -PathType Leaf)) {
        throw "docs/release/nexus/CHANGELOG_NEXUS_PLAIN.txt is required for the Nexus Changelog field."
    }
    $lines = @(Get-Content -LiteralPath $nexusPlainChangelogPath)
    if ($lines.Count -ne 2) {
        throw "docs/release/nexus/CHANGELOG_NEXUS_PLAIN.txt must contain exactly two non-empty lines: English followed by Chinese."
    }
    foreach ($line in $lines) {
        if ([string]::IsNullOrWhiteSpace($line) -or $line -match '[\[\]`*_>#]|^\s*[-+*]\s|^\s*\d+[.)]\s') {
            throw "docs/release/nexus/CHANGELOG_NEXUS_PLAIN.txt must contain plain text without Markdown, BBCode, list markers, or quote prefixes."
        }
    }
}

function Assert-ChangelogSection($entry, [string]$text, [string[]]$allowedTitles) {
    $headings = [regex]::Matches($text, $releaseHeadingPattern)
    if ($headings.Count -eq 0 -or $headings[0].Groups['title'].Value -cnotin $allowedTitles) {
        $expected = ($allowedTitles | ForEach-Object { "'## $_'" }) -join ' or '
        throw "$($entry.Label): the first release heading must be $expected. Write this change's entries before packaging."
    }
    $heading = $headings[0]
    $title = $heading.Groups['title'].Value
    $start = $heading.Index + $heading.Length
    $end = if ($headings.Count -gt 1) { $headings[1].Index } else { $text.Length }
    $section = $text.Substring($start, $end - $start)
    if ($section -notmatch $changelogBulletPattern) {
        throw "$($entry.Label): '## $title' must contain at least one changelog bullet."
    }
    foreach ($language in $entry.Languages) {
        $pattern = '(?ms)^###[ \t]+{0}[ \t]*\r?\n(?<body>.*?)(?=^###[ \t]+|\z)' -f [regex]::Escape($language)
        $languageSection = [regex]::Match($section, $pattern)
        if (-not $languageSection.Success -or $languageSection.Groups['body'].Value -notmatch $changelogBulletPattern) {
            throw "$($entry.Label): '## $title' must contain a changelog bullet under '### $language'."
        }
    }
    foreach ($other in ($headings | Select-Object -Skip 1)) {
        $otherTitle = $other.Groups['title'].Value
        if ($otherTitle -eq $unreleasedTitle -or $otherTitle -in $allowedTitles) {
            throw "$($entry.Label): unexpected '## $otherTitle' below the first release section."
        }
    }
}

function Resolve-NewVersion([string]$requested, [string]$current, [version]$baseline, [string]$log) {
    $from = Get-ReleaseNumber $current
    $base = if ($Stable) { $baseline } else { $from }
    if (!$requested) {
        if (!$current.EndsWith('-dev')) { throw 'No development changes to promote. Specify -Bump for new changes.' }
        $requested = 'patch'
    }
    if ($Stable -and $requested -in 'patch','minor') {
        if ($from.Major -gt $base.Major) { $requested = 'major' }
        elseif ($from.Minor -gt $base.Minor) { $requested = 'minor' }
    }
    $number = switch ($requested) {
        'major' { [version]::new(($base.Major + 1), 0, 0) }
        'minor' { [version]::new($base.Major, ($base.Minor + 1), 0) }
        'patch' { [version]::new($base.Major, $base.Minor, ($base.Build + 1)) }
        default {
            if ($Stable -and $requested.EndsWith('-dev')) { throw 'A stable version cannot end in -dev.' }
            Get-ReleaseNumber $requested
        }
    }
    if ($number.Major -ne $base.Major -and !$AllowMajor) { throw 'Changing x requires user approval and -AllowMajor.' }
    if ($Stable) { return $number.ToString() }

    # Prior cycles may have consumed this preview tag. Never reuse one.
    $used = [regex]::Matches($log, '(?m)^##[ \t]+(\S+-dev)[ \t]*\r?$') | ForEach-Object { $_.Groups[1].Value }
    while ("$number-dev" -cin $used -and $requested -in 'patch','minor','major') {
        $number = [version]::new($number.Major, $number.Minor, ($number.Build + 1))
    }
    return "$number-dev"
}

# Read-only checks run before any file is rewritten, so a failed preflight leaves the tree untouched.
function Assert-BumpInputs([string]$current, [string]$next) {
    Assert-PlainNexusChangelog $current
    foreach ($entry in $changelogs) {
        Assert-ChangelogSection $entry $entry.Text @($unreleasedTitle, $next)
    }
    $metadata = Get-Content -LiteralPath $nexusMetadataPath -Raw
    $props = Get-Content -LiteralPath $propsPath -Raw

    if ($props -notmatch ('<Version>{0}</Version>' -f [regex]::Escape($current))) {
        throw "Could not find <Version>$current</Version> in $propsPath."
    }
    if ($metadata -notmatch [regex]::Escape("dist/NotEnoughItems-$current.zip")) {
        throw "The Nexus metadata does not reference dist/NotEnoughItems-$current.zip; fix the version fields before bumping."
    }
    if ($metadata -notmatch ('Not Enough Items {0} \(Mono\)' -f [regex]::Escape($current))) {
        throw "The Nexus metadata does not reference 'Not Enough Items $current (Mono)'; fix the version fields before bumping."
    }
    $versionRows = [regex]::Matches($metadata, '\|\s*\*\*Version\*\*\s*\|\s*`(?<value>[^`]+)`')
    if ($versionRows.Count -ne 2) {
        throw "The Nexus metadata must have two '| **Version** |' rows; found $($versionRows.Count). Fix the version fields before bumping."
    }
    foreach ($row in $versionRows) {
        if ($row.Groups['value'].Value -ne $current) {
            throw "A Nexus metadata Version row says '$($row.Groups['value'].Value)' instead of '$current'; fix the version fields before bumping."
        }
    }
}

function Merge-DevelopmentNotes($entry, [string]$current, [version]$baseline) {
    $text = $entry.Text
    $headings = [regex]::Matches($text, $releaseHeadingPattern)
    $start = $headings[0].Index
    $offset = if ($headings[0].Groups['title'].Value -eq $unreleasedTitle) { 1 } else { 0 }
    if ($headings[$offset].Groups['title'].Value -cne $current) { throw "Missing $current in $($entry.Label)." }
    $groups = [ordered]@{}
    $entry.Titles = @()
    for ($i = 0; $i -lt $headings.Count; $i++) {
        $title = $headings[$i].Groups['title'].Value
        if ($title -ceq $baseline.ToString()) { break }
        if ($i -ge $offset -and !$title.EndsWith('-dev')) { throw "Unexpected heading $title in $($entry.Label)." }
        $entry.Titles += $title
        if ($i + 1 -ge $headings.Count) { throw "Missing $baseline in $($entry.Label)." }
        $section = $text.Substring($headings[$i].Index, $headings[$i+1].Index - $headings[$i].Index)
        Assert-ChangelogSection $entry $section @($title)
        $body = ($section.Substring($headings[$i].Length).Trim() -replace '\s*\n---$', '').Trim()
        if (!$entry.Languages.Count) { $groups['project'] += @($body); continue }
        foreach ($language in $entry.Languages) {
            $pattern = '(?ms)^###[ \t]+{0}[ \t]*\r?\n(.*?)(?=^###[ \t]+|\z)' -f $language
            $groups[$language] += @([regex]::Match($body, $pattern).Groups[1].Value.Trim())
        }
    }
    $nl = if ($text.Contains("`r`n")) { "`r`n" } else { "`n" }
    $blocks = @("## $unreleasedTitle")
    foreach ($key in $groups.Keys) {
        if ($entry.Languages.Count) { $blocks += "### $key" }
        $blocks += $groups[$key] -join $nl
    }
    if ($entry.Languages.Count) { $blocks += '---' }
    # Preserve published history; only the new stable section is aggregated.
    $entry.Text = $text.Substring(0, $start) + ($blocks -join "$nl$nl") + "$nl$nl" + $text.Substring($headings[$offset].Index)
}

function Set-NexusMetadataVersion([string]$current, [string]$next) {
    $text = Get-Content -LiteralPath $nexusMetadataPath -Raw
    $updated = $text.Replace($current, $next)
    Set-Content -LiteralPath $nexusMetadataPath -Value $updated -Encoding utf8 -NoNewline
}

function Set-SourceVersion([string]$current, [string]$next) {
    $text = Get-Content -LiteralPath $propsPath -Raw
    $updated = $text.Replace("<Version>$current</Version>", "<Version>$next</Version>")
    Set-Content -LiteralPath $propsPath -Value $updated -Encoding utf8 -NoNewline
}

# The release rule: every version reference must agree with src/Directory.Build.props.
function Assert-ReleaseMetadata([string]$version) {
    Assert-PlainNexusChangelog $version
    $problems = [System.Collections.Generic.List[string]]::new()

    foreach ($entry in $changelogs) {
        Assert-ChangelogSection $entry (Get-Content -LiteralPath $entry.Path -Raw) @($version)
    }

    $metadata = Get-Content -LiteralPath $nexusMetadataPath -Raw
    if ($metadata -notmatch ('dist/NotEnoughItems-{0}\.zip' -f [regex]::Escape($version))) {
        $problems.Add("docs/release/nexus/NEXUS_METADATA.md: the Archive field must be dist/NotEnoughItems-$version.zip.")
    }
    if ($metadata -notmatch ('Not Enough Items {0} \(Mono\)' -f [regex]::Escape($version))) {
        $problems.Add("docs/release/nexus/NEXUS_METADATA.md: the Display Name must be 'Not Enough Items $version (Mono)'.")
    }
    $versionFields = [regex]::Matches($metadata, '\|\s*\*\*Version\*\*\s*\|\s*`(?<value>[^`]+)`')
    if ($versionFields.Count -ne 2) {
        $problems.Add("docs/release/nexus/NEXUS_METADATA.md: expected two '| **Version** |' rows, found $($versionFields.Count).")
    }
    foreach ($field in $versionFields) {
        if ($field.Groups['value'].Value -ne $version) {
            $problems.Add("docs/release/nexus/NEXUS_METADATA.md: a Version row says '$($field.Groups['value'].Value)' but the source version is $version.")
        }
    }

    if ($problems.Count -gt 0) {
        throw ("Release metadata is out of sync:`n - " + ($problems -join "`n - "))
    }
    Write-Output "Release metadata: $version (changelogs, version config and Nexus fields agree)"
}

$current = Get-ReleaseVersion (Get-Content -LiteralPath $propsPath -Raw)
$next = $current
if ($Bump -or $Stable) {
    foreach ($entry in $changelogs) { $entry.Text = Get-Content -LiteralPath $entry.Path -Raw }
    $log = (Invoke-ReleaseGit @('show', 'HEAD:docs/CHANGELOG.md')) -join "`n"
    $baseline = Get-StableBaseline $current $log
    $next = Resolve-NewVersion $Bump $current $baseline $log
    Assert-ReleaseStep $current $next $baseline
    if ($Stable -and $current.EndsWith('-dev')) {
        foreach ($entry in $changelogs) { Merge-DevelopmentNotes $entry $current $baseline }
        if (($changelogs[0].Titles -join ',') -cne ($changelogs[1].Titles -join ',')) {
            throw 'The project and Nexus development histories differ.'
        }
    }
    Assert-BumpInputs $current $next
}
Assert-WorkspaceVersion $next

if ($next -cne $current) {
    foreach ($entry in $changelogs) {
        $title = [regex]::Match($entry.Text, $releaseHeadingPattern).Groups['title']
        $updated = $entry.Text.Remove($title.Index, $title.Length).Insert($title.Index, $next)
        Set-Content -LiteralPath $entry.Path -Value $updated -Encoding utf8 -NoNewline
    }
    Set-NexusMetadataVersion $current $next
    Set-SourceVersion $current $next
    Write-Output "Bumped $current -> $next in docs/CHANGELOG.md, CHANGELOG_NEXUS.md, NEXUS_METADATA.md and Directory.Build.props"
}

Assert-ReleaseMetadata $next

$buildArgs = @{}
if ($PSBoundParameters.ContainsKey('GameRoot')) { $buildArgs.GameRoot = $GameRoot }
& (Join-Path $PSScriptRoot 'Build.ps1') @buildArgs
