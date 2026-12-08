# Builds the SplitProbe plugin, or a snippet, with Roslyn's csc. Paths come from tools\env.ps1 (JIBBERS_DIR, CSC).
#   build.ps1                 -> builds src\SplitProbe.cs into BepInEx\plugins\SplitProbe\SplitProbe.dll
#   build.ps1 -Snippet name   -> builds snippets\name.cs into BepInEx\probe\in\name_<n>.dll (the plugin runs it)
#   build.ps1 -Snippet name -CheckOnly -> compiles only, queues nothing
param([string]$Snippet, [switch]$CheckOnly)
. (Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) "tools\env.ps1")
$probe = Split-Path $PSScriptRoot -Parent
$refs = Get-RefsFile
$common = @("/nologo", "/noconfig", "/nostdlib+", "/target:library", "/langversion:latest", "/unsafe+", "/optimize+", "/nowarn:CS1701,CS1702,CS0618,CS8632", "@$refs")
if (-not $Snippet) {
    $outDir = "$Game\BepInEx\plugins\SplitProbe"
    New-Item -ItemType Directory -Force $outDir | Out-Null
    & $Csc @common "/out:$PSScriptRoot\SplitProbe.dll" "$probe\src\SplitProbe.cs"
    if ($LASTEXITCODE -ne 0) { throw "build failed" }
    Copy-Item "$PSScriptRoot\SplitProbe.dll" $outDir -Force
    "built plugin -> $outDir"
} else {
    if (-not (Test-Path "$PSScriptRoot\SplitProbe.dll")) { throw "build the probe plugin first (build.ps1 with no arguments): snippets reference SplitProbe.dll" }
    $stamp = [DateTime]::Now.ToString("HHmmss")
    $name = "${Snippet}_$stamp"
    $tmp = "$PSScriptRoot\$name.dll"
    & $Csc @common "/r:$PSScriptRoot\SplitProbe.dll" "/out:$tmp" "$probe\snippets\$Snippet.cs" "$probe\snippets\_common.cs" | ForEach-Object { Write-Host $_ }
    if ($LASTEXITCODE -ne 0) { throw "build failed" }
    if ($CheckOnly) { Remove-Item $tmp; "compiled $name (not queued)"; return }
    Move-Item $tmp "$Game\BepInEx\probe\in\$name.dll" -Force
    "queued $name"
}
