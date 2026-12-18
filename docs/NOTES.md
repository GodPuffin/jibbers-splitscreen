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

- **Cause:** the snow painter (`TerrainPainter`, singleton `_wcx_k__BackingField` on `MapImporter`) keeps powder tiles in a window of 16 × 16 cells of 16 m (256 m) around the camera it follows (`wet`, player 1's `WorldCamera`). Window origin `wdx` (cell units, floor(pos/16)), cell-to-tile map `wdo`, 64 tiles. Packing down and sinking need a tile, so outside the window powder rides like packed snow. (Wrong: riding is the same outside the window; only the tracks aren't drawn. See "Powder tracks far from player 1", session 8.) The map's powder amount (`dge`, about 0.40) is the same everywhere, so it isn't the cause.
- **Fix:** a prefix on `TerrainPainter.LateUpdate` moves the followed camera to the centre of the riders, and a finalizer puts it back. The centre is of all riders when they fit (within about 190 m, leaving 32 m on each side), else of the largest group that fits, preferring lower-numbered players.
- **Test:** player 2 at Teardrop, 142-163 m from player 1: both stayed inside the window for 12 s as it moved. That route has no powder, so sinking itself wasn't seen there.
- **Limit:** riders more than about 190 m apart: only the group with player 1 gets powder (960 m since session 8, with `PowderWindow`). A full fix would be a painter (or window) per player, with the shader globals switched per camera.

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

## Lifts, grab prompts and the skis menu per player (session 7; built, not yet tested in the game)

**Report.** Joined players couldn't sit on chairlifts or T-bars, their grab prompt showed the wrong button, and the menu for taking skis off and putting them on didn't appear in their part of the screen.

All of this was found by reading the game's code (disassembly with the scratchpad tools, no game running). Nothing in this section has run in the game yet.

**Lift seats (`Lifts.cs`).**
- A lift carrier (`PooledGrabTarget`) can only be grabbed or sat on while it holds a "shadow": a MuJoCo body from a small static pool per kind of carrier (`PooledGrabTarget+iq`: GameObject `xwl`, `MjMocapBody` `xwm`, geoms `xwn`, carrier `xwo`, `xwp`). The active rigs are a second pool (`+ip`).
- `LiftLine.Update` calls `PooledGrabTarget.ett()` a few times a second. That calls `etu(string kind, List<iq> pool, Vector3 centre)` once per kind, with the centre taken from `Manager.bbbt` ("the rider"), which outside rider code is player 1.
- `etu` keeps the active, matching carriers nearest the centre, up to `pool.Count`. It releases (`etv`) the pool's shadows on other carriers, then gives free shadows (`etr`, `SetParent`, `GrabTarget.ero`) to the kept carriers whose shadow field (`+0xB8`) is empty. Because of that check, two calls with separate pools never put two shadows on one carrier.
- Fix: a prefix on `etu` (found as the one static `void (string, List<>, Vector3)` on `PooledGrabTarget`) runs only in a splitscreen game.
  - It splits the pool into one list per rider. Each shadow stays with the rider nearest its carrier, up to an equal share, and the rest fill the riders that are short.
  - It then calls `etu` once per rider, with that rider's list and centre: player 1's centre moved by the rider's offset from player 1.
- Log: "lifts: PooledGrabTarget.etu hands out lift seats; …", then "lift seats '<kind>': N shadows shared between M players (player 1: a, player 2: b)" once per kind and player count.

**Lift chairs standing still (`Lifts.cs`).**
- `LiftLine.Update` pauses the carriers farther than `vjq` (float at `0x108`, set by `cmj`) from `vjt`, player 1's FollowCam. A distance of 0 or less means "no limit".
- Fix: while a joined player's camera is within `vjq` + 30 m of the straight line between a line's stations, that line's `Update` runs with `vjq` at 0. A finalizer puts the old distance back, unless the update set one of its own.
- Log: "lifts: lift lines near a joined player keep their chairs moving (pause distance vjq at 0x108)", and "a joined player is near a lift line: …" once.

