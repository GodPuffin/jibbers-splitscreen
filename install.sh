#!/usr/bin/env bash
# Installs Jibbers Splitscreen on Linux and Steam Deck, for the Windows version of Jibbers running through Proton. It
# does what install.ps1 does on Windows: finds the game through Steam, installs BepInEx 6.0.0-be.793 (the Windows IL2CPP
# build, because the game is the Windows build) if it's missing, checked against the SHA-256 of the build the mod was
# tested with, sets UnityLogListening = false in BepInEx.cfg (with it on, BepInEx crashes at startup; see
# docs/NOTES.md), and copies the plugin from the latest GitHub release into BepInEx/plugins. Proton loads BepInEx's
# winhttp.dll only with the Steam launch option this prints at the end.
# Jibbers also has a native Linux version, which Steam installs unless the game is set to run through Proton. The mod
# is made for the Windows version, so when this finds the Linux one it stops and says how to switch.
#
# Run it straight from GitHub:
#   curl -fsSL https://raw.githubusercontent.com/GodPuffin/jibbers-splitscreen/main/install.sh | bash
# With options:
#   curl -fsSL https://raw.githubusercontent.com/GodPuffin/jibbers-splitscreen/main/install.sh | bash -s -- --disable
# Options:
#   --game-dir <folder>  the Jibbers folder, when Steam doesn't know it (also read from JIBBERS_DIR)
#   --zip <file>         install the plugin from this release zip instead of downloading the latest release
#   --uninstall          remove the plugin; BepInEx and the plugin's settings stay
#   --disable            turn BepInEx off, for example before playing online (renames winhttp.dll)
#   --enable             turn BepInEx back on
# It changes only the game folder, never starts the game, and refuses to run while the game is open.
# Everything runs from main(), called on the last line, so a download cut short runs nothing.

set -euo pipefail

APP_ID=4314170
REPO=GodPuffin/jibbers-splitscreen
PLUGIN_ZIP_URL="https://github.com/$REPO/releases/latest/download/JibbersSplitscreen.zip"
BEPINEX_VERSION=6.0.0-be.793
BEPINEX_URL='https://builds.bepinex.dev/projects/bepinex_be/793/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793%2Bdbc82f0.zip'
BEPINEX_SHA256=5b63d7d0e92a2448ccd13b738ff95ff1cc1026c6d718555d4df8e6c824953ac4
LAUNCH_OPTION='WINEDLLOVERRIDES="winhttp=n,b" %command%'
ONE_LINER="curl -fsSL https://raw.githubusercontent.com/$REPO/main/install.sh | bash"
TMP=""

say() { printf '%s\n' "$*"; }
warn() { printf '\033[33mWarning: %s\033[0m\n' "$*"; }
fail() { printf '\033[31mJibbers Splitscreen: %s\033[0m\n' "$*" >&2; exit 1; }
has() { command -v "$1" >/dev/null 2>&1; }

# Steam's own folders: the usual install, Flatpak and Snap.
steam_roots() {
    local r
    for r in "$HOME/.steam/steam" "$HOME/.steam/root" "$HOME/.local/share/Steam" \
             "$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam" "$HOME/snap/steam/common/.local/share/Steam"; do
        if [ -d "$r" ]; then printf '%s\n' "$r"; fi
    done
}

# Every Steam library: each Steam folder and the libraries in its libraryfolders.vdf.
steam_libraries() {
    local root vdf
    steam_roots | while IFS= read -r root; do
        printf '%s\n' "$root"
        for vdf in "$root/steamapps/libraryfolders.vdf" "$root/config/libraryfolders.vdf"; do
            if [ -f "$vdf" ]; then sed -n -E 's/^[[:space:]]*"path"[[:space:]]+"([^"]*)".*/\1/p' "$vdf"; fi
        done
    done | awk '!seen[$0]++'
}

# A folder holding the native Linux version of the game: Unity's Linux player (UnityPlayer.so, GameAssembly.so or an
# .x86_64 program) and no Jibbers.exe.
linux_build() {
    if [ -f "$1/Jibbers.exe" ]; then return 1; fi
    [ -f "$1/UnityPlayer.so" ] || [ -f "$1/GameAssembly.so" ] || compgen -G "$1/*.x86_64" >/dev/null
}

