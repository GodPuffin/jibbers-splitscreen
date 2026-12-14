# Builds the Jibbers Splitscreen plugin with Roslyn's csc against the game's BepInEx assemblies, and copies it into
# BepInEx\plugins\JibbersSplitscreen. Paths come from tools\env.ps1 (JIBBERS_DIR, CSC). After compiling it runs
# tools\names.ps1 -Check, which warns when a game update could break the base game through the plugin.
#   build.ps1            -> build and install (the game must be closed: it locks the DLL)
#   build.ps1 -NoInstall -> build only (mod\bin\JibbersSplitscreen.dll)
param([switch]$NoInstall)
. (Join-Path (Split-Path $PSScriptRoot -Parent) "tools\env.ps1")
$refs = Get-RefsFile
$bin = Join-Path $PSScriptRoot "bin"
New-Item -ItemType Directory -Force $bin | Out-Null
$src = Get-ChildItem (Join-Path $PSScriptRoot "src") -Filter *.cs | ForEach-Object { $_.FullName }
& $Csc /nologo /noconfig /nostdlib+ /target:library /langversion:latest /unsafe+ /optimize+ /nowarn:CS1701,CS1702,CS0618,CS8632 "@$refs" "/out:$bin\JibbersSplitscreen.dll" @src | ForEach-Object { Write-Host $_ }
if ($LASTEXITCODE -ne 0) { throw "build failed" }
$global:LASTEXITCODE = 0
& (Join-Path $Root "tools\names.ps1") -Check
if ($LASTEXITCODE -eq 1) { Write-Warning "a game update could break the base game through the methods above; tools\Names.cs says how to fix it" }
if ($NoInstall) { "built $bin\JibbersSplitscreen.dll"; return }
$dest = "$Game\BepInEx\plugins\JibbersSplitscreen"
New-Item -ItemType Directory -Force $dest | Out-Null
Copy-Item "$bin\JibbersSplitscreen.dll" $dest -Force
"built and installed -> $dest"
