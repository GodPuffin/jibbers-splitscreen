# Installs Jibbers Splitscreen with one command, for players who don't build it themselves. It finds the game through
# Steam, installs BepInEx 6.0.0-be.793 (IL2CPP, win-x64) if it's missing (checked against the SHA-256 of the build the
# mod was tested with), sets the one BepInEx option this game needs (UnityLogListening = false, or BepInEx crashes at
# startup; see docs/NOTES.md), and copies the plugin from the latest GitHub release into BepInEx\plugins.
#
# Run it straight from GitHub (PowerShell 5.1 or 7):
#   irm https://raw.githubusercontent.com/GodPuffin/jibbers-splitscreen/main/install.ps1 | iex
# With options, from GitHub or from a downloaded copy:
#   & ([scriptblock]::Create((irm https://raw.githubusercontent.com/GodPuffin/jibbers-splitscreen/main/install.ps1))) -Disable
#   powershell -ExecutionPolicy Bypass -File install.ps1 -GameDir "D:\Games\Jibbers"
# Options:
#   -GameDir <folder>  the Jibbers folder, when Steam doesn't know it (also read from JIBBERS_DIR)
#   -Zip <file>        install the plugin from this release zip instead of downloading the latest release
#   -Uninstall         remove the plugin; BepInEx and the plugin's settings stay
#   -Disable           turn BepInEx off, for example before playing online (renames winhttp.dll)
#   -Enable            turn BepInEx back on
# It changes only the game folder, never starts the game, and refuses to run while the game is open.
param(
    [string]$GameDir,
    [string]$Zip,
    [switch]$Uninstall,
    [switch]$Disable,
    [switch]$Enable
)

