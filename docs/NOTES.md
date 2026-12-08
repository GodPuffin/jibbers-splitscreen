# Development notes

Findings, test results and dangers from building the mod, one section per working session, newest at the end. They were written as the work went, so earlier sections can be superseded by later ones.

- Game names (types, obfuscated members such as `RagdollController.fek`) are from Jibbers build 27195833. The obfuscated names change with game updates.
- "This PC" is the development laptop; "the user" is the repository owner, who play-tests with gamepads.
- Screenshots cited as `evidence/...` and probe dumps cited as `probe/build/*-out.txt` are kept out of the repository (local only).
- The build originally used a checked-in `probe/build/refs.rsp`; it is now generated as `obj/refs.rsp` by `tools/env.ps1`.

# Session 2: splitscreen as a mod inside one game

Feasibility test, 2026-12-06. I stayed in singleplayer (Joyosa Park) throughout. I didn't touch networking, didn't open the Multiplayer menu, and added no Defender exclusions.

**The game updated before this session** to build **27195833** (GameAssembly.dll 145,917,440 bytes), still Unity 6000.3.12f1 IL2CPP. JibbersModLoader's `symbols.json` targets 27185920. Class names still match (RagdollSpawner, PlayerSpawner, FollowCam, ...), but the obfuscated member names are different in this build. So I used the repo's docs as a map and found the members again by reflection over the interop assemblies and by xref scans.

## Step 1: mod loader

**BepInEx 6.0.0-be.793 (IL2CPP, win-x64) works, after one config change.**
- Out of the box it crashed at startup with CLR fatal error 0x80131506, even with no plugins. Cause: Il2CppInterop's class-injection setup (`InjectorHelpers`) can't find `Class::Init` in this GameAssembly. The log says "Class::Init signatures have been exhausted, using a substitute!", and the substitute crashes. BepInEx's Unity log listener is what starts that setup.
- **Fix:** in `BepInEx\config\BepInEx.cfg`, set `[Logging] UnityLogListening = false`. After that BepInEx starts every time:
  - it generates the interop assemblies with Cpp2IL and Il2CppInterop 1.5.3, into `BepInEx\interop`, with no `Il2Cpp` namespace prefix;
  - it loads plugins (`evidence/s2-1-bepinex-main-menu.jpg`).
- **What works:**
  - Harmony patches on game methods;
  - calling game methods and reading or writing fields through the interop;
  - Il2CppInterop's runtime xref scanner.
- **What doesn't:** anything that injects a new IL2CPP class (`ClassInjector`, `AddComponent<MyOwnMonoBehaviour>`). It hits the same crash.

**UnityExplorer (yukieiji fork v4.13.6, BepInEx IL2CPP CoreCLR) doesn't work on this build.** It crashes in `AddComponent<UniversalBehaviour>`, because UniverseLib needs class injection. I moved it to `BepInEx\plugins-disabled`.