fail_linux_build() {
    fail "Steam installed the Linux version of Jibbers (in $1), and this mod needs the Windows version, run through" \
        "Proton. In Steam, right-click Jibbers > Properties > Compatibility, turn on \"Force the use of a specific Steam" \
        "Play compatibility tool\" and pick Proton Experimental. Steam then downloads the Windows version; when it has" \
        "finished, run this again."
}

find_game() {
    local dir="${1:-${JIBBERS_DIR:-}}" lib name acf found candidate linux=""
    if [ -n "$dir" ]; then
        if [ "$dir" != / ]; then dir=${dir%/}; fi
        # Steam's steamapps/common folder instead of the game's own.
        if [ ! -f "$dir/Jibbers.exe" ] && ! linux_build "$dir" && [ -d "$dir/Jibbers" ]; then dir="$dir/Jibbers"; fi
        if linux_build "$dir"; then fail_linux_build "$dir"; fi
        if [ ! -f "$dir/Jibbers.exe" ]; then fail "there's no Jibbers.exe in $dir. Give --game-dir the folder that holds Jibbers.exe."; fi
        (cd "$dir" && pwd)
        return 0
    fi
    while IFS= read -r lib; do
        name=Jibbers
        acf="$lib/steamapps/appmanifest_$APP_ID.acf"
        if [ -f "$acf" ]; then
            found=$(sed -n -E 's/^[[:space:]]*"installdir"[[:space:]]+"([^"]*)".*/\1/p' "$acf" | head -n 1)
            if [ -n "$found" ]; then name=$found; fi
        fi
        candidate="$lib/steamapps/common/$name"
        if [ -f "$candidate/Jibbers.exe" ]; then printf '%s\n' "$candidate"; return 0; fi
        if [ -z "$linux" ] && linux_build "$candidate"; then linux=$candidate; fi
    done < <(steam_libraries)
    if [ -n "$linux" ]; then fail_linux_build "$linux"; fi
    fail "couldn't find Jibbers in any Steam library. Run this again with the folder that holds Jibbers.exe:"$'\n' \
        "   $ONE_LINER -s -- --game-dir \"/path/to/Jibbers\""
}

# The Steam build of the game, from the app manifest two folders above the game's own; empty when it isn't there.
game_build() {
    local acf="$1/../../appmanifest_$APP_ID.acf"
    if [ -f "$acf" ]; then sed -n -E 's/^[[:space:]]*"buildid"[[:space:]]+"([0-9]+)".*/\1/p' "$acf" | head -n 1; fi
}

download() {
    if has curl; then curl -fsSL -o "$2" "$1"
    elif has wget; then wget -q -O "$2" "$1"
    else fail "this needs curl or wget."
    fi
}

sha256() {
    if has sha256sum; then sha256sum "$1" | cut -d ' ' -f 1
    else shasum -a 256 "$1" | cut -d ' ' -f 1
    fi
}

extract() {
    mkdir -p "$2"
    if has unzip; then unzip -o -q "$1" -d "$2"
    elif has bsdtar; then bsdtar -xf "$1" -C "$2"
    elif has python3; then python3 -I -m zipfile -e "$1" "$2"
    else fail "this needs unzip, bsdtar or python3 to unpack zips."
    fi
}

install_bepinex() {
    local zip="$TMP/BepInEx.zip" hash
    say "Downloading BepInEx $BEPINEX_VERSION from builds.bepinex.dev..."
    download "$BEPINEX_URL" "$zip"
    hash=$(sha256 "$zip")
    if [ "$hash" != "$BEPINEX_SHA256" ]; then fail "the BepInEx download doesn't match the build this mod was tested with (SHA-256 $hash). Nothing was installed."; fi
    extract "$zip" "$1"
    say "Installed BepInEx $BEPINEX_VERSION."
}