function Install-JibbersSplitscreen {
    param([string]$GameDir, [string]$Zip, [switch]$Uninstall, [switch]$Disable, [switch]$Enable)
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'   # Windows PowerShell's progress bar makes downloads many times slower

    $AppId = '4314170'
    $Repo = 'GodPuffin/jibbers-splitscreen'
    $PluginZipUrl = "https://github.com/$Repo/releases/latest/download/JibbersSplitscreen.zip"
    $BepInExVersion = '6.0.0-be.793'
    $BepInExUrl = 'https://builds.bepinex.dev/projects/bepinex_be/793/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793%2Bdbc82f0.zip'
    $BepInExSha256 = '5B63D7D0E92A2448CCD13B738FF95FF1CC1026C6D718555D4DF8E6C824953AC4'

    function Say([string]$text) { Write-Host $text }
    function Warn([string]$text) { Write-Host "Warning: $text" -ForegroundColor Yellow }

    function Write-Utf8([string]$path, [string]$text) {
        [IO.File]::WriteAllText($path, $text, (New-Object System.Text.UTF8Encoding $false))
    }

    # Every Steam library on this PC: Steam's own folder (from the registry) and those in its libraryfolders.vdf.
    function Get-SteamLibraries {
        $roots = @()
        foreach ($key in 'HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam', 'HKLM:\SOFTWARE\Valve\Steam') {
            $p = Get-ItemProperty $key -ErrorAction SilentlyContinue
            if ($p -and $p.SteamPath) { $roots += $p.SteamPath }
            if ($p -and $p.InstallPath) { $roots += $p.InstallPath }
        }
        $roots += Join-Path ${env:ProgramFiles(x86)} 'Steam'
        $libs = @()
        foreach ($root in $roots) {
            $libs += $root
            $vdf = Join-Path $root 'steamapps\libraryfolders.vdf'
            if (Test-Path $vdf) {
                foreach ($m in [regex]::Matches((Get-Content $vdf -Raw), '"path"\s+"([^"]+)"')) { $libs += $m.Groups[1].Value -replace '\\\\', '\' }
            }
        }
        $libs | ForEach-Object { [IO.Path]::GetFullPath(($_ -replace '/', '\')).TrimEnd('\') } | Select-Object -Unique
    }

    function Find-Game([string]$dir) {
        if (-not $dir) { $dir = $env:JIBBERS_DIR }
        if ($dir) {
            if (-not (Test-Path (Join-Path $dir 'Jibbers.exe'))) { throw "there's no Jibbers.exe in $dir. Give -GameDir the folder that holds Jibbers.exe." }
            return (Resolve-Path $dir).Path
        }
        foreach ($lib in Get-SteamLibraries) {
            $acf = Join-Path $lib "steamapps\appmanifest_$AppId.acf"
            $name = 'Jibbers'
            if (Test-Path $acf) {
                $m = [regex]::Match((Get-Content $acf -Raw), '"installdir"\s+"([^"]+)"')
                if ($m.Success) { $name = $m.Groups[1].Value }
            }
            $candidate = Join-Path $lib "steamapps\common\$name"
            if (Test-Path (Join-Path $candidate 'Jibbers.exe')) { return $candidate }
        }
        throw "couldn't find Jibbers in any Steam library. Run this again with -GameDir and the folder that holds Jibbers.exe."
    }

    # The Steam build of the game, from the app manifest two folders above the game's own; $null when it isn't there.
    function Get-GameBuild([string]$game) {
        $acf = [IO.Path]::GetFullPath((Join-Path $game "..\..\appmanifest_$AppId.acf"))
        if (-not (Test-Path $acf)) { return $null }
        $m = [regex]::Match((Get-Content $acf -Raw), '"buildid"\s+"(\d+)"')
        if ($m.Success) { return $m.Groups[1].Value }
        return $null
    }

    function Get-File([string]$url, [string]$out) {
        Invoke-WebRequest -Uri $url -OutFile $out -UseBasicParsing
    }

    function Install-BepInEx([string]$game, [string]$temp) {
        $zip = Join-Path $temp 'BepInEx.zip'
        Say "Downloading BepInEx $BepInExVersion from builds.bepinex.dev..."
        Get-File $BepInExUrl $zip
        $hash = (Get-FileHash $zip -Algorithm SHA256).Hash
        if ($hash -ne $BepInExSha256) { throw "the BepInEx download doesn't match the build this mod was tested with (SHA-256 $hash). Nothing was installed." }
        Expand-Archive $zip -DestinationPath $game -Force
        Say "Installed BepInEx $BepInExVersion."
    }

    # BepInEx's Unity log listener starts Il2CppInterop's class injection, which crashes on this game's Unity build.
    # BepInEx reads the setting before it starts the listener, and keeps a value that is already in the file.
    function Set-UnityLogListeningOff([string]$game) {
        $cfg = Join-Path $game 'BepInEx\config\BepInEx.cfg'
        if (-not (Test-Path $cfg)) {
            New-Item -ItemType Directory -Force (Split-Path $cfg) | Out-Null
            Write-Utf8 $cfg "[Logging]`r`n`r`n## Off for Jibbers: with it on, BepInEx crashes at startup.`r`nUnityLogListening = false`r`n"
            Say 'Set UnityLogListening = false in BepInEx.cfg.'
            return
        }
        $text = [IO.File]::ReadAllText($cfg)
        if ($text -match '(?m)^[ \t]*UnityLogListening[ \t]*=[ \t]*false[ \t]*\r?$') { return }
        if ($text -match '(?m)^[ \t]*UnityLogListening[ \t]*=') {
            $text = $text -replace '(?m)^([ \t]*UnityLogListening[ \t]*=)[^\r\n]*', '$1 false'
        } else {
            $text = $text.TrimEnd() + "`r`n`r`n[Logging]`r`nUnityLogListening = false`r`n"
        }
        Write-Utf8 $cfg $text
        Say 'Set UnityLogListening = false in BepInEx.cfg.'
    }

    function Install-Plugin([string]$game, [string]$zipFile, [string]$temp) {
        if ($zipFile) {
            $zipFile = (Resolve-Path $zipFile).Path
        } else {
            $zipFile = Join-Path $temp 'JibbersSplitscreen.zip'
            Say 'Downloading the latest Jibbers Splitscreen release...'
            try { Get-File $PluginZipUrl $zipFile }
            catch {
                if ($_.Exception.Message -match '404') { throw "there's no release on github.com/$Repo/releases yet." }
                throw "couldn't download the latest release from github.com/$Repo/releases: $($_.Exception.Message)"
            }
        }
        $unpacked = Join-Path $temp 'plugin'
        Expand-Archive $zipFile -DestinationPath $unpacked -Force
        $src = Join-Path $unpacked 'BepInEx\plugins\JibbersSplitscreen'
        if (-not (Test-Path (Join-Path $src 'JibbersSplitscreen.dll'))) { throw "$zipFile has no BepInEx\plugins\JibbersSplitscreen\JibbersSplitscreen.dll; it isn't a Jibbers Splitscreen release." }
        $info = $null
        $infoFile = Join-Path $src 'release.json'
        if (Test-Path $infoFile) { $info = Get-Content $infoFile -Raw | ConvertFrom-Json }

        $dest = Join-Path $game 'BepInEx\plugins\JibbersSplitscreen'
        if (Test-Path $dest) { Remove-Item $dest -Recurse -Force }
        New-Item -ItemType Directory -Force $dest | Out-Null
        Copy-Item (Join-Path $src '*') $dest -Recurse -Force
        if ($info) { Say "Installed Jibbers Splitscreen $($info.version) in $dest." } else { Say "Installed Jibbers Splitscreen in $dest." }

        $build = Get-GameBuild $game
        if ($info -and $build -and $build -ne $info.gameBuild) {
            Warn "this is game build $build, but this release was made for build $($info.gameBuild). Game updates rename the code the mod uses, so parts of splitscreen may not work until a new release."
        }
    }

    if (@($Uninstall, $Disable, $Enable | Where-Object { $_ }).Count -gt 1) { throw 'use only one of -Uninstall, -Disable and -Enable.' }

    $game = Find-Game $GameDir
    Say "Jibbers: $game"
    if (Get-Process -Name Jibbers -ErrorAction SilentlyContinue) { throw 'Jibbers is running. Close it, then run this again.' }

    $proxy = Join-Path $game 'winhttp.dll'
    $proxyOff = Join-Path $game 'winhttp.dll.disabled'
    $core = Join-Path $game 'BepInEx\core\BepInEx.Unity.IL2CPP.dll'

    if ($Disable) {
        if (Test-Path $proxy) {
            Move-Item $proxy $proxyOff -Force
            Say 'BepInEx is off: the game starts without mods. Run this with -Enable to turn it back on.'
        } elseif (Test-Path $proxyOff) { Say 'BepInEx is already off.' }
        else { Say "BepInEx isn't installed." }
        return
    }
    if ($Enable) {
        if (Test-Path $proxyOff) { Move-Item $proxyOff $proxy -Force; Say 'BepInEx is on again.' }
        elseif (Test-Path $proxy) { Say 'BepInEx is already on.' }
        else { Say "BepInEx isn't installed. Run this without options to install it." }
        return
    }
    if ($Uninstall) {
        $dest = Join-Path $game 'BepInEx\plugins\JibbersSplitscreen'
        if (Test-Path $dest) { Remove-Item $dest -Recurse -Force; Say 'Removed Jibbers Splitscreen.' }
        else { Say "Jibbers Splitscreen isn't installed." }
        Say 'BepInEx and the settings in BepInEx\config\jibbers.splitscreen.cfg are still there. Run this with -Disable to turn BepInEx off.'
        return
    }

    $temp = Join-Path ([IO.Path]::GetTempPath()) ('jibbers-splitscreen-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
    New-Item -ItemType Directory -Force $temp | Out-Null
    try {
        if (-not (Test-Path $core)) {
            if ((Test-Path $proxy) -or (Test-Path $proxyOff)) {
                throw "there's a winhttp.dll in the game folder but no BepInEx. Something else uses it; move it away, or install BepInEx $BepInExVersion by hand (see the README)."
            }
            Install-BepInEx $game $temp
        } elseif (-not (Test-Path $proxy) -and -not (Test-Path $proxyOff)) {
            Say "BepInEx's winhttp.dll is missing, so BepInEx doesn't start."
            Install-BepInEx $game $temp
        } else {
            $version = (Get-Item (Join-Path $game 'BepInEx\core\BepInEx.Core.dll') -ErrorAction SilentlyContinue).VersionInfo.ProductVersion
            if ($version -and -not $version.StartsWith($BepInExVersion)) {
                Warn "BepInEx $version is installed; this mod was tested with $BepInExVersion. Keeping it."
            } else {
                Say "BepInEx $BepInExVersion is already installed."
            }
            if (-not (Test-Path $proxy)) {
                Move-Item $proxyOff $proxy -Force
                Say 'BepInEx was off; turned it back on. Run this with -Disable to turn it off again.'
            }
        }
        Set-UnityLogListeningOff $game
        Install-Plugin $game $Zip $temp
    } finally {
        Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue
    }

    if (Test-Path (Join-Path $game 'version.dll')) {
        Warn "there's a version.dll in the game folder: probably JibbersModLoader. Nobody has tested it running alongside BepInEx. If the game doesn't start, run this with -Disable."
    }
    if (-not (Test-Path (Join-Path $game 'BepInEx\interop'))) {
        Say 'The first start takes a few minutes longer while BepInEx prepares the game''s code.'
    }
    Write-Host 'Done. Start Jibbers and pick PLAY > SPLITSCREEN; players join by pressing a button on a gamepad.' -ForegroundColor Green
}

try {
    Install-JibbersSplitscreen -GameDir $GameDir -Zip $Zip -Uninstall:$Uninstall -Disable:$Disable -Enable:$Enable
} catch {
    Write-Host "Jibbers Splitscreen: $($_.Exception.Message)" -ForegroundColor Red
    if ($PSCommandPath) { exit 1 }   # only when run as a file: under iex, exit would close the player's PowerShell window
}
