# Jibbers Splitscreen

> **Note:** this mod is vibecoded. An AI coding assistant (Claude) wrote nearly all of the code and notes, and a person
> tested it in the game. Expect rough edges.

Local splitscreen for [Jibbers](https://store.steampowered.com/app/4314170/), for up to four players on one PC. It's a
[BepInEx 6](https://github.com/BepInEx/BepInEx) (IL2CPP) plugin. It adds **SPLITSCREEN** to the PLAY menu, and players join
during a game by pressing a button on a gamepad.

![Four players in quarters, each in their own outfit, leaving tracks in powder](docs/images/four-players.jpg)

## Features

- **Up to four players**, each with their own camera, part of the screen, HUD (speed, spawn point, trick announcer), character, outfit, ski skin and cloth simulation.
- **Join and leave mid-game**: any free gamepad joins; each player's own menu (Back/View) picks a saved character and a saved outfit, or leaves.
- **Per-player respawn**: holding Start respawns only that player. Other riders keep their physics state, welds and grab anchors.
- **Spawn drone per player** (D-pad up) to pick a spawn marker.
- **Shared world per rider**: ski friction, powder, and props such as rails and trees work for every rider, not only player 1. Powder tracks show for riders up to about 960 m apart (`PowderWindow`), not only near player 1.
- **Lifts, lights and prompts per rider**: chairlift and T-bar seats near each player; lifts that show and run near any player, and lights that turn on near any player, not only near player 1; grab prompts that face each player's camera with their own buttons; the skis on/off menu and the lift seat prompt (sit down, get off, POV) in each player's part of the screen, with that player's buttons.
- **Rumble per player**: each gamepad rumbles for its own rider. A gamepad that disconnects goes back to its player when a button on it (or on any free gamepad) is pressed.
- **Offline only**: it runs only in a singleplayer game started from PLAY > SPLITSCREEN. SINGLEPLAYER, MULTIPLAYER and TUTORIAL play exactly as without the mod.

## Install

### Windows

Close the game, then run this in PowerShell:

```powershell
irm https://raw.githubusercontent.com/GodPuffin/jibbers-splitscreen/main/install.ps1 | iex
```

[`install.ps1`](install.ps1) finds Jibbers through Steam, then:
- installs **BepInEx 6.0.0-be.793** (Unity IL2CPP, win-x64) from [builds.bepinex.dev](https://builds.bepinex.dev/projects/bepinex_be) if it isn't there yet. It checks the download against the SHA-256 of the build the mod was tested with.
- sets `[Logging] UnityLogListening = false` in `BepInEx\config\BepInEx.cfg`. With it on, BepInEx crashes at startup on this Unity build.
- copies the plugin from the latest [release](https://github.com/GodPuffin/jibbers-splitscreen/releases) to `BepInEx\plugins\JibbersSplitscreen\`.

Run it again to update. The first start after BepInEx is installed takes a few minutes longer while BepInEx prepares the game's code.

To pass an option, run the installer as a script block:

```powershell
& ([scriptblock]::Create((irm https://raw.githubusercontent.com/GodPuffin/jibbers-splitscreen/main/install.ps1))) -Disable
```

A downloaded copy also works: `powershell -ExecutionPolicy Bypass -File install.ps1 -Disable`.

| Option | Effect |
|---|---|
| `-Disable` | Turns BepInEx off, for example before playing online: renames `winhttp.dll` in the game folder |
| `-Enable` | Turns BepInEx back on. Installing or updating also does |
| `-Uninstall` | Removes the plugin. BepInEx and the plugin's settings stay |
| `-GameDir <folder>` | The Jibbers folder, if Steam doesn't know it (or set `JIBBERS_DIR`) |
| `-Zip <file>` | Installs from a downloaded release zip instead of the latest release |

### Linux and Steam Deck

The mod needs the Windows version of Jibbers, run through Proton. Jibbers also has a Linux version, and Steam installs that one unless you tell it otherwise, so first:

1. In Steam, right-click Jibbers > Properties > Compatibility, turn on "Force the use of a specific Steam Play compatibility tool" and pick Proton Experimental. Steam downloads the Windows version; wait until it has finished.

   The two versions may keep settings and local saves in different places: Unity's Linux games use `~/.config/unity3d`, and the Windows version under Proton uses its own prefix in `steamapps/compatdata/4314170`. What Steam Cloud syncs follows you either way.
1. Close the game, then run this in a terminal (on Steam Deck, in Desktop Mode):

   ```bash
   curl -fsSL https://raw.githubusercontent.com/GodPuffin/jibbers-splitscreen/main/install.sh | bash
   ```

[`install.sh`](install.sh) does what `install.ps1` does. It installs the same Windows build of BepInEx, because the game is the Windows build. It looks for Steam in its usual folders, including the Flatpak and Snap ones. If it finds the Linux version, it stops and says how to switch.

Proton loads BepInEx only with a launch option. Set it once: in Steam, right-click Jibbers > Properties > General > Launch Options, and enter:

```
WINEDLLOVERRIDES="winhttp=n,b" %command%
```

The options are `--disable`, `--enable`, `--uninstall`, `--game-dir <folder>` and `--zip <file>`, with the same effects as on Windows. Pass them after `bash -s --`:

```bash
curl -fsSL https://raw.githubusercontent.com/GodPuffin/jibbers-splitscreen/main/install.sh | bash -s -- --disable
```

### By hand

1. Install BepInEx 6.0.0-be.793, Unity IL2CPP, win-x64, into the Jibbers folder (`steamapps\common\Jibbers`). On Linux, also set the launch option above.
2. Start the game once so BepInEx generates `BepInEx\interop`, then close it.
3. In `BepInEx\config\BepInEx.cfg`, set `[Logging] UnityLogListening = false`.
4. Extract `JibbersSplitscreen.zip` from the latest release into the Jibbers folder.

## Play

| Action | Gamepad | Keyboard (testing aids) |
|---|---|---|
| Start | PLAY > **SPLITSCREEN**, pick a map | |
| Join | any button on a free gamepad | **F9** adds a test player |
| Player menu (characters, outfits, leave) | Back/View; D-pad or bumpers left/right switch between characters and outfits, A picks, B closes | Backspace, when the keyboard drives a joined player; arrows, Enter |
| Spawn drone | D-pad up; Select Spawn respawns there | Alt+Up, then 0 |
| Respawn | hold Start | hold R |
| Remove last player | Leave game in their menu | **F10** |
| Move the keyboard to the next player | | **F8** |

Settings are in `BepInEx\config\jibbers.splitscreen.cfg`:

| Setting | Default | Effect |
|---|---|---|
| `MaxPlayers` | 4 | Players a splitscreen game takes (2-4) |
| `JoinKey` / `LeaveKey` / `SwapKey` | F9 / F10 / F8 | Keyboard testing aids above |
| `TopBottom` | false | Two players split top and bottom instead of left and right |
| `HudScale` | 1 | Size of each player's speed and spawn display (0.5-2) |
| `SpawnSpacing` | 2.5 | Metres between joining players, and how far overlapping riders are pushed apart |
| `PowderWindow` | 64 | Width, in cells of 16 m, of the area where skis leave tracks in powder (16-128; the game's is 16). It follows the players and covers them all while they are within 16 m × this − 64 m of each other: 960 m at 64 |
| `TraceJoin` | false | Logs player 1's position frame by frame during a join or leave |
| `UpdateNotice` | true | When the game has updated since this version of the mod was made, says so on the main menu |

## Build

Requirements: Windows, the game with BepInEx installed as above, and the Roslyn `csc.exe` that comes with Visual Studio 2022 or its Build Tools. A .NET SDK isn't needed.

```powershell
mod\build.ps1             # build and install (close the game first: it locks the DLL)
mod\build.ps1 -NoInstall  # build only, to mod\bin\JibbersSplitscreen.dll
```

The build scripts find the game in Steam's default library. Set `JIBBERS_DIR` if it's elsewhere, and `CSC` to use a specific compiler. The compiler references every managed assembly in the game's `dotnet`, `BepInEx\core` and `BepInEx\interop` folders. `tools\env.ps1` lists them in `obj\refs.rsp`. Those assemblies come from your own copy of the game and are not in this repository.

### Releases

GitHub can't build the plugin, because it compiles against the game's own assemblies. Releases are built on a PC that has the game:

```powershell
mod\release.ps1           # build and pack mod\bin\JibbersSplitscreen.zip
mod\release.ps1 -Publish  # also publish it as GitHub release v<Version> (needs gh, and every commit pushed)
```

The version and the game build come from `Version` and `GameBuild` in `mod/src/Plugin.cs`. Raise `Version` before each release. The zip holds `BepInEx\plugins\JibbersSplitscreen\` with the DLL, this README, the license, and `release.json`. `install.ps1` reads that file to warn when the player's game build differs.

**Game updates** change the obfuscated member names the mod uses. Where it can, the mod finds members by signature, and it logs a warning when it can't. The others are compiled in: `tools\names.ps1` lists them and where each is used. A renamed one may break part of splitscreen but never the game itself, so no Harmony patch, class setup or `Plugin.Load` may use one outside a `try`. The build checks this with `tools\names.ps1 -Check`, which needs a .NET runtime (6 or later) as `dotnet`, and `release.ps1` refuses to pack a build that fails it. See `docs/NOTES.md` for each name and how it was found, and for what to do after a game update.

## Repository layout

| Path | What |
|---|---|
| `mod/src/` | The plugin. `Plugin.cs` is the entry point, `Session.cs` runs a splitscreen game, `Mode.cs` adds the menu button; see the file headers |
| `install.ps1`, `install.sh` | The players' installers for Windows, and for Linux and Steam Deck: BepInEx, its setting and the latest release (see Install) |
| `mod/build.ps1` | Builds and installs the plugin |
| `mod/release.ps1` | Packs a release zip and publishes it on GitHub |
| `probe/` | SplitProbe, a dev plugin that runs C# snippets inside the running game; used for every investigation and test (see `probe/README.md`) |
| `tools/env.ps1` | Game path, compiler and reference list, shared by the scripts |
| `tools/names.ps1`, `tools/Names.cs` | Lists the game's obfuscated names compiled into the plugin, and checks that a game update can't break the game through them |
| `docs/NOTES.md` | Development notes: how the game works inside, what was tried, test results, and things that crash the game |
| `docs/LOADER-PORT.md` | What porting the mod to JibbersModLoader's SDK would take, and why not now |

## Status and limits

Made for Jibbers build 27195833. Known limits:
- It is written for that build. Game updates rename the code the mod uses: the main menu and the log say so when the build differs, and parts of splitscreen may stop working until the mod is rebuilt and checked. It's made so that an update breaks only parts of splitscreen, not the game itself (see Build).
- The pause menu, phone and spawn-point UI stay player 1's.
- A contact between two riders reaches only one rider's friction pass in that step.
- Each kind of lift has a small pool of seats, which the players share equally. With more players than a kind has seats, someone gets none.
- Every camera shows every player's grab prompt, each turned toward its own player.
- Powder tracks show only where the riders are within about 960 m of each other (see `PowderWindow`); farther apart, only the largest group that fits leaves them (player 1's first). Riding in powder is the same everywhere. The game keeps tracks in 64 cells of 16 m for all riders together, so with more riders old tracks fade sooner.
- The game keeps only the nearest few of some lights on. In splitscreen the players share that number, so fewer of those may be on around each player.
- Multiplayer and splitscreen don't mix: the mod stays off in online games.

## Disclaimer

A fan-made mod, not affiliated with or endorsed by the makers of Jibbers. It contains no game files or assets. Use it
offline; turn BepInEx off before playing online.

## License

[MIT](LICENSE)
