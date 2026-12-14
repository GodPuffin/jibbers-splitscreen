# Working on Jibbers Splitscreen

A BepInEx 6 IL2CPP plugin that adds local splitscreen (up to four players) to Jibbers, a Unity 6000.3 IL2CPP game with
obfuscated code, MuJoCo physics, Rewired input and FMOD audio. Read `README.md` for what it does and
`docs/NOTES.md` for how the game works inside and what has been tried.

## Rules

- **Offline singleplayer only.** Never pick or call MULTIPLAYER, INVITE FRIENDS, FishNet or the game's net code. Never connect the game to online servers. Never add Defender exclusions.
- The game's files and assemblies stay out of the repository: no DLLs from `BepInEx\interop`, `BepInEx\core` or `dotnet`, and no dumps of game code (`probe/build/*-out.txt` is ignored).
- Only edit the game install through the build scripts (plugins folder, probe queue).

## Where you can work

**In a cloud session** there is no game and no Windows, and there are no game assemblies, so the code can't be compiled or run there.
- Write changes that follow the surrounding code: how it finds obfuscated members (by signature, with a logged warning when not found), its logging, and its file-header comments.
- Don't guess obfuscated names (`fek`, `bdvf`, ...). Use only names already in the code or in `docs/NOTES.md`. If a change needs a new game member, describe how to find it and add a probe snippet in `probe/snippets/` that finds or checks it.
- End the PR description with a **Needs a local test** list: what to build, what to do in the game, and what log lines to expect.

**On the development laptop** (Windows, game installed):
- Build with `mod\build.ps1` (`-NoInstall` to only compile). Installing needs the game closed.
- Test with probes (`probe/README.md`): `probe\build\restart.ps1` starts the game windowed and offline; `bash probe/build/nav.sh` goes PLAY > SPLITSCREEN > Joyosa Park and joins a second player; `probe\build\run.ps1 <snippet>` runs a snippet in the game.
- The log is `BepInEx\LogOutput.log` in the game folder.
- The GPU is often off, so the game is slow: use long waits.
- Close the game when done. The laptop is the user's: stop when they need it.

## Conventions

- Each source file starts with a comment saying what it does and why. Keep those comments current.
- Log in plain sentences, and log a repeated event only once (see `Plugin.L` uses).
- Settings go through `Config.Bind` in `Plugin.cs`, and the README's table lists them.
- A game update must never break the base game, only parts of splitscreen. So a Harmony patch, a class's static setup and `Plugin.Load` never use an obfuscated game name (`hv`, `yrc`, ...) outside a `try`, not even after an early return: put it in a `[NoInlining]` helper called inside the `try`, and type patch parameters by a base class (`ref Il2CppSystem.Object`). `mod\build.ps1` checks this with `tools\names.ps1 -Check`; fix every warning it gives.
- After a change, add findings, test results and anything that crashed the game to `docs/NOTES.md`, in a new section for the session.

## Things that crash the game

From `docs/NOTES.md` ("Dangers" sections):
- Il2CppInterop class injection (`ClassInjector`, `AddComponent<OwnBehaviour>`).
- Harmony-patching every method of `RagdollController`/`BaseRagdollController`.
- The XrefScanner on some methods, e.g. `ClothManager.dmt`.
- Patching a method whose code is shared with another patched method; check with `InputRouter.ClaimCode`.
