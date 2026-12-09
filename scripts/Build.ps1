#Requires -Version 7.0
param([string]$GameRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path)
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$GameRoot = (Resolve-Path -LiteralPath $GameRoot).Path

function Assert-PackFiles([string]$root, [string[]]$files) {
    foreach ($file in $files) {
        $required = Join-Path $root $file
        if (!(Test-Path -LiteralPath $required -PathType Leaf)) { throw "Missing built-in UI pack file: $required" }
    }
}

# Check the source tree before compiling or creating staging. Never use old output to fill gaps.
$packFiles = @(foreach ($pack in 'default', 'modernity_dark') {
    $packPath = "resourcepacks/$pack"
    $layoutPath = "$packPath/assets/notenoughitems/screens/nei/nei_gui.json"
    $metadata = @("$packPath/pack.json", $layoutPath)
    if ($pack -eq 'modernity_dark') { $metadata += "$packPath/NOTICE.md" }
    Assert-PackFiles $projectRoot $metadata
    $metadata

    $layout = Join-Path $projectRoot $layoutPath
    $images = (Get-Content -LiteralPath $layout -Raw | ConvertFrom-Json -AsHashtable).images
    if ($images -isnot [System.Collections.IDictionary] -or $images.Count -eq 0) {
        throw "Missing built-in UI pack images in: $layout"
    }
    foreach ($frame in $images.Values) {
        if ($frame.texture -isnot [string] -or $frame.texture -cnotmatch '\Anotenoughitems:(textures/gui/(?:[a-z0-9_-]+/)*[a-z0-9_-]+\.png)\z') {
            throw "Invalid built-in UI pack texture location in ${layout}: $($frame.texture)"
        }
        $relative = "$packPath/assets/notenoughitems/$($Matches[1])"
        # Validate the declared crop against the loose PNG, not just the embedded fallback.
        $reader = [IO.BinaryReader]::new([IO.File]::OpenRead((Join-Path $projectRoot $relative)))
        try {
            $header = $reader.ReadBytes(24)
            if ($header.Length -ne 24 -or [BitConverter]::ToString($header, 0, 8) -ne '89-50-4E-47-0D-0A-1A-0A' -or
                [Text.Encoding]::ASCII.GetString($header, 12, 4) -ne 'IHDR') { throw "Invalid PNG: $relative" }
            $w = [Net.IPAddress]::NetworkToHostOrder([BitConverter]::ToInt32($header, 16))
            $h = [Net.IPAddress]::NetworkToHostOrder([BitConverter]::ToInt32($header, 20))
            $r = $frame.srcRect
            if ($r.Count -ne 4 -or $r[0] -lt 0 -or $r[1] -lt 0 -or $r[2] -le 0 -or $r[3] -le 0 -or
                $r[0] + $r[2] -gt $w -or $r[1] + $r[3] -gt $h) { throw "Invalid srcRect $r for ${relative} (${w}x${h})." }
        } finally { $reader.Dispose() }
        $relative
    }
}) | Sort-Object -Unique
# This second-tier atlas is only referenced when the first-tier frame is unavailable.
$packFiles += 'resourcepacks/default/assets/notenoughitems/textures/gui/sprites/nei_tabbed_sprites.png'
Assert-PackFiles $projectRoot $packFiles

$dist = Join-Path $projectRoot 'dist'
if ((Test-Path -LiteralPath $dist) -and ((Get-Item -LiteralPath $dist -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    throw "Refusing to build into a linked output directory: $dist"
}
$packageDir = Join-Path $dist 'NotEnoughItems'
$stagingDir = Join-Path $dist ('.staging-' + [guid]::NewGuid().ToString('N'))
$stagedPackage = Join-Path $stagingDir 'NotEnoughItems'
$stagedDll = Join-Path $stagedPackage 'NotEnoughItems.dll'

try {
    # A fresh output directory keeps stale assets out of both deliverables.
    & dotnet build (Join-Path $projectRoot 'src\NotEnoughItems\NotEnoughItems.csproj') -c Release -o $stagedPackage "-p:GameRoot=$GameRoot" --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Plugin build failed.' }
    Assert-PackFiles $stagedPackage $packFiles
    & dotnet run --project (Join-Path $projectRoot 'tests\NotEnoughItems.Tests\NotEnoughItems.Tests.csproj') -c Release "-p:GameRoot=$GameRoot" "-p:NeiAssemblyPath=$stagedDll"
    if ($LASTEXITCODE -ne 0) { throw 'Regression tests failed.' }

    # Publish only the plugin DLL and its content, not SDK/debug sidecars.
    foreach ($relativePath in @('NotEnoughItems.deps.json', 'NotEnoughItems.pdb', 'NotEnoughItems.xml')) {
        $sidecar = Join-Path $stagedPackage $relativePath
        if (Test-Path -LiteralPath $sidecar -PathType Leaf) { Remove-Item -LiteralPath $sidecar -Force }
    }
    $version = (Get-Item -LiteralPath $stagedDll).VersionInfo.ProductVersion.Split('+')[0]
    $zipName = "NotEnoughItems-$version.zip"
    $zipPath = Join-Path $dist $zipName
    $checksumPath = "$zipPath.sha256"
    $stagedZip = Join-Path $stagingDir $zipName
    $stagedChecksum = "$stagedZip.sha256"
    # Archive the directory itself, not its contents: drag it into BepInEx/plugins.
    Compress-Archive -LiteralPath $stagedPackage -DestinationPath $stagedZip
    $sha256 = (Get-FileHash -LiteralPath $stagedZip -Algorithm SHA256).Hash.ToLowerInvariant()
    # Use the sha256sum format with an archive filename relative to the checksum file.
    Set-Content -LiteralPath $stagedChecksum -Value "$sha256  $zipName`n" -Encoding ascii -NoNewline

    foreach ($file in @($zipPath, $checksumPath)) {
        if (Test-Path -LiteralPath $file -PathType Container) { throw "Expected a file, not a directory: $file" }
    }
    if (Test-Path -LiteralPath $packageDir -PathType Container) {
        $previousPackage = Get-Item -LiteralPath $packageDir -Force
        if ($previousPackage.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Refusing to replace a linked package directory: $packageDir"
        }
        Remove-Item -LiteralPath $packageDir -Recurse -Force
    }
    Move-Item -LiteralPath $stagedPackage -Destination $packageDir
    [IO.File]::Move($stagedZip, $zipPath, $true)
    [IO.File]::Move($stagedChecksum, $checksumPath, $true)
    Write-Output "Package directory: $packageDir"
    Write-Output "Package archive: $zipPath"
    Write-Output "SHA-256: $sha256"
    Write-Output "Checksum file: $checksumPath"
} finally {
    if (Test-Path -LiteralPath $stagingDir -PathType Container) { Remove-Item -LiteralPath $stagingDir -Recurse -Force }
}
