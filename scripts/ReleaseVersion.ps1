#Requires -Version 7.0
# Release names are exact: do not let System.Version silently normalize a tag.
function Get-ReleaseNumber([string]$Version) {
    if ($Version -cnotmatch '\A(?:0|[1-9][0-9]*)(?:\.(?:0|[1-9][0-9]*)){2}(?:-dev)?\z') {
        throw "Invalid release version '$Version'. Expected x.y.z or x.y.z-dev."
    }
    return [version]($Version -creplace '-dev$', '')
}

function Get-ReleaseVersion([xml]$Props) {
    $version = [string]$Props.Project.PropertyGroup.Version
    $null = Get-ReleaseNumber $version
    return $version
}

function Get-StableBaseline([string]$Current, [string]$Changelog) {
    if (!$Current.EndsWith('-dev')) { return Get-ReleaseNumber $Current }
    $titles = [regex]::Matches($Changelog, '(?m)^##[ \t]+(?<version>\S+)[ \t]*\r?$')
    if ($titles[0].Groups['version'].Value -cne $Current) { throw "Expected changelog for $Current." }
    foreach ($title in $titles) {
        $version = $title.Groups['version'].Value
        if (!$version.EndsWith('-dev')) { return Get-ReleaseNumber $version }
    }
    throw "Missing stable baseline before $Current."
}

# Development builds advance independently. A stable release advances exactly
# once from the previous stable, even after several higher-numbered previews.
function Assert-ReleaseStep([string]$Current, [string]$Next, [version]$Baseline) {
    $from = Get-ReleaseNumber $Current
    $to = Get-ReleaseNumber $Next
    if ($Next.EndsWith('-dev')) {
        if ($to -le $from) { throw "Development version $Next must be higher than $Current." }
        if ($to.Major -gt $from.Major -and ($to.Major -ne $from.Major + 1 -or $to.Minor -ne 0 -or $to.Build -ne 0)) {
            throw 'A major development release must advance exactly one major and start at x.0.0-dev.'
        }
        return
    }
    if ($to.Major -gt $Baseline.Major) {
        if ($to.Major -ne $Baseline.Major + 1 -or $to.Minor -ne 0 -or $to.Build -ne 0 -or $to.Major -lt $from.Major) {
            throw 'A major release must advance exactly one major from the stable baseline and start at x.0.0.'
        }
    } elseif ($to.Major -ne $Baseline.Major -or $from.Major -ne $Baseline.Major -or
        !(($to.Minor -eq $Baseline.Minor + 1 -and $to.Build -eq 0) -or
          ($from.Minor -eq $Baseline.Minor -and $to.Minor -eq $Baseline.Minor -and $to.Build -eq $Baseline.Build + 1))) {
        throw "Invalid stable step from $Baseline via $Current to $Next."
    }
}

function Assert-ReleaseIntent([string]$Current, [string]$Next, [string[]]$BodyLines) {
    if (!$Next.EndsWith('-dev') -and "Release-Latest: $Next" -cnotin $BodyLines) {
        throw "A formal release requires an explicit stable-release command and the standalone body line 'Release-Latest: $Next'."
    }
    if ((Get-ReleaseNumber $Current).Major -ne (Get-ReleaseNumber $Next).Major -and "Release-Major: $Next" -cnotin $BodyLines) {
        throw "Changing x requires explicit user approval and the standalone body line 'Release-Major: $Next'."
    }
}
