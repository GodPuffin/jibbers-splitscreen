# Lists the game's obfuscated names compiled into the plugin (a game update renames them), and checks that no Harmony
# patch, class setup or plugin load uses one outside a try, so a game update can't break the base game. See
# tools\Names.cs for how. Needs a .NET runtime (6 or later) on the PATH, as `dotnet`; the game's own one has no host.
#   names.ps1          -> list the names and where each is used, then the check
#   names.ps1 -Check   -> only the check: prints the problems and exits with 1 when there are any (mod\build.ps1 runs this)
#   names.ps1 -Dll x   -> another build of the plugin (default mod\bin\JibbersSplitscreen.dll)
param([string]$Dll, [switch]$Check)
. (Join-Path $PSScriptRoot "env.ps1")
if (-not $Dll) { $Dll = Join-Path $Root "mod\bin\JibbersSplitscreen.dll" }
if (-not (Test-Path $Dll)) { throw "no $Dll; build the plugin first (mod\build.ps1 -NoInstall)" }
$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) { Write-Warning "names.ps1: no dotnet on the PATH, so the game-update check didn't run (install a .NET runtime, 6 or later)"; return }

# Compiled against the game's bundled .NET 6 assemblies, run on any newer runtime.
$out = Join-Path $Root "obj\names"
$exe = Join-Path $out "Names.dll"
$src = Join-Path $PSScriptRoot "Names.cs"
if (-not (Test-Path $exe) -or (Get-Item $src).LastWriteTimeUtc -gt (Get-Item $exe).LastWriteTimeUtc) {
    New-Item -ItemType Directory -Force $out | Out-Null
    $refs = Get-ChildItem "$Game\dotnet" -Filter *.dll | Where-Object {
        try { [void][System.Reflection.AssemblyName]::GetAssemblyName($_.FullName); $true } catch { $false }
    } | ForEach-Object { "/r:`"$($_.FullName)`"" }
    $rsp = Join-Path $out "refs.rsp"
    Set-Content -Path $rsp -Value $refs -Encoding utf8
    & $Csc /nologo /noconfig /nostdlib+ /target:exe /langversion:latest /optimize+ "@$rsp" "/out:$exe" $src | ForEach-Object { Write-Host $_ }
    if ($LASTEXITCODE -ne 0) { throw "names.ps1: Names.cs didn't compile" }
    Set-Content -Path (Join-Path $out "Names.runtimeconfig.json") -Encoding utf8 -Value '{"runtimeOptions":{"tfm":"net6.0","rollForward":"Major","framework":{"name":"Microsoft.NETCore.App","version":"6.0.0"}}}'
}
$args2 = @($Dll)
if ($Check) { $args2 += "--check" }
& $dotnet.Source $exe @args2
if ($Check -and $LASTEXITCODE -ne 0) { $global:LASTEXITCODE = 1 }