# BepInEx's Unity log listener starts Il2CppInterop's class injection, which crashes on this game's Unity build.
# BepInEx reads the setting before it starts the listener, and keeps a value that is already in the file.
# BepInEx writes the file with CRLF line endings (it runs as a Windows program), so this does too.
set_unity_log_listening_off() {
    local cfg="$1/BepInEx/config/BepInEx.cfg"
    if [ ! -f "$cfg" ]; then
        mkdir -p "$(dirname "$cfg")"
        printf '[Logging]\r\n\r\n## Off for Jibbers: with it on, BepInEx crashes at startup.\r\nUnityLogListening = false\r\n' > "$cfg"
    elif grep -Eq '^[[:space:]]*UnityLogListening[[:space:]]*=[[:space:]]*false[[:space:]]*$' "$cfg"; then
        return 0
    elif grep -Eq '^[[:space:]]*UnityLogListening[[:space:]]*=' "$cfg"; then
        sed -i -E 's/^([[:space:]]*UnityLogListening[[:space:]]*=)[^[:cntrl:]]*/\1 false/' "$cfg"
    else
        printf '\r\n[Logging]\r\nUnityLogListening = false\r\n' >> "$cfg"
    fi
    say 'Set UnityLogListening = false in BepInEx.cfg.'
}

install_plugin() {
    local game="$1" zip="$2" src dest info version="" made_for="" build rc=0
    if [ -z "$zip" ]; then
        zip="$TMP/JibbersSplitscreen.zip"
        say 'Downloading the latest Jibbers Splitscreen release...'
        download "$PLUGIN_ZIP_URL" "$zip" 2>/dev/null || rc=$?
        # curl -f exits 22 on an HTTP error, wget 8.
        if [ "$rc" -eq 22 ] || [ "$rc" -eq 8 ]; then fail "there's no release on github.com/$REPO/releases yet."; fi
        if [ "$rc" -ne 0 ]; then fail "couldn't download the latest release from github.com/$REPO/releases."; fi
    fi
    extract "$zip" "$TMP/plugin"
    src="$TMP/plugin/BepInEx/plugins/JibbersSplitscreen"
    if [ ! -f "$src/JibbersSplitscreen.dll" ]; then fail "$zip has no BepInEx/plugins/JibbersSplitscreen/JibbersSplitscreen.dll; it isn't a Jibbers Splitscreen release."; fi
    info="$src/release.json"
    if [ -f "$info" ]; then
        version=$(sed -n -E 's/.*"version"[[:space:]]*:[[:space:]]*"([^"]*)".*/\1/p' "$info" | head -n 1)
        made_for=$(sed -n -E 's/.*"gameBuild"[[:space:]]*:[[:space:]]*"([^"]*)".*/\1/p' "$info" | head -n 1)
    fi

    dest="$game/BepInEx/plugins/JibbersSplitscreen"
    rm -rf "$dest"
    mkdir -p "$dest"
    cp -R "$src/." "$dest/"
    say "Installed Jibbers Splitscreen${version:+ $version} in $dest."

    build=$(game_build "$game")
    if [ -n "$made_for" ] && [ -n "$build" ] && [ "$build" != "$made_for" ]; then
        warn "this is game build $build, but this release was made for build $made_for. Game updates rename the code the mod uses, so parts of splitscreen may not work until a new release."
    fi
}

usage() {
    say 'Installs Jibbers Splitscreen and BepInEx. Options:'
    say '  --game-dir <folder>  the Jibbers folder, when Steam doesn'"'"'t know it'
    say '  --zip <file>         install from this release zip instead of the latest release'
    say '  --uninstall          remove the plugin (BepInEx and the settings stay)'
    say '  --disable            turn BepInEx off, for example before playing online'
    say '  --enable             turn BepInEx back on'
}