**MelonLoader: not tried**, for three reasons:
- BepInEx worked.
- The latest MelonLoader (0.7.3) has an open issue for newer Unity 6000.x builds (#1159, milestone 0.8.0). The issue for 6000.3.12 (#1170) was closed as a duplicate of it.
- MelonLoader uses the same Il2CppInterop, so the class-injection limit would most likely be the same.

**Probe tooling (in this folder).** UnityExplorer was out, so I wrote a small BepInEx plugin, SplitProbe, that loads C# snippets into the running game:
- `probe/src/SplitProbe.cs`
  - Ticks once per frame, from Harmony postfixes on `EventSystem.Update` and `MjScene.LateUpdate` (the same hooks JibbersModLoader's hot-load pump uses).
  - Every 0.25 s it loads any DLL dropped into `BepInEx\probe\in`, runs its `Script.Run`, and writes the output to `BepInEx\probe\out`.
  - Snippets can register their own per-frame callbacks.
- `probe/build/build.ps1` builds the plugin, or one snippet, with csc and `refs.rsp`. `probe/build/run.ps1 <snippet>` builds a snippet, drops it in and prints its output.
- `probe/snippets/*.cs` are the tests below. `probe/build/*-out.txt` holds the object dumps and xref call graphs.

## Step 2: a second simulated rider

**It works.** A second rider falls, collides with the terrain, ragdolls and gets back up.

How the game spawns a rider:
- `PlayerSpawner.skiPrefab` is the rider prefab (`SkiCharacter`). The game instantiates it under `Bodies`.
- On its root are RagdollController, RagdollPoser, RagdollSpawner, GearSpawner, Grabber and others.
- It has 40 MjBodies and 5 free joints: body, 2 skis, 2 poles.

How MuJoCo picks up bodies:
- `Mujoco.MjScene` is the game's customised MuJoCo 3.3.6. That assembly isn't obfuscated.
- It only simulates bodies that existed when the scene was compiled.
- `MjScene.AddSubtree` exists, but only the object placer calls it.

What I did (`spawn.cs`, `lift.cs`, `move.cs`):
1. `Object.Instantiate(PlayerSpawner.skiPrefab, PlayerSpawner.transform)`.
2. Set `MjScene.SceneRecreationAtLateUpdateRequested = true`. MuJoCo recompiles the scene in its next LateUpdate, and `FullBuildCount` goes up. The rebuild took 146–387 ms, which shows as one hitch.
3. After the rebuild the new rider is a full MuJoCo ragdoll. With two riders the scene had 99 bodies and nq 220.
4. To prove it's simulated, I lifted the new rider about 3 m and gave it upward speed. I did this by writing its free joints' `qpos`/`qvel` directly (Unity (x, y, z) is MuJoCo (x, z, y)).
5. It fell, hit the snow, crumpled, and got back up on its own: the RagdollController's balance runs on it like on rider 1.
   - `evidence/s2-2-two-riders-standing.jpg`
   - `evidence/s2-2a-rider2-dropped-midair.jpg`
   - `evidence/s2-2b-rider2-impact.jpg`
   - `evidence/s2-2c-rider2-recovered.jpg`
6. Riders can collide with each other: every rider body has contype 0x1E and conaffinity 0x3F.

What I found along the way:
- **A rebuild teleports the riders already in the world.** Rider 1 jumped from (67.7, -162.7, 179.4) to (0.2, -153.2, 0.8). That's the same spot where newly instantiated riders appear (near the `Bodies` origin).
- **Moving a rider after the rebuild:** `RagdollSpawner.fte(...)` and `MjScene.SyncUnityToMjState()` did nothing. Writing `qpos` works. Moving the new rider's root transform *before* the rebuild also works.
- **Riders must not overlap when the scene is built.** My first four-rider attempt (`quad.cs`) left two new riders on the same spot. MuJoCo generated 1558 contacts and ran out of its arena of about 42 MB (`MUJOCO_LOG.TXT`: "mj_stackAlloc: out of memory"), and the game closed. Placing each new rider somewhere free before the rebuild fixed it (`multi.cs`).
- **No gear.** Spawned riders show the base body with no clothes; skis show on some and not on others. GearSpawner probably needs a profile. I didn't look into it.

## Step 3: second camera

**It works.** Each camera follows its own rider.
- Clone `Essentials/WorldCamera`. It carries Camera, FollowCam, the URP camera data and an FMOD StudioListener.
- Point the clone's `FollowCam.target` at the rider's `QuickRigCharacter_Hips`, and its `targetRagdoll` at the rider.
- Set the viewport rects to (0, 0, 0.5, 1) and (0.5, 0, 0.5, 1).

Code and evidence: `splitcam.cs`, `evidence/s2-3a-splitscreen-two-cameras.jpg`, `evidence/s2-3b-splitscreen-riders-apart.jpg`.

Results:
- **fps** (2880×1800 window, RTX 4060 Laptop): 44.6 with 2 riders and 1 view, 46.8 with 2 riders and 2 views. The second view cost nothing measurable.
- **Global UI:** the HUD, phone, pause menu and prompts are drawn once for the whole screen.
- **Audio:** the clone brings a second FMOD listener, so two are active.

## Step 4: can a second controller drive that rider?

**Yes, by giving each rider an input snapshot built from one Rewired player.** I verified this with the keyboard; no gamepad was connected.

How the game reads rider input:
- Every gameplay read goes through one static helper class (obfuscated name `bxo`):
  - `bxo.sai(action)` calls `Player.GetAxis`;
  - `bxo.sag` calls `GetButton`;
  - `bxo.sah` calls `GetButtonDown`.
- Each helper loops over a cached `Player[]` (`bxo.bjkd` = Rewired Player0, Player1, Player2) and **combines all of them**. Today any controller drives the one rider.
- Once per frame per rider, `RagdollController.fdy()` calls `jn.fhg(0.01, 0.01, false)`. That builds an input snapshot of type `jn` (sticks, grabs, tucks, buttons) from those helpers.
- When `RagdollController.InputOverride` (a `jn`) is set, the rider uses it instead.

Rewired setup:
- Map categories are Default, UI, Ragdoll, Replay and SpawnSelector. `qa` (on `CoreSystems/Rewired Manager`) switches categories per context.
- Player0 owns keyboard and mouse. Player1 and Player2 have no devices.
- Config: `autoAssignJoysticks=True`, `maxJoysticksPerPlayer=1`, `distributeJoysticksEvenly=True`, primary input source RawInput, `useXInput=True`. So pads should be dealt one per player, Player0 first. Untested, because no pad was connected.
- Player0's Ragdoll keys: WASD left stick, arrows right stick, Q/E or Shift grabs, Ctrl/Space tucks, R Start, F/L stick press, number keys Action0–9.

The test (`route.cs`). Every frame, for each rider:
1. Temporarily set `bxo.bjkd` to one player only.
2. Call the game's own `jn.fhg`.
3. Put the full list back.
4. Assign the snapshot to that rider's `InputOverride`.

Rider 2 got Player0 and rider 1 got Player1. Keys moved only rider 2; rider 1 stood idle. Evidence: `evidence/s2-4a-routing-before-keys.jpg`, `evidence/s2-4b-keyboard-drives-only-rider2.jpg`.

**Not covered by `InputOverride`.** These read `bxo` directly, so they still combine all players:
- `RagdollController.Update` and `RagdollSpawner.Update` (respawn and reset buttons);
- `FollowCam.gio` (camera orbit);
- the `kb` and `in` Updates (skis, poles, grab);
- Spectator, ObjectPlacer, Console, and the menus and UI.

A full mod narrows `bxo.bjkd` around each of those per rider too, with the same trick (Harmony prefix and postfix). Until then, pressing respawn would most likely respawn every rider at the same spot and cause the overlap crash above. I didn't press it.

**Only 3 Rewired gameplay players are defined.** A 4th player needs one of two things:
- a 4th player added to the Rewired userData before Rewired starts;
- the mod reading that pad directly (`ReInput.controllers`) and building its snapshot itself.

## Extra: four riders, four views

What `multi.cs` and `perf.cs` set up:
- 3 extra riders, placed 2.5 m apart beside rider 1 before the rebuild;
- one FollowCam per rider, in quadrants;
- input routing: rider 1 from Player0, rider 2 from Player1, rider 3 from Player2, rider 4 from no one.

Results:
- **It worked.** All four riders are simulated in four views, and the rebuild took 292 ms (`evidence/s2-5-four-riders-quad.jpg`). Rider 1 is lying down top-left: the rebuild teleported it back to that spawn spot and it fell.
- **Input:** while W was held for 2.5 s, only rider 1's routed stick read (0, 1). Riders 2–4 stayed at (0, 0).
- **fps:**

  | Riders | Views | fps |
  |---|---|---|
  | 1 | 1 | 74.2 |
  | 4 | 1 | 41.0 |
  | 4 | 4 | 32.8 (26.4 in the first seconds after the rebuild) |

  Most of the cost is the extra ragdolls (MuJoCo runs on the CPU, 179 bodies with 4 riders), not the extra cameras.

## Changes on this PC (session 2)

- **Game folder** (`C:\Program Files (x86)\Steam\steamapps\common\Jibbers`). I added BepInEx 6.0.0-be.793:
  - `winhttp.dll`, `doorstop_config.ini`, `.doorstop_version`, `changelog.txt`, `dotnet\`;
  - `BepInEx\`, which contains:
    - config, core, interop, cache and logs;
    - `plugins\SplitProbe\`;
    - `plugins-disabled\sinai-dev-UnityExplorer\`;
    - `probe\{in,out,loaded}`.
- **Game files:** no original game file was modified.
- **`MUJOCO_LOG.TXT`** in the game folder was written by the game when the overlap test crashed.
- **`BepInEx.cfg`:** `UnityLogListening = false`, which is required. The disk log level is back to the default.
- **Downloads:** BepInEx came from builds.bepinex.dev and UnityExplorer from its GitHub releases. Both went into the session scratchpad, not Downloads.
- **Game config:** I didn't edit the game's own config.
- **Network and security:** no networking or multiplayer, and no Defender changes.

**To turn the mod loader off** (do this before playing online): delete or rename `winhttp.dll` in the game folder. Without it BepInEx doesn't load at all.

**To remove everything:** also delete `BepInEx\`, `dotnet\`, `doorstop_config.ini`, `.doorstop_version`, `changelog.txt` and `MUJOCO_LOG.TXT`.

## Verdict: feasible with caveats

Everything a splitscreen mod needs worked in a live singleplayer game:
- extra riders fully simulated by MuJoCo;
- one camera per rider in its own part of the screen;
- per-rider input built by the game's own snapshot code.

None of it touches networking or accounts.

The caveats:
1. **No custom classes.** The mod can only use Harmony patches and calls into existing game types: no custom MonoBehaviours, no UnityExplorer. Everything tested worked within that limit.
2. **Names change with every game update.** The mod should find members by signature and xrefs at startup, for example "the static `Player[]` read by the method that calls `Player.GetAxis`". The alternative is regenerating a name map after each update.
3. **Performance.** 4 riders run at about 33 fps on this laptop at 2880×1800, down from 74. 2 players are fine. 4 players need lower resolution or quality, or cheaper physics.
4. **Spawning rebuilds the physics scene.** Each rebuild is a 150–390 ms hitch and teleports the existing riders. The mod has to:
   - save and restore every rider's `qpos`/`qvel` around a rebuild;
   - never build with overlapping riders;
   - make respawn per rider.
5. **Some input still combines all players.** Respawn, camera and ski/pole code read every player, so they need per-rider narrowing. A 4th player needs custom Rewired setup. Real gamepads are untested.
6. **The UI is single-player:** HUD, phone, pause menu, spawn selector, gear and profile.
7. **The MuJoCo arena (about 42 MB) overflowed** when riders were stacked inside each other. A four-rider pile-up in normal play might also hit it. Check whether the model's memory size can be raised.

## What the full mod would take

1. **Loader.** BepInEx 6 be.793 IL2CPP with `UnityLogListening = false`, and one Harmony-only plugin, with a simple way to switch it off for online play.
2. **Name resolution.** Find `bxo`, `bjkd`, `jn.fhg`, `InputOverride`, FollowCam's target fields and so on by signature and xrefs, so game updates don't break the mod.
3. **Joining.** In singleplayer, "press Start on a pad to join":
   - spawn a rider from `skiPrefab` at a free spot;
   - rebuild once, saving and restoring all riders;
   - dress the new rider (GearSpawner with a profile, or a copy of player 1's gear).
4. **Per-player input.**
   - Assign each pad to a Rewired player, and add a 4th player.
   - Route snapshots through `InputOverride`.
   - Wrap every direct `bxo` reader that belongs to a rider (RagdollController, RagdollSpawner, `kb` and `in` Updates, FollowCam) so it sees only its own player.
5. **Cameras.**
   - One WorldCamera clone per player.
   - Split vertically for 2 players, quadrants for 3–4.
   - One active FMOD listener.
   - Each player's camera input.
6. **Respawn and other modes.** Respawn per player with separate spawn points. Keep replays, spectator and the object placer player-1-only.
7. **UI.** Per-viewport HUD and name tags, or hide them. Pause from any pad. The phone and menus stay player 1's.
8. **Performance.** Render-scale and quality options for splitscreen, and a profile of MuJoCo cost per rider.
9. **Gamepads.** Test with real pads (XInput and others).

The riskiest unknowns are steps 4 and 6: finding every direct input read, and making respawn and checkpoints per player. Step 8 is the other one: is 4-player physics fast enough on typical PCs?

# Session 3: 2-player splitscreen prototype

**Status: working prototype.** Join, play, respawn, leave and rejoin all run without errors in a singleplayer map. Player 2 wears player 1's full outfit, including the cloth jacket, vest and trousers. Only tested with one keyboard (F8 swap); no gamepad was connected. Everything stays in singleplayer: no networking code is called, and nothing touches accounts or Defender.

## How to use it

- **Build and install:** `mod\build.ps1`. It compiles `mod\src\*.cs` with Visual Studio 2022's `csc` against the game's interop assemblies and copies `JibbersSplitscreen.dll` to `BepInEx\plugins\JibbersSplitscreen\`. The game must be closed, because the DLL is locked while it runs.
- **In a singleplayer map:**
  - **F9** adds player 2 beside player 1, with their own half of the screen and their own camera.
  - **F9** again removes player 2. You can rejoin as often as you like.
- **Controllers.** Player 1 keeps the keyboard and mouse. With one gamepad, the gamepad goes to player 2. With two, the first goes to player 1 and the second to player 2.
- **F8** (testing aid) swaps which controls drive which rider, so one keyboard can drive player 2.
- **Respawn:** hold **R** (or the pad's respawn button). It respawns only the rider whose controls are holding it.
- **Config** in `BepInEx\config\jibbers.splitscreen.cfg`:

  | Setting | Default | Effect |
  |---|---|---|
  | `JoinKey` | F9 | Adds or removes player 2 |
  | `SwapKey` | F8 | Swaps the controls (testing aid) |
  | `KeyboardPlayer` | 1 | Which player keeps keyboard and mouse |
  | `TopBottom` | false | Splits top/bottom instead of left/right |
  | `SpawnSpacing` | 2.5 | Metres to the side where player 2 appears |
  | `TraceJoin` | false | Logs player 1's position frame by frame during a join or leave |

- **Restart the game offline** with `probe\build\restart.ps1`. It launches windowed at 1600×900 through the Steam app id.

## How it works

The rest of this section is for whoever picks up the code. Obfuscated names are from build 27195833.

### Joining

`Session.Join` and `FinishJoin` run these steps in order:

1. **Save the physics world.** Every MuJoCo joint's `qpos`/`qvel` is saved, keyed by its component (`PhysicsState`). A scene rebuild hands out new addresses, and the saved state goes back afterwards. A joint is read or written only where `m->jnt_qposadr`/`jnt_dofadr` agree with the component; joints not yet in the model keep `QposAddress -1`.
2. **Prepare per-player statics** (`RiderStatics.Prepare`):
   - clear the statics on rider types that point at player 1's rider;
   - record the Int32 statics;
   - snapshot the game's service registry.
3. **Instantiate** the ski or snowboard prefab next to player 1 (named `…(P2)`).
4. **Add the parts the game adds to the local rider at runtime.** These are not on the prefab: `Grabber` (grabbing, hand anchors), `in` (pole and ski welds) and `kb` (knockout camera). Player 2 gets fresh copies, which register as player 2's singletons.
5. **Share player 1's spawn points** with player 2's `RagdollSpawner` (`ShareSpawnPoints`). Player 1's list came from the map-load event before player 2 existed.
6. **`RiderStatics.Finish`:**
   - record player 2's values;
   - put player 1's back;
   - note counters that player 2's parts moved;
   - take the registry entries player 2 claimed.
7. **Rebuild the MuJoCo scene.** A rebuild is either full or "fast" (`TryFastRebuild`, which doesn't raise `FullBuildCount`). It is detected by the build count, the `Data` pointer and `LastRebuildMs` together. Then restore the saved joints.
8. **Clone player 1's `WorldCamera`.** Retarget the clone to player 2 and repoint player 2's references into player 1's objects (`Refs.Remap`). Mute the clone's audio listener and split the viewports.
9. **Dress player 2:**
   - give them a copy of player 1's body data (`BaseRagdollController.evw(ee, false)`: hair, face, skin);
   - apply player 1's outfit (`GearSpawner.Apply`).
10. **Find player 2's physics objects outside the rider** (`GrabAnchor_L/R` mocap bodies at the scene root), so they leave with player 2.
11. **Give player 2 a cloth simulation** (`Cloth.Join`). This is how player 2 gets the jacket, trousers and vest:
    - *Why it's needed:* those garments aren't part of the rider. One scene-wide GPU cloth simulation, `ClothManager` at `Systems/Cloth`, builds them around the local rider and draws them with its own `MeshFilter`/`MeshRenderer` (a 20102-vertex mesh, 3 `Cloth` materials). It also hides the skin they cover (`ix.Hide`). It serves one rider.
    - *Copying it:* player 1's `ClothManager` is copied under an inactive holder, so the copy's `Awake` doesn't run before it's set up. Its `bodyContainer` is pointed at player 2's rider; the game's setup (`Start` → `dpo`) binds to the first rider under `bodyContainer`, which is normally `Bodies` and holds both riders. The copy is then moved next to the original, under `Systems`.
    - *Running as player 2:* the copy joins player 2's objects in `RiderStatics`. `ClothManager.wmy` (the static "the cloth simulation" slot) becomes per player. Both `ClothManager`s join the input router, so their `Start`, updates, `OnDestroy` and event handlers run as their own rider.
    - *Dressing it:* once the copy has bound to player 2 (`Cloth.Frame`), player 1's outfit goes on it, as player 2: `ClothManager.doh(outfit, false)`, with the outfit read from player 1's `ClothManager`.

### While both play

- **Input routing** (`InputRouter`). Every gameplay input read goes through one static helper (`bxo`) that merges a cached Rewired `Player[]`. While a method of one rider's components or camera runs, that array is narrowed to the rider's own Rewired player. The method's `Update`, `FixedUpdate`, `LateUpdate` and physics-step callbacks are all wrapped.
- **Per-player globals** (`RiderStatics`). The same switch swaps the game's global state to the running rider's set:
  - **singletons:** `Grabber.xvi`, `in.xsr`, `kb.yya`, and `Manager.bbbt` (the static "the rider" slot);
  - **service registry entries:** the game's `Dictionary<Type, MonoBehaviour>` (`pp.basq`, read by `pp.ibi<T>()`). Player 2's `RagdollController`, `FollowCam` and `Phone` register there and would replace player 1's. The registry is found by its type, not its name.
- **Event bus gating.** `ResetEvent` and `RagdollResetFinishedEvent` reach every rider's handlers; each rider's handlers only act on their own rider's events. IL2CPP folds identical handlers, so a logged event name can be its twin's. The two cloth simulations are gated the same way, so one rider's respawn resets only that rider's clothes (`ClothManager.dqj` → `dnc`).
- **Respawn.** Player 1's hold-to-respawn is the game's own, in `Manager.Update`. For player 2, the mod reads the same hold and calls `Manager.irx()` as player 2, which respawns the rider in `Manager.bbbt`.
- **Step guard.** A rider's spawn or respawn resets all of `mjData` and then poses only that rider. Each rider is saved before every physics step and put back if the step wiped it (the log line "the other rider's respawn reset player 1's physics").
- **The game's own rebuilds.** For example, when objects are placed, player 2 is restored to where it was.
- **Cameras.** Each camera is kept on its own rider, and player 1's stays `MainCamera`. `KeepRidersApart` moves player 2 aside if the riders end up inside each other.

### Leaving

1. **Remove player 2's cloth simulation** (`Cloth.Leave`), while input routing is still on, so its `OnDestroy` runs as player 2. Two things protect player 1's clothes:
   - *The shared mesh:* player 2's copy uses the same garment mesh as player 1's, so its `MeshFilter` lets go of that mesh first.
   - *The shared cache:* the garment meshes and GPU buffers sit in a static cache keyed by outfit (`gj`, `Dictionary<string, gj> gj.xal`), shared by every cloth simulation wearing that outfit. `ClothManager.OnDestroy` empties the whole cache (`gj.dyj`), and `dov` drops the outfit's entry (`gj.dyi(key)`). That is fine for the game, whose one simulation only goes with the map. While player 2's copy is destroyed, the mod makes the cache's static clean-up methods (the static void ones taking nothing or a key; 9 in this build) do nothing. Player 2's own GPU buffers are still released.
2. Remove player 2's physics-step handlers. The game never unsubscribes a destroyed rider's skis, poles and parts (`Subscriptions`).
3. Deactivate player 2 and their extra objects, and rebuild without them.
4. Destroy them with player 2's globals in place, so parts unregister from player 2's singletons.
5. Put back:
   - player 1's registry entries;
   - the part-id counter `RagdollPart.ymm` (19 per rider, bumped by player 2's parts).

## Test results (latest build, keyboard only)

No errors or warnings in the log for the whole run:

- **Join.** Full rebuild of about 170 ms; 78 world joints keep their place; player 2 appears beside player 1 with their own camera.
- **Player 2 respawn** (F8, hold R). Player 2 moves to a spawn point and player 1 is restored after the wipe.
- **Player 1 respawn** (hold R). Player 2 is unaffected.
- **Leave** (F9). Rebuild of about 120 ms; the counter is reset and nothing is left behind.
- **Rejoin, respawn after the rejoin, a second leave.** All clean; repeated several times.
- **Both riders respawning in the same frame** (probe `bothrespawn`, `overlap`). No crash. They went to different spawn points (see limitations), so an exact overlap at one spawn point wasn't reproduced.
- **Clothes** (Joyosa Park, three joins and leaves in one run, no probes until the end):
  - player 2 joins in the jacket, vest and trousers, every time;
  - each rider keeps the clothes through their own and the other's respawns;
  - player 1 keeps them after every leave;
  - afterwards (probe `cloth1state`), one `ClothManager` was left, player 1's: its 20102-vertex mesh, renderer, 3 materials and outfit were intact, it hid 16 parts, and `ClothManager.wmy` pointed at it again.

## Bugs fixed this session

- **Player 1 thrown to (0,0,0) on join.** Player 2's parts wrote through player 1's singletons. Fixed with per-player singletons and the step guard.
- **Player 2 couldn't grab or hold poles, and had no knockout camera.** The runtime-added parts were missing.
- **Player 2's respawn did nothing.** Player 2 had no spawn points, and the respawn is `Manager.irx()`, not a reset handler.
- **Leave threw every frame** (`MjMocapBody.OnSyncState` on a destroyed `GrabAnchor`). Player 2's scene-root anchors stayed in the simulation.
- **Rejoin failed after a leave.**
  - *Symptoms:* `RagdollSpawner.fsx` NRE in player 2's `Start`, then `IndexOutOfRange` in `RagdollSpawner.fsq` and player 1 at the origin. After any leave, `DynamicLight.Update` also threw every frame.
  - *Cause:* the service registry (above). Player 2's `FollowCam` and `RagdollController` replaced player 1's there and were dead after the leave, so the next player 2's spawner got a dead camera in `Start`.
  - *How it was found:* diffing all rider-type statics before the join and after a leave (`probe/snippets/staticsnap.cs`), then `xref5` and `ppstate`.
  - *Earlier wrong theories, for the record:* "the MainCamera tag moved" and "the part-id counter". Neither was the cause; the counter is reset anyway.
- **Player 2's bare default body.** Player 2 had no body data; it now gets a copy of player 1's.
- **Player 2 had no jacket or trousers.**
  - *Cause:* those garments come from the scene-wide cloth simulation, which served only player 1.
  - *Fix:* player 2 gets a copy of it (Joining, step 11).
  - *How it was found:*
    - `clothdiff` showed player 1's suit wasn't on the rider's renderers;
    - `clothfind` found the extra `MeshRenderer` at `Systems/Cloth`;
    - `clothmgr` and `xref7` showed how the simulation binds to a rider and dresses it.
  - *Earlier wrong lead, for the record:* `BodyMain`, `ix` and `GearSpawner.xff` (the old limitation entry). `ix` only hides the skin under the clothes.
- **Player 2 leaving took player 1's jacket and trousers with it.**
  - *Cause:* the shared garment cache (Leaving, step 1). Player 2's copy emptied it on `OnDestroy`, which destroyed player 1's garment mesh. Putting player 1's outfit back on (`doh`) didn't rebuild the mesh.
  - *A fix that didn't work:* giving player 2 its own copy of the mesh. The copy's setup took the shared cache mesh again.

## Known limitations

- **Player 2 always wears player 1's outfit**, taken at join.
  - *Outfit changes mid-session, untested:* if player 1 changes outfit while player 2 is in, the rider's gear follows (`Gear.OnApply`). Player 2's cloth simulation should also hear the game's `OutfitChangeEvent` (`ClothManager.dqn` → `doh`), but this wasn't tried.
- **Two GPU cloth simulations run while player 2 is in.** The frame rate wasn't measured.
- **Player 2's respawn point is fixed.** Player 2 always respawns at the spawn point shared at join. Player 1 respawns at the game's choice, which moves along the run.
- **Single-player UI.** Pause, menus, the phone, the spawn menu and the HUD stay player 1's. Player 2 has no respawn UI, only the hold.
- **`Camera.main` is always player 1's camera**, so anything that uses it (some effects) follows player 1.
- **Gamepads untested.** No real gamepad was connected during this session.
- **`KeepRidersApart` never triggered.** Riders never ended up inside each other in testing.
- **Names are hard-coded** for build 27195833 in a few places: `Manager.irx`, `BaseRagdollController.evw`, `bxo`, and `ClothManager.doh`. `doh` falls back to the one `void (outfit, bool)` method. The mod logs a warning and degrades if one is missing. The service registry, singletons, counters, the cloth simulation's rider and outfit fields, and the garment cache are found by type.
- **The cloth copy relies on `bodyContainer`.** The game's cloth setup binds to the first rider under `ClothManager.bodyContainer`, a serialized field. If an update binds differently, the mod warns that player 2's cloth simulation "took … instead of player 2" and leaves it undressed.

## Changes on this PC (session 3)

- **Added** `BepInEx\plugins\JibbersSplitscreen\JibbersSplitscreen.dll` and `BepInEx\config\jibbers.splitscreen.cfg`.
- **Unchanged since session 2:**
  - `BepInEx\plugins\SplitProbe\`, the test harness that runs `probe/snippets/*.cs` dropped into `BepInEx\probe\in`;
  - the BepInEx install.
- **Not touched:** the game's own files and config, networking, accounts and Defender.
- **Crashes:** the game crashed five times during investigation, all from probes, none from the mod (see dangers below). Restarting it was enough each time.
- **Probe snippets added for the clothes** (in `probe/snippets`):
  - `clothdiff`, `clothfind`, `clothmgr`: what each rider wears and where the cloth simulation is;
  - `xref7`: what a method calls; it takes `Type.method`, and writes `probe/build/xref7-out.txt`;
  - `cloth2`, `cloth2check`: building and dressing player 2's copy by hand;
  - `cloth1state`: the state of every cloth simulation;
  - `set`: sets `Api.Store` flags for the next snippet.

**To remove the mod:** delete `BepInEx\plugins\JibbersSplitscreen\` (and the cfg). To remove the probe harness as well, delete `BepInEx\plugins\SplitProbe\` and `BepInEx\probe\`. To turn all mods off, rename `winhttp.dll`, as in session 2.

## Dangers (crashed the game or corrupted the session)

- **Blanket Harmony patches on `RagdollController` methods.** `feg` has `SkiScan&` by-ref parameters, and the native-to-managed trampoline throws NREs.
- **`XrefScanner`** on:
  - `RagdollController.fed`;
  - `XrefScanner.UsedBy` together with scanning `GearSpawner.Apply`/`Awake`;
  - `ClothManager.dng`.
- **Destroying a second `ClothManager` without the cache guard.** It empties the shared garment cache (`gj.dyj`), and player 1's jacket and trousers vanish until the map is reloaded.
- **Reading a `Nullable<bool>` interop field** (`hw.xie`) throws an NRE and aborts the probe, though the game survives.
- **Reading every static field of every game type.** This was the first version of `staticsnap`; the runtime crashed with an access violation. Limit it to the rider types.
- **Building an interop value-type event** with a reference field in managed code (`new OutfitChangeEvent()`) and passing it to the game's handler.
- **Stale probes.** A probe queued while the game isn't running runs at the next startup, before the mod's patches, and double-patches methods ("input routing stack wasn't empty" every frame). Check that `BepInEx\probe\in` is empty before starting the game.
- **Window focus.** After a PowerShell command, the terminal has focus and the game pauses its input. Run `probe\build\focus.ps1` before sending keys.

# Session 4: SPLITSCREEN as its own mode, up to four players

**Status: working, keyboard-tested only.** SPLITSCREEN is a third choice in the PLAY menu. Up to four players join and leave during a game, each with their own camera, part of the screen, HUD, outfit, spawn point and spawn drone. SINGLEPLAYER, MULTIPLAYER and TUTORIAL play exactly as without the mod. No gamepad was connected, so every joined player was driven with the keyboard through the F8 testing aid. Everything stays in singleplayer: no networking code is called, and nothing touches accounts or Defender.

## How to use it

- **Start:** PLAY > **SPLITSCREEN**, then pick a map. It's a singleplayer game; the mod only runs in a game started this way.
- **Join:** press any button on a free gamepad. The hint "Press any button on a gamepad to join" shows where there's room. **F9** adds a test player without a gamepad.
- **Pick an outfit:** a joining player's menu opens in their part of the screen with the saved outfits. They open it again with **Back/View**, or **Backspace** when the keyboard drives them. It also has **Leave game**.
- **Leave:** **Leave game** in the player's menu, or **F10**, which removes the last player who joined.
- **Spawn drone:** D-pad up (**Alt+Up** on the keyboard). Fly over the map and put the crosshair on a marker; its name shows. Select Spawn (**0**) respawns that player there. D-pad up again leaves.
- **Respawn:** hold Start (**R**). It respawns only that player.
- **F8** (testing aid) moves the keyboard to the next player, so one keyboard can drive everyone in turn.
- **Layouts:** two players side by side, or top and bottom with `TopBottom`. Three or four players get quarters; with three, the empty quarter is a dark panel with the join hint.
- **Config** in `BepInEx\config\jibbers.splitscreen.cfg`:

  | Setting | Default | Effect |
  |---|---|---|
  | `MaxPlayers` | 4 | Players a splitscreen game takes (2–4) |
  | `JoinKey` | F9 | Adds a test player without a gamepad |
  | `LeaveKey` | F10 | Removes the last player who joined |
  | `SwapKey` | F8 | Moves the keyboard to the next player (testing aid) |
  | `TopBottom` | false | Two players split top and bottom instead of left and right |
  | `HudScale` | 1 | Size of each player's speed and spawn display (0.5–2) |
  | `SpawnSpacing` | 2.5 | Metres between joining players, and how far apart overlapping riders are pushed |
  | `TraceJoin` | false | Logs player 1's position frame by frame during a join or leave |

- **Testing window:** the game starts at 2880×1800, and the taskbar covers the bottom HUD. After `probe\build\restart.ps1`, run `probe\build\run.ps1 res` for a 1920×1200 window.

## What was added (by file)

- `Mode.cs`: the SPLITSCREEN button, a copy of SINGLEPLAYER's that shares its click action. The PLAY menu is laid out again afterwards (`VerticalList.lna`), or the copy overlaps SINGLEPLAYER.
- `Controllers.cs`: which gamepad belongs to which player, and which of each player's input maps are on. Rewired has three players; `Hooks.BeforeRewiredAwake` adds a fourth.
- `Menus.cs`: each joined player's menu (outfits and leaving).
- `Hud.cs`: each player's small speed and spawn display, the P1–P4 tags, the join hint and the empty-quarter panel. The game's own HUD is hidden during the session.
- `Gear.cs`, `Cloth.cs`: each player's own outfit, on the rider (`GearSpawner.Apply`) and on their cloth simulation (`ClothManager.doh`).
- `Drones.cs`: each player's spawn drone, markers, crosshair, hover check and controls panel.
- `SharedRefs.cs`: repairs references a scene-wide object keeps to a rider that left.

## Bugs fixed this session

- **Crash at session start** (`GearSpawner.Apply` → access violation → CLR fail-fast).
  - *Cause:* an Il2CppInterop bug. When a Harmony-patched method takes a non-blittable value type of 1, 2, 4 or 8 bytes, x64 passes it in a register. The trampoline treats it as a pointer.
  - *Fix:* `Refs.HasUnpatchableParameter` finds such parameters (with `il2cpp_class_value_size`), and the input router doesn't wrap those methods. They run for every rider's event:
    - `OutfitChangeEvent`: `GearSpawner.edd`, `CustomizablePiece.dyx`, `ClothManager.dqn`;
    - `PlayerSpawnEvent`: `FollowCam.gki`, `ClothManager.dqd`;
    - `LoadReplayClipEvent`: `RagdollController.ffk`, `BaseRagdollController.ewh`;
    - `CharacterChangeEvent`: `BaseRagdollController.ewg`;
    - `ReplayCharacterLookEvent`: `BaseRagdollController.ewi`;
    - `DetachSkiDebugEvent` (2 bytes): `SegmentSki.elf`;
    - `SessionMarkerSetEvent`: `Manager.isj`.
  - *Outfits:* because the outfit handlers hear every rider, `Gear.BeforeApply` and `Cloth.KeepOutfit` put a joined player's own outfit back whenever another rider's outfit event reaches them.
- **Crash on join** (`set_yrm`, access violation).
  - *Cause:* `RagdollSpawner.yrm`–`yrr` and `Drone.zki`–`zkm` are C# `const`s (field flags 0x8051). Il2CppInterop still exposes them as settable properties, and writing one crashes in `il2cpp_field_static_set_value`.
  - *Fix:* `Refs.IsWritableStatic` (static, not literal or init-only, with a real offset) filters every per-player static. `Drone.zkq`, the current drone, is the only writable one there.
- **A player's drone could pick a spawn point only if their view was at the centre of the screen.**
  - *Cause:* the hover check, `RagdollSpawner.ftn` (called from `LateUpdate`, returns the marker Select Spawn takes), looks for the marker nearest the screen's centre. Each player's markers are drawn around the centre of their own view.
  - *How it was found:* probe `hovertest` put a marker at the view's centre, then at the screen's, and called `ftn`. It returned a spawn point only at the screen's centre.
  - *Fix:* `Drones.InstallHover` patches `ftn`. While it runs, the player's marker container moves so their view's centre is on the screen's centre; drawing is unaffected. Found by signature (no parameters, returns `SpawnPointData`); the name is a fallback.
  - *Wrong lead, for the record:* the sphere cast in `RagdollSpawner.Update`. Its "source" in the xref scan, `BouruesWkgmkz….XRdHats…`, is a Rewired timer lambda, not a camera.
- **Player 1 saw frozen markers in their drone.**
  - *Cause:* a joined rider's spawner makes 58 markers on player 1's canvas when it wakes up, before it gets its own canvas. Nothing moves them afterwards.
  - *Fix:* `Drones.HideUnlisted` hides markers player 1's spawner doesn't list, at each join and whenever player 1 opens their drone.
- **The drone's controls panel was always at the right of the whole screen.** It now goes in the part of the screen of whoever last opened their drone (`Drones.PlaceControls`).
- **`NullReferenceException` in MuJoCo's step after a player left** (`CustomContactFriction.hbd` → `RagdollController.Knockout` → `MjBody.position`).
  - *Cause:* the scene-wide `CustomContactFriction` (`Systems/Custom Physics`) keeps the rider that spawned last (`zzh`) and every spawned rider's skis (`zzg`). Both kept the destroyed rider.
  - *Fix:* after a rider is destroyed, `SharedRefs.Repair` points `zzh` back at player 1's rider and drops destroyed skis.
- **The join hint overlapped player 2's tag, and the empty quarter showed stale pixels with three players.** The hint now goes in the empty quarter, or in a strip at the top; the empty quarter is a dark panel.
- **Esc on a joined player's menu also opened player 1's pause menu** (keyboard testing aid only). The game's pause menu hears Esc whoever the keyboard drives. Backspace now opens and closes the menu too.

## Test results (keyboard only, Joyosa Park, GPU off)

- **PLAY menu:** SINGLEPLAYER, SPLITSCREEN, MULTIPLAYER, TUTORIAL and BACK, laid out correctly.
- **Joins:** players 2, 3 and 4 joined one after another. The layouts were halves, then quarters, with coloured P1–P4 tags. Joins and leaves rebuilt the physics in 150–250 ms.
- **HUD:** each player has their own spawn name, direction and speed. The join hint was:
  - with one player: at the top;
  - with two: at the top of player 2's half, clear of the tag;
  - with three: on the dark empty quarter;
  - with four: gone.
- **Outfits:** player 2 picked Outfit 2 and player 3 Default. Only their own riders changed, cloth included.
- **Drones** (players 1, 2 and 4 in a four-player game, players 1 and 2 in a two-player game):
  - each drone flies in its own part of the screen, with the crosshair at its centre;
  - markers follow that player's camera, and the hovered marker grows and shows its name;
  - Select Spawn respawned only that player there (player 2 at Jump Line, player 1 at Up Jibs, player 4 at Butter Pad), and the others kept their spawn points;
  - the controls panel showed in that player's part of the screen.
- **Respawn:** player 2 held R and respawned at their own spawn point. Player 1 was put back after the physics wipe.
- **Leaving:**
  - player 4 chose Leave game from their menu, and the screen went back to three players;
  - F10 removed player 2 in a two-player game;
  - after the `SharedRefs` fix, a leave logs the repair and no exceptions follow.
- **Not tested:** gamepads (none connected); `TopBottom`; frame rate.

## Known limitations

- **Gamepads untested.** Joining by gamepad, a pad player's menu (Back/View, D-pad, A, B) and their drone controls have only been checked through the keyboard path.
- **`CustomContactFriction` has one "player."** Its `zzh` is whichever rider spawned or respawned last, and it computes `playerSpeedVal` and `playerTurnVal` and decides rail knockouts from that rider. The effect on the other riders' skiing isn't known yet. It may need running once per rider, like the input router does for rider parts. *Session 5 runs it once per rider (below).*
- **Unwrapped handlers** (list above) hear every rider's events. Outfits are guarded. Nothing else harmful was seen in testing.
- **Single-player UI.** Several screens stay full-size and follow player 1:
  - pause and the phone;
  - the "Offline" status panel shown during a drone;
  - the help panels.
  
  Placing objects from the drone wasn't tried for joined players.
- **Esc with the keyboard on a joined player** still opens player 1's pause menu. Use Backspace (testing aid only).
- **Names hard-coded** for build 27195833, besides those in session 3: `RagdollSpawner.ftn` (found by signature first), `VerticalList.lna`. The spawner's `yrc`, `yrd`, `yrf` and `yrk` fields are used directly.

## Logs and crash diagnosis

- **Unity log:** `%USERPROFILE%\AppData\LocalLow\Off-Balance Interactive\Jibbers\Player.log`. Older notes give a GWorks path, which is stale.
- **BepInEx:** `BepInEx\LogOutput.log`. When the CLR fail-fasts, the managed stack is in `BepInEx\ErrorLog.log`. A coreclr fault at offset `0x1d1fdd` is the fail-fast itself, not the cause.
- **`InstantFlushing`** in `BepInEx.cfg` was set to true while diagnosing crashes, so the log has the last lines before a crash. It's back to false (the default).

## Changes on this PC (session 4)

- **Updated** `BepInEx\plugins\JibbersSplitscreen\JibbersSplitscreen.dll` (version 0.2.0); new keys in `jibbers.splitscreen.cfg`.
- **`BepInEx.cfg`:** `InstantFlushing` set to true for a while, then back to false.
- **Probe snippets added** (in `probe/snippets`):
  - `res`: windowed 1920×1200;
  - `myhud`: dumps the mod's and the game's HUD;
  - `sflags`: static field flags;
  - `markers`, `inview`: where markers are drawn, against each camera;
  - `crosshair`: finds the drone crosshair;
  - `hover`, `hover2`: marker fields;
  - `spawnstate`: each rider's spawner fields and nearest markers;
  - `hovertest`: where the hover check looks (calls `ftn`);
  - `castsrc`: what the obfuscated getter before the sphere cast is;
  - `friction`: `CustomContactFriction`'s references and destroyed entries;
  - `xref9`, `xref10`: what methods call (`xref9-out.txt`, `xref10-out.txt` in `probe/build`).
- **Crashes:** besides the two crash bugs fixed above (session start, join), the game crashed twice from probes (see below). It was also restarted after each rebuild.

## Dangers (session 4 additions)

- **`XrefScanner`** on `RagdollSpawner.ftc(String)` (probe `spawnxref`) and on `FollowCam.gjt()` (the third method in `xref10`) crashed the game.
- **Writing a `const` static** through its interop property (above).
- **Harmony-patching a method with a 1-, 2-, 4- or 8-byte non-blittable struct parameter** (above). Check with `Refs.HasUnpatchableParameter` first.

# Session 5: ski friction per rider, and safe respawns

**Status: working with two riders.** Each rider now skis with its own friction, snow and powder. One rider's respawn or physics blow-up no longer moves the others. Player 2 was driven by probes, not a gamepad. The last tests ran with the GPU on. Everything stayed in singleplayer: no networking code, no online servers, no Defender changes.

## Ski friction per rider (`SharedFriction.cs`)

The game's ski friction is one scene object, `CustomContactFriction` (`Systems/Custom Physics`). It was written for one rider. Its step handler (`hbd`) goes over every MuJoCo contact once per step, but it does several things through "the player" only (`zzh`, the rider that spawned last):
- rail and jib knockouts (`RagdollController.fer`) go to the player, whoever's ski hit the rail;
- skis break under force only while the player is going fast;
- powder sinking and drag use the player's state;
- grabs, sounds and rumble go through the player's singletons and gamepad.

**Fix: the step runs once per rider ("passes").** Each pass sees:
- only that rider's contacts: mjData's contact array points at a copy of just those, and contacts without a rider go with player 1;
- that rider as the player, and only that rider's skis;
- that rider's own copy of the values the step keeps between steps;
- that rider's input and singletons (`InputRouter.RunAs`).

Player 1 goes last, so whatever the step leaves for the rest of the frame is player 1's.

What else a pass keeps per rider, found by disassembling `hbd`:
- **Requested forces:** the undo queues `zzb` and `zzc` hold MuJoCo body ids. The request dictionaries `zzd`, `zze` and `zzf` are cleared once applied, so only the first pass applies them and nothing is applied twice. Later passes get empty undo queues.
- **Powder:** the pre-batch handler's "a ski is in deep snow" flag (`baaw`) and the snow samples per ski (`zzt`).
- **Part contact state:**
  - *What the step does:* before going over its contacts it clears the state of every ski part (`zzj`, `Dictionary<int, SkiPart>`) and ragdoll part (`zzi`, `Dictionary<int, RagdollPart>`), for every rider. The keys are `MjBody.MujocoId`; the owner is the rider of that body.
  - *Fix:* after each pass, the other riders' parts get their plain value fields back, read from IL2CPP's metadata.
  - *A/B test:* without the restore, player 2 fell over right after respawning (up 0.18). With it, player 2 stayed up (1.00).
- **Snow:** `TerrainPainter` refreshes its CPU copy of the snow only around one point. The pre-batch handler (`hbb`) picks that point from the player, so it also runs once per rider. Without this, a joined rider got stale snow and fell as soon as it respawned.

Also checked: with the testing aid `dbgCross` on, passes after the first wrote no forces into another rider's bodies. Both riders' powder flags work.

## Respawns and blow-ups (`Session.cs`, `PhysicsState.cs`, `Plugin.cs`)

A respawn runs `RagdollController.fek(mjData*, mjModel*)`. The mod finds it by signature (the only method with those parameters) and hooks it as the rider reset. `fek` calls `mj_resetData`, which resets all of MuJoCo, then poses only that rider. The step guard saves every rider before each step and puts back any rider the step reset. Three bugs in the guard were fixed.

- **A respawn of player 1 threw player 2 back to where they joined.**
  - *Cause:* `mj_resetData` puts each rider at the model's `qpos0`, which is the pose from when the scene was last built: the origin for player 1, but where they joined for the others. The guard only looked for riders at the origin.
  - *Fix:* a rider's "home" is the `qpos0` of its root free joint (`PhysicsState.RootHome`). The guard checks a rider when the step reset MuJoCo (a rider reset ran, or MuJoCo's clock went back), and restores it if it ended at home after starting more than 2 m away.
  - *Found with:* probe `track`, which logs every rider's position per frame around player 1's respawn.
- **A respawn loop after a blow-up.**
  - *Cause:* the guard put back a saved state that was itself blown up. MuJoCo wiped it again on the next step, the game respawned every rider, and so on.
  - *Fix:* a saved state with |qpos| ≥ 1e6 or |qvel| ≥ 1e4 is never put back (`PhysicsState.Sane`). When several riders respawn in the same step, each is saved right after its own reset, so later resets put it back at its new spawn.
- **One rider's blow-up respawned every rider.**
  - *The game's chain:*
    1. `MjScene.StepScene` calls `ReportPhysicsException`.
    2. `CheckForPhysicsException` throws when any of MuJoCo's 8 warning counters (`mjData.warning0`–`warning7`) is set; it clears the counter first.
    3. The catch block logs "Physics Exception!" and "Simulation Exploded:" to Player.log, calls `CheckPhysicsStuff`, then raises `MjScene.physicsErrorEvent`.
    4. Every `RagdollController` subscribes its respawn (`fej`) to that event.
  - *Fix:*
    - A prefix on `ReportPhysicsException` finds the rider at fault: the owner of the joint that a bad-qpos, bad-qvel or bad-qacc warning names, or a rider whose saved state was already blown up.
    - For that call only, the other riders' handlers come out of the event, and a postfix puts them back.
    - For warnings that name no joint (inertia, buffer full, bad ctrl), everyone respawns, as the game does.
    - The log names the warning, e.g. `physics error (bad qvel at dof 0) caused by player 2: only they respawn; player 1 keeps riding`.

**Tests (Joyosa Park, two riders):**
- player 1 held respawn: player 2 stayed where it was, and the log shows it was put back;
- player 2 respawned: player 1 kept skiing;
- player 2 blown up (probe `explode`, joint velocities set to 1e11): MuJoCo's warning named dof 0, which is player 2's, so only player 2 respawned and player 1 kept skiing;
- player 1 blown up: the warning named dof 111 (player 1's dofs are 111–205), so only player 1 respawned and player 2 was put back.

**Game quirk:** after MuJoCo's own wipe, the rider at fault respawns in place, which is its `qpos0`. For player 1 that's the map origin, and at Joyosa Park it fell about 130 m. Singleplayer probably does the same, since player 1's `qpos0` is the origin there too. Not verified.

## Known limitations (session 5)

- **Props follow player 1 only.**
  - *Cause:* `StaticColliderPool` keeps physics colliders only around one centre, a Transform reached through a `Manager` static (`[+0xA0]+0x18`). It rebuilds when that centre moves more than 5 m, or every 0.25 s.
  - *Effect:* joined riders far from player 1 pass through props.
  - *Internals, for a fix:* grid dictionary at `+0x40` (cell size `+0x120`, range `+0x11C`), large records list at `+0x48`, candidates at `+0xF8`/`+0x100` with the count at `+0x108`. Records are at `+0x68` (stride `0x58`; position `+0x24`, radius `+0x50`), checked by `rkk(record, centre, stamp)`.
  - *Status:* a version with one centre per rider was designed but not built.
- **A contact between two riders** goes to one rider's pass, so only that rider's parts get contact state from it in that step.
- **Two natural blow-ups** happened in earlier play, cause unknown. They are now logged with MuJoCo's warning name.
- **A rider reset outside a physics step** is logged as a warning but not guarded. It never happened in testing.
- **Names hard-coded** for build 27195833: the friction step's fields (`zzb`–`zzj`, `zzt`, `baau`–`baay`, `baaw`). `fek` is found by signature. `ReportPhysicsException` and `physicsErrorEvent` come from `Mujoco.Runtime`, which isn't obfuscated.

## Testing with probes

- **Start a test:**
  1. `probe\build\restart.ps1`, then `probe\build\run.ps1 res`;
  2. `bash probe/build/nav.sh`: PLAY > SPLITSCREEN > Joyosa Park, then joins player 2;
  3. `bash probe/build/trial.sh K`: respawns rider K and samples both riders three times over about 20 s.
- **Delete stale probes** in `BepInEx\probe\in` before restarting: they run at startup, before the mod's patches.
- **Each probe run is a new assembly**, so state shared between runs goes through `AppDomain.SetData`.
- **Probe snippets added** (in `probe/snippets`):
  - `clickbtn`: lists or clicks game buttons;
  - `join`: adds a test player (as F9);
  - `riders`: positions, speeds, powder flags and guard restores;
  - `respawnk`: respawns rider K;
  - `fdbg`, `frictionab`, `frictionon`, `frictionoff`: the friction passes' testing aids;
  - `offsets`: field offsets for reading the disassembly;
  - `rcflags`: each rider's respawn fields;
  - `wipes0`: resets the guard's log counter;
  - `looptrace`: counts respawn calls per rider;
  - `physbad`: saved-state sanity and MuJoCo's warning counters;
  - `explode`: sets rider K's joint velocities;
  - `track`: positions per frame around player 1's respawn;
  - `owns`: which dofs and qpos indices each rider owns, and the warning counters.

## Changes on this PC (session 5)

- **Updated** `BepInEx\plugins\JibbersSplitscreen\JibbersSplitscreen.dll`. The version number is still 0.2.0.
- **Probe and test scripts** added in `probe/snippets` and `probe/build` (above).
- **Game restarts:** the game was stopped and restarted after each rebuild.

# Session 6: far-apart riders, trick announcer, ski skin

**Status: working with two riders.** Fixed the problems from the first gamepad play test: the slowdown, rails and powder far from player 1, the trick announcer and player 2's ski skin. Player 2 was driven by probes; the user played one session with two gamepads in between. Everything stayed in singleplayer: no networking code, no online servers, no Defender changes.

## The slowdown (`Refs.cs`, `InputRouter.cs`)

- **Cause:** garbage on the game's IL2CPP heap. Every call through Il2CppInterop that returns a value type boxes it there (32 bytes each): `Dictionary.TryGetValue`, `ContainsKey`, Unity's `==` and `Session.Alive`, even `GC.CollectionCount`. `RiderStatics.Apply` switched every per-rider static and registry entry about 560 times a frame with two riders, through those calls. The heap filled, collections ran 2.3 times a second, and frames stalled more and more.
- **Fix:** the switches read and write raw.
  - Static fields: `Refs.StaticRefField` finds the field, `ReadStatic` and `WriteStatic` move the object pointer with `il2cpp_field_static_get_value` / `set_value`.
  - The registry (`pp.basq`, `Dictionary<Type, MonoBehaviour>`): entries are only read again when its version count (`+0x2C`, found by testing a fresh dictionary) or address changed; writes only when the wanted object differs.
  - "Alive" reads `m_CachedPtr` directly. `OwnerOf` is cached by address and emptied each frame.
  - InputRouter's Rewired player list is switched raw too.
- **Result:** 2.3 → 0.7 collections a second with two riders; 0.07 with one.
- **Measured far apart** (probe `fps`, riders 159-160 m apart, 2 minutes, GPU on): average frame 12.8-13.0 ms in every 20 s interval, 95th percentile 20.8 ms, worst 28-35 ms after the first interval; 0.55-0.8 collections a second. No slowdown over time.
- **Open:** the IL2CPP heap grew about 0.5 MB a second over those 2 minutes (probe `heap`: 186 → 259 MB). Not yet compared with singleplayer; a longer session would show whether it levels off.

## Rails and trees far from player 1 (`SharedProps.cs`)

`StaticColliderPool` gives colliders (1024 slots) only to props near one centre, player 1. A prefix on its offer method (`rkk(record, centre, stamp)`, found by signature) offers the props near players 2-4 too, on the first offer of each rebuild, and skips player 1's offers of props already taken. Field offsets are found by name: stamp `bisq` 0x128, count `bisg` 0x108, range `bisl` 0x11C (40 m), records `birm` 0x68 (stride 0x58, position +0x4, radius +0x30), record count `biro` 0x78. Test: 0 → 91 colliders around a far player 2.

## Powder far from player 1 (`SharedSnow.cs`)

- **Cause:** the snow painter (`TerrainPainter`, singleton `_wcx_k__BackingField` on `MapImporter`) keeps powder tiles in a window of 16 × 16 cells of 16 m (256 m) around the camera it follows (`wet`, player 1's `WorldCamera`). Window origin `wdx` (cell units, floor(pos/16)), cell-to-tile map `wdo`, 64 tiles. Packing down and sinking need a tile, so outside the window powder rides like packed snow. The map's powder amount (`dge`, about 0.40) is the same everywhere, so it isn't the cause.
- **Fix:** a prefix on `TerrainPainter.LateUpdate` moves the followed camera to the centre of the riders, and a finalizer puts it back. The centre is of all riders when they fit (within about 190 m, leaving 32 m on each side), else of the largest group that fits, preferring lower-numbered players.
- **Test:** player 2 at Teardrop, 142-163 m from player 1: both stayed inside the window for 12 s as it moved. That route has no powder, so sinking itself wasn't seen there.
- **Limit:** riders more than about 190 m apart: only the group with player 1 gets powder. A full fix would be a painter (or window) per player, with the shader globals switched per camera.

## Trick announcer per player (`Hud.cs`, `InputRouter.cs`)

- **The game's:** `UI/MainCanvas/Overlay/InGameOverlay/TrickTracker`, component `buf`, shown by the `trick-tracker` global (`OnGlobalToggler`). Scale 0.3, at (400, 80) from the centre of a 1920 × 1080 overlay; the bars run off the right edge on purpose. `buf.qth(TrickPerformedEvent)` adds a bar; `qti(ResetEvent)` clears them; it subscribes in `Awake`.
- **The event** has no rider (name, details, trick `ke`, sequence id, isUpdate). It is raised by the rider's trick recognizer (`RagdollController.yge`, type `ki`, with `kg` and `kj`), so InputRouter knows the rider whose code raised it.
- **Fix:** each player gets a copy in their HUD area, in a box with `RectMask2D` so it clips to their view, without the toggler (it follows the game's), registered as a part of that rider (`InputRouter.AddPart`). `TrickPerformedEvent` joined the per-rider events, so each copy hears only its rider's tricks. The game's own is scaled to zero during the session.
- **Size:** placed in proportion to the view; 0.7 of the game's size with two players, 0.6 with three or four, the game's with one.
- **Test** (probe `trickfire`): an event raised as player 2 reached only player 2's copy, one as player 1 only player 1's; the screenshot shows each in its own half.
- **Not checked:** a real trick raising the event inside the rider's own code (the log line "TrickPerformedEvent at buf of player N, raised by player N" shows it).
- `bh` (per rider) also hears every rider's `TrickPerformedEvent`; what it counts is unknown.

## Ski skin for joined players (`Gear.cs`)

- **Cause:** `GearSpawner.Apply(outfit, false)` puts the gear on but not each piece's look. That is `CustomizablePiece.dyu(hv)` (found by signature: its one method taking the outfit type), which the game calls from its outfit change event. A joined player never got that event for their own outfit: their skis had no texture, and every piece's `xbl` (its gear item, `gt`) was null.
- **Fix:** `ApplyTo` calls it on every piece of the rider after `Apply`. A prefix keeps a joined rider's pieces in that player's outfit when the event for player 1's change reaches them.
- **Test:** player 2's ski texture went from none to `Skis_Base_Cat`.

## Probes added (session 6)

- `rawstatic`, `primcost`, `regwatch`: raw static access and what allocates.
- `propsinj`, `poolnear`: the props pool.
- `painter`, `snowq`, `powderline`, `powdercross`, `powderat`, `powdersamples`, `focuswatch`, `focusset`, `winmove`, `slide`: the snow painter and powder; `slide` respawns player 2 at a spawn point and logs powder and window state.
- `farspawn` (Pick 999 only lists spawn points and their distance from player 1).
- `trickui`-`trickui5`, `trickwho`, `trickke`, `bus`, `globals`: the trick announcer; `trickfire` shows it and sends test tricks as each player.
- `skiskin`-`skiskin3`: gear pieces and ski textures.
- `shot`: a screenshot of the game into the scratchpad. `fps`: frame times and collections every 20 s.

## Dangers (session 6)

- **A probe struct as Harmony `__state`** (`out State`) broke `MjScene.FixedUpdate`/`LateUpdate` (InvalidProgramException); physics froze and the log grew by 316k lines. Use `out long` or a static stack. `unmeter` removes that meter.
- **Patching arbitrary `StaticColliderPool` methods** (`perf3`) crashed the game after a respawn.
- **Install with the game running** fails (the DLL is locked): stop the game, build, then restart.
- **`NetBus`** has generic raise methods next to the local bus (`buv`); probes call handlers directly instead of raising events.

## Changes on this PC (session 6)

- **Updated** `BepInEx\plugins\JibbersSplitscreen\JibbersSplitscreen.dll`.
- **Probe snippets** added in `probe/snippets` (above).
- **Game restarts** after each rebuild. The game's trick announcer was shown for a test and hidden again; its `trick-tracker` setting was not changed.

## Play test with two gamepads (session 6, after the fixes above)

The user played about 15 minutes: player 2 rode and respawned on the far side of the map (200-640 m from player 1), while player 1 stood at a spawn point at (-262, -226, 435) for most of it.

- **Freezes (the main problem).** First 13.6 ms frames, then main-thread freezes of 3.5-35 s every 30-60 s once player 1 stood still and player 2 rode elsewhere. Physics took 25-35 ms during them and the snow painter 0 ms; one CPU core busy and the GPU idle.
  - **Where:** the freeze sampler (probe `stack`) caught every sample in `AudioManager.Update` → `FMOD.Studio.EventInstance.set3DAttributes` → fmodstudio.dll waiting. FMOD's command queue was full: 62 of 128 MB in use (peak 97 MB), 12 stalls, 4.5 s spent stalled.
  - **What:** 8,000-9,500 live FMOD event instances, almost all ski ride surface sounds: `Ski_Ride/02 Surface_Powder` and `01 Surface_Piste` in equal numbers (about 4,000 each), plus `00 Surface_None_(Airborne)` (1,500) earlier. They sat at player 1's position, in `STOPPING`, with timeline 0 and mostly no channel group: FMOD hadn't processed them yet. The count kept rising (4,067 → 5,312 powder in about 3 minutes) and dropped only slowly. `AudioManager`'s list `zij` (instance, fade, flag) held 2,300-2,600 entries.
  - **Likely cause:** the ski ride sound is one global loop for "the player" (`AudioManager.Loop.SkiRide` in `zgl`, `Dictionary<Loop, EventInstance>`; target transform in `zgm`). Each rider's physics code sets its surface, so with player 1 on piste and player 2 in powder (or airborne) the loop changes surface at every physics step. Each change starts a new surface event (`AudioManager.gew`: `LoopEvents.gae(surface)`, create, `loadSampleData`) and fades the old one out through `zij`. That is hundreds of new instances a second, which FMOD can't keep up with. The riders were never on different surfaces for long in the earlier tests.
  - **Other ride sound code:** `yz` (a rider's model) has its own ride instance (`bczd`, state `bczf`, `RideAudio`); its ride method (`moe`, `eop`, `mwr`, `kpe`: the same code) stops the old instance (`AudioManager.gde`) and creates the new surface event on the rider (`gdc`).
  - **Not proven yet:** which call each rider makes. A 15 s Harmony trace (`ridetrace`) of `yz`'s ride methods and `AudioManager`'s creators counted nothing (the user may have been idle by then; `gcm`/`gcl` couldn't be patched: `IL Compile Error`).
- **Powder far apart:** player 2 rode powder about 500 m from player 1 without sinking or leaving tracks. This is the known window limit (about 190 m); see "Powder far from player 1" above.
- **Impulse on the other rider at a respawn:** the user saw it several times. Each of player 2's respawns logs "another rider's respawn reset player 1's physics; put player 1 back (70 joints)". Once, a blow-up followed ("physics error (bad qacc at dof 103) caused by player 1"), and player 1 respawned.
- **Trick announcer:** no "TrickPerformedEvent" routing lines in the log, so the game's `trick-tracker` setting was probably off; not checked in play.
- **Ski skin and outfits:** player 2 joined and dressed without errors ("dressed player 2 (joined)").
- **Probes added:** `audio` (AudioManager fields, FMOD buffer use, top events by instance count), `audioloops` (loop types and the ride audio types), `typedump`, `ridesnd`, `rideinst` (ride instances by state, position, group, and the buses), `ridetrace` (on/read), `xref11` (callers of the ride surface lookup and of the instance creators; output in `probe/build/xref11-out.txt`), `stall2` (stall watcher with physics, painter and collection timers), `stack` (freeze sampler: native main-thread stacks named from IL2CPP's method table), `mem`.

## Fixes after the play test (built, installed and tested; results in the next section)

- **Loop sounds follow player 1 (`SharedAudio.cs`, for the freezes).** A prefix on each of `AudioManager`'s static loop methods (void, first parameter `AudioManager.Loop`: `gfi`, `gcs`, `gct`, `gcu`, `gcv`, `gcy`, `gcz` in build 27195833, found by signature) skips the call while another rider's code runs (`InputRouter.Current` > 0) in a shared session. The ambience, ski ride and wind loops then follow player 1, whose camera has the only listener. One-shot sounds are unchanged. The log shows "sound: player N's code drives the X loop; skipped" once per player and loop, and a debug line once a minute with the counts.
  - **To check in game:** those log lines appear; with player 1 still on piste and player 2 riding powder, probe `audio` shows a handful of `Ski_Ride` instances, not thousands, and no freezes. If the lines never appear, the ride loop is driven from code InputRouter doesn't attribute to a rider, and the fix doesn't catch it.
- **Other riders keep their physics through a respawn (`PhysicsState.Hold`/`PutBack`, `Session.BeforeRiderReset`, the respawn hook in `Plugin.cs`, for the impulse).** Before: the step guard put back only positions and velocities, and only after the step. The other riders spent that step at their `qpos0` pose with their warm start, applied forces and controls wiped; the friction step's requests from that pose were applied on the next step. Now a prefix on the rider reset (`fek`) holds every other rider's whole state: qpos, qvel, `qacc_warmstart`, `qfrc_applied` for its dofs, `xfrc_applied` for its jointed bodies, and `ctrl`/`act` for actuators on its joints. A postfix puts it back as soon as the reset is done. `AfterStep`'s check stays for resets MuJoCo makes itself (bad state). The log line is now "player N's respawn reset MuJoCo; player K keeps its physics as it was (… joints, with forces, controls and the solver's warm start)".
  - **To check in game:** player 2 respawns repeatedly while player 1 rides or stands; player 1 shouldn't jolt, and "put player 1 back" lines should stop (they now mean MuJoCo reset by itself).
- **Updated** `BepInEx\plugins\JibbersSplitscreen\JibbersSplitscreen.dll`.

## Second play test (session 6, with the fixes above)

The user played again with two gamepads, player 2 riding and respawning far from player 1 (110-260 m apart).

- **Freezes: fixed.** The log shows "player 2's code drives the SkiRide loop; skipped" and the same for Wind. Probe `audio` found 5-6 live FMOD instances (it was 8,000-9,500) and an empty command queue. Frames averaged 12.8-18 ms a minute with no stalls; the user said performance was "a lot better".
- **Respawn blow-ups: fixed after a second change.** With `Hold`/`PutBack` alone, player 1 still blew up twice in about 10 of player 2's respawns (bad qacc at dofs 195 and 110). Two more things a reset changes for every rider:
  - **Welds.** `mj_resetData` sets `eq_active` back to `eq_active0`, which switches the other rider's hand-forearm welds (eq 7/9 for one rider, 17/19 for the other; on by default, off while riding) back on. `Session.BeforeRiderReset` now saves every weld's state (`PhysicsState.CaptureWelds`) and `AfterRiderReset` puts back the ones that don't involve the respawning rider's bodies (`RestoreWelds(…, inside: false)`). `AfterStep` also puts back, for each rider it restores, the welds whose bodies all belong to it (`inside: true`), using a copy taken before the step; it skips riders that respawned themselves.
  - **Mocap bodies.** The reset puts every mocap body back at its model position, including the grab anchors (`GrabAnchor_R/L`, ids 0-1 for the second rider, 8-9 for the first; the `GrabShadow_chair_*` and `Anchor` bodies are parked at (x, -800, 0)). `AfterRiderReset` puts back the anchors that moved (`CaptureMocap`/`RestoreMocap`).
  - **Result:** 20 respawns of player 2 with 0 physics errors. The log shows "put back 2 of the other riders' welds that player 2's respawn turned on" after most of them and "put back 4 of the other riders' grab anchors" after some.
- **Respawn timing (probe `resetwhen`):** the rider reset (`RagdollController.fek`) runs inside `MjScene.FixedUpdate`'s step, while `d->time` is still the value from before the step. (Corrected in the solo test below: it runs between `mj_step1` and `mj_step2`, not before the step.)
- **Input routing (probe `inputwho`):** every gameplay action is read with rider 0 or 1 (`bxo.sag`/`sah`/`sai`); only PlayerList, Debug1-6 and Chat are read with -1. So player 2's grab input can't reach player 1, which the user thought they saw and then wasn't sure about. Probe `eqwatch` showed only player 2's welds change during its grabs.
- **Clock (probe `timejump`):** a reset also sets `d->time` back to 0. Two jumps of 6.2 s and 8.6 s back caused no blow-ups; their effect on cloth wasn't checked.
- **Two more reports** (both fixed in the solo test below):
  - **Clothes:** "the clothes will just shake a little when the other character respawns", both ways.
  - **Crash:** while the user rode player 2 and player 1 idled, player 2 sometimes got "an impulse force applied to him right when [player 1's] crash happens" and stumbled. Player 1 respawned twice on its own in that run (the game respawns an idle rider after some crashes).
- **Grab anchors after a respawn:** the respawning rider's own anchors were put back too (4 anchors a respawn instead of 2); fixed in the solo test below.
- **Probes added:** `bxosig`, `inputwho` (input reads by action and rider), `resetwhen`, `resetpeek` (reset timing), `eqmocap`, `weldwatch`, `grabanchors`, `eqwatch` (welds and mocap bodies), `timejump` (sets `d->time` to 0 after 15 s).

## Solo test: the respawn's zeroed step (session 6, after the user went to bed)

Testing on my own, keyboard-free: Joyosa Park, player 2 joined by probe `join`, respawns by probe `respawnk`, nobody steering.

**Cause of both reports.** The rider reset (`RagdollController.fek` → `mj_resetData`) runs in `MjScene`'s `ctrlCallback`, which `MjScene.StepScene` calls between `mj_step1` and `mj_step2`. The reset zeroes everything `mj_step1` computed for every rider: body positions (`xpos`/`xquat`), mass matrix, contacts (`ncon` 0), constraints, sensors. The mod's put-back restores the other riders' joint state but not those, so `mj_step2` integrates every rider from zeroes. The transforms are then synced from zero positions for that one step:
- **Cloth shake.** Probe `clothorder` logged player 1's hips during player 2's respawn frame: correct at the reset's start, (0, 0, 0) at its end and at the end of that `MjScene.FixedUpdate`, back to normal one step later. The cloth's own `ClothManager.FixedUpdate` runs right after `MjScene.FixedUpdate`, so player 1's cloth sees its rider teleport to the origin and back. Probe `clothwatch` (each cloth's GPU particle positions read back every frame, `ClothManager.wse`, mean move relative to the hips): player 1's cloth moved 55-60 mm in each of player 2's respawn frames (median 2-3 mm), settling over about 15 frames. Setting MuJoCo's clock back to 0 without a reset (probe `timejump`) didn't move it, so the clock isn't the cause.
- **Impulse.** Probe `kickwatch` (every step: each rider's root velocity change, with what else changed): each of 3 player 1 respawns changed player 2's root velocity by 0.52-0.60 m/s over the next step (normal 0.01-0.03), with no contacts for anyone in the reset step. Player 1's hard landings without a respawn (2.7 and 4.7 m/s kicks) didn't reach player 2.

**Fix (`PhysicsState.RecomputeStepOne`, called at the end of `Session.AfterRiderReset`).** After the other riders, welds and anchors are put back, the first half of the step is redone for the state as it is now: `mj_fwdPosition`, `mj_sensorPos`, `mj_energyPos`, `mj_fwdVelocity`, `mj_sensorVel`, `mj_energyVel` (`mj_step1` without its checks). Only while riders share the map. The log says "recomputed the physics step's positions and velocities after a respawn" once.

**Also fixed: grab anchor owners.** `AfterRiderReset` decided which anchors were the respawning rider's from its position after the respawn, so its own anchors were put back at its old spot. `BeforeRiderReset` now picks each anchor's owner (the rider within 5 m, nearest) before the reset moves anyone.

**Tests with the installed build** (4 respawns of each rider, 12 s apart):
- Kicks: after player 2's respawns, player 1's root changed 0.00-0.04 m/s a step; after player 1's, player 2's 0.00-0.02 m/s.
- Cloth: player 1's cloth didn't react to 3 of player 2's respawns; on the 4th it moved 9-12 mm for 3 frames (the frame after took 90 ms). Player 2's cloth didn't react to any of player 1's respawns.
- Anchors: "put back 2 of the other riders' grab anchors" each time (3 once), not 4. Player 1's respawns turned 4 of player 2's welds on, all put back.
- No physics errors.
- The same results came from probe `step1fix` (the recompute as a probe) before the build: player 2 changed 0.00-0.02 m/s after each of 3 player 1 respawns, and player 1's cloth didn't move at player 2's.
- Soak: 12 respawns, alternating riders, 6 s apart. No physics errors, no exceptions.

**Also fixed: respawning on top of the other rider (`Session.MoveAsideIfInside`).** Probe `bothrespawn` respawns both riders in the same frame. Both landed on the same spawn point: 541 contacts, up to 28 cm deep, and the next step threw them apart at 13 and 19 m/s (player 2 ended up lying down). This was there before the recompute; the recompute only lets the step see the overlap at once instead of one step later. Now, after a respawn, if the respawning rider's root is within 1 m of another rider's, it's moved sideways by the spawn spacing (to its camera's right) and 0.3 m up. The log says "player N respawned inside player K; moved player N aside".
- Tests (3 same-frame double respawns, 15 s apart): "player 2 respawned inside player 1; moved player 2 aside" each time; 0 contacts in the reset step; both riders upright afterwards; no physics errors. The 5-6.5 m/s "kicks" `kickwatch` reports there are each rider's own respawn (its old speed to the spawn speed, 2.8 m/s), not a push from the other.
- Single respawns after it (2 of each rider): the other rider's root changed 0.00-0.04 m/s a step. Once player 2 changed 0.08-0.22 m/s after player 1's respawn, but it was changing just as much in the steps before (17 contacts with the ground and an applied force), so that's its own motion, not the respawn.

**Seen on the way:**
- A respawn makes the next frame take 90-97 ms. That's probably the respawning rider's cloth running its 200 warm-up steps (`ClothManager.warmupSteps`).
- The game changes a few actuator gains, biases and dof dampings of each rider every few steps, and geom friction, `eq_data` and `eq_solref` on a respawn. `kickwatch` found none of them crossing riders.
- MuJoCo options: timestep 0.003, solver 2 (Newton), 20 iterations, no island flag set; the step reports 2-8 islands.
- Each rider's `ClothManager` loads its own copy of the cloth compute shader (`dof`: `Resources.Load` + `Instantiate`), so the two simulations don't share GPU state.

**Probes added:** `kickwatch` (velocity kicks and per-step changes, by owner), `clothbufs` (each cloth simulation's settings and GPU buffers), `clothwatch` (cloth motion relative to the rider, per frame), `clothorder` (player 1's hips at each stage of a respawn frame), `step1fix` (the recompute as a probe), `xref12` (ClothManager scans; see dangers).

**Dangers (session 6, solo test):**
- **`XrefScanner` on `ClothManager.dmt`** (probe `xref12`) crashed the game. The earlier methods' results are in `probe/build/xref12-out.txt` (several scans came back empty or with errors).
- **Patching every `RagdollController`/`BaseRagdollController` method** (the first `kickwatch`) crashed the game within seconds. Before that, one call failed in Il2CppInterop's trampoline: `fcu` shares its code with a method the game calls without an object (null `this`), and the failed call doesn't run. `kickwatch` now patches only `fek`.

**Changes on this PC:** updated `BepInEx\plugins\JibbersSplitscreen\JibbersSplitscreen.dll`; the game restarted several times (two crashes from probes, above).

## A second camera on the CUSTOMIZE screen (`Mode.cs`, `Session.cs`)

**Report.** The user played splitscreen, went back to the main menu and opened CUSTOMIZE: the screen split in two, with a second view of the rider.

**Cause.** Splitscreen mode stayed on after the game went back to the main menu, and the CUSTOMIZE screen is a scene of its own (`Customize`) with a rider (`SkiCharacter(Clone)`) and a follow camera, like a map. `Session.TryStart` found them and started a session there ("can't find the game's speed and spawn point HUD", "player 1's spawner has no marker canvas"), and the user's gamepad button joined player 2, whose camera took half the screen. The same happened without playing first: PLAY > SPLITSCREEN, BACK, CUSTOMIZE.

**The game's scenes** (probe `scenes`): main menu `MainMenu` (#2), loading `LoadingScreen` (#5), a map `Main` (#3, loaded on its own), CUSTOMIZE `Customize` (#4); also `Controls`, `Startup` and `Server` in the build. The phone (pause) menu has no CUSTOMIZE; it's only on the main menu.

**Fix.**
- `Session.TryStart` doesn't start while a scene that isn't a map is loaded (`Mode.MenuScene`: `MainMenu`, `Customize`, `Controls`, `Startup`, `LoadingScreen`, `Server`). The log says "not starting splitscreen in the game's Customize scene: it isn't a map" once per scene (not for the main menu or the loading screen).
- Splitscreen mode goes off when the main menu comes back after a session ran ("splitscreen mode off: back at the main menu"). PLAY > SPLITSCREEN turns it on again.
- A running session ends if `MainMenu`, `Customize` or `Controls` loads ("the game opened its … scene").

**Tests** (probes only):
- Before the fix (installed build): PLAY > SPLITSCREEN, BACK, CUSTOMIZE started a session in `Customize`; a test player joined, and the screen showed two views of the rider.
- With the fix: the same steps logged "not starting splitscreen in the game's Customize scene", with no session and one camera; a test join did nothing.
- From CUSTOMIZE's BACK TO MENU, then PLAY > SPLITSCREEN > Joyosa Park: the session started and player 2 joined as before.
- From the map back to the main menu (probe `tomenu`): "splitscreen mode off: back at the main menu", the session ended, and CUSTOMIZE stayed one view. PLAY > SPLITSCREEN again started splitscreen with player 2.
- No errors or exceptions in the log.

**Probes added:** `scenes` (loaded scenes, menus and cameras, each time they change), `allbuttons` (every button and window, active or not), `clickany` (clicks a button by name even when hidden), `openphone` (opens the phone menu through its pause handler), `winmethods` (UIWindow, SimpleWindow and PhoneMenu methods), `xrefqan` (what the phone's Back To Menu calls), `tomenu` (loads `MainMenu` the way Back To Menu ends).

**Seen on the way:**
- Clicking the phone's BACK TO MENU from a probe (its handler `PhoneMenu.qan`, with the phone opened by `openphone`) did nothing. The handler calls `Phone.egc`, `AudioManager.gdy` and then `SceneManager.LoadScene`; something before the load returns early when the phone wasn't opened by a real pause. `tomenu` loads `MainMenu` directly instead.
- The map select stays open (a popup) when you back out of the PLAY menu with BACK.
