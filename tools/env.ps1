# Shared by the build and test scripts (dot-source it): where the game is, which C# compiler to use, and the compiler's
# reference list.
#   $Game  the Jibbers install folder: $env:JIBBERS_DIR, else Steam's default library
#   $Csc   Roslyn csc.exe: $env:CSC, else the one in the newest Visual Studio (vswhere), else VS 2022 Community's
#   Get-RefsFile  writes obj\refs.rsp (one /r: per managed assembly in the game's dotnet, BepInEx\core and
#                 BepInEx\interop folders) when it's missing or older than those folders, and returns its path
$ErrorActionPreference = "Stop"
$Root = Split-Path $PSScriptRoot -Parent

$Game = if ($env:JIBBERS_DIR) { $env:JIBBERS_DIR } else { "C:\Program Files (x86)\Steam\steamapps\common\Jibbers" }

function Find-Csc {
    if ($env:CSC) { return $env:CSC }
    $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    if (Test-Path $vswhere) {
        $found = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -find "MSBuild\**\Bin\Roslyn\csc.exe" | Select-Object -First 1
        if ($found) { return $found }
    }
    return "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\Roslyn\csc.exe"
}
$Csc = Find-Csc

function Get-RefsFile {
    $dirs = @("$Game\dotnet", "$Game\BepInEx\core", "$Game\BepInEx\interop")
    foreach ($d in $dirs) {
        if (-not (Test-Path $d)) { throw "no $d. Set JIBBERS_DIR to the Jibbers folder, with BepInEx 6 (IL2CPP) installed and the game run once so BepInEx\interop exists." }
    }
    $rsp = Join-Path $Root "obj\refs.rsp"
    $header = "# references from $Game"
    if (Test-Path $rsp) {
        $made = (Get-Item $rsp).LastWriteTimeUtc
        $stale = $dirs | Where-Object { (Get-Item $_).LastWriteTimeUtc -gt $made }
        if (-not $stale -and (Get-Content $rsp -TotalCount 1) -eq $header) { return $rsp }
    }
    $lines = [System.Collections.Generic.List[string]]::new()
    $lines.Add($header)
    foreach ($d in $dirs) {
        foreach ($f in Get-ChildItem $d -Filter *.dll | Sort-Object Name) {
            # Native libraries (coreclr, hostfxr, dobby, ...) have no assembly name; csc can't reference them.
            try { [void][System.Reflection.AssemblyName]::GetAssemblyName($f.FullName) } catch { continue }
            $lines.Add("/r:`"$($f.FullName)`"")
        }
    }
    New-Item -ItemType Directory -Force (Split-Path $rsp) | Out-Null
    Set-Content -Path $rsp -Value $lines -Encoding utf8
    return $rsp
}
