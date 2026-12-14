# Porting to JibbersModLoader: scope

What it would take to move Jibbers Splitscreen from BepInEx 6 to the C# SDK of
[JibbersModLoader](https://github.com/jaxoncarelos/JibbersModLoader), and whether it's worth it. Nothing was ported, installed
or run for this. It comes from reading this repository (at `dcfbd87`) and the loader's repository (at `02fad03`,
2026-12-08): its guides, `sdk/AGENTS.md`, `sdk/docs/`, `docs/DISTRIBUTION.md`, the SDK's `Hooks.cs` and `TypedDetour.cs`, the
template, and its Rumble, ChairLift and Hank Mod Pack mods. Session 9, 2026-12-13.

## Recommendation

**Don't port now.** Keep the BepInEx plugin as the mod.

- Almost every patch has a replacement in the SDK, and the SDK's 12-slot limit doesn't matter: what the mod needs are Around
  hooks and typed detours, which have no slot limit. So the port is possible, but it is a rewrite. Nearly every line that
  touches the game goes through Il2CppInterop types, Harmony or reflection over the interop assemblies. Rough size: 11 to 16
  sessions, more than building the mod has taken so far (sessions 2 to 9).
- Three things could stop it, and none can be settled by reading: adding the fourth Rewired player (the loader starts mods
  too late for the current way), the cost of several hundred runtime detours, and whether two mods' detours can share a game
  method.
- Testing needs the loader to go online on its first start, and the probe workflow has to be rebuilt.
- The catalog takes only GPL-3.0-only code, and it already has mods (Rumble, ChairLift, Hank Mod Pack) that would fight a
  splitscreen game.

Worth revisiting if players ask for it in the loader's catalog, or if BepInEx stops working on a game build. Then start with the
one-session spike (step 0 under "Size and order of work"), which answers the three open questions before anything is
rewritten.

## The two side by side

