# Packs a release of Jibbers Splitscreen and, with -Publish, puts it on GitHub, where install.ps1 and install.sh download it from
# (releases/latest/download/JibbersSplitscreen.zip). GitHub can't build the plugin: it compiles against the game's own
# assemblies, which only a PC with the game has. So releases are built here.
# The zip holds BepInEx\plugins\JibbersSplitscreen\ with the DLL, README.md, LICENSE and release.json (the plugin version,
# the game build it was made for and the BepInEx it was tested with), so it can also be extracted into the game folder.
#   release.ps1           -> build and pack mod\bin\JibbersSplitscreen.zip
#   release.ps1 -Publish  -> also create GitHub release v<Version> with the zip (needs gh, signed in, and every commit pushed)
# The version and game build come from Plugin.Version and Plugin.GameBuild in src\Plugin.cs. A build that fails the
# game-update check (tools\names.ps1 -Check: a game update could break the base game through it) isn't packed.
param([switch]$Publish)
$ErrorActionPreference = "Stop"
$Root = Split-Path $PSScriptRoot -Parent

$plugin = Get-Content (Join-Path $PSScriptRoot "src\Plugin.cs") -Raw
$version = [regex]::Match($plugin, 'const string Version = "([^"]+)"').Groups[1].Value
$gameBuild = [regex]::Match($plugin, 'const string GameBuild = "([^"]+)"').Groups[1].Value
if (-not $version -or -not $gameBuild) { throw "can't find Version and GameBuild in src\Plugin.cs" }
$tag = "v$version"

if ($Publish) {
    # Check before building, so a release always matches a pushed commit and never reuses a version.
    if (-not (Get-Command gh -ErrorAction SilentlyContinue)) { throw "publishing needs the GitHub CLI (gh)" }
    if (git -C $Root status --porcelain) { throw "there are uncommitted changes; commit them so the release matches a commit" }
    $ahead = git -C $Root rev-list --count "@{u}..HEAD"
    if ($LASTEXITCODE -ne 0 -or $ahead -ne "0") { throw "this branch has commits that aren't pushed; push them first" }
    # Windows PowerShell turns a native command's redirected error output into an error, which Stop would throw.
    $ErrorActionPreference = "Continue"
    gh release view $tag *> $null
    $exists = $LASTEXITCODE -eq 0
    $ErrorActionPreference = "Stop"
    if ($exists) { throw "release $tag already exists; raise Version in src\Plugin.cs" }
}

& (Join-Path $PSScriptRoot "build.ps1") -NoInstall | Out-Host
# A release must pass the game-update check: no game update may break the base game through it (tools\Names.cs).
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw "the release's game-update check needs a .NET runtime (6 or later) on the PATH, as dotnet" }
$global:LASTEXITCODE = 0
& (Join-Path $Root "tools\names.ps1") -Check | Out-Host
if ($LASTEXITCODE -ne 0) { throw "the game-update check failed (see above); fix it before releasing" }

$stage = Join-Path $Root "obj\release"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
$dir = Join-Path $stage "BepInEx\plugins\JibbersSplitscreen"
New-Item -ItemType Directory -Force $dir | Out-Null
Copy-Item (Join-Path $PSScriptRoot "bin\JibbersSplitscreen.dll"), (Join-Path $Root "README.md"), (Join-Path $Root "LICENSE") $dir
$info = [ordered]@{ version = $version; gameBuild = $gameBuild; bepinex = "6.0.0-be.793" } | ConvertTo-Json
[IO.File]::WriteAllText((Join-Path $dir "release.json"), $info, (New-Object System.Text.UTF8Encoding $false))

$zip = Join-Path $PSScriptRoot "bin\JibbersSplitscreen.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip)
$entries = [IO.Compression.ZipFile]::OpenRead($zip)
try { $entries.Entries | ForEach-Object { "  $($_.FullName)" } } finally { $entries.Dispose() }
"packed $zip (Jibbers Splitscreen $version, game build $gameBuild)"
if (-not $Publish) { return }

$notes = @"
Jibbers Splitscreen $version, for Jibbers build $gameBuild and BepInEx 6.0.0-be.793 (IL2CPP, win-x64).

To install or update, close the game and run this in PowerShell:

    irm https://raw.githubusercontent.com/GodPuffin/jibbers-splitscreen/main/install.ps1 | iex

On Linux or Steam Deck (Proton), run this in a terminal, then set Jibbers's launch options to WINEDLLOVERRIDES="winhttp=n,b" %command%:

    curl -fsSL https://raw.githubusercontent.com/GodPuffin/jibbers-splitscreen/main/install.sh | bash

Both install BepInEx if it's missing. To install by hand instead, set up BepInEx as the README says, then extract JibbersSplitscreen.zip into the Jibbers folder.
"@
gh release create $tag $zip --title "Jibbers Splitscreen $version" --notes $notes --target (git -C $Root rev-parse HEAD)
if ($LASTEXITCODE -ne 0) { throw "gh release create failed" }
"published $tag"
