<#
.SYNOPSIS
    Builds both plugins in Release mode and packs them as release zips.

.DESCRIPTION
    Creates, in the folder "artifacts":

      PlanetCrafter.DedicatedServer-<version>.zip                 plugin only
      PlanetCrafter.DirectConnect-<version>.zip                   plugin only
      PlanetCrafter.DedicatedServer-<version>-with-BepInEx.zip    plugin and BepInEx
      PlanetCrafter.DirectConnect-<version>-with-BepInEx.zip      plugin and BepInEx
      UnityDoorstop-<version>-source.zip                          source of BepInEx's loader
      SHA256SUMS.txt

    Every zip is extracted directly into a game folder. A plugin-only zip holds
    BepInEx/plugins/<plugin>/<plugin>.dll and the license, for a game folder that has BepInEx
    already. A "-with-BepInEx" zip adds all files of the official BepInEx release, unchanged, and
    the licenses of its components (BepInEx/core/THIRD-PARTY-NOTICES.txt), so that one zip is all a
    game folder without BepInEx needs. Debug symbols are not included.

    The BepInEx version and the SHA-256 of its zip are read from docker/Dockerfile, so that the
    packages and the Docker image use the same BepInEx. The zip is downloaded once into
    artifacts/.cache and checked against that hash. The loader in it (winhttp.dll, UnityDoorstop) is
    under the LGPL 2.1, which asks for its source code to be offered where the binary is offered:
    attach UnityDoorstop-<version>-source.zip to the release next to the packages.

    The build needs the game's assemblies: set GameDir in local.props (see local.props.example) or
    pass -GameDir. Local paths are mapped away (PathMap), and the script stops if the built DLLs still
    contain the repository path. Each DLL records the commit it was built from; the script warns if
    that commit is not tagged v<version> or the working tree has changes.

.PARAMETER GameDir
    Planet Crafter installation with BepInEx 5 to compile against. Default: GameDir from local.props.

.PARAMETER BepInExZip
    Use this copy of BepInEx_win_x64_<version>.zip instead of downloading it. It must have the
    SHA-256 given in docker/Dockerfile.

.EXAMPLE
    pwsh build/package-release.ps1