**Grab prompt (`Prompts.cs`).**
- `Grabber.Update` makes a `WorldPrompt` (`Grabber.xvv`) at the scene root.
- `WorldPrompt.Start` sets its one Transform field `befx` to the camera from the game's registry. Start runs outside rider code, so that is player 1's camera. `LateUpdate` turns and scales the prompt toward `befx`.
- `lyv(int)` (WorldPrompt's one `void(Int32)`) sets the glyph's (`UnityUIPlayerControllerElementGlyph`) player id. The game never calls it in singleplayer. **Wrong (session 8):** it sets the glyph's action, and `Grabber.Update` calls it inlined every frame. See "Player 2's grab prompt showed Q and E".
- Fix: each frame, a joined rider's prompt gets `befx` = that rider's camera. Each rider's prompt gets `lyv(its Rewired player)` once per prompt and player.
  - When a rider leaves or the session ends, the prompt faces player 1's camera again.
  - Both fields are read raw at their offsets (`Refs.InstanceOffset`), so this makes no wrappers each frame.
- Log: "player N's grab prompt faces their own camera (it faced player 1's)", "player N's grab prompt shows Rewired player P's controls".

**Button glyphs in texts (`Prompts.cs`).**
- `bxo.sbs(string, string, string)` (the input class's only static string(3×string)) builds `<rewiredElement playerId=0 actionName="…">` tags. The skis menu (`ble.oqo`) and the knockout camera (`kb.Update`, `kb.hlc`) use it.
- Fix: a postfix rewrites the tag to the rider's Rewired player when it runs in a rider's code (`InputRouter.Current`).
- Log: "prompts: bxo.sbs builds button glyph tags; …", then "button glyphs in player N's texts show Rewired player P's controls".

**Skis menu (`Prompts.cs`).**
- `in.Update` makes the menu (`ble`) with `ble.oqp(in.transform, …)`. Its text comes from `UIManager.qwz(Transform, string)`, which makes a new screen-space-overlay canvas under the rider. The `ble` object is a sibling of that text.
- `ble.oqm` shows and hides the menu through `transform.parent.gameObject`, and `in.OnDestroy` destroys that parent.
- Fix: the menu's field is found among player 1's parts as the one holding a MonoBehaviour type with static `Shape`, `Text` and `Stretch` (expected `in.xta`). The search runs every 3 s until the part is there.
  - Once someone has joined, each rider's canvas contents go into a frame ("Splitscreen view (Pn)").
  - The frame covers the rider's part of the screen at the full screen's layout size, scaled down 0.7 (halves) or 0.6 (quarters) like the trick announcer.
  - The game now shows and hides the frame, and the canvas stays active. If the game destroys the frame, the empty canvas goes too.
  - At the end of a session the contents go back on their canvas.
- Log: "prompts: in.xta is a rider's skis menu (ble); …", "player N's skis menu sits in their part of the screen".

**Code review fixes (same session):**
- If wrapping a menu fails partway, it is undone and not tried again for that menu (it would have made a new frame object every frame).
- The empty canvas left when the game destroys a framed menu is destroyed.
- The glyph hook is tried again in the first session if the input class wasn't found at load.
- `Session.Screens()` is cached until the riders shown or the layout setting change (it ran 3 to 4 times a frame, with 4 allocations each).
- `Drones.Frame` reuses the canvas it already looked up.
- The per-frame drone scan in `Drones.Frame` stays. A slower scan would let a new drone's first frames run as player 1.

**Known limits:**
- Each kind of lift has a few shadows. With more players than shadows, someone can't ride that kind. The active-rig pool (`+ip`) may also limit how many players ride at once.
- Every camera sees every rider's prompt, each turned toward its own rider.
- Other texts that rider code puts on new overlay canvases through `UIManager.qwz` (the knockout camera's hints, `RagdollSpawner`) aren't moved into the rider's part of the screen.

**Needs a local test** (`mod\build.ps1` with the game closed, then `probe\build\restart.ps1` and `bash probe/build/nav.sh`, or play with gamepads):
1. The log at load has the "lifts:" and "prompts:" lines above, with no warnings from `Lifts`/`Prompts`.
2. With player 2 away from player 1, player 2 rides to a chairlift and a T-bar: the grab prompt faces player 2's camera and shows player 2's button, and the seat can be grabbed and sat on. The log has "lift seats '…': … shared between 2 players". `probe\build\run.ps1 liftseats` lists each shadow's carrier and its distance to each rider.
3. The chairs near player 2 move while player 1 is far away.
4. Player 2 opens the skis on/off menu: it appears in player 2's half, with player 2's buttons. Player 1's still appears in player 1's half.
5. Leave player 2 (F10), then end the session (back to the menu). Player 1's skis menu and prompt still work, and the log has no exceptions.

## Things that may break later (session 7, from reading the game's code; 1-3 fixed in the next section, the rest unchanged)

Found by listing the game's callers of `Camera.main`, the types that hold a camera or a rider, and every bus event handler outside the rider (scratchpad xref tools, no game running). Probes `followers` and `liftseats` check them in the game (both only read).

1. **Rumble goes to whichever gamepad was used last.** (Fixed in the next section, differently from the idea below.)
   - `Rumble` is one object (`Rumble.bdor`). Every rider's code queues vibration through its static `lce(Pulse, float, bool)` and `lcf(Vibration, float)`: crashes, landings, rails (`RagdollController`, `SegmentSki`, `Pole`, `CustomContactFriction.hbe`, `RagdollPart`).
   - Each frame `Rumble.Update` takes `ReInput.controllers.GetLastActiveController()`. If that is a gamepad that can vibrate, it becomes `bdoy` (`+0x48`) and `lcc` stops the one before it. The read is not through the game's `Player[]`, so `InputRouter` doesn't route it.
   - Result in splitscreen: all players' rumble goes to the pad last touched, and it jumps between pads as players move their sticks. With the keyboard last, nothing rumbles.
   - Fix idea: while `Rumble.Update` runs, make the last active controller player 1's pad (a prefix and postfix setting a flag, and a prefix on Rewired's `ControllerHelper.GetLastActiveController`). Skip `lce`/`lcf` from a joined rider's code (`InputRouter.Current > 0`). Then vibrate that rider's own pad directly with `Joystick.SetVibration(motor, level, duration)`.
2. **A gamepad that disconnects and comes back joins as a new player.** (Fixed in the next section.)
   - `Controllers` keeps each rider's joystick id and turns Rewired's auto-assign off. Nothing watches for disconnects.
   - A pad that comes back is a joystick no player owns, so pressing a button on it adds a new player. The old rider stays without a controller until removed with F10. Player 1's pad does the same.
   - Fix idea: poll instead of Rewired's connect events, which need a delegate conversion and so Il2CppInterop class injection, which crashes this game.
     - Every half second, check that each rider's joystick is still in `ReInput.controllers.Joysticks`.
     - A rider whose pad is gone waits for it. Its hardware id (`Joystick.hardwareIdentifier` or `deviceInstanceGuid`) is remembered.
     - A free pad with that id, or the first free pad pressed while someone waits, goes back to that rider.
3. **A game update renames the obfuscated members.** (The load-time warning is in, and the main menu notice. Session 11 made sure a renamed one can't break the base game; the compiled-in names are still compiled in, listed by `tools\names.ps1`.)
   - Steam's `appmanifest_4314170.acf` says `buildid 27195833`. Steam updates the game on its own.
   - Most members are found by signature and log a warning when missing. The mod also uses some by name, compiled in:
     - `RagdollSpawner.yrf`, `yrd`, `yrk` and `yrc`, and `znv` (Drones);
     - `ee` and `xyi` (Gear);
     - `TerrainPainter.wet` (SharedSnow).
   - Others it finds by string: `vjq`, `hbb`, `doh`, `evw`, `irx`, `bjkd`, and SharedFriction's and SharedProps' field names.
   - After an update BepInEx regenerates the interop assemblies, and the mod has to be rebuilt against them. A compiled-in name that no longer exists then throws when its method first runs. `Plugin.Run` ends the session on such an error, and turns splitscreen off after 5 errors: safe, but unusable, and the log doesn't say why.
   - Fix idea: at load, read `buildid` from the app manifest. When it isn't 27195833, log one line that the mod was written for build 27195833 and parts may not work. Later: find the compiled-in names by signature too.
4. **Missions follow player 1 and hear every player's crashes** (only if the map has them; `followers` shows `qz`).
   - The mission system (`qz`: phase `bbfx`, rider `bbgc`, camera `bbgk`, ghosts, demo recording) isn't part of a rider, so its handlers aren't wrapped.
   - `ixl(KnockoutEvent)` and `ixm(RespawnEvent)` both call `ixk`, which ends or marks the attempt. `ixn(TrickPerformedEvent)` counts tricks. So a joined player's crash, respawn or trick counts in player 1's mission.
   - Fix idea: a prefix on those three that skips events raised in a joined rider's code (`InputRouter.Current > 0`).
5. **Terrain scatter is drawn only around player 1** (visual).
   - `byj` (per terrain: `entries` of mesh and material, `drawRadius`) draws its instances with `Graphics.DrawMeshInstanced` (no camera, so in every view). It picks them within `drawRadius` of `Camera.main`, which is player 1's (joined cameras are untagged).
   - A joined player far from player 1 sees bare terrain around them, and player 1's scatter in the distance.
   - Fix idea: run its draw (`sju`, from `byj.Update`) once more per joined camera, with that camera's position. That needs `Camera.main` answered differently during the call, or the method's position source found.
6. **Sky, background and level of detail follow player 1's camera** (visual, likely minor).
   - `EnvironmentManager.hqb` (from `Update`) puts `Camera.main`'s position into a material vector (background mountains).
   - The sky (`byh`: `addCameraHeight`, `volumeTrigger`) reads `Camera.main` in several methods.
   - `MTAssets.UltimateLODSystem.UltimateLevelOfDetail.OnRenderObject` picks detail by `Camera.main`. It's in the build; `followers` says whether the map uses it.
7. **Replays in splitscreen are untested and probably break.**
   - `EnterReplayEvent`, `ExitReplayEvent` and `LoadReplayClipEvent` reach every rider's handlers: `RagdollController.ffl`/`ffm`/`ffk`, `BaseRagdollController.ewh`/`ewj`, `FollowCam.gkl`/`gkm`, `SegmentSki.ele`.
   - `LoadReplayClipEvent` can't be wrapped (see "Bugs fixed", the 1–8-byte struct parameter), so a joined rider would load player 1's clip.
   - Fix idea: end the splitscreen session on `EnterReplayEvent`, or test it first.
8. **Smaller:**
   - The GPU particles (`GpuParticles`, snowfall and spray) draw for every camera (camera argument null). Where they spawn may still follow player 1's camera; not checked.
   - The on-screen input display (`InputButtonVisualizer`, `InputStickVisualizer`) shows player 1's rider.
   - Time scale (slow motion, `Manager.Update` → `Time.timeScale`) is player 1's button and slows everyone.

**Not a problem:**
- `GpuParticles` draw for every camera.
- `TerrainPainter` is covered by SharedSnow.
- `StaticColliderPool` is covered by SharedProps.
- `CustomContactFriction`'s reset lambda (`__c.ham` → `hay`) is also what a rider's own reset (`fek`) runs.

## Rumble per player, gamepad reconnects and the build check (session 7, continued; built, not yet tested in the game)

Fixes for issues 1-3 above. Built with `mod\build.ps1 -NoInstall`; not installed and not run in the game.

**Rumble per player** (`Rumbles.cs`).
- What the game does (build 27195833, read from the disassembly):
  - `Rumble.Create()` makes a GameObject with a `Rumble`, puts it in the static `Rumble.bdor`, and loads its settings into `bdox` (`+0x40`, `RumbleSettings`, `Resources.Load`).
  - `Start` only subscribes: three settings callbacks (`lcg(string)`, `lch(float)`, `lci(bool)`, through `pp`) and `lcj(RagdollResetFinishedEvent)` on the bus (`buv.qzx`). `OnDestroy` stops its pad (`lcc(null)`) and unsubscribes. Neither touches `bdor`.
  - The requests `lce(Pulse, float, bool)` and `lcf(Vibration, float)` are static. Outside the physics step they call `bdor.Accept`. Inside it, `lcf` queues into the static `bdos` (drained by `Rumble+__c.lby`, which calls `lcf` again), and `lce` defers through `Rumble+bay` closures that call `lce` again. Either way the request lands on whatever `bdor` is when it's played: player 1's.
  - Callers of `lce`: `RagdollController` (and its nested `ji`/`jh`), `RagdollPoser`, `RagdollPart`, `SegmentSki`, `Pole`, `CustomContactFriction.hbe`, `UICursor`. Of `lcf`: `CustomContactFriction.hbe` (skids, carves, grinds).
  - Rewired's `ReInput.ControllerHelper` has three `GetLastActiveController`: `()`, `(ControllerType)` and a generic `<T>()`. Looking it up by name and no parameters is ambiguous, so the mod picks the non-generic one returning `Controller`. Its other callers: `qa.LateUpdate`, `ss` (5 methods), `NetManager.Update`, `MainMenu`; a few calls a frame.
- What the mod does during a splitscreen game:
  - Each joined player gets a copy: a new GameObject `Splitscreen rumble (P2)` with a `Rumble` whose `bdox` is the game's settings object. Its `Start` subscribes it to the game's rumble options like the original.
  - Prefix and finalizer on `Rumble.Update` note whose Rumble is updating. A prefix on `GetLastActiveController()` answers with that player's pad (`Controllers.PadFor`, null for a player without one) while one is.
  - Prefixes on `lce` and `lcf`: a request from a joined rider's code (`InputRouter.Current > 0`, main thread) is held. Once a frame, `Rumbles.Frame` plays them with `bdor` set raw to the rider's copy, then puts the game's back. Continuous vibrations are kept at their strongest per frame, as `Accept` does.
  - Player 1's requests, and ones from no rider's code (menus), take the game's path to the game's Rumble, which now plays on player 1's pad only. A player 1 on the keyboard gets no rumble on anyone's pad.
- Things to watch for in the test:
  - Every Rumble listens to `RagdollResetFinishedEvent`. A respawn may quiet every player's rumble for `respawnQuietTime`, not only the respawning player's.
  - `Rumble.Update` has a branch for `bdpb` (`+0x52`, set by `lci(bool)`, one of the game's settings) that looks up a text object. If that setting is on, the copies may throw there every frame (an exception from `Rumble.Update` in the log).

**Gamepad reconnects** (`Controllers.cs`).
- Rewired takes a disconnected joystick off its player. With auto-assign off (the mod turns it off), it gives it to no one when it comes back, and `PressedFreePad` saw a free pad.
- Every 0.25 s `Controllers.Frame` checks that each rider's joystick id is still on its Rewired player (not merely connected: a pad that reconnects between two checks is off the player either way). If not, the rider waits for a pad.
- `Controllers.Reclaim(pad)` runs before `RequestJoin`. A free pad pressed while someone waits goes to the rider it belonged to (same `hardwareIdentifier` and `deviceInstanceGuid`), else to the rider who has waited longest. It joins as a new player only when no one waits.
- No Rewired events: subscribing needs a delegate conversion, which is class injection.

**Build check** (`Plugin.cs`). At load the plugin reads `buildid` from `steamapps\appmanifest_4314170.acf` (two folders above `Paths.GameRootPath`) and compares it with `Plugin.GameBuild` (27195833). The same build logs one info line; another logs a warning that names both builds. The check only reads the file.

**Checked offline** (interop assemblies, no game): `Rumble` has one static `Rumble` field (`bdor`) and one `RumbleSettings` field (`bdox`). There's one static `void (Pulse, float, bool)` (`lce`) and one `void (Vibration, float)` (`lcf`). The manifest regex reads 27195833.

**Needs a local test:**
1. Close the game, run `mod\build.ps1`, start the game, PLAY > SPLITSCREEN, join a second gamepad.
2. The log has `game build 27195833, the one this mod was written for` and `rumble: each player's gamepad rumbles for their own rider (Rumble.bdor, settings bdox, requests lce and lcf)`. After the join: `rumble: player 2 has their own copy of the game's Rumble, playing on their own gamepad`.
3. Player 2 crashes or lands hard: only player 2's pad rumbles. Same for player 1. Player 2 skids or carves: player 2's pad. Pressing buttons on one pad must not move the other's rumble to it.
4. Turn rumble off in the game's options: neither pad rumbles.
5. Turn player 2's pad off or unplug it. The log has `player 2's gamepad ('…') disconnected; …`. Turn it back on and press a button: `controllers: '…' -> player 2` and `player 2 has their gamepad back`, with no new player. Then try a different free pad while player 2's is off: it goes to player 2.
6. Watch for exceptions from `Rumble.Update` and for everyone's rumble going quiet when one player respawns.

## Third play test: lifts, lights and lift prompts (session 8; play-tested except player 1's seat prompt)

**Report** (two Xbox 360 pads; player 1 on keyboard and mouse, Joyosa Park):
- Player 2 couldn't see a lift until player 1 came closer.
- The prompts to sit down, get off and switch POV on a chairlift showed in the middle of the screen, not in player 2's half.
- Player 2's prompt showed keyboard buttons, though player 2 played with a pad.
- Lights far from player 1 didn't come on for player 2.
- Bad stutter. Cause: the laptop was on battery. Measured on battery with probe `stutter` (40 s): 47.6 ms a frame on average; `MjScene.FixedUpdate` 21.5 ms a frame; `RiderStatics.Apply` 2244 calls and 3.7 ms a frame, with the IL2CPP heap growing 3.2 MB/s; the session's new hooks (rumble, pad checks) under 0.1 ms each. The slow frames had no GC in them and were outside the mod's code.

The rest was found by reading the game's code (scratchpad disassembly and xref tools, no game running) and the play test's log.

**Lift lines (`Lifts.cs`).** `LiftLine.cls()`, called from `Update` every frame, measures from `vjt` (player 1's FollowCam, from `pp.ibi()`) to the line's bounds `vjn` (`Bounds`, at `0xE8`):
- Past `vjo` (`0x100`) the line's renderers (`vjm`) are turned off and `Update` and `LateUpdate` return early (flag at `0xA1`), unless `clt()` says otherwise. This is why player 2 couldn't see lifts.
- Past `vjp` (`0x104`) it sets `vjr` (`0x10C`). `clp()` then skips every other frame (`(frame + vjs) & 1`).
- `vjq` (`0x108`, per carrier, from `vjt`) is the pause distance that session 7 already handled.
- A distance of 0 or less means "no limit" for all three.
- Fix: the `Update` prefix now does this for each of the three. When a joined camera is within that distance, the distance is 0 for that update, and the finalizer puts it back.
  - `vjo` and `vjp` are measured to the bounds, exactly as the game does: read raw as centre and extents.
  - `vjq` is still measured to the line between the stations, plus 30 m.
  - The joined cameras' positions are read once a frame.
- `LiftLine.clx(bool)`, which shows each carrier, doesn't use the camera.
- Log: "lifts: lift lines near a joined player show, update every frame and keep their chairs moving (vjo at 0x100, vjp at 0x104, vjq at 0x108, bounds vjn at 0xE8)", then "a joined player is within a lift line's vjo distance …: it shows for them …" once per distance.

**Lights (`Lights.cs`, new).** `DynamicLight.Update` counts its timer `vig` (`0x60`) down and checks every 0.1 s, if the time of day (`EnvironmentManager.hpl()`) is between `minTime` and `maxTime`:
- `ckf()` (its one instance `bool()`) keeps a transform `vih` (`0x68`, refreshed from `pp.ibi()` only when it is null or destroyed). It measures this light's distance to it into `vik` (`0x78`).
  - Nearer than `vic` (`0x54`): full intensity.
  - Up to `vib` (`0x50`): fades over `vid` (`0x58`).
  - Farther: returns false.
- `SetActive(on)`: on is `ckf() && (!vim || vin < limit)`. `vin` (`0x84`) is a rank that a static sort of all lights (`vho`, comparison `vhp`) gives by distance, and the limit is a static int.
- Fix: a prefix on `ckf` finds the nearest player's camera (FollowCam transforms, read once a frame).
  - If that is a joined player's camera, the prefix writes that camera into `vih` before the check, raw with IL2CPP's write barrier (`Refs.WriteRef`), and a finalizer writes back what was there.
  - So each light turns on and fades by the nearest player, and the ranks are by that distance too. The limited lights' budget is shared between the players.
- Log: "lights: DynamicLight.ckf measures from the nearest player's camera in splitscreen (camera vih at 0x68)", then "a light is nearest player 2's camera: …" once.

**The lift seat prompt (`Prompts.cs`).** `kb` (`Grabber`, `in` and `kb` are the parts the game adds to the local rider) is the lift seat part, not a knockout camera as these notes said before.
- It holds the seat carrier it rides (`ka`: `seats`, `seatRange`, static `WithSeats`) in `yye`/`yyq`, and the prompt's text `yyx` (TMP_Text) and background `yyy` (Image).
- `kb.fvt()` makes the text with `UIManager.qwz(kb.transform, …)` (a screen-wide overlay canvas under the rider). It then adds the background as the text's sibling.
- `kb.Update` (the same code as `kb.hlc` and `kb.hep`) builds the text with `bxo.sbs` glyph tags and `FollowCam.gjl`/`gjo` (POV). It sets the text with `bxo.sbt` and shows or hides it through `yyx.transform.parent.gameObject`, like the skis menu.
- Fix: the skis menu's framing is now a list of overlays: the skis menu, and the seat prompt.
  - The seat prompt is found as the one TMP_Text field of a rider part type that also holds a type with a static `WithSeats`. Offline, that is only `kb.yyx`.
  - Each overlay's item is read raw each frame. If the game makes a new one, the new one is framed.
- Log: "prompts: kb.yyx is a rider's lift seat prompt (TMP_Text); …", "player N's lift seat prompt sits in their part of the screen".

**Player 2's keyboard buttons.** The play test's log has no "button glyphs in player 2's texts …" line and no "player 2's grab prompt …" lines, so neither glyph fix ever changed anything for player 2. The log's controllers line: "keyboard and mouse and 'Xbox 360 Controller' -> player 1", and the second pad joined as player 2.
- `bxo.sbs` builds the tag from encrypted string pieces. It has no player or device check. Rewired's glyph component, which `bxo.sbt` adds to the text, picks the glyph from the tag's player, and a tag without one means player 0.
- So the tags for player 2 named player 0. Either `kb.Update` didn't run as player 2 when it built them, or the tag isn't spelled as the fix expects (`rewiredElement`, matched case-sensitively until now). Not known yet; probe `prompts` shows what `bxo.sbs` returns and each rider's prompt texts.
- Fix: a second hook, a prefix on `bxo.sbt(TMP_Text, string)` (the input class's one static method with those parameters). When the text has glyph tags, they name the player whose code runs, or else the rider the text sits under (found by walking up its parents to a rider's root). The tag match is now case-insensitive.
- Log: "prompts: bxo.sbt sets texts with button glyphs; …", then "button glyphs in a text under player 2 show Rewired player 1's controls".
- Why player 2's grab prompt was never found (`Grabber.xvv` stayed empty or destroyed all session) is also open; probe `prompts` shows it.

**Probes:** `prompts` (each rider's grab prompt, seat prompt and skis menu, their texts and canvases, each Rewired player's last active controller, and `bxo.sbs("Jump", null, null)`), and `farlights` (lights within 150 m of a camera with their distances and state; each lift line's three distances, each camera's distance to its bounds, and whether it shows). Both only read.

**Checked offline** (scratchpad `newcheck.ps1` over the interop assemblies): each lookup finds exactly one member: `DynamicLight.ckf` and `vih`; `LiftLine.vjo`, `vjp`, `vjq` (floats with native fields) and `vjn`; `kb.yyx`; `bxo.sbt` and `bxo.sbs`. The mod and both probes compile.

**Needs a local test** (`mod\build.ps1` with the game closed; two pads, player 1 on a pad or the keyboard):
1. At load the log has the "lifts:", "lights:" and both "prompts: bxo…" lines, with no warnings from `Lifts`, `Lights` or `Prompts`.
2. Player 2 rides far from player 1 (opposite ends of Joyosa Park): the lifts near player 2 show and their chairs move smoothly. Night: the lamps near player 2 are lit. `probe\build\run.ps1 farlights` lists them.
3. Player 2 grabs a chair and sits: the sit, get-off and POV prompts are in player 2's half, with pad buttons. Player 1's are in player 1's half. Run `probe\build\run.ps1 prompts` while player 2 sits, and keep the output.
4. Player 2's grab prompt: does it show over the chair, with player 2's button? `prompts` shows whether player 2's Grabber has one.
5. Leave player 2 (F10) and end the session: player 1's prompts and the lifts still work; no exceptions.

**Test result (fourth play test, same evening; two pads, player 1 on the keyboard).** "p2 on the chairlift working good". The log:
- At load: the "lifts:", "lights:" and both "prompts: bxo…" lines, with no warnings or errors.
- In the session: "prompts: kb.yyx is a rider's lift seat prompt (TMP_Text); …".
- Player 2 came within each of a line's distances: `vjo` 100 m (the line showed), `vjp` 200 m (it updated every frame) and `vjq` 60 m (its chairs kept moving).
- "lift seats 'chair': 4 shadows shared between 2 players (player 1: 2, player 2: 2)".
- "player 2's grab prompt faces their own camera …" and "… shows Rewired player 1's controls". This time player 2's Grabber had a prompt; why it had none in the third play test is still unknown.
- "button glyphs in player 2's texts show Rewired player 1's controls": the tag postfix in rider code did it. The `bxo.sbt` fallback never logged, so it wasn't needed here.
- "player 2's lift seat prompt sits in their part of the screen".
- Not tested yet: lights (no "a light is nearest player 2's camera" line). The lights only check during their set hours (`minTime`-`maxTime`, probably evening and night). Also player 1's seat prompt, since player 1 didn't sit on a lift.
- Later the same run: "I tried the lights looked good and saw the p1 seat prompt". The log has "a light is nearest player 2's camera: it turns on and fades by their distance".
- Player 1's seat prompt: not tested after all (the user may not have sat player 1 on a lift). The log has no "player 1's lift seat prompt sits in their part of the screen", which fits that. If player 1's prompt shows in the middle of the screen, run probe `prompts` while player 1 sits: it lists every `kb` and `in` on each rider, in case the one on the root isn't the one in use.

## Player 2's grab prompt showed Q and E (session 8, continued; checked in the game with a probe)

**Report:** after the lift fixes, player 1's seat prompt was fine, but player 2's grab prompts (on a pad) still showed Q and E, player 1's keyboard keys.

**Probe `prompts`** (extended to list Rewired's glyph components, run in the user's game):
- Each rider's `GrabPrompt(Clone)` has one glyph, `Canvas/Glyph` (`UnityUIPlayerControllerElementGlyph`, no options asset). Player 1's had `_actionName` `RightGrab`, player 2's `LeftGrab`. Both had `_playerId` 0.
- Rewired player 0: keyboard and mouse, no pad. Rewired player 1: one pad, no keyboard. Players 2 and 3: nothing.
- `bxo.sbs("Jump", null, null)` returns `<rewiredElement playerId=0 actionName="Jump">`. The skis menu's and the seat prompt's texts for player 2 had Xbox 360 sprites, so the tag fix works.
- Rewired's `Player.ControllerHelper.GetLastActiveController()` can't be called through the interop (`ExecutionEngineException: Invalid call`). The probe lists each player's pads instead.

**Cause:** `WorldPrompt.lyv(int)`, which session 7 took for the glyph's player setter, sets the glyph's action:
- It calls the glyph's virtual getter and setter at vtable slots `0x348`/`0x358` (the getter only to skip an equal value).
- `Grabber.Update` has the same code inlined, with 7 or 8 depending on which hand is nearer: the left and right grab actions. It has no caller of its own, which is why the call list showed none.
- So the mod's `lyv(1)` set player 2's prompt to action 1 for a frame, the Grabber put back 7 or 8, and `_playerId` stayed 0. The log's "player 2's grab prompt shows Rewired player 1's controls" was wrong.

**Fix (`Prompts.cs`):**
- Find WorldPrompt's one native field of type `UnityUIPlayerControllerElementGlyph` (`glyph`), and the glyph's own serialized `_playerId` (Rewired's name, an int with a native field).
- Each frame, for every rider including player 1, read the glyph raw and write `_playerId` = `InputRouter.PlayerFor(k)` if it differs.
  - Player 1 counts too: while another rider has the keyboard, player 1 is another Rewired player.
  - When the session ends, player 1's glyph goes back to 0.
- The `lyv` call is gone.
- Log: "player 2's grab prompt shows Rewired player 1's controls (it showed player 0's)". Warnings if the glyph field or `_playerId` isn't found.

**Tried in the running game** with probe `grabglyph`, which sets the glyphs as the fix does: player 2's went from 0 to 1. Player 1's stayed 0. The user then saw pad buttons on player 2's grab prompt.

**Needs a local test** (`mod\build.ps1` with the game closed): player 2 on a pad near a chair or skis. The grab prompt shows pad buttons (bumpers or triggers), not Q and E. Player 1 on the keyboard still sees Q and E. The log has the line above once.

## Powder tracks far from player 1 (session 8, continued; built, installed and tested with probes)

**Request:** make powder work further away from player 1. The user had seen player 2 ride powder about 500 m away "without sinking or leaving tracks" (second play test, session 6).

**The snow painter** (`TerrainPainter`, build 27195833, from disassembly):
- Fields: tile resolution 0x20 (512), tile pool size 0x24 (64), `windowDim` 0x28 (16), window map `wdo` 0xA0 (`float[windowDim²]`, allocated in `Awake`).
- `dfg()` makes, on first use, the tile atlas at 0x88 (a RenderTexture array, 512 × 512 × 64, RGBA8, about 64 MB), compute buffers, and the window map texture `wdn` at 0x98 (`windowDim²`). It also sets them as global textures.
- `dgu()` uploads `wdo` into `wdn` and sets a global vector: the window's origin (x, z), the cell size and `windowDim`. The shaders read the window's size from there, so they follow a bigger window.
- `dfw()` walks the carvers' rectangles and calls `dgs(Vector2Int cell)` for every cell they touch.
  - `dgs` returns the cell's tile from `wdr` (`Dictionary<Vector2Int, dx>`) or takes one: a free one (`[tile+1Ch] == 0`) or the oldest (`[tile+20h]`) not used this frame (`[tile+28h]`).
  - It doesn't check the window: skis carve tiles wherever they go. `dgt` dispatches the carving for each tile.
- `wdx` is the window's origin in cells of 16 m. `wde` (32) isn't the cell size; probe `window` used it as one at first.
- `dge(pos)` is the map's powder amount: 0.40 nearly everywhere off piste and 0 on groomed runs (probe `powdermap`). `dgc(pos, out h)` is the snow height. `dgl(pos, out dw)` is about terrain data, not tiles.

**What the window does** (A/B test, same slope at (-132.5, -324.5) in Joyosa Park, 8 m of drop over 32 m, player 2 about 600 m from player 1, probe `powderslide`; the level reloaded between the two with probes `powderwindow`, `tomenu` and `nav.sh`):

| | Game's window (16 cells) | Mod's window (64 cells) |
|---|---|---|
| Player 2's cells | outside the window, with tiles (38 → 48 in use) | inside the window, with tiles (42 → 64 in use) |
| Speed at 1, 5, 10, 15 s | 18, 37, 26, 16 km/h | 18, 38, 26, 17 km/h |
| Hips above the snow | 1.19 → 0.95 m | 1.18 → 0.96 m |
| Screenshot | legs gone below the knees into smooth snow, no trench | two deep trenches behind the rider |

- So the window only decides which tiles are drawn. The session 6 note that outside it "powder rides like packed snow" was wrong.
- Not tested: riding again over your own old tracks outside the window.
- Player 1 on the same slope: similar speeds and depth. The friction step's powder flag (`baaw`, "a ski is in deep snow") stayed 0 for both players there, so it isn't something player 2 is missing.
- The first try picked the steepest powder spot: a 108 m drop over 32 m, where player 2 hung 4.5 m above the snow and didn't move. The probe now looks for about 8 m over 32 m, with powder 16, 32 and 48 m downhill, within 120 m of player 1's height, or uses a fixed spot.

**Fix:** a bigger window in splitscreen games (`SharedSnow.cs`, `Plugin.cs`):
- New setting `PowderWindow`: 64 cells (1024 m) by default, from 16 to 128.
- A prefix on `TerrainPainter.Awake` sets `windowDim` before `Awake` allocates `wdo`, only when `Mode.On`. The painter is made with the map, after SPLITSCREEN is picked; there is none at the main menu.
- The centring from session 6 reads `windowDim`, so the riders now all fit while they are within 960 m of each other (1024 m less 32 m on each side).
- Log: "snow: the powder window is 64 cells of 16 m (1024 m) in this game; the game's is 16". Probe `window` showed a 64 × 64 window map and both riders inside it, 533-600 m apart.
- Frame times with player 2 596 m away: 12.8-12.9 ms on average, p95 20.8 ms. With the game's window earlier this session: 13.4 ms on average, p95 20.8 ms. No measurable cost.
- Limit: the tile pool is still 64 for all riders together. Once it is full, `dgs` reuses the oldest tile not used this frame, so with more riders old tracks fade sooner. This comes from reading the code; it wasn't timed. The pool size (0x24) could be raised in the same prefix, at 1 MB of video memory per tile.

**README screenshot:** `docs/images/four-players.jpg` is new: four players, each in their own outfit, side by side on that slope with their tracks (probes `outfits4` and `quadshot`; 2560 × 1440, saved at 1600 × 900).

**A probe broke a rider's clothes (not a mod bug in play):**
- `Gear.Wear(k, outfit)` with the outfit player k already wore, while k's garment mesh was shared with another player, left k with no jacket and no torso.
- `Cloth`'s `Protected` lets go of the shared mesh, and the game's dress method doesn't build it again for the same outfit. A different outfit afterwards didn't bring it back in that level.
- The player menu never does this: `Menus.Choose` checks `Gear.Same` first. Only probe `outfits4` did, before it checked too. A check in `Cloth.Frame` (skip an outfit the copy already wears) would rule it out.

**Probes added:**
- `window`: the painter's sizes, origin, tiles in use and which riders are in the window. `slide` now uses `windowDim`.
- `powdermap`: a character map of `dge` around player 1.
- `powderslide`: respawns rider `K` on a powder slope far from player 1 through spawn point `Pick` (moved there and put back), then logs speed, depth, powder flag, cell, tile and distance every 0.5 s for 15 s.
- `powderwindow`: sets `PowderWindow` for this run only (not saved); the next level loaded takes it.
- `closemenu`: closes a player's menu (a test player's outfit picker covers their view).
- `outfits4`: gives each joined player a different saved outfit.
- `quadshot`: respawns every rider side by side on the slope, facing downhill, and saves a screenshot 5 s later.

## Play test: rumble per gamepad (session 8, after the powder window)

The user played with two gamepads: each pad rumbled for its own rider (`Rumbles.cs`, session 7). Not reported on: gamepad reconnects, a respawn quieting the other player's rumble (`RagdollResetFinishedEvent`), and the powder window.

## Installing without building: `install.ps1`, `install.sh` and `mod/release.ps1` (session 9; tested on fake game folders, and a clean install in the game)

**Where Jibbers players get mods (2026-12-13):**
- **mod.io**, through the game's own Mods menu. It has only content: skins, models, clothing, poses, maps, characters, tweaks and movesets. The game wouldn't load a DLL from there.
- **[JibbersModLoader](https://github.com/jaxoncarelos/JibbersModLoader)** for code mods:
  - a `version.dll` loader beside `Jibbers.exe`, with its own C# SDK on .NET 8 (not BepInEx, Il2CppInterop or Harmony);
  - an in-game catalog (Options > Mods) with signed automatic updates;
  - about 15 mods, among them Rumble, ChairLift and Hank Mod Pack (which has a join-spawn part).
- **Its catalog:**
  - It is curated: mods arrive as source through a "Submit a mod" issue, become a pull request into that repository, and are published when the maintainer merges them.
  - Only plain C# built from its template is accepted, under GPL-3.0-only.
  - Its list of checked game builds includes 27195833, the one this mod targets.
- **Porting to it:** this mod has 29 Harmony patches in 15 files. Most of them would become typed detours there, since its simpler hooks take only methods that return nothing or a bool and have at most two non-float parameters, 12 per game. `docs/LOADER-PORT.md` maps each patch and dependency to the SDK and recommends not porting now:
  - it would be a rewrite of about 11-16 sessions;
  - the loader starts mods too late for the fourth Rewired player;
  - the cost of several hundred detours, and two mods' detours on one method, are untested.

  If a port is wanted, it starts with a one-session spike that answers those questions first.
- **Its claims and our tests:**
  - Its README says BepInEx and MelonLoader fail on this game. BepInEx be.793 works here once `UnityLogListening` is off (session 2).
  - Nobody has tried running it alongside BepInEx.
  - Its first start downloads its catalog and .NET runtime from GitHub, so testing with it means the game process goes online. Ask the user first.

**The BepInEx download:**
- URL: `https://builds.bepinex.dev/projects/bepinex_be/793/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793%2Bdbc82f0.zip`, 34,339,235 bytes.
- SHA-256: `5B63D7D0E92A2448CCD13B738FF95FF1CC1026C6D718555D4DF8E6C824953AC4`.
- All 228 files in it match the copy installed on this PC that the mod was developed on.
- The zip has no `BepInEx\config`, so extracting it over an install keeps the settings. `BepInEx.Core.dll` reports ProductVersion `6.0.0-be.793+dbc82f05…`, which the installer checks.

**`install.ps1`** (repository root; runs under `irm … | iex`, as a script block, or with `-File`):
- **Finding the game:** it looks in Steam's libraries (the registry's SteamPath and `libraryfolders.vdf`, then `appmanifest_4314170.acf` for the folder name). `-GameDir` and `JIBBERS_DIR` override that.
- **Checks:** it refuses while `Jibbers` is running.
- **BepInEx:**
  - When `BepInEx\core\BepInEx.Unity.IL2CPP.dll` is missing, it installs BepInEx from the URL above after checking the hash.
  - It refuses when the folder has a `winhttp.dll` but no BepInEx.
  - When BepInEx is already there, it warns if the version isn't be.793 and keeps it.
- **The setting:** it writes `UnityLogListening = false` into `BepInEx.cfg`. It creates the file if needed, replaces the value if the key is there, or adds a `[Logging]` section otherwise. The file is written as UTF-8 without a BOM, with CRLF line endings.
- **The plugin:** it unpacks the release zip, replaces `BepInEx\plugins\JibbersSplitscreen\`, and warns when Steam's build id differs from `gameBuild` in the zip's `release.json`.
- **Other loaders:** it warns when there's a `version.dll`, which is probably JibbersModLoader.
- **Switches:** `-Disable` renames `winhttp.dll` to `winhttp.dll.disabled`, and `-Enable` or installing renames it back. `-Uninstall` removes only the plugin folder.
- **Errors:** they print one red line. Under `iex` it never calls `exit`, which would close the player's window.

**`mod/release.ps1`:** builds with `build.ps1 -NoInstall` and stages `obj\release\BepInEx\plugins\JibbersSplitscreen\`: the DLL, README.md, LICENSE and `release.json`, holding the version and game build from `Plugin.cs` and the BepInEx version. It zips that to `mod\bin\JibbersSplitscreen.zip` with `ZipFile.CreateFromDirectory`, so the zip's paths use `/`. With `-Publish`, it first checks that `gh` is there, that nothing is uncommitted or unpushed, and that tag `v<Version>` is new. Then it runs `gh release create`.

**`install.sh`** (Linux and Steam Deck, where the game runs through Proton; `curl … | bash`, options after `bash -s --`):
- **Same steps as `install.ps1`:** the same Windows BepInEx zip and hash, the same config edit (CRLF, as BepInEx itself writes under Wine), the same switches and refusals.
- **Finding the game:** Steam's own folders (`~/.steam/steam`, `~/.steam/root`, `~/.local/share/Steam`, Flatpak `~/.var/app/com.valvesoftware.Steam/…`, Snap `~/snap/steam/…`), the `"path"` entries in their `libraryfolders.vdf`, then `appmanifest_4314170.acf`.
- **Unpacking:** with `unzip`, else `bsdtar`, else `python3 -I -m zipfile`. Downloads use `curl`, else `wget`, and the hash `sha256sum`, else `shasum`.
- **Checks:**
  - "is the game running" is `pgrep -f Jibbers.exe`;
  - the BepInEx version is read by finding `6.0.0-be.793` in `BepInEx.Core.dll`.
- **Proton:** it loads BepInEx's `winhttp.dll` only with the launch option `WINEDLLOVERRIDES="winhttp=n,b" %command%`. The script prints that instead of editing Steam's `localconfig.vdf`. With BepInEx off (`winhttp.dll` renamed), the option can stay, and Wine uses its own winhttp.
- **Safe to pipe:** everything runs from `main "$@"` on the last line, so a download cut short runs nothing.

**`install.sh` tests:**
- **Where:** WSL Ubuntu 24.04 (bash 5.2, no `unzip` or `bsdtar`, so the `python3` path), with a fake `HOME` holding a Steam folder, a `~/.steam/steam` symlink and a second library whose path has a space.
- **What passed:**
  - Every case from the PowerShell list.
  - An unknown option and `--help`.
  - The game-build warning, after changing the manifest's `buildid`.
  - Piping into `bash -s` with and without options.
  - The wrong-hash copy: nothing written, no temp folder left.
- **Git Bash:** with `unzip` and `JIBBERS_DIR`, it installed the same 228 BepInEx files.

**Tests (PowerShell 5.1 and 7, on a fake game folder in the scratchpad holding only a `Jibbers.exe`):**
- **Fresh install:** downloaded BepInEx, checked the hash, extracted it, wrote the config and installed the plugin from the local zip.
- **Repeat runs:**
  - Running it again kept BepInEx and replaced the plugin.
  - `-Disable` and `-Enable` worked, each twice in a row.
  - Installing while BepInEx was off turned it back on.
- **Config file:**
  - A full CRLF `BepInEx.cfg` with `UnityLogListening = true` became `= false`, still all CRLF and with no BOM.
  - A config without the key got a `[Logging]` section.
- **Refusals:**
  - two switches at once;
  - a folder without `Jibbers.exe`;
  - a zip that isn't a release;
  - a foreign `winhttp.dll`;
  - a wrong BepInEx hash (with a copy of the script whose hash was changed): nothing was written, and no temp folder was left.
- **Warnings:** `version.dll` gave its warning.
- **No release yet:** downloading the latest release reports "there's no release … yet". Piped into `iex` in both 5.1 and 7, the error left the shell open.
- **Real game:** `-Enable` only, as a script block. It found `C:\Program Files (x86)\Steam\steamapps\common\Jibbers` through Steam, said BepInEx is already on, and changed nothing (the folder's file times were compared).
- **release.ps1:** packed 0.2.0 for build 27195833 (four entries: the DLL, LICENSE, README.md, release.json). It was not published.

**Clean install on the laptop (session 9, continued; the user allowed it):**
- **Setup:** the game's BepInEx install was moved aside into `steamapps\common\Jibbers-bepinex-backup`: `BepInEx`, `dotnet`, `winhttp.dll`, `doorstop_config.ini`, `.doorstop_version` and `changelog.txt`, 2,234 files. That left plain Jibbers.
- **Install:** `install.ps1` was downloaded from the PR branch's raw URL (identical to the file in the repository) and run as a script block with `-Zip mod\bin\JibbersSplitscreen.zip`. It downloaded BepInEx, checked the hash, wrote a new `BepInEx.cfg` holding only `UnityLogListening = false`, and installed the plugin.
- **First start (`restart.ps1`):** no crash.
  - BepInEx logged "Generating interop assemblies" and generated 161.
  - The prebuilt DLL loaded and found every member it looks for by signature.
  - Rewired went from 3 to 4 players, and "added SPLITSCREEN to the PLAY menu" came about 80 s after the start.
  - No warning or error lines, and no "Class::Init signatures have been exhausted".
- **So:** writing the setting before BepInEx's first run is enough. The players' install needs no first start to make the config.
- **Second start:** with SplitProbe built against the fresh interop, `nav.sh` went PLAY > SPLITSCREEN > Joyosa Park and joined player 2. The log showed:
  - the lift seats shared 2 and 2;
  - the friction passes per rider;
  - player 2's grab prompt on their own camera and controls;
  - no warnings or errors.
  
  Screenshot: two halves, P1 and P2, with player 2's outfit menu open.
- **Restore:** the test install was deleted and the original moved back: 2,234 files, the same `BepInEx.cfg` and `jibbers.splitscreen.cfg` (hashes compared), the same plugins. The backup folder was removed. `obj\refs.rsp` was deleted so the next build lists the restored interop again.

**Release v0.2.0 and the one-liner from `main` (session 9, after the merge):**
- **Release:** `mod\release.ps1 -Publish` created v0.2.0 on `main` (4fe6133), with `JibbersSplitscreen.zip` (100,823 bytes). `releases/latest/download/JibbersSplitscreen.zip` serves that same zip, and its `release.json` reads 0.2.0, build 27195833, be.793.
- **One-liner on the laptop:** Windows PowerShell 5.1, given `irm …/main/install.ps1 | iex` as if typed at its prompt, worked on the real game (game closed):
  - it said BepInEx was already installed and downloaded the latest release;
  - the plugin folder then held the release's four files, with the DLL identical to the release build;
  - `BepInEx.cfg` and the other plugins were unchanged.

  Running the same text with `-EncodedCommand` also worked.
- **The bare `-Command` form fails here:** `powershell.exe -NoProfile -Command "irm …/install.ps1 | iex"` stops with `iex : At line:1 char:7 + param( … Missing ')' in function parameter list`. It is repeatable, and nothing is installed. It fails the same way:
  - from Claude's sandboxed shell;
  - from a PowerShell 7.6 Terminal-panel tab outside the sandbox;
  - with `JIBBERS_DIR` pointing at a folder that doesn't exist, so the game folder plays no part.
- **What doesn't fail:**
  - anything added to that command line: `; 'x'` after it, `try { … }`, `-NoExit`, `-ExecutionPolicy RemoteSigned` or `Unrestricted`;
  - `(irm …) | iex`, `iex (irm …)`, `(iwr -UseBasicParsing …).Content | iex`;
  - a local copy through `Get-Content -Raw | iex`.
- **What was ruled out:** in that form `irm` passes one string of 12,801 characters to `iex`, and `Parser.ParseInput` finds no errors in it.
- **Not found:** the cause. The reported `char:166` doesn't fit the 88-character command, so 5.1 seems to run more than it was given.
- **Not testable here:** starting it through `cmd.exe`, `Start-Process`, or `-ExecutionPolicy Bypass` with this command. This laptop refuses those launches ("Access is denied").
- **The user's own tests:**
  - They pasted the one-liner into Windows PowerShell opened from the Start menu. It worked.
  - In Command Prompt, with `JIBBERS_DIR` set to a folder that doesn't exist, they ran `powershell -c "irm …/install.ps1 | iex"`. Windows refused to start it ("Access is denied."), twice.
  
  So the refusals come from something on this PC, not Claude's sandbox. Whether `cmd` users hit the parse error is still unknown. The user judged it minor: the README's way works.
- **For players:** typing the one-liner at a PowerShell prompt, as the README says, works. If a player reports this parse error from `powershell -c "…"`, have them use `iex (irm …)` instead.
- **Another session used the game at the same time:** it started the game at 9:07 PM, between two of these runs. That run loaded the release DLL and picked SPLITSCREEN. It isn't the cause of the parse error, which needs no game. A second one-liner run, at about 9:10 PM, reinstalled the same release files.

**Not tested yet:**
- The game on Linux or Steam Deck. Nobody has run the mod or BepInEx under Proton, and there's no Linux PC with the game here.
- BepInEx together with JibbersModLoader.

**Also:** a comment in `Plugin.cs` had `steamapps\a` turned into a BEL character. It now reads `steamapps\appmanifest_4314170.acf`.

**Changes on this PC (session 9):**
- BepInEx be.793 was downloaded seven times: into the scratchpad for the hash, by the PowerShell and Linux fresh-install and wrong-hash tests (the Linux ones in WSL's /tmp, removed afterwards), and by the clean install in the game. The installers' temp folders were removed.
- The game folder was not changed by the fake-folder tests. The clean-install test moved its BepInEx install aside and back, as described above.
- `mod\bin\JibbersSplitscreen.dll` and `JibbersSplitscreen.zip` were built. They are ignored by git.
- The game's `BepInEx\plugins\JibbersSplitscreen` now holds the v0.2.0 release (DLL, README.md, LICENSE, release.json) instead of a `build.ps1` build. The next `mod\build.ps1` replaces the DLL; the other three files are ignored by BepInEx.

# Session 10: joined players pick their character

**Status: built, installed and tested in the game** (2026-12-13), with probes and with keys sent to the game through the F8 testing aid. No gamepad was connected. Everything stayed in singleplayer: no networking code, no online servers, no Defender changes.

**Request:** joined players could pick an outfit, but not their character.

## How the game keeps characters

- **The character type** is `ee` (build 27195833): what the character creator saves (face, hair, skin tone, character models such as hats, and body shape values).
- **Saved characters:** `pp.blme` holds them in the game's order, and `pp.baun` holds them by id. `pp.blmf` is player 1's current one.
- **Fields:** `wia` is the name and `whz` the id (getters `blay` and `blax`). `wit` lists the character models, `wid` is the body data, and about 30 floats are body shape values.
- **Each rider has its own copy:** `BaseRagdollController.xyi` (also `blej`) is a copy of its character, not the saved object. At join, `Gear.GiveBody` gives player 2 a copy of player 1's (`evw(ee, false)`).
- **On this PC's save** (probe `charbody`): Character 11, Character 2 and Default. They differ only in look: `wic` (0.5 or 0.283, probably skin tone) and the models (Character 11 has one, a wooden log over the head and torso). Every body shape value was the default on all three.
- **Where the game changes characters:** only on CUSTOMIZE. The phone menu has no CUSTOMIZE (session 6), so in a level player 1 never changes character through the game.

## What the game's character change does (probes `charxref`, `charswap`)

- `BaseRagdollController.ewg(CharacterChangeEvent)` stops the change that is running (the `Coroutine` field `xyh`) and starts the coroutine `ewc(ee)`. The event handler runs for every rider (session 4: its parameter can't go through a patch).
- **Watched** (`charswap` started `ewc` on player 2 and logged postfixes): about 10 frames later the coroutine called `evw(character, true)`, which called `ewa(character)`. Nothing else watched ran: no `evy`, `evz`, `ewb` or `ClothManager.dpo`, and no MuJoCo rebuild. Player 2 then had Character 11's log model, and player 1 was unchanged.
- **Forward scans** (`charxref`):
  - `evw(ee, bool)` → `ewa`, a serialized compare (`bwz.rsx`, `SequenceEqual`) and `ee.din()` (a copy).
  - `ewa(ee)` → `SegmentSki.ekt(ee)`, `evr` (skin colour), `ix.eyl(Color, ee)` and `GearSpawner.ech(ee, jc, Material)`. This is the look.
  - `evy(ee, bool)` → the body shape: `jc.Apply(jw, BodyData)`, `SegmentSki.ejo(ee, float)`, `Pole.ehe`, `ix.eyj(jc)` and others. `jc` keeps sizes of `MjGeom`s, so a shape change would need a physics rebuild.
  - `evz(ee)` → `evy` and `ewa`. `ewb()` → `ee.din()`, `evy`, `GearSpawner.ebx()` and `buv.rab`.
  - `ClothManager.dql(BodyShapeChangedEvent)` → `Array.Clear`, `dpo()` (set up around its rider again) and `doh(hv, bool)` (dress again).

## What was added

- **`Characters.cs`:**
  - `Saved()` lists the saved characters from `pp.blme`, or from `pp.baun` if that's empty. Repeated names are numbered, as for outfits.
  - `Become(k, character)` runs the game's change on rider k, as rider k: it stops the running change and starts the coroutine, as `ewg` does. The coroutine is found by signature (the one method taking `ee` and returning `IEnumerator`), and the `Coroutine` field by type. Without the coroutine it calls `evw(character, true)` directly. Log: "player 2 picked Character 11 as their character".
  - A prefix on `evw` (by name, as `Gear` already used it) keeps a joined rider's look in that player's character when another character comes in. Log: "player 2 keeps their own character when the game changes player 1's (logged once)". It checks `HasUnpatchableParameter` and `ClaimCode` first.
  - Characters are compared by id, as riders hold copies.
- **`Menus.cs`:**
  - Two tabs, CHARACTER and OUTFIT, each ending with Leave game. Left and right switch tabs: the D-pad (`UI Left`, `UI Right`) or the bumpers (`UI TabLeft`, `UI TabRight`, read only if the game has them); A/D or the arrows on the keyboard.
  - The menu opens on CHARACTER, and the current character is marked "current".
  - Picking a character or outfit now leaves the menu open, so a player can pick both. B (Backspace) closes it. Before, picking an outfit closed it.
  - The panel is as tall as the longer tab.
- **Other files:** `Session` records the joining player's character (`Characters.Join`) and forgets it on leave and at the end (`Characters.Forget`). `Gear.RiderOf` is now internal.
- **README:** the features list and the controls table mention characters.
- **`probe/build/keys.ps1`:** focuses the game and presses keys. `keybd_event` with only the virtual key didn't reach the game (Rewired reads raw input). With the scan code it does.

## Tests (Joyosa Park, two players, keyboard on player 2 through F8)

- **At join:** player 2's menu opened on CHARACTER with "Character 2 current" (player 1's). Log: "player 2's menu is open (3 saved characters, 6 saved outfits)".
- **Picking a character** (Up, Enter): "player 2 picked Character 11 as their character". Player 2 got the log model, "current" moved to Character 11, and player 1 was unchanged.
- **The outfit tab** (Right, Down, Enter): "dressed player 2 (picked Outfit 6)" and "dressed player 2's cloth garments". The character stayed.
- **Backspace** closed the menu. After a respawn player 2 still had both.
- **The guard:** `charswap` started the game's change coroutine on player 2 with Default, as player 1's change event would. The log said "player 2 keeps their own character when the game changes player 1's", and player 2 still had Character 11 (probe `chars`).
- **Player 1's change:** the coroutine on player 1 with Default. Player 1 became Default, and player 2 kept Character 11.
- **Leave and rejoin:** the new player 2 started as Default, player 1's character then, marked "current".
- **The keyboard help line** ran to the panel's edges. It's shorter now ("Arrows: choose, tab   Enter: pick   Backspace: done"), and fits.
- No warnings, errors or exceptions in the log.

## Not tested

- **Gamepad:** switching tabs with the D-pad or the bumpers. No pad was connected.
- **Characters with a different body shape, or ski and pole sizes,** from player 1's. On this save all three had the default shape. The game's change may then also call `evy`, which would need a physics rebuild and a cloth refit (`ClothManager.dql`). Or the joined player may keep player 1's shape. To test: make a character with a changed shape on CUSTOMIZE, pick it for player 2, and look for `evy` with `charswap`.
- **Three or four players** picking characters.
- **Player 1 changing character in a level through the game:** the game has no way to.

## Dangers (session 10)

- **`XrefScanner` on `CharacterCustomizationMenu.Edit`** crashed the game.
- **`XrefScanner` on `BaseRagdollController.ewg`** crashed it on the second run, though the first run scanned it. An earlier run never finished `BaseRagdollController+it.MoveNext` (the coroutine's body); that game was gone afterwards. Scans of these methods aren't reliable. Watch them with postfixes instead (`charswap`).
- **Two sessions using the game at once:** another Claude session tested in the same install during this one. `restart.ps1` closes any running game, and probes run in whichever game picks them up. Check for a running game and queued probes before starting.

## Probes added (session 10)

- `chars`: the saved characters, and each rider's copy and which saved one it is.
- `charbody`: every field of each saved character and rider copy, side by side, with differences marked.
- `charxref`: forward scans of the character methods (see Dangers).
- `charswap`: starts the game's change coroutine on rider `K` with character `Pick`, and logs what runs for 15 s.
- `uiactions`: which UI input actions the game has.

## Changes on this PC (session 10)

- The plugin build in `BepInEx\plugins\JibbersSplitscreen` was replaced by `mod\build.ps1` builds with this change.
- The game was restarted several times and crashed twice from probes (scans, above).
- `BepInEx\probe\out` has `charxref-out.txt`, `charxref-out-1.txt` and `charxref-out-2.txt`, and the screenshot `shot.png`.

# Session 11: a game update can't break the base game; a notice on the main menu

**Status: built, installed and tested in the game** (2026-12-13) with probes, on build 27195833: no game update was out to test against. Everything stayed in singleplayer: no networking code, no online servers, no Defender changes.

**Request:** what happens when someone installs the mod on an updated game, and what updating it takes. Then: make sure an update can't break the game itself, and say on the main menu that the mod needs updating, in a way that keeps working after the update.

## What a renamed member does (tested outside the game)

- .NET binds a compiled-in member when it compiles the method that uses it. When the member is gone, the method throws before any of its code runs: `MissingMethodException` for a field (Il2CppInterop makes fields properties) and `TypeLoadException` for a type. Checked with a small program compiled against one assembly and run against a copy with the names changed. A check at the top of the method ("not in splitscreen: return") doesn't help, nor a `try` in the same method. The same read in a helper method, called inside the `try`, is caught.
- A Harmony patch that throws takes the game's method with it in every game: the patched method's replacement stops before it calls the game's code. (From how Il2CppInterop's trampolines work, which catch and log the exception; not tested here.)
- A patch whose parameter has a renamed type (`ref hv __0`): HarmonyX refuses it at `Patch` ("IL Compile Error"), and the game's method stays unpatched and works. The same patch with `ref` of a base type (`ref Base __0` on an `hv : Base` parameter) installs and replaces the argument, before and after the rename. Tested with BepInEx's own HarmonyX, run on the game's bundled .NET 6 runtime: BepInEx's MonoMod crashes on .NET 8 ("Internal CLR error").
- A class whose static setup throws is unusable from then on: every use throws `TypeInitializationException`.

## What was at risk (the build of 19c8813, before this change)

`tools\names.ps1` found these. A game update renaming the name would break each in every game, splitscreen or not:
- `SharedSnow.BeforePaint` (on `TerrainPainter.LateUpdate`) read `TerrainPainter.wet`: the game's snow painting would stop (no powder tracks) with an error every frame.
- `Drones.BeforeHover` and `AfterHover` (on `RagdollSpawner.ftn`) read `RagdollSpawner.yrc`: the drone's spawn point selection would stop.
- `Hooks.BeforeGearApply`, `Gear.KeepPieceOutfit`, `Cloth.KeepOutfit` and `Characters.KeepCharacter` took the outfit or character as its obfuscated type (`ref hv`, `ref ee`): their patches would fail at install. `BeforeGearApply`'s was installed in `Hooks.Install` without a `try`, so the plugin's load would stop there, with only the per-frame and `MjScene.LateUpdate` hooks in.
- `Gear`'s static setup (`setBody = FindSetBody()`) named `ee`: `Gear` would be unusable, and since `Session.End` uses it, `Hooks.Run`'s error handler would throw from its catch block in the per-frame, physics and step hooks.

## What changed

- The four outfit and character patches take `ref Il2CppSystem.Object` and check the object against the type found at run time: `Gear.OutfitType` (`GearSpawner.Apply`'s parameter type) and `Characters.characterType` (the look setter's).
- `TerrainPainter.wet`, `RagdollSpawner.yrc` and the character's name and id fields are read in `[NoInlining]` helper methods called inside the patches' `try`. `Gear.setBody` is looked up on first use.
- `Hooks.Install` installs each part in its own `try` (`Step`), so one that fails leaves the others. `Hooks.Run`'s catch block ends the session inside its own `try`.
- `tools\names.ps1` (`tools\Names.cs`) reads the built DLL's metadata. It lists the obfuscated game names compiled in (21 on this build) and where each is used. It then checks the entry points: patches (42), class setups (34) and `Plugin.Load`. It follows their calls outside catch blocks, including the static setup of each class they use. `mod\build.ps1` runs it with `-Check` and warns; `mod\release.ps1` refuses to pack when it fails. On the build of 19c8813 it reports all of the above; on this change, nothing. It needs a .NET runtime (6 or later) on the PATH.
- `UpdateNotice`: when Steam's build isn't `GameBuild`, a band at the top of the screen says which build the mod was made for, which this is, and where to look for a newer version. It shows while the `MainMenu` scene is loaded, or in every scene if no scene of that name turned up in the first minute. It uses only Unity's UI and TextMeshPro, scene names as strings, and its own postfix on `EventSystem.Update`, and takes the font from any text on screen. The `UpdateNotice` setting turns it off. `Plugin.CheckGameBuild` now returns the build when it differs.

## Tests (Joyosa Park, two players)

- **Build:** "game-update check: no patch, class setup or plugin load uses an obfuscated game name outside a try".
- **Load:** every part installed as before, with no warnings, and "game build 27195833, the one this mod was written for", so no notice.
- **Notice:** probe `updatenotice` installs it as if the game were build 12345678. It showed at the top of the title screen ("Press any button") in the game's font, readable and over the sky, and logged "showing the game update notice on the main menu". It was gone in Joyosa Park.
- **Outfit guards** with the new parameter type: player 2 in another outfit (`outfits4`), then probe `keepguards` ran `GearSpawner.Apply`, `CustomizablePiece.dyu` and `ClothManager.doh` on player 2's rider with player 1's outfit. The log said "player 2 keeps their own outfit when the game changes player 1's", "player 2's ski skin and gear colours stay theirs …" and "player 2's jacket and trousers stay theirs …", and player 2's cloth kept their own outfit. `GearSpawner` and the pieces have no outfit field to read back.
- **Character guard:** `charswap` started the change to Character 11 on player 2. The log said "player 2 keeps their own character when the game changes player 1's", the coroutine's next step ran `ewa("Character 2")`, and player 2 still had Character 2 (`chars`). So the argument replaced through the base-typed `ref` reaches the game's method.
- **Snow:** "snow: first window centred on more than player 1 (players mask 3, …)", with the camera read through the new helper.
- **Drone hover:** probe `hovercheck` ran `ftn` for both players through the hover patches, with no warning.
- No errors or exceptions in the log.

## Not tested

- **A real game update:** none was out. What a renamed member does was tested only outside the game (above).
- **The notice's fallback** (no `MainMenu` scene), and the `UpdateNotice = false` setting.
- **SINGLEPLAYER** after this change. Player 1's gear in the splitscreen game went on through the changed `GearSpawner.Apply` prefix, which returns at once outside splitscreen.

## After a game update

1. Let Steam update the game. Start it once with BepInEx (`probe\build\restart.ps1`): BepInEx regenerates `BepInEx\interop`, which takes a few minutes. The log shows the build warning, and a "can't find …" or "couldn't set up …" warning for each signature or string lookup that failed. Close the game.
2. `mod\build.ps1 -NoInstall`: the compile errors are the compiled-in names that are gone. `tools\names.ps1` lists all of them, with where each is used.
3. Find each again with probes, from what this file says about it (its type, what it does, what calls it), and change the names. Set `GameBuild` in `Plugin.cs` to the new build and raise `Version`.
4. Test with `nav.sh` (SPLITSCREEN, Joyosa Park, join), go through the features, and check SINGLEPLAYER. Add a section here.
5. `mod\release.ps1 -Publish`. Players get it by running the installer again; the mod doesn't update itself.
6. If BepInEx itself fails on the new build (a new Unity version), a newer BepInEx build is needed: its version, URL and SHA-256 in `install.ps1` and `install.sh`, and `bepinex` in `mod\release.ps1`.

## Probes added (session 11)

- `updatenotice`: shows the game update notice as if the game were another build.
- `keepguards`: runs the game's three outfit methods on player 2's rider with player 1's outfit, and reports what each part holds.
- `hovercheck`: runs each player's spawn pick (`ftn`) through the mod's hover patches.

## Release

`Version` is now 0.3.0, for a release with this change and session 10's character choice.

## Changes on this PC (session 11)

- The plugin in `BepInEx\plugins\JibbersSplitscreen` is a `mod\build.ps1` build with this change (version 0.3.0).
- The game was started once and closed.
- `obj\names` holds the compiled check (ignored by git). The session's scratchpad holds a copy of the game's .NET 6 runtime for the HarmonyX test, outside the repository.
- `BepInEx\probe\out` has the new probes' outputs and two screenshots in `shot.png` (the last is the splitscreen game).

## Steam Deck: Steam installs the Linux version (session 12, cloud; no game here)

**Report (2026-12-17):** on a Steam Deck the one-liner said "couldn't find Jibbers in any Steam library", though Jibbers was installed and played (23 hours) from `~/.local/share/Steam`. The user then put `--game-dir …/steamapps/common/` after `bash` instead of after `bash -s --`, and bash refused the option.

**Cause:** Jibbers has a native Linux version. Steam's store data (`appdetails` for 4314170) lists windows, mac and linux, with Linux requirements of Ubuntu 22.04 or newer. Steam installs the Linux version on Linux unless the game is set to a Proton tool, so the folder has no `Jibbers.exe`, which is what both installers look for. Everything so far (BepInEx's Windows build, the `winhttp.dll` launch option, the plugin) assumes the Windows version under Proton.

**What changed in `install.sh`:**
- `linux_build` recognises a folder with Unity's Linux player (`UnityPlayer.so`, `GameAssembly.so` or a `*.x86_64`) and no `Jibbers.exe`. Found that way, through Steam or `--game-dir`, the script stops and says how to switch: Properties > Compatibility > "Force the use of a specific Steam Play compatibility tool" > Proton Experimental, wait for the download, run it again.
- `--game-dir` pointing at `steamapps/common` goes on into its `Jibbers` folder, and a trailing `/` is dropped.
- "couldn't find Jibbers" now prints the whole command with `bash -s -- --game-dir`.
- README: the Linux section starts with the Proton step, and says settings and local saves may live in different places for the two versions.

**Tests (this container, bash 5, fake `HOME`s with a Steam folder, the `~/.steam/steam` symlink and an "sd card" library with a space):**
- Linux build through the manifest, on the SD card library, through `--game-dir …/common/` and piped into `bash -s --`: each gave the Proton message and exit 1.
- The Windows build (with a stale `UnityPlayer.so` beside `Jibbers.exe`): found automatically and through `--game-dir …/common/`; `--uninstall`, `--disable` and piped `--enable` ran as before.
- No game: the new not-found message with the full command. A folder without the game: the old "there's no Jibbers.exe" message.
- A test whose own command line holds "Jibbers.exe" makes `pgrep -f` report the game as running. Run such tests from a script file.

**Not known yet:**
- Whether the Windows version runs under Proton, and whether BepInEx and the mod do. Nobody has tried. The Deck user is the first.
- Where the Linux version keeps settings and progress, and whether Steam Cloud carries them to the Windows version. Unity's Linux convention would be `~/.config/unity3d/Off-Balance Interactive/Jibbers`; under Proton, `steamapps/compatdata/4314170/pfx/drive_c/users/steamuser/AppData/LocalLow/Off-Balance Interactive/Jibbers`.
- A native Linux port (BepInEx's linux-x64 IL2CPP build with `run_bepinex.sh`) is untried. It would need the Linux version's code checked for the same obfuscated names and signatures the mod uses.