| | This mod now | JibbersModLoader C# SDK |
|---|---|---|
| Loader | BepInEx 6.0.0-be.793 (`winhttp.dll`) | `version.dll` bootstrap, then `JibbersMods\system\jibbers_loader.dll` |
| Runtime | .NET 6 CoreCLR (BepInEx) | .NET 8, bundled in `JibbersMods\dotnet\runtime\` |
| Game access | Il2CppInterop wrappers generated on first start, Harmony | its own bindings: `Jibbers.Sdk.Game.*` (stable names, found by shape), `Jibbers.Interop.*` (raw names), `Il2CppClass`/`Il2CppField`/`Il2CppMethod` |
| Hooks | Harmony prefix, postfix, finalizer on any method Il2CppInterop can pass | events, pre-hooks, Around hooks, typed detours (below) |
| When mods load | before the first scene | "about 8 to 45 s after the game starts (when its window is up)" (`sdk/docs/SDK.md`) |
| Settings | `BepInEx\config\jibbers.splitscreen.cfg` | `[Toggle]`, `[Slider]`, `[Choice]`, `[KeyBinding]` properties, shown in Options > Mods, saved in `JibbersMods\<id>.settings.json` |
| Log | `BepInEx\LogOutput.log` | `jibbers_hotload.log` beside `Jibbers.exe` |
| Unknown game build | warns and runs; parts may not work | loads no mods until the build is in its compatibility list |
| Distribution | GitHub release + `install.ps1` / `install.sh` | in-game catalog (Options > Mods > Install and update mods), signed updates |

The SDK's ways into the game (`docs/guides/concepts.md`, `sdk/dotnet/Jibbers.Sdk/Runtime/Hooks.cs`):

- **Event**: `Events.Subscribe` adds a listener to the game's event bus. It only listens: it can't skip or narrow the game's
  own handlers.
- **Pre-hook** (`XxxMethod.Before`, `Hooks.Before`): runs before a method. Instance methods only, returning void or bool, at
  most two parameters, none a float or double. 12 methods in the whole game, shared by every C# mod; Rumble, ChairLift and Hank
  Mod Pack already use some. It can't change arguments, skip the method or run after it.
- **Around** (`MethodRef.Around((instance, original) => ...)`): wraps a zero-argument void instance method; `original()` runs
  it, leaving it out skips it. Built on detours, no slot limit.
- **Typed detour** (`Detour<TDelegate>`, on a method's `NativeCode`): replaces any function. The delegate must match the
  native signature exactly, `(this, arguments..., MethodInfo*)`, or the game crashes. No slot limit.

## The 29 Harmony patches

Each row is one `Plugin.Patcher.Patch` call. Five calls patch several methods: the garment cache (#9), the input context
(#10, two handlers), the input router (#13, hundreds), the PLAY buttons (#17, three) and the sound loops (#24, seven).

| # | File | Game method | What the patch does | SDK replacement |
|---|---|---|---|---|
| 1 | Plugin | `EventSystem.Update` (every scene) | postfix: the once-a-frame tick (`Session.Frame`: joins, layout, HUD, menus, rumble; `Mode.Frame`; `SharedAudio.Frame`) | **Around**, original first. Not the pre-hook on `Game.Env.Manager.Update` the loader's mods use: that object exists only in maps, and the SPLITSCREEN button needs the main menu |
| 2 | Plugin | `MjScene.LateUpdate` | finalizer: after a rebuild, puts the other riders' joint state back; runs even if the game threw | **Around** (`Game.Physics.Scene.LateUpdateMethod`). Check what an IL2CPP exception does inside `original()`: the finalizer relied on Il2CppInterop turning it into a managed exception |
| 3 | Plugin | `GearSpawner.Apply(outfit, notify)` | prefix replaces the outfit with the joined player's own; postfix remembers player 1's | **Detour** `void(nint self, nint outfit, byte notify, nint method)`. A pre-hook can't change an argument or run after |
| 4 | Plugin | `MjScene.FixedUpdate` | prefix and postfix: save every rider before the step, put back riders another rider's respawn reset | **Around** (`Game.Physics.Scene.FixedUpdateMethod`). ChairLift pre-hooks the same method |
| 5 | Plugin | `MjScene.ReportPhysicsException` | prefix and postfix: when MuJoCo blows up, only the rider at fault respawns | **Around** if it is a parameterless void instance method (Mujoco.Runtime isn't obfuscated; check), else **Detour** |
| 6 | Plugin | Rewired `InputManager_Base.Awake` | prefix: adds a fourth Rewired player (the game has three) before Rewired builds its players | **None clear.** The loader starts mods 8 to 45 s after the game, long after this Awake. Without a new way, at most three players |
| 7 | Plugin | `RagdollController.fek(mjData*, mjModel*)`, by signature | prefix and postfix: hold the other riders around one rider's respawn reset | **Detour** `void(nint self, nint data, nint model, nint method)`. A pre-hook fits the "before" half only |
| 8 | Cloth | `ClothManager.doh(outfit, bool)`, by signature | prefix: skips or replaces player 1's outfit change on a joined player's cloth copy | **Detour** |
| 9 | Cloth | garment cache `gj`: its static void clean-up methods (`dyj`, `dyi`; no parameter or a string key) | prefix: skips them while a joined player's cloth copy is removed or re-dressed | **Detour** per method. Static: no pre-hook or Around |
| 10 | Controllers | input context `qa`: its `EnterOrbitCamEvent` and `ExitOrbitCamEvent` handlers | prefix: skips a joined rider's request, so player 1's keyboard maps stay theirs | **Detour** `void(nint self, nint evt, nint method)`: an event struct of 1, 2, 4 or 8 bytes comes in a register, a bigger one as a pointer, both fit an `nint` |
| 11 | Drones | `RagdollSpawner.ftn()` returning `SpawnPointData`, by signature | prefix and postfix: the marker under each player's own crosshair | **Detour** `nint(nint self, nint method)`. The SDK's `RagdollSpawner.SelectedSpawnMethod` is also a parameterless method returning a spawn point, and Hank Mod Pack detours it: check whether it is the same method on 27195833 |
| 12 | Gear | `CustomizablePiece.dyu(outfit)` | prefix: keeps a joined player's ski skin and gear colours | **Detour** |
| 13 | InputRouter | every Unity message (`Update`, `LateUpdate`, `FixedUpdate`, `Start`, `OnEnable`, `OnDisable`, `OnDestroy`), physics-step callback (`...Args` parameter) and bus-event handler (`...Event` parameter) of each game component type on a rider, its `FollowCam` and the scene's `Manager`; one patch per piece of native code | prefix and postfix: narrow the game's input list (`bxo.bjkd`) to the rider's Rewired player and switch the per-rider statics and registry entries; a rider's event reaches only that rider (the prefix skips the others) | Unity messages: **Around**. Step callbacks and bus handlers: **Detour** `void(nint self, nint arg, nint method)` (one more `nint` for two-argument callbacks). See below |
| 14 | Lifts | `PooledGrabTarget.etu(string kind, List pool, Vector3 centre)`, static, by signature | prefix: skips, then runs the hand-out once per rider with their share of the pool | **Detour** `void(nint kind, nint pool, nint centre, nint method)`; the 12-byte Vector3 comes as a pointer |
| 15 | Lifts | `LiftLine.Update` | prefix and finalizer: a line near a joined player's camera shows, updates every frame and moves all its chairs (`vjo`, `vjp`, `vjq` zeroed for the call) | **Around** |
| 16 | Lights | `DynamicLight.ckf()` returning bool, by signature | prefix and finalizer: the distance check measures from the nearest player's camera (`vih` swapped and put back) | **Detour** `byte(nint self, nint method)`. Returns a bool, so not Around; a pre-hook has no "after" to put the camera back |
| 17 | Mode | the PLAY buttons' click actions (methods taking a `Button` on `MainMenu`'s nested types) | prefix: tells whether SPLITSCREEN, SINGLEPLAYER, MULTIPLAYER or TUTORIAL was picked | **Detour**, or no hook: the SDK makes buttons with their own callback (`Game.Ui.Button.Create`, `Game.Ui.NavigatableMenu.AddButton`), so SPLITSCREEN needn't share SINGLEPLAYER's action. The mode then goes on in its own callback and off at the main menu, as it already does |
| 18 | Prompts | input class `bxo`: its static `string(string, string, string)` that builds glyph tags | postfix: renames `playerId=0` in the result to the rider's player | **Detour** `nint(nint a, nint b, nint c, nint method)`, returning a new IL2CPP string |
| 19 | Prompts | input class: its static `(TMP_Text, string)` set-text helper | prefix: renames the tags in the string for the rider the text belongs to | **Detour** `void(nint text, nint value, nint method)` |
| 20 | Rumbles | `Rumble.Update` | prefix and finalizer: marks whose Rumble is updating | **Around** |
| 21 | Rumbles | Rewired `ReInput.ControllerHelper.GetLastActiveController()` (the non-generic one) | prefix: answers with the updating player's gamepad | **Detour** `nint(nint self, nint method)`. Rewired is IL2CPP code too, not obfuscated |
| 22 | Rumbles | `Rumble.lce(Pulse, float, bool)`, static, by signature | prefix: holds a joined rider's pulse, replayed once a frame on their Rumble copy | **Detour** `void(nint pulse, float intensity, byte flag, nint method)` |
| 23 | Rumbles | `Rumble.lcf(Vibration, float)`, static, by signature | prefix: the same for continuous vibration | **Detour** |
| 24 | SharedAudio | `AudioManager`'s static loop methods (void, first parameter `AudioManager.Loop`; 7 in build 27195833) | prefix: skips a loop call from a joined rider's code (the game froze for seconds without it) | **Detour** per method, one delegate type per signature |
| 25 | SharedFriction | `CustomContactFriction.hbd(MjStepArgs)`, by signature | prefix: skips, then runs the step once per rider with only that rider's contacts | **Detour** `void(nint self, nint args, nint method)`, each pass through `Original` |
| 26 | SharedFriction | `CustomContactFriction.hbb()`, by name, checked | prefix: skips, then runs the pre-batch handler once per rider | **Around**, if `original()` may be called more than once in one call (check `MethodHook`), else **Detour** |
| 27 | SharedProps | `StaticColliderPool.rkk(int, Vector3, int)`, by signature | prefix: on a rebuild's first offer also offers the props near players 2-4; skips props already taken | **Detour** `void(nint self, int record, nint centre, int previous, nint method)` |
| 28 | SharedSnow | `TerrainPainter.LateUpdate` | prefix and finalizer: centres the powder window on the riders (camera `wet` moved for the call) | **Around** |
| 29 | SharedSnow | `TerrainPainter.Awake` | prefix: sets `windowDim` to `PowderWindow` before the painter sizes its window map | **Around** (a pre-hook fits too, but spends a shared slot) |

**Tally:** 9 Around (two of them to be checked: #5, #26), 18 typed detours, 1 both (#13), 1 with no clear replacement (#6),
and no pre-hooks.
- Several methods fit a pre-hook's signature (#1, #3, #7, #10, #12, #16, #17, #29), but most of those patches also skip the
  method, change an argument or run after it, which a pre-hook can't do.
- A pre-hook could do the whole job only for #1, #29 and perhaps #17, and Around does those without a slot.

**The input router (#13)** is the hard part:
- It makes several hundred detours at runtime, as rider types are first seen.
- The calls are frequent: with two riders, `RiderStatics.Apply` ran 2,244 times a frame (session 8), about 1,100 wrapped
  calls.
- Every Around and `Detour.Create<T>` call goes through a managed delegate ("slightly slower per call", `Hooks.cs`). The
  per-call cost against Harmony's is unknown. Measure it before porting anything else.
- The owner lookup by instance pointer and the raw switches of the input list and statics carry over unchanged.
- Gain: typed detours pass a 1-8-byte struct parameter correctly. So the handlers Il2CppInterop can't patch
  (`OutfitChangeEvent`, `LoadReplayClipEvent`; `Refs.HasUnpatchableParameter`) could be wrapped per rider. The outfit guards
  (#3, #8, #12) might then be unnecessary, and a joined rider could load their own replay clip.

## Other dependencies

### Il2CppInterop

Il2CppInterop runs through every file. Uses in `mod/src`:
- 76 `Il2CppType.Of`, 84 `Cast`/`TryCast`, 39 `Il2CppObjectBase`;
- `Il2CppReferenceArray`/`Il2CppStructArray`;
- `Il2CppSystem.Collections.Generic` lists, dictionaries and queues;
- `Il2CppSystem.Delegate` (`Combine`, invocation lists);
- `Il2CppClassPointerStore`, `Il2CppInteropUtils` (native code of a method), and about 20 `IL2CPP.il2cpp_*` exports (field
  offsets and flags, class sizes, static get and set, the write barrier).

What each becomes:

| Now | SDK |
|---|---|
| interop wrappers of game types (`RagdollController`, `FollowCam`, `GearSpawner`, `ClothManager`, `CustomContactFriction`, `LiftLine`, `Rumble`, `WorldPrompt`, `Grabber`, `MainMenu`, `Button`, ...) | raw bindings `Jibbers.Interop.Game.*`, or `Game.*` where the catalogue has the class (`Game.Player.Ragdoll`, `Game.Camera.Follow`, `Game.Physics.Scene`, `Game.Player.RagdollSpawner`, `Game.Ui.*`) |
| Unity types (`Transform`, `GameObject`, `Camera` rects, `Canvas`, `RectTransform`, `MeshFilter`, `Object.Instantiate`/`DestroyImmediate`, `FindObjectsOfType`) | `Jibbers.Interop.UnityEngine.*` (bound by name from Unity 6000.3's assemblies) and `Unity.*` helpers; members the build stripped through `Il2Cpp.ICall` |
| MuJoCo pointers `MujocoLib.mjData_*`, `mjModel_*`, `mjContact_` (PhysicsState, SharedFriction, Session, Diag) | raw `Jibbers.Interop.Mujoco.*` if it covers these structs (check), else hand-written layouts checked with `mj_version() == 336`; whole-state calls through `GameNativeLibrary.TryLoad("mujoco")`, as Rewind and ChairLift do |
| Rewired (`ReInput`, `Player.controllers`, joystick assignment, map categories, `InputManager_Base.userData`, the glyph's `_playerId`), TMPro | by name through `Il2CppClass`/`Il2CppMethod` (Rewired isn't obfuscated; Hank Mod Pack's `RewiredMute` does this), or raw bindings if the SDK has them for Rewired's assembly (check) |
| reflection over interop assemblies to find members by signature (`Refs.cs`, every `Install`) | `Il2CppClass.Fields`/`Methods`, `ParameterTypes`, `ReturnType`, `IsStatic`, `NativeCode`, field offsets (which include the 16-byte header) |
| raw static and field reads and writes (`Refs.ReadStatic`, `WriteRef`, the switches in `RiderStatics`) | `Il2CppField` get and set, `Il2CppApi` for the write barrier; the same raw approach |
| `Il2CppSystem.Delegate.Combine` on `MjScene.physicsErrorEvent`; reading delegate fields to unsubscribe a leaving rider (`Subscriptions.cs`) | `System.Delegate` methods called through `Il2CppMethod`; `Delegates.Native` makes an IL2CPP delegate from a native function, which Il2CppInterop can't on this build |
| keeping objects alive (Il2CppInterop's GC handles) | `.Keep()` / `GameRef`; check `IsDead()` before using a kept Unity object |

### Obfuscated members

Names below are from the code and `docs/NOTES.md`, for build 27195833:

| Area | Members |
|---|---|
| Input | `bxo` (input class) and `bjkd` (its `Player[]`); its glyph-tag and set-text helpers (by signature); `qa` (input context) |
| Respawn | `RagdollController.fek`; `Manager.bbbt` (the rider slot) and Manager's respawn method (by signature) |
| Outfits | `hv` (outfit type); `ClothManager.doh`; `gj` with `dyj` and `dyi`; `CustomizablePiece.dyu`; `BaseRagdollController.evw` (Gear) |
| Spawn drone | `RagdollSpawner.ftn` and `yrc` (marker container); `Drone.zkq`; RagdollSpawner's statics (by type) |
| Lifts | `PooledGrabTarget.etu`; `LiftLine.vjt`, `vjo`, `vjp`, `vjq`, `vjn`; `kb` (lift seat part) |
| Lights | `DynamicLight.ckf`, `vih` |
| Menu | `Button.bdvf`, `bdvi`; `NavigatableMenu.bdxm`; `VerticalList.lna` |
| Rumble | `Rumble.bdor`, `bdox`, `lce`, `lcf` |
| Friction | `CustomContactFriction.hbd`, `hbb`, `zzh`, `zzg`, `zzb`-`zzj`, `zzt`, `baau`-`baay` (`baaw`: powder flag) |
| Props | `StaticColliderPool.rkk`; fields `bisq`, `bisg`, `bisl`, `birm`, `biro` |
| Snow | `TerrainPainter.wet` (`windowDim` is a real name) |
| Registry | `pp.basq`, `pp.ibi<T>()` |

In the SDK each would be one of these:
- **A symbol rule** registered at load (`SymbolTable.Register(json)`, ids prefixed with the mod's id). The rule language
  (`params`, `argc`, `return`, `static`, `type`, `parent`, `nth`) covers what the mod already finds by signature or by type.
  Members it finds only by name would need new rules: `hbb`, `vjo`-`vjq`, the friction values and the props pool's fields.
  Those are plain value fields told apart only by name today, so they're the hardest.
- **A raw binding** (`Jibbers.Interop.Game.X.name`), which breaks with each game update as the names do now. ChairLift reads
  a `LiftLine` field this way, although `sdk/AGENTS.md` says not to hard-code obfuscated names.

The loader's published API data (`docs/data`, generated 2026-10-26) comes from an older build: GameAssembly 111,196,160 bytes,
not the 145,917,440 of 27195833. Check that the SDK release that supports 27195833 ships raw bindings for it.

### Settings

`Config.Bind` in `Plugin.cs` becomes typed properties on the mod class. Saved keys keep their names with `Key = "..."`.

| Setting | Now | SDK |
|---|---|---|
| `MaxPlayers` | int 2-4, default 4 | `[Slider("Players", 4, 2, 4, 1)]`; 3 until #6 is solved |
| `JoinKey`, `LeaveKey`, `SwapKey` | `Rewired.KeyboardKeyCode` F9, F10, F8 | `[KeyBinding(..., Key.F9)]` and so on, read with `Input.OnPressed` (only while focused and not typing). Alpine Vision uses F10 to cycle the weather |
| `TopBottom` | bool | `[Toggle]` |
| `HudScale` | float 0.5-2 | `[Slider]` |
| `SpawnSpacing` | float, no range | `[Slider]` with a range (for example 1-6 m) |
| `PowderWindow` | int 16-128 | `[Slider(..., 64, 16, 128, 16)]`; read in `TerrainPainter.Awake`, so a change applies at the next map |
| `TraceJoin` | bool | `[Toggle]` in a Debug section, or a command (`OnCommand("splitscreen.trace")`) |

The SDK adds an "enabled" toggle. Around, pre-hook and event callbacks stop while it is off, but typed detours keep running and
must check `Enabled` themselves. Switching it off mid-game must end the session first, or joined riders are left with
switched statics.

### Logging

- `Plugin.L.LogInfo`/`LogWarning`/`LogError` (BepInEx `ManualLogSource`) becomes `Log(...)` / `Jibbers.Sdk.Log` in
  `jibbers_hotload.log`. The "logged once" pattern carries over.
- The many `LogDebug` lines (each wrapped method, "watching" lines) need a debug setting.
- The SDK logs an exception from a callback once and swallows it, which is close to the mod's own `Run`.
- `probe/build/*.ps1`, `nav.sh` and the docs read `BepInEx\LogOutput.log`, and would change.

### Per-frame work and lifecycle

- **Per frame:**
  - The tick (#1) and the physics hooks (#2, #4) become Around hooks.
  - Work outside a hook goes through `MainThread.Run`/`Later`.
  - `OnLoad` isn't on the main thread. Detours and lookups can be set up there, as Hank Mod Pack does, but nothing that
    touches a game object.
- **Load time:** mods load 8 to 45 s after start. Everything except #6 is installed before a map loads, as now.
- **Performance protection** (`docs/PERFORMANCE-PROTECTION.md`) is on by default. After four frames of 80 ms or more in five
  seconds, it pauses the costliest mod if that mod's callbacks took a large share of them. On the laptop with the GPU off,
  frames are often that slow. Pausing this mod mid-session
  would stop the input routing while joined riders exist. The port must opt out (`AllowPerformanceSuspension => false`).
  Time spent in a detour's `Original` isn't charged to the mod, so the friction passes (#25) would count only their own
  work.
- **Unload:** the SDK removes hooks and detours when the mod unloads or is suspended. `OnUnload` must end the session.
- **Native code shared by several methods:** IL2CPP folds identical methods into one piece of code. `InputRouter.ClaimCode`
  keeps one patch per piece; with `Il2CppMethod.NativeCode` that check carries over, and it is still needed.

## Blockers and risks

### License

The catalog takes only source under GPL-3.0-only. Submissions are copied into `mods/cs/<Folder>` of the loader's repository, and
`DISTRIBUTION.md` says modifications and derived work are GPL-3.0-only too. This repository is MIT.
- MIT code can go into a GPL-3.0-only project, so a port could be submitted. But the copy in the catalog would be
  GPL-3.0-only, and changes made there by others couldn't come back here under MIT.
- The alternative is keeping the port outside the catalog: players would copy a DLL into `JibbersMods\cs\` by hand, which
  loses the point of the catalog.
- This is the user's decision.

### Going online

- On the first start, the loader downloads its signed catalog and the .NET runtime from GitHub (`DISTRIBUTION.md`).
- After that, the bootstrap checks the catalog before loading mods, and the SDK runtime fetches `manifest.json` about 15 s into
  each start (`GAME-BUILDS.md`). The game process goes online each time.
- These aren't the game's servers, but the project's rule is offline only, so installing the loader on the laptop needs the
  user's OK.
- Starts after the first work offline from the cache.
- A loader built from source can be given an empty update URL (`tools\package_sdk.ps1 -UpdateUrl ''`). Whether the bootstrap's
  catalog check can be switched off as well is unknown. Building from source needs Rust and the .NET 8 SDK on the laptop.
- The SDK also has Steam party features (`Jibbers.Sdk.Multiplayer`, "Play together"). The port must not use them.

### Conflicts with the catalog's mods

- **Rumble** (`mods/cs/Rumble`):
  - It drives every pad (all XInput slots and every Rewired joystick) with the same levels, from the rider of
    `Follow.First()` and from every rider's one-shot sounds (a detour of `AudioManager`'s FMOD one-shot).
  - In a splitscreen game every pad would shake for whoever's camera comes first and for every landing, on top of this mod's
    per-player rumble (#20-#23).
  - The two can't run together. Options: the port declares `Conflicts => ["rumble"]`, or the two agree on a way to tell
    Rumble whose pad is whose.
- **ChairLift** (`mods/cs/ChairLift`):
  - "Your rider" is the first live `RagdollController`, which in splitscreen can be any player's.
  - It reads A and Y from any gamepad (`Gamepad.Read()` reads them all), so another player's A press seats that rider.
  - It pre-hooks `MjScene.FixedUpdate` (#4) and writes the whole MuJoCo state with `mj_setState` every step while riding,
    which crosses this mod's save and restore around the step (`PhysicsState`).
  - It also switches off the collisions of other riders near the chair.
  - Expect wrong-rider seating and physics fights. Declare a conflict, or make ChairLift ask which rider is whose.
  - This mod's own lift work (#14, #15) uses the game's lift seats, not ChairLift's.
- **Hank Mod Pack** (`mods/cs/HankModPack`):
  - Improved Spawn detours `RagdollSpawner.SelectedSpawnMethod` and the spawner's placement method, and moves the spawn point
    objects themselves. Joined riders share player 1's spawn point list (Session), so a move would shift everyone's respawns.
    It finds other players by their nameplates, which an offline game doesn't have, so it should stay idle, but check #11.
  - `RewiredMute` turns the gameplay maps of every joystick off and back on while its panel is open. That can undo
    `Controllers`' per-player map switching.
  - Its controller quick menu reads every XInput pad, so any player can open it.
  - Lower risk than Rumble and ChairLift; it needs a test.
- **Two hooks on one method:** the loader detours with `retour`. Whether a second detour on an already-detoured method
  works, and what happens to an Around hook and a pre-hook slot on the same method (#4 with ChairLift, #11 with Hank Mod
  Pack), isn't documented. It needs a test.

### Testing: SplitProbe is BepInEx-only

Every investigation and test of this mod went through SplitProbe (`probe/`):
- a BepInEx plugin that loads snippet DLLs from `BepInEx\probe\in` once a frame;
- 195 snippets, about 10,300 lines, all written against Il2CppInterop;
- `restart.ps1`, `run.ps1` and `nav.sh` built around them.

Under the loader:
- A local-only SDK mod could do the same: load DLLs from a folder with .NET 8's `AssemblyLoadContext` and run them from its
  frame hook. The snippets would then be rewritten against the SDK as each is needed, perhaps 20 to 30 of them for the port.
- The loader's developer build (Rust, without the `release` feature) answers JSON on `127.0.0.1:47820`. Its Inspector example
  gives class dumps and live object views, which cover some of what the dump snippets do.
- The build moves from `csc` and `refs.rsp` to `dotnet build` with the .NET 8 SDK.
- The loader's mods come with a `<Mod>.Tests` project that runs without the game, and a submission would too. Some of this
  mod's logic can be tested that way: screen layout, the powder window's groups, the lift seat shares, rumble holding.

### The fourth player

`Hooks.BeforeRewiredAwake` adds a fourth Rewired player before Rewired builds its players, at game start. The loader starts mods
8 to 45 s later. Unless Rewired can rebuild its players at runtime, which needs a probe, a port takes three players.

### Unknowns in the SDK

None of these can be settled by reading:
- the cost of several hundred detours called about 1,100 times a frame (#13);
- an IL2CPP exception inside an Around hook's `original()` or a detour's `Original` (#2, #15, #16, #20 and #28 were
  finalizers, so the mod's restore ran even then);
- calling `original()` more than once per call (#26);
- two detours on one method;
- whether the SDK's raw bindings cover build 27195833, MuJoCo's structs and Rewired.

### Game updates

On a build that isn't in its compatibility list, the loader loads no mods at all until the loader's maintainer validates the
build. After a game update, the port would be off until then. The BepInEx plugin warns and keeps running. On the other hand,
the SDK's symbols find renamed members by shape after an update, and the maintainer re-checks them.

### Review

A submission is read by the loader's maintainer before it is merged.
- This one would be about 8,000 lines: several hundred runtime detours, raw offsets, reflection-style lookups and MuJoCo
  memory writes.
- `sdk/AGENTS.md` asks for symbols instead of obfuscated names and offsets.
- Expect a long review, and changes asked for.

## What a port would gain

- **For players:**
  - one loader that many Jibbers players already have;
  - the in-game catalog with signed updates and settings in Options > Mods;
  - no BepInEx, so no first start of several minutes while BepInEx prepares the game's code, and no
    `UnityLogListening` fix.
- **Handlers Il2CppInterop can't patch:** typed detours pass the 1-8-byte struct parameters that Il2CppInterop gets wrong
  ("Dangers (session 4 additions)"). The unwrapped handlers (`OutfitChangeEvent`, `LoadReplayClipEvent`) could become
  per-rider.
- **IL2CPP delegates and buttons:** the SDK makes them itself (`Delegates.Native`, `Game.Ui.Button.Create`). SPLITSCREEN
  could have its own click action (#17).
- **Lookups by shape:** the SDK's symbol rules state how a member is found, which is what the mod's `Install` methods do by
  hand.

## Size and order of work

The mod is about 8,000 lines in 23 files. The knowledge carries over: which methods, why, and what crashes. Most of the code
doesn't, because it reaches the game through Il2CppInterop types and Harmony. Expect most lines that touch the game to change.
`Refs.cs` (809 lines), `Session.cs` (1,046) and `SharedFriction.cs` (895) change the most.

| Step | What | Sessions |
|---|---|---|
| 0. Spike | With the user's OK for the loader's downloads, and BepInEx turned off (`install.ps1 -Disable`): install the loader; build a throwaway SDK mod that wraps `EventSystem.Update` and `MjScene.FixedUpdate` with Around, makes ~300 detours on rider `Update` methods and times them, checks whether Rewired players can be added after start, and checks two detours on one method. Decide go or no-go here | 1 |
| 1. Tools | A local probe mod (snippet DLLs from a folder), the build with `dotnet`, `restart`/`nav` scripts for the new log path; a `.Tests` project for pure logic | 1-2 |
| 2. Skeleton | Mod class, settings, logging, frame tick, the SPLITSCREEN button with its own callback, session start and end, one joined rider with camera and split screen | 2-3 |
| 3. Input routing | `InputRouter` and `RiderStatics` on Around and detours; measure per-frame cost against the BepInEx build | 2 |
| 4. Physics | `PhysicsState`, the respawn guards (#2, #4, #5, #7), `SharedFriction`, `Subscriptions`, `SharedRefs` | 2-3 |
| 5. Everything else | Cloth, Gear, Drones, Hud, Menus, Prompts, Lifts, Lights, SharedProps, SharedSnow, SharedAudio, Rumbles, Controllers | 3-4 |
| 6. Play tests and submission | Two to four gamepads on the laptop; with Rumble, ChairLift and Hank Mod Pack installed; symbol rules instead of names; submit | 1-2 |

**Total: about 11 to 16 sessions**, plus the play-testing time the user gives. Step 0 is worth doing on its own only if a port
is wanted. Its answers decide whether steps 1 to 6 can deliver four players at a usable frame rate.