#>
param(
    [string]$GameDir,
    [string]$BepInExZip
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$root = Split-Path $PSScriptRoot -Parent
$artifacts = Join-Path $root 'artifacts'
$cache = Join-Path $artifacts '.cache'
$plugins = 'PlanetCrafter.DedicatedServer', 'PlanetCrafter.DirectConnect'
$notices = Join-Path $PSScriptRoot 'release/THIRD-PARTY-NOTICES.txt'

# UnityDoorstop, the loader inside the BepInEx release (see .doorstop_version in its zip), and the
# source archive GitHub serves for that tag.
$doorstopVersion = '4.6.0'
$doorstopSourceUrl = "https://github.com/NeighTools/UnityDoorstop/archive/refs/tags/v$doorstopVersion.zip"
$doorstopSourceSha256 = '95a3d62f5cb2fc792f1dfc61e6b09f78e685e0966401e6f9e6fa58540249e0ea'

function Get-Sha256([string]$Path) {
    (Get-FileHash $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

# Downloads a file unless it is there already, and checks its hash either way.
function Get-VerifiedFile([string]$Url, [string]$Path, [string]$Sha256) {
    if (-not (Test-Path $Path)) {
        Write-Host "Downloading $Url ..."
        $partial = "$Path.partial"
        Invoke-WebRequest -Uri $Url -OutFile $partial -UseBasicParsing
        Move-Item $partial $Path -Force
    }
    $actual = Get-Sha256 $Path
    if ($actual -ne $Sha256) {
        throw "$Path has SHA-256 $actual, expected $Sha256. Delete it to download it again."
    }
}

# Reads ARG <name>=<value> from the Dockerfile.
function Get-DockerfileArg([string]$Name) {
    $dockerfile = Get-Content (Join-Path $root 'docker/Dockerfile') -Raw
    $match = [regex]::Match($dockerfile, "(?m)^ARG\s+$Name=(\S+)\s*$")
    if (-not $match.Success) { throw "ARG $Name not found in docker/Dockerfile." }
    $match.Groups[1].Value
}

# Adds a file to a zip under the given name.
function Add-ZipFile($Zip, [string]$Path, [string]$Name) {
    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($Zip, $Path, $Name)
}

# ----- versions ---------------------------------------------------------------------------------

# The version must agree between each project file and its PluginInfo.cs.
$versions = foreach ($plugin in $plugins) {
    $project = [xml](Get-Content (Join-Path $root "src/$plugin/$plugin.csproj") -Raw)
    $projectVersion = ($project.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
    $pluginInfo = Get-Content (Join-Path $root "src/$plugin/PluginInfo.cs") -Raw
    $infoVersion = [regex]::Match($pluginInfo, 'Version\s*=\s*"([^"]+)"').Groups[1].Value
    if ($projectVersion -ne $infoVersion) {
        throw "$plugin`: project version $projectVersion differs from PluginInfo.Version $infoVersion."
    }
    $projectVersion
}
$version = $versions | Select-Object -First 1
if (@($versions | Sort-Object -Unique).Count -ne 1) {
    throw "The plugins have different versions: $($versions -join ', ')."
}

$bepInExVersion = Get-DockerfileArg 'BEPINEX_VERSION'
$bepInExSha256 = Get-DockerfileArg 'BEPINEX_SHA256'

# The notices describe one BepInEx release; a different one needs new notices.
$noticesText = Get-Content $notices -Raw
foreach ($expected in "BepInEx $bepInExVersion", $bepInExSha256, "UnityDoorstop $doorstopVersion") {
    if ($noticesText.IndexOf($expected, [StringComparison]::Ordinal) -lt 0) {
        throw "build/release/THIRD-PARTY-NOTICES.txt does not mention '$expected'. Update it for the BepInEx release in docker/Dockerfile."
    }
}

# ----- third-party downloads --------------------------------------------------------------------

New-Item -ItemType Directory -Force $artifacts, $cache | Out-Null

if ($BepInExZip) {
    $bepInExZipPath = (Resolve-Path $BepInExZip).Path
    $actual = Get-Sha256 $bepInExZipPath
    if ($actual -ne $bepInExSha256) {
        throw "$bepInExZipPath has SHA-256 $actual, expected $bepInExSha256 (docker/Dockerfile)."
    }
}
else {
    $bepInExZipPath = Join-Path $cache "BepInEx_win_x64_$bepInExVersion.zip"
    Get-VerifiedFile "https://github.com/BepInEx/BepInEx/releases/download/v$bepInExVersion/BepInEx_win_x64_$bepInExVersion.zip" `
        $bepInExZipPath $bepInExSha256
}

$bepInEx = [IO.Compression.ZipFile]::OpenRead($bepInExZipPath)
try {
    $entry = $bepInEx.GetEntry('.doorstop_version')
    if (-not $entry) { throw "$bepInExZipPath has no .doorstop_version." }
    $reader = [IO.StreamReader]::new($entry.Open())
    try { $bundledDoorstop = $reader.ReadToEnd().Trim() } finally { $reader.Dispose() }
}
finally {
    $bepInEx.Dispose()
}
if ($bundledDoorstop -ne $doorstopVersion) {
    throw "BepInEx $bepInExVersion contains UnityDoorstop $bundledDoorstop; update the UnityDoorstop values in this script and the notices."
}

$doorstopSource = Join-Path $artifacts "UnityDoorstop-$doorstopVersion-source.zip"
Get-VerifiedFile $doorstopSourceUrl $doorstopSource $doorstopSourceSha256

# ----- build ------------------------------------------------------------------------------------

$buildArgs = @(
    'build', (Join-Path $root 'PlanetCrafterServer.sln'),
    '-c', 'Release',
    '-p:DeployToGame=false',
    "-p:PathMap=$($root.TrimEnd('\'))=."
)
if ($GameDir) { $buildArgs += "-p:GameDir=$GameDir" }
Write-Host "Building $version ..."
& dotnet @buildArgs
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed with exit code $LASTEXITCODE." }

# ----- packages ---------------------------------------------------------------------------------

$assets = @()
foreach ($plugin in $plugins) {
    $dll = Join-Path $root "src/$plugin/bin/Release/netstandard2.1/$plugin.dll"
    if (-not (Test-Path $dll)) { throw "Build output not found: $dll" }

    # Local paths must not end up in a published file.
    $text = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($dll))
    if ($text.IndexOf($root, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
        throw "$plugin.dll contains the local path '$root'."
    }

    $folder = "BepInEx/plugins/$plugin"

    $zipPath = Join-Path $artifacts "$plugin-$version.zip"
    if (Test-Path $zipPath) { Remove-Item $zipPath }
    $zip = [IO.Compression.ZipFile]::Open($zipPath, [IO.Compression.ZipArchiveMode]::Create)
    try {
        Add-ZipFile $zip $dll "$folder/$plugin.dll"
        Add-ZipFile $zip (Join-Path $root 'LICENSE') "$folder/LICENSE.txt"
    }
    finally {
        $zip.Dispose()
    }
    $assets += $zipPath

    # The same plus every file of the BepInEx release, byte for byte and with its timestamps.
    $bundlePath = Join-Path $artifacts "$plugin-$version-with-BepInEx.zip"
    if (Test-Path $bundlePath) { Remove-Item $bundlePath }
    $bundle = [IO.Compression.ZipFile]::Open($bundlePath, [IO.Compression.ZipArchiveMode]::Create)
    $bepInEx = [IO.Compression.ZipFile]::OpenRead($bepInExZipPath)
    try {
        foreach ($source in $bepInEx.Entries) {
            $target = $bundle.CreateEntry($source.FullName)
            $target.LastWriteTime = $source.LastWriteTime
            if ($source.FullName.EndsWith('/')) { continue }
            $in = $source.Open()
            $out = $target.Open()
            try { $in.CopyTo($out) } finally { $out.Dispose(); $in.Dispose() }
        }
        Add-ZipFile $bundle $notices 'BepInEx/core/THIRD-PARTY-NOTICES.txt'
        Add-ZipFile $bundle $dll "$folder/$plugin.dll"
        Add-ZipFile $bundle (Join-Path $root 'LICENSE') "$folder/LICENSE.txt"
    }
    finally {
        $bepInEx.Dispose()
        $bundle.Dispose()
    }
    $assets += $bundlePath

    Write-Host "Created $zipPath"
    Write-Host "Created $bundlePath"
}
$assets += $doorstopSource

$sums = foreach ($asset in $assets) { "$(Get-Sha256 $asset)  $(Split-Path $asset -Leaf)" }
Set-Content -Path (Join-Path $artifacts 'SHA256SUMS.txt') -Value $sums

# ----- which commit the DLLs belong to -----------------------------------------------------------

$head = (& git -C $root rev-parse HEAD 2>$null)
$tagged = @(& git -C $root tag --points-at HEAD 2>$null) -contains "v$version"
$dirty = [bool](& git -C $root status --porcelain 2>$null)
Write-Host ''
Write-Host "Built from commit $head."
if (-not $tagged) { Write-Warning "This commit is not tagged v${version}: the packages do not belong to the release tag." }
if ($dirty) { Write-Warning "The working tree has changes that are not committed: the DLLs contain code that no commit has." }

Write-Host ''
$sums | ForEach-Object { Write-Host $_ }
