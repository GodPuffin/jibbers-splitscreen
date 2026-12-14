# SplitProbe

A development plugin that runs C# snippets inside the running game, so code can be tried without restarting it.
UnityExplorer doesn't work on this game build (it needs IL2CPP class injection), so every investigation and test of
the mod went through this.

- `src/SplitProbe.cs`: the plugin. Every frame (from Harmony postfixes on `EventSystem.Update` and `MjScene.LateUpdate`) it runs callbacks that snippets registered in `Api.Frame`. Every 0.25 s it loads any DLL dropped into `BepInEx\probe\in`, calls its `Script.Run(StringBuilder)`, and writes the output to `BepInEx\probe\out\<name>.txt`.
- `snippets/*.cs`: one `public static class Script` each; `_common.cs` (helpers `H.All<T>()`, `H.Path`, `H.Fmt`) is compiled into every snippet. Each starts with a comment saying what it does.
- `build/`: scripts (they use `tools/env.ps1`).

## Use

```powershell
probe\build\build.ps1                      # build and install the plugin (game closed)
probe\build\run.ps1 riders                 # build a snippet, run it in the game, print its output
probe\build\build.ps1 -Snippet x -CheckOnly # compile only
probe\build\restart.ps1                    # restart the game windowed (1600x900), offline
probe\build\keys.ps1 -Keys F8,Up,Enter     # focus the game and press keys (F8 first moves the keyboard to player 2)
```

```bash
bash probe/build/nav.sh      # from the main menu: PLAY > SPLITSCREEN > Joyosa Park, then join player 2
bash probe/build/trial.sh 1  # respawn player 2 and sample both riders afterwards
```

The game must be running, focused and unpaused for snippets to run (`build\focus.ps1` focuses it). Snippets that
register `Api.Frame` callbacks keep running until they remove themselves; long watchers log to `BepInEx\LogOutput.log`
under their own source name.

## Useful snippets

| Snippet | What |
|---|---|
| `clickbtn` | Lists active menu buttons; clicks one whose label or name matches `Click` |
| `join`, `leave` | Join a test player, remove the last one |
| `riders` | Each player's hips position, uprightness and distance moved |
| `respawnk` | Respawns player `K + 1` |
| `kickwatch` | Per-step velocity changes of each rider, with what else changed (respawns, contacts, forces) |
| `clothwatch` | Each cloth simulation's motion relative to its rider, per frame |
| `scenes` | Logs which Unity scenes are loaded whenever that changes |
| `updatenotice` | Shows the mod's game update notice as if the game were another build |
| `keepguards` | Runs the game's outfit methods on player 2 with player 1's outfit, to check the mod's outfit guards |

Many snippets are one-off investigations kept as a record. `docs/NOTES.md` says which ones found what, and which crashed
the game.