main() {
    local game_dir="" zip="" action=install game proxy off core
    while [ $# -gt 0 ]; do
        case "$1" in
            --game-dir) if [ $# -lt 2 ]; then fail "--game-dir needs a folder."; fi; game_dir=$2; shift 2 ;;
            --zip) if [ $# -lt 2 ]; then fail "--zip needs a file."; fi; zip=$2; shift 2 ;;
            --uninstall|--disable|--enable)
                if [ "$action" != install ]; then fail "use only one of --uninstall, --disable and --enable."; fi
                action=${1#--}; shift ;;
            -h|--help) usage; return 0 ;;
            *) fail "unknown option $1. Use --help to list the options." ;;
        esac
    done
    if [ -n "$zip" ] && [ ! -f "$zip" ]; then fail "there's no file $zip."; fi

    game=$(find_game "$game_dir")
    say "Jibbers: $game"
    if has pgrep && pgrep -f 'Jibbers\.exe' >/dev/null 2>&1; then fail 'Jibbers is running. Close it, then run this again.'; fi

    proxy="$game/winhttp.dll"
    off="$game/winhttp.dll.disabled"
    core="$game/BepInEx/core/BepInEx.Unity.IL2CPP.dll"

    case "$action" in
        disable)
            if [ -f "$proxy" ]; then mv -f "$proxy" "$off"; say 'BepInEx is off: the game starts without mods. Run this with --enable to turn it back on.'
            elif [ -f "$off" ]; then say 'BepInEx is already off.'
            else say "BepInEx isn't installed."
            fi
            return 0 ;;
        enable)
            if [ -f "$off" ]; then mv -f "$off" "$proxy"; say 'BepInEx is on again.'
            elif [ -f "$proxy" ]; then say 'BepInEx is already on.'
            else say "BepInEx isn't installed. Run this without options to install it."
            fi
            return 0 ;;
        uninstall)
            if [ -d "$game/BepInEx/plugins/JibbersSplitscreen" ]; then rm -rf "$game/BepInEx/plugins/JibbersSplitscreen"; say 'Removed Jibbers Splitscreen.'
            else say "Jibbers Splitscreen isn't installed."
            fi
            say 'BepInEx and the settings in BepInEx/config/jibbers.splitscreen.cfg are still there. Run this with --disable to turn BepInEx off.'
            return 0 ;;
    esac

    TMP=$(mktemp -d)
    trap 'rm -rf "$TMP"' EXIT
    if [ ! -f "$core" ]; then
        if [ -f "$proxy" ] || [ -f "$off" ]; then
            fail "there's a winhttp.dll in the game folder but no BepInEx. Something else uses it; move it away, or install BepInEx $BEPINEX_VERSION by hand (see the README)."
        fi
        install_bepinex "$game"
    elif [ ! -f "$proxy" ] && [ ! -f "$off" ]; then
        say "BepInEx's winhttp.dll is missing, so BepInEx doesn't start."
        install_bepinex "$game"
    else
        if grep -aqF "$BEPINEX_VERSION" "$game/BepInEx/core/BepInEx.Core.dll" 2>/dev/null; then
            say "BepInEx $BEPINEX_VERSION is already installed."
        else
            warn "another BepInEx version is installed; this mod was tested with $BEPINEX_VERSION. Keeping it."
        fi
        if [ ! -f "$proxy" ]; then
            mv -f "$off" "$proxy"
            say 'BepInEx was off; turned it back on. Run this with --disable to turn it off again.'
        fi
    fi
    set_unity_log_listening_off "$game"
    install_plugin "$game" "$zip"

    if [ -f "$game/version.dll" ]; then
        warn "there's a version.dll in the game folder: probably JibbersModLoader. Nobody has tested it running alongside BepInEx. If the game doesn't start, run this with --disable."
    fi
    if [ ! -d "$game/BepInEx/interop" ]; then
        say "The first start takes a few minutes longer while BepInEx prepares the game's code."
    fi
    say ''
    say "Proton loads BepInEx only with this launch option. If you haven't set it yet: in Steam, right-click Jibbers,"
    say 'pick Properties, and under General > Launch Options enter:'
    say "    $LAUNCH_OPTION"
    say ''
    printf '\033[32m%s\033[0m\n' 'Done. Start Jibbers and pick PLAY > SPLITSCREEN; players join by pressing a button on a gamepad.'
}

main "$@"
