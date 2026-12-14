// The splitscreen session: up to four riders in one singleplayer map. Player 1 is the game's own rider; the others
// join (a button on a free gamepad, or F9 for a test player without one) and leave one at a time, each with their own
// camera, part of the screen, input, singletons, cloth simulation, spawn point, drone and HUD.
using System;
using System.Collections.Generic;
using System.Reflection;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Rewired;
using UnityEngine;

namespace JibbersSplitscreen
{
    internal static class Session
    {
        internal const int Max = RiderStatics.Max;
        enum Op { None, Joining, Leaving }

        internal sealed class Rider
        {
            internal int Index;
            internal bool Joined;
            internal RagdollController Ragdoll;
            internal RagdollSpawner Spawner;
            internal Transform Root, Target;
            internal FollowCam Cam;
            internal Camera Camera;
            internal GameObject CamObject;
            internal readonly PhysicsState Phys = new PhysicsState();
            internal Vector3? Before, Home;
            internal bool Respawned; // reset by its own respawn during this step; Phys holds the pose it got
            internal readonly List<GameObject> Extras = new List<GameObject>();
            internal readonly List<(MethodInfo method, object target)> ResetHandlers = new List<(MethodInfo, object)>();
            internal float RespawnHold;
            internal bool RespawnFired;
        }

        static readonly Rider[] riders = new Rider[Max];
        static bool on;
        static Op op;
        static int opRider;
        static Joystick opPad;
        static readonly Queue<Joystick> joins = new Queue<Joystick>();
        static RiderStatics statics;
        // world: every joint except the joining or leaving rider's, saved around our own rebuilds.
        static readonly PhysicsState world = new PhysicsState();
        static int wipes, activeFrames, waitFrames, requests, retags;
        static float lastShove, respawnHoldTime = 1f;
        static (int builds, IntPtr data, double ms) lastBuild;
        static Rect cam0Rect;
        static string cam0Tag;
        static HashSet<IntPtr> physicsBeforeJoin;
        static Manager manager;
        static MethodInfo respawnMethod;

        internal static bool IsActive => on;
        internal static Rider Get(int k) => k >= 0 && k < Max ? riders[k] : null;
        internal static bool Has(int k) => k >= 0 && k < Max && riders[k] != null && riders[k].Joined;
        internal static RiderStatics Statics => statics;
        internal static int Count { get { int n = 0; foreach (var r in riders) if (r != null) n++; return n; } }
        internal static int Limit => Mathf.Min(Mathf.Clamp(Plugin.MaxPlayers.Value, 1, Max), ReInput.isReady ? ReInput.players.playerCount : 3);
        internal static Transform Root0 => riders[0]?.Root;
        internal static bool MenuOpen(int k) => Menus.IsOpen(k);
        internal static bool InSelector(int k) => Has(k) && Drones.InSelector(riders[k]);

        // ---------------------------------------------------------------- per frame

        internal static void Frame()
        {
            InputRouter.RecoverIfLeaked();
            Mode.Frame();
            if (!ReInput.isReady) return;
            if (!on)
            {
                if (Mode.On) TryStart();
                return;
            }
            var r0 = riders[0];
            if (!Alive(r0.Root) || !Alive(r0.Cam)) { End("player 1's rider or camera is gone (map change?)"); return; }
            if (!Mode.On) { End("splitscreen mode is off"); return; }
            if (Time.realtimeSinceStartup >= nextSceneLook)
            {
                nextSceneLook = Time.realtimeSinceStartup + 0.5f;
                var menu = Mode.MenuScene();
                if (menu == "MainMenu" || menu == "Customize" || menu == "Controls") { End($"the game opened its {menu} scene"); return; }
            }
            for (int k = 1; k < Max; k++)
                if (Has(k) && (!Alive(riders[k].Root) || !Alive(riders[k].Cam))) { End($"player {k + 1}'s rider or camera is gone"); return; }

            Keys();
            Controllers.Frame();
            var pad = Controllers.PressedFreePad();
            if (pad != null && !Controllers.Reclaim(pad)) RequestJoin(pad, $"a button on '{pad.name}'");
            if (op == Op.None && joins.Count > 0) Join(joins.Dequeue());

            statics.Adopt();
            activeFrames++;
            KeepCameras();
            Controllers.Sync();
            KeepRidersApart();
            Respawns();
            Cloth.Frame();
            Drones.Frame();
            Hud.Frame();
            Prompts.Frame();
            Rumbles.Frame();
            Menus.Frame();
        }

        static void Keys()
        {
            var keyboard = ReInput.controllers.Keyboard;
            if (keyboard == null) return;
            if (keyboard.GetKeyDown(Plugin.JoinKey.Value)) RequestJoin(null, Plugin.JoinKey.Value.ToString());
            if (keyboard.GetKeyDown(Plugin.LeaveKey.Value))
            {
                for (int k = Max - 1; k >= 1; k--) if (Has(k)) { RequestLeave(k); break; }
            }
            if (keyboard.GetKeyDown(Plugin.SwapKey.Value))
            {
                int next = InputRouter.KeyboardRider;
                do next = (next + 1) % Max; while (next != 0 && !Has(next));
                InputRouter.KeyboardRider = next;
                Plugin.L.LogInfo(next == 0 ? "keyboard back on player 1" : $"keyboard now drives player {next + 1} (testing aid)");
            }
        }

        internal static void RequestJoin(Joystick pad, string why)
        {
            if (Count + joins.Count >= Limit)
            {
                Plugin.L.LogInfo($"{why}: already {Count} players, the most this session allows ({Limit})");
                return;
            }
            if (pad != null)
            {
                if (Controllers.Owns(pad) || (op == Op.Joining && opPad != null && opPad.id == pad.id)) return;
                foreach (var queued in joins) if (queued != null && queued.id == pad.id) return;
            }
            joins.Enqueue(pad);
            Plugin.L.LogInfo($"{why}: a player will join");
        }

        internal static void RequestLeave(int k)
        {
            if (!Has(k) || op != Op.None) return;
            Leave(k);
        }

        // Player k's hold-to-respawn, as player 1's in the game: the scene's Manager reads player 1's hold and respawns
        // the rider in its static rider slot. For a joined rider the mod reads the same button and calls Manager's
        // respawn method as that rider, whose slot then holds that rider. If the method can't be found (another game
        // build), the rider's own reset handlers run instead, which resets its grabs and gear but doesn't move it.
        static void Respawns()
        {
            for (int k = 1; k < Max; k++)
            {
                if (!Has(k)) continue;
                var r = riders[k];
                var player = ReInput.players.GetPlayer(InputRouter.PlayerFor(k));
                if (player == null || InputRouter.Blocked[k] || InSelector(k) || !player.GetButton("Start")) { r.RespawnHold = 0; r.RespawnFired = false; continue; }
                r.RespawnHold += Time.unscaledDeltaTime;
                if (r.RespawnFired || r.RespawnHold < respawnHoldTime) continue;
                r.RespawnFired = true;
                Respawn(k);
            }
        }

        internal static void Respawn(int k)
        {
            var r = riders[k];
            ShareSpawnPoints(riders[0], r, false);
            bool moved = false;
            int handlers = 0;
            InputRouter.RunAs(k, () =>
            {
                int resets = InputRouter.ResetsApplied;
                if (respawnMethod != null && Alive(manager))
                {
                    try { respawnMethod.Invoke(manager, null); moved = true; }
                    catch (Exception e) { Plugin.L.LogWarning($"Manager.{respawnMethod.Name} failed for player {k + 1}: {e.InnerException?.Message ?? e.Message}"); }
                }
                if (InputRouter.ResetsApplied != resets) return; // the respawn already told the rider's parts
                foreach (var (method, target) in r.ResetHandlers)
                {
                    try { method.Invoke(target, new[] { Activator.CreateInstance(method.GetParameters()[0].ParameterType) }); handlers++; }
                    catch (Exception e) { Plugin.L.LogWarning($"player {k + 1}'s {method.DeclaringType.Name}.{method.Name} failed: {e.InnerException?.Message ?? e.Message}"); }
                }
            });
            Plugin.L.LogInfo($"player {k + 1} respawned{(moved ? "" : " in place (no respawn method)")}{(handlers > 0 ? $"; ran {handlers} reset handlers" : "")}");
        }

        // Manager's respawn method in build 27195833, found by tracing the game's hold-to-respawn: a parameterless
        // method that respawns Manager's static rider at the chosen spawn point.
        const string RespawnMethodName = "irx";

        static void FindManager()
        {
            const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            manager = null;
            foreach (var o in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<Manager>()))
            {
                manager = o.Cast<Manager>();
                respawnHoldTime = Mathf.Max(0.2f, manager.respawnHoldTime);
            }
            respawnMethod = typeof(Manager).GetMethod(RespawnMethodName, F, null, Type.EmptyTypes, null);
            if (respawnMethod != null && respawnMethod.ReturnType != typeof(void)) respawnMethod = null;
            if (respawnMethod == null || manager == null)
                Plugin.L.LogWarning($"can't find Manager.{RespawnMethodName}() on this game build; joined players' respawn will only reset them in place");
        }

        static void FindResetHandlers(Rider r)
        {
            r.ResetHandlers.Clear();
            const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            foreach (var c in r.Root.GetComponentsInChildren(Il2CppType.Of<Component>(), true))
            {
                var type = Refs.InteropType(c);
                object target = null;
                for (var t = type; Refs.IsGameType(t); t = t.BaseType)
                    foreach (var m in t.GetMethods(F))
                    {
                        var ps = m.GetParameters();
                        if (ps.Length != 1 || ps[0].ParameterType.Name != "ResetEvent" || m.ReturnType != typeof(void)) continue;
                        target ??= Activator.CreateInstance(type, c.Pointer);
                        r.ResetHandlers.Add((m, target));
                    }
            }
        }

        // ---------------------------------------------------------------- physics

        // Called after MjScene.LateUpdate, which is where MuJoCo rebuilds the scene when asked to. A rebuild is either
        // full (FullBuildCount goes up) or fast (only the mjData and LastRebuildMs change), so all three are compared.
        internal static void AfterPhysics()
        {
            if (!on) return;
            var scene = Mujoco.MjScene.Instance;
            if (scene == null) return;
            var build = BuildOf(scene);
            bool rebuilt = build != lastBuild;
            string kind = build.builds != lastBuild.builds ? "full" : "fast";
            lastBuild = build;

            if (op == Op.Joining)
            {
                waitFrames++;
                var r = riders[opRider];
                if (rebuilt)
                {
                    int n = world.Restore();
                    int bound = r.Phys.BoundCount();
                    if (bound * 2 > r.Phys.Count)
                    {
                        Plugin.L.LogInfo($"physics rebuilt ({kind}, {scene.LastRebuildMs:F0} ms) with player {opRider + 1}'s {bound} joints; {n} other joints kept in place");
                        FinishJoin(opRider);
                    }
                    else RetryRebuild($"a {kind} rebuild left player {opRider + 1} out of the simulation");
                }
                else if (waitFrames % 60 == 0) RetryRebuild("no rebuild yet");
                return;
            }
            if (op == Op.Leaving)
            {
                waitFrames++;
                if (rebuilt)
                {
                    int n = world.Restore();
                    Plugin.L.LogInfo($"physics rebuilt ({kind}, {scene.LastRebuildMs:F0} ms) without player {opRider + 1}; {n} joints kept in place");
                    FinishLeave(opRider);
                }
                else if (waitFrames % 60 == 0) RetryRebuild("no rebuild yet");
                return;
            }
            if (rebuilt)
            {
                // The game rebuilt the scene itself (for example after placing objects). Player 1 is the game's
                // business; joined riders go back to where they were the frame before.
                var kept = new List<string>();
                for (int k = 1; k < Max; k++) if (Has(k)) kept.Add($"player {k + 1} ({riders[k].Phys.Restore()} joints)");
                if (kept.Count > 0) Plugin.L.LogInfo($"the game rebuilt physics ({kind}, requested by '{scene.RecreationRequester}'); kept {string.Join(", ", kept)} in place");
            }
            for (int k = 1; k < Max; k++) if (Has(k)) riders[k].Phys.Capture();
        }

        // Around every physics step while riders share the map: a rider's (re)spawn resets all of MuJoCo's state and
        // then poses only that rider, which leaves the others where MuJoCo's reset puts them: the pose they had when the
        // scene was last built (the origin for player 1, where they joined for the others). The game never had to care,
        // with one rider. Each rider is saved before the step and put back if the step reset MuJoCo (a rider's reset
        // ran, or MuJoCo's clock went back) and left the rider at that default pose, far from where it was.
        //
        // Two cases need more than that. When the simulation blows up, MuJoCo wipes its state itself and the game
        // respawns every rider in the same step (BeforePhysicsCheck narrows that to the rider at fault when it can
        // tell): each respawn wipes the riders respawned before it, which go back to the pose their own respawn gave
        // them (saved right after it), not to the blown-up state from before the step. And a saved state that is
        // itself blown up is never put back: MuJoCo would only wipe it again on the next step, the game would respawn
        // everyone again, and so on every step.
        internal static bool Shared => on && op == Op.None && Count > 1;

        internal static void BeforeStep()
        {
            if (!Shared) return;
            SharedFriction.KeepPlayerOne();
            inStep = true;
            resetInStep = false;
            timeBefore = PhysicsState.SimulationTime();
            weldsBeforeStep = PhysicsState.CaptureWelds();
            for (int k = 0; k < Max; k++)
            {
                var r = riders[k];
                if (r == null || !r.Joined && k != 0) continue;
                r.Phys.Capture();
                r.Before = r.Phys.RootPosition();
                r.Home = r.Phys.RootHome();
                r.Respawned = false;
            }
        }

        // Right before a rider's respawn resets MuJoCo (RagdollController's reset; see Hooks): hold every other rider's
        // whole state, to put it back as soon as the reset is done (PhysicsState.Hold).
        internal static void BeforeRiderReset(RagdollController rc)
        {
            if (!Shared || rc == null) return;
            for (int k = 0; k < Max; k++)
            {
                var r = riders[k];
                if (r?.Ragdoll == null || !r.Joined && k != 0 || r.Ragdoll.Pointer == rc.Pointer) continue;
                r.Phys.Hold();
            }
            weldsBeforeReset = PhysicsState.CaptureWelds();
            mocapBeforeReset = PhysicsState.CaptureMocap();
            // Each rider has a pair of grab anchors that sit at the rider: an anchor belongs to the rider whose root is
            // nearest it now, before the reset moves anyone, within 5 m.
            var at = new Vector3?[Max];
            for (int j = 0; j < Max; j++) if (riders[j] != null && (riders[j].Joined || j == 0)) at[j] = riders[j].Phys.RootPosition();
            int n = mocapBeforeReset == null ? 0 : mocapBeforeReset.Length / 7;
            mocapOwner = new int[n];
            for (int k = 0; k < n; k++)
            {
                var p = PhysicsState.MocapAt(mocapBeforeReset, k);
                int nearest = -1; float best = 25f;
                for (int j = 0; j < Max; j++)
                {
                    if (at[j] == null) continue;
                    float d2 = (at[j].Value - p).sqrMagnitude;
                    if (d2 < best) { best = d2; nearest = j; }
                }
                mocapOwner[k] = nearest;
            }
        }

        static byte[] weldsBeforeStep, weldsBeforeReset;
        static double[] mocapBeforeReset;
        static int[] mocapOwner;

        // After a rider's respawn has reset MuJoCo and posed that rider: the other riders get their held state back, so
        // the step goes on for them as if nothing happened. AfterStep still checks them, for resets MuJoCo makes itself.
        internal static void AfterRiderReset(RagdollController rc)
        {
            if (!Shared || rc == null) return;
            resetInStep = true;
            if (!inStep && outsideStep++ < 5)
                Plugin.L.LogWarning("a rider's reset ran outside a physics step");
            int who = -1;
            for (int k = 0; k < Max; k++)
            {
                var r = riders[k];
                if (r?.Ragdoll == null || !r.Joined && k != 0 || r.Ragdoll.Pointer != rc.Pointer) continue;
                r.Phys.Capture();
                r.Before = r.Phys.RootPosition();
                r.Respawned = true;
                who = k;
            }
            for (int k = 0; k < Max; k++)
            {
                var r = riders[k];
                if (r == null || k == who || !r.Phys.Held) continue;
                int n = r.Phys.PutBack();
                if (n > 0 && held++ < 20)
                    Plugin.L.LogInfo($"{(who < 0 ? "a rider's" : $"player {who + 1}'s")} respawn reset MuJoCo; player {k + 1} keeps its physics as it was ({n} joints, with forces, controls and the solver's warm start)");
            }
            // The other riders' welds go back to how they were; the respawning rider keeps the defaults its respawn
            // expects. The grab anchors go back to where they were.
            if (who >= 0)
            {
                int welds = PhysicsState.RestoreWelds(weldsBeforeReset, riders[who].Phys.BodyIds(), false);
                if (welds > 0 && weldLogs++ < 20) Plugin.L.LogInfo($"put back {welds} of the other riders' welds that player {who + 1}'s respawn turned on");
            }
            // The respawning rider's grab anchors stay where its respawn put them (owners from BeforeRiderReset).
            var owner = mocapOwner;
            Func<int, bool> theirs = k => who >= 0 && owner != null && k < owner.Length && owner[k] == who;
            int anchors = PhysicsState.RestoreMocap(mocapBeforeReset, theirs);
            if (anchors > 0 && weldLogs++ < 20) Plugin.L.LogInfo($"put back {anchors} of the other riders' grab anchors (mocap bodies) that the respawn moved");
            weldsBeforeReset = null; mocapBeforeReset = null; mocapOwner = null;
            if (who >= 0) MoveAsideIfInside(who);
            // The reset ran between the two halves of the step and zeroed what the first half computed: redo it for the
            // state now (every rider put back, the respawning rider posed). Without this the rest of the step moves
            // every rider from zeroed positions, forces and contacts, and the other riders' bones (and so their cloth and
            // cameras) sit at the map origin for that step.
            if (PhysicsState.RecomputeStepOne() && recomputes++ == 0)
                Plugin.L.LogInfo("recomputed the physics step's positions and velocities after a respawn (first time; not logged again)");
        }

        static int weldLogs, recomputes;

        // Two riders that respawn in the same step can land on the same spawn point. Inside each other MuJoCo finds
        // hundreds of contacts and throws them apart (13-19 m/s in a test). The respawning rider moves aside now,
        // before the step's contacts are computed; KeepRidersApart only catches it a frame later.
        static void MoveAsideIfInside(int who)
        {
            var r = riders[who];
            var at = r.Phys.RootPosition();
            if (at == null) return;
            for (int k = 0; k < Max; k++)
            {
                var o = riders[k];
                if (k == who || o == null || !o.Joined && k != 0) continue;
                var other = o.Phys.RootPosition();
                if (other == null || (at.Value - other.Value).sqrMagnitude > 1f) continue;
                var side = r.Cam != null ? r.Cam.transform.right : Vector3.right;
                side.y = 0;
                side = side.sqrMagnitude > 1e-4f ? side.normalized : Vector3.right;
                r.Phys.Shift(side * Plugin.SpawnSpacing.Value + Vector3.up * 0.3f);
                r.Phys.Capture();
                r.Before = r.Phys.RootPosition();
                Plugin.L.LogInfo($"player {who + 1} respawned inside player {k + 1}; moved player {who + 1} aside");
                return;
            }
        }

        static int held;

        // Before MjScene.ReportPhysicsException, which throws (and catches) when any of MuJoCo's 8 warning counters is
        // set, then raises physicsErrorEvent: every rider's RagdollController respawns in place. With several riders
        // that would respawn the ones whose physics was fine, at their default pose (MuJoCo has just reset), so they are
        // left out of the event when the rider at fault is known: the one whose joint a bad-qpos/qvel/qacc warning
        // names, or whose state was already blown up before the step. AfterStep then puts the others back.
        internal static void BeforePhysicsCheck()
        {
            heldErrorEvent = null;
            if (!Shared) return;
            int which = -1, info = 0;
            for (int i = 0; i < 8 && which < 0; i++)
                if (PhysicsState.Warning(i, out int n, out int last) && n > 0) { which = i; info = last; }
            if (which < 0) return;
            bool named = which >= 4 && which <= 6; // mjWARN_BADQPOS (a qpos index), BADQVEL, BADQACC (a dof index)
            var atFault = new bool[Max];
            string faults = "", others = "";
            for (int k = 0; k < Max; k++)
            {
                var r = riders[k];
                if (r?.Ragdoll == null || !r.Joined && k != 0) continue;
                atFault[k] = !r.Phys.Sane || named && r.Phys.Owns(info, which != 4);
                if (atFault[k]) faults += (faults.Length > 0 ? ", " : "") + (k + 1);
                else others += (others.Length > 0 ? ", " : "") + (k + 1);
            }
            string joint = null;
            for (int k = 0; k < Max && named && joint == null; k++) joint = riders[k]?.Phys.JointAt(info, which != 4);
            string what = WarningNames[which] + (named ? $" at {(which == 4 ? "qpos" : "dof")} {info}{(joint != null ? $", joint {joint}" : "")}" : "");
            if (faults.Length == 0 || others.Length == 0)
            {
                if (physicsErrors++ < 20) Plugin.L.LogInfo($"physics error ({what}); every rider respawns, as the game does");
                return;
            }
            var ev = Mujoco.MjScene.physicsErrorEvent;
            if (ev == null) return;
            Il2CppSystem.Delegate kept = null;
            int left = 0;
            foreach (var handler in ev.GetInvocationList())
            {
                var target = handler.Target;
                bool innocent = false;
                for (int k = 0; k < Max && target != null; k++)
                    if (!atFault[k] && riders[k]?.Ragdoll != null && riders[k].Ragdoll.Pointer == target.Pointer) innocent = true;
                if (innocent) left++;
                else kept = kept == null ? handler : Il2CppSystem.Delegate.Combine(kept, handler);
            }
            if (physicsErrors++ < 20)
                Plugin.L.LogInfo(left == 0
                    ? $"physics error ({what}) caused by player {faults}, but no respawn handler of player {others} found; every rider respawns"
                    : $"physics error ({what}) caused by player {faults}: only they respawn; player {others} keeps riding");
            if (left == 0) return;
            heldErrorEvent = ev;
            Mujoco.MjScene.physicsErrorEvent = kept?.Cast<Il2CppSystem.Action>();
        }

        internal static void AfterPhysicsCheck()
        {
            if (heldErrorEvent == null) return;
            Mujoco.MjScene.physicsErrorEvent = heldErrorEvent;
            heldErrorEvent = null;
        }

        static readonly string[] WarningNames = { "inertia", "contact buffer full", "constraint buffer full", "visual geom buffer full",
            "bad qpos", "bad qvel", "bad qacc", "bad ctrl" };
        static Il2CppSystem.Action heldErrorEvent;
        static int physicsErrors;

        internal static void AfterStep()
        {
            inStep = false;
            if (!Shared) return;
            if (!resetInStep && !(PhysicsState.SimulationTime() < timeBefore)) return;
            for (int k = 0; k < Max; k++)
            {
                var r = riders[k];
                if (r == null || !r.Joined && k != 0) continue;
                var after = r.Phys.RootPosition();
                if (r.Before == null || after == null) continue;
                var home = r.Home ?? Vector3.zero;
                if ((after.Value - home).sqrMagnitude > 0.05f * 0.05f || (r.Before.Value - home).sqrMagnitude < 2f * 2f) continue;
                if (!r.Phys.Sane)
                {
                    if (blownUp++ < 20) Plugin.L.LogInfo($"player {k + 1}'s physics blew up and MuJoCo reset it; left for the game's respawn");
                    continue;
                }
                int n = r.Phys.Restore();
                // A rider that respawned itself in this step keeps the welds its respawn expects.
                int welds = r.Respawned ? 0 : PhysicsState.RestoreWelds(weldsBeforeStep, r.Phys.BodyIds(), true);
                if (welds > 0 && weldLogs++ < 20) Plugin.L.LogInfo($"put back {welds} of player {k + 1}'s welds that MuJoCo's reset turned on");
                if (wipes++ < 20)
                    Plugin.L.LogInfo(r.Respawned
                        ? $"another rider's respawn in the same step reset player {k + 1}'s physics; put player {k + 1} back where its own respawn put it ({n} joints)"
                        : $"another rider's respawn reset player {k + 1}'s physics; put player {k + 1} back ({n} joints)");
            }
        }

        static int blownUp, outsideStep;
        static bool inStep, resetInStep;
        static double timeBefore;

        static void RetryRebuild(string why)
        {
            if (++requests > 4)
            {
                if (op == Op.Joining) AbortJoin($"physics never took player {opRider + 1} in ({why})");
                else { Plugin.L.LogWarning($"physics never rebuilt without player {opRider + 1} ({why}); removing them anyway"); FinishLeave(opRider); }
                return;
            }
            Plugin.L.LogInfo($"{why}; asking MuJoCo to rebuild again");
            RequestRebuild();
        }

        // ---------------------------------------------------------------- session start and end

        static float nextTry, nextSceneLook;
        static string refusedIn;

        static void TryStart()
        {
            if (Time.realtimeSinceStartup < nextTry) return;
            nextTry = Time.realtimeSinceStartup + 0.5f;
            // Only in a map: the main menu's CUSTOMIZE scene has a rider and a follow camera too.
            var menu = Mode.MenuScene();
            if (menu != null)
            {
                if (menu != refusedIn && menu != "MainMenu" && menu != "LoadingScreen") Plugin.L.LogInfo($"not starting splitscreen in the game's {menu} scene: it isn't a map");
                refusedIn = menu;
                return;
            }
            refusedIn = null;
            if (!FishNet.InstanceFinder.IsOffline) return;
            var cam0 = FindPlayerOneCamera();
            if (cam0 == null || cam0.targetRagdoll == null || cam0.target == null) return;
            if (ActiveSpawner() == null) return;
            if (!InputRouter.Resolve()) { Plugin.L.LogError("couldn't find the game's input player list; can't route input per player"); Mode.Off("no input player list"); return; }

            int dead = Subscriptions.RemoveOwnedBy(null);
            if (dead > 0) Plugin.L.LogInfo($"removed {dead} physics-step handlers of destroyed objects");

            var r0 = riders[0] = new Rider { Index = 0, Joined = true, Cam = cam0, Ragdoll = cam0.targetRagdoll, Target = cam0.target };
            r0.Root = r0.Ragdoll.transform;
            r0.Camera = cam0.GetComponent(Il2CppType.Of<Camera>()).Cast<Camera>();
            r0.CamObject = cam0.gameObject;
            r0.Spawner = r0.Root.GetComponent(Il2CppType.Of<RagdollSpawner>())?.Cast<RagdollSpawner>();
            r0.Phys.Track(r0.Root);
            // Normally MainCamera; if a broken earlier session left it untagged, make it the main camera again.
            cam0Tag = r0.Camera.tag;
            if (cam0Tag != "MainCamera" && Camera.main == null) { cam0Tag = "MainCamera"; r0.Camera.tag = cam0Tag; }
            cam0Rect = r0.Camera.rect;
            retags = 0; wipes = 0; blownUp = 0; outsideStep = 0; physicsErrors = 0; activeFrames = 0;

            statics = RiderStatics.Begin(Refs.GameTypesOn(r0.Root), r0.Root, typeof(FollowCam), typeof(Manager));
            InputRouter.Begin(r0.Root, cam0, statics);
            Controllers.Begin();
            Rumbles.Begin();
            FindManager();
            op = Op.None;
            joins.Clear();
            on = true;
            Mode.Played();
            Hud.Begin();
            Hud.Add(0);
            Plugin.L.LogInfo($"splitscreen session started with player 1 ({r0.Root.name}); press a button on a free gamepad to join (up to {Limit} players), or {Plugin.JoinKey.Value} for a test player without one");
        }

        // Ends the session without assuming anything is still alive (map change, error, back to the menu).
        internal static void End(string why)
        {
            if (!on) return;
            Plugin.L.LogInfo("splitscreen session ended: " + why);
            try { SharedFriction.Reset(); } catch (Exception e) { Plugin.L.LogError(e); }
            try { Menus.End(); } catch (Exception e) { Plugin.L.LogError(e); }
            try { Hud.End(); } catch (Exception e) { Plugin.L.LogError(e); }
            try { Prompts.End(); } catch (Exception e) { Plugin.L.LogError(e); }
            try { Lifts.End(); } catch (Exception e) { Plugin.L.LogError(e); }
            for (int k = Max - 1; k >= 1; k--)
            {
                var r = riders[k];
                if (r == null) continue;
                try { Cloth.Leave(k); } catch (Exception e) { Plugin.L.LogError(e); }
                try { Drones.Leave(k); } catch (Exception e) { Plugin.L.LogError(e); }
                try { DestroyCamera(r); } catch (Exception e) { Plugin.L.LogError(e); }
                Gear.Forget(k);
                Characters.Forget(k);
                try { if (Alive(r.Root)) Subscriptions.RemoveOwnedBy(r.Root); } catch (Exception e) { Plugin.L.LogError(e); }
            }
            try { Cloth.End(); } catch (Exception e) { Plugin.L.LogError(e); }
            try { Drones.End(); } catch (Exception e) { Plugin.L.LogError(e); }
            try { statics?.End(); } catch (Exception e) { Plugin.L.LogError(e); }
            try { InputRouter.End(); } catch (Exception e) { Plugin.L.LogError(e); }
            try { Rumbles.End(); } catch (Exception e) { Plugin.L.LogError(e); }
            try { Controllers.End(); } catch (Exception e) { Plugin.L.LogError(e); }
            try
            {
                var r0 = riders[0];
                if (r0 != null && Alive(r0.Camera))
                {
                    if (cam0Rect.width > 0) r0.Camera.rect = cam0Rect;
                    if (cam0Tag != null && !r0.Camera.CompareTag(cam0Tag)) r0.Camera.tag = cam0Tag;
                }
            }
            catch (Exception e) { Plugin.L.LogError(e); }
            for (int k = 0; k < Max; k++) { riders[k]?.Phys.Track(null); riders[k] = null; }
            world.Track(null);
            joins.Clear();
            op = Op.None;
            statics = null; manager = null; physicsBeforeJoin = null; cam0Tag = null;
            on = false;
        }

        // ---------------------------------------------------------------- join

        static PlayerSpawner ActiveSpawner()
        {
            foreach (var o in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<PlayerSpawner>()))
            {
                var s = o.Cast<PlayerSpawner>();
                if (s.isActiveAndEnabled) return s;
            }
            return null;
        }

        static void Join(Joystick pad)
        {
            int k = 1;
            while (k < Max && riders[k] != null) k++;
            if (k >= Limit) { Plugin.L.LogInfo("no free player slot"); return; }
            var r0 = riders[0];
            var spawner = ActiveSpawner();
            if (spawner == null) { Plugin.L.LogWarning("no PlayerSpawner in this scene"); return; }

            int dead = Subscriptions.RemoveOwnedBy(null);
            if (dead > 0) Plugin.L.LogInfo($"removed {dead} physics-step handlers of destroyed objects");
            var prefab = r0.Root.name.StartsWith("Snowboard") ? spawner.snowboardPrefab : spawner.skiPrefab;
            string targetPath = Refs.PathFrom(r0.Root, r0.Target);

            // Save the world before the new rider exists: until MuJoCo takes it in, its joints claim joint 0's address,
            // and its parts write there as they wake up, which threw player 1 (joint 0 at the time) across the map.
            world.TrackScene(null);
            world.Capture();
            physicsBeforeJoin = PhysicsOutsideRiders();
            Diag.Start(r0.Root, 12);
            Diag.Point("before Instantiate");
            statics.PrepareJoin();

            var root = UnityEngine.Object.Instantiate(prefab, r0.Root.parent != null ? r0.Root.parent : spawner.transform);
            root.name = prefab.name + $"(P{k + 1})";
            var r = riders[k] = new Rider { Index = k, Root = root };
            var added = AddMissingParts(r0.Root, root);
            if (added.Count > 0) Plugin.L.LogInfo($"gave player {k + 1} the parts the game adds to the local rider at runtime: {string.Join(", ", added)}");
            // Before the new rider's Start: the spawner's chosen spawn point is a static index into its own list, so
            // the list has to be player 1's by then, or the index runs past the end of the new rider's one-entry list.
            r.Spawner = root.GetComponent(Il2CppType.Of<RagdollSpawner>())?.Cast<RagdollSpawner>();
            ShareSpawnPoints(r0, r, true);
            statics.FinishJoin(k, root);
            r.Target = root.Find(targetPath);
            if (r.Target == null) { opRider = k; AbortJoin($"player {k + 1}'s rider has no '{targetPath}'"); return; }
            // Place the new rider beside player 1 before MuJoCo sees it; riders built inside each other make the
            // simulation explode (MuJoCo runs out of contact memory and the game closes).
            var side = r0.Cam.transform.right; side.y = 0;
            side = side.sqrMagnitude > 1e-4f ? side.normalized : Vector3.right;
            float offset = Plugin.SpawnSpacing.Value * ((k + 1) / 2) * (k % 2 == 1 ? 1 : -1);
            root.position += (r0.Target.position - r.Target.position) + side * offset + Vector3.up * 0.5f;
            Diag.Point("after Instantiate and placing");
            r.Ragdoll = root.GetComponent(Il2CppType.Of<RagdollController>()).Cast<RagdollController>();
            InputRouter.AddRider(k, root);
            Drones.Prepare(k, statics);

            r.Phys.Track(root);
            requests = 0; waitFrames = 0;
            opRider = k; opPad = pad;
            RequestRebuild();
            op = Op.Joining;
            Plugin.L.LogInfo($"player {k + 1} joining: rider spawned, rebuilding physics");
        }

        static void FinishJoin(int k)
        {
            var r0 = riders[0];
            var r = riders[k];
            r.CamObject = UnityEngine.Object.Instantiate(r0.CamObject, r0.CamObject.transform.parent);
            r.CamObject.name = r0.CamObject.name + $"(P{k + 1})";
            r.CamObject.tag = "Untagged";
            statics.AddExtra(k, r.CamObject.transform);
            r.Cam = r.CamObject.GetComponent(Il2CppType.Of<FollowCam>()).Cast<FollowCam>();
            r.Camera = r.CamObject.GetComponent(Il2CppType.Of<Camera>()).Cast<Camera>();
            MuteListeners(r.CamObject);
            r.Cam.target = r.Target;
            r.Cam.targetRagdoll = r.Ragdoll;

            int remapped = Refs.Remap(r0.Root, r.Root, r0.Cam.transform, r.CamObject.transform);
            Plugin.L.LogInfo($"pointed {remapped} references of player {k + 1}'s rider and camera at their own objects");
            Drones.ClearCopied(r.Cam);

            ShareSpawnPoints(r0, r, true);
            var outfit = Gear.CurrentOutfit();
            Gear.Dress(r0.Root, r.Root, outfit, k);
            Characters.Join(k);
            InputRouter.AddCamera(r.Cam, k);
            Cloth.Join(k, r0.Ragdoll, r.Ragdoll, statics, Cloth.PlayerOneOutfit() ?? outfit);
            FindExtras(r);
            FindResetHandlers(r);
            Drones.Join(k, r0, r, statics);
            if (opPad != null) Controllers.Assign(k, opPad);
            Rumbles.Join(k);
            r.Joined = true;
            op = Op.None;
            ApplyLayout();
            Hud.Add(k);
            Menus.OpenPicker(k);
            Plugin.L.LogInfo($"player {k + 1} joined{(opPad != null ? $" with '{opPad.name}'" : " without a controller")}. {Plugin.LeaveKey.Value} removes the last player; {Plugin.SwapKey.Value} moves the keyboard to the next player (testing aid)");
            opPad = null;
        }

        // ---------------------------------------------------------------- leave

        static void Leave(int k)
        {
            var r = riders[k];
            Menus.Close(k);
            Hud.Remove(k);
            Controllers.Release(k);
            Rumbles.Leave(k);
            Cloth.Leave(k);
            Drones.Leave(k);
            DestroyCamera(r);
            r.Joined = false;
            ApplyLayout();
            opRider = k;
            if (Alive(r.Root))
            {
                // Stop the rider's physics-step handlers first (the game never removes them), take it out of MuJoCo's
                // view while its parts still run as it (so they unregister from its singletons, not player 1's),
                // rebuild, then destroy it.
                int handlers = Subscriptions.RemoveOwnedBy(r.Root);
                r.Root.gameObject.SetActive(false);
                foreach (var extra in r.Extras) if (Alive(extra)) extra.SetActive(false);
                world.TrackScene(r.Root);
                world.Capture();
                Diag.Start(riders[0].Root, 8);
                Diag.Point("leave requested");
                requests = 0; waitFrames = 0;
                RequestRebuild();
                op = Op.Leaving;
                Plugin.L.LogInfo($"player {k + 1} leaving: removed {handlers} physics-step handlers, rebuilding physics without them");
            }
            else FinishLeave(k);
        }

        // Joining failed: drop the new rider again. It never made it into the simulation, so no rebuild is needed.
        static void AbortJoin(string why)
        {
            int k = opRider;
            Plugin.L.LogWarning($"player {k + 1} could not join: " + why);
            var r = riders[k];
            Cloth.Leave(k);
            Drones.Leave(k);
            if (r != null && Alive(r.Root)) Subscriptions.RemoveOwnedBy(r.Root);
            if (r != null && r.Extras.Count == 0) FindExtras(r);
            if (r != null) DestroyCamera(r);
            DestroyRider(k);
            try { SharedRefs.Repair(riders[0]?.Ragdoll); } catch (Exception e) { Plugin.L.LogWarning("shared physics repair: " + e.Message); }
            op = Op.None;
            opPad = null;
        }

        static void FinishLeave(int k)
        {
            DestroyRider(k);
            try { SharedRefs.Repair(riders[0]?.Ragdoll); } catch (Exception e) { Plugin.L.LogWarning("shared physics repair: " + e.Message); }
            op = Op.None;
            ApplyLayout();
            Plugin.L.LogInfo($"player {k + 1} left");
        }

        // Destroys rider k with its singletons in place, so parts that clear their registration as they go (grabbing,
        // pole carrying) clear its own, not player 1's.
        static void DestroyRider(int k)
        {
            var r = riders[k];
            if (r == null) return;
            Prompts.Leave(k);
            statics?.Apply(k);
            try
            {
                if (Alive(r.Root))
                {
                    r.Root.gameObject.SetActive(false);
                    UnityEngine.Object.DestroyImmediate(r.Root.gameObject);
                }
                // The rider's parts usually destroy their own scene objects as they go; whatever is left goes now.
                foreach (var extra in r.Extras) if (Alive(extra)) UnityEngine.Object.DestroyImmediate(extra);
                r.Extras.Clear();
            }
            finally
            {
                statics?.RemoveRider(k);
                InputRouter.RemoveRider(k);
                Gear.Forget(k);
                Characters.Forget(k);
                r.Phys.Track(null);
                riders[k] = null;
            }
        }

        // A rider's parts make physics objects of their own outside the rider: Grabber's hand anchors are mocap bodies
        // at the top of the scene. They are the MuJoCo components outside every rider that appeared while the rider
        // joined; they must leave the simulation together with it, or MuJoCo keeps stepping destroyed objects.
        static HashSet<IntPtr> PhysicsOutsideRiders()
        {
            var set = new HashSet<IntPtr>();
            foreach (var o in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<Mujoco.MjComponent>(), true))
            {
                var t = o.Cast<Component>().transform;
                bool inRider = false;
                foreach (var r in riders) if (r != null && Alive(r.Root) && t.IsChildOf(r.Root)) inRider = true;
                if (!inRider) set.Add(o.Pointer);
            }
            return set;
        }

        static void FindExtras(Rider r)
        {
            r.Extras.Clear();
            if (physicsBeforeJoin == null) return;
            var seen = new HashSet<IntPtr>();
            foreach (var p in PhysicsOutsideRiders())
            {
                if (physicsBeforeJoin.Contains(p)) continue;
                var go = new Component(p).gameObject;
                bool other = false;
                foreach (var o in riders) if (o != null && o != r && o.Extras.Exists(e => e.Pointer == go.Pointer)) other = true;
                if (!other && seen.Add(go.Pointer)) r.Extras.Add(go);
            }
            if (r.Extras.Count > 0)
                Plugin.L.LogInfo($"player {r.Index + 1}'s parts made {r.Extras.Count} physics objects outside its rider: {string.Join(", ", r.Extras.ConvertAll(g => g.name))}");
        }

        // ---------------------------------------------------------------- helpers

        // The game adds some parts to the local player's rider after spawning it (grabbing, pole and ski carrying, lift
        // seats: Grabber, in and kb in build 27195833), so they aren't on the prefab. A joined rider gets
        // fresh copies in the same order. They set themselves up in Awake and Start; Awake runs here, while player 1's
        // singletons are cleared, so the new parts register as the new rider's.
        static List<string> AddMissingParts(Transform from, Transform to)
        {
            var have = new HashSet<string>();
            foreach (var c in to.GetComponents(Il2CppType.Of<Component>())) have.Add(c.GetIl2CppType().FullName);
            var added = new List<string>();
            foreach (var c in from.GetComponents(Il2CppType.Of<Component>()))
            {
                var type = c.GetIl2CppType();
                if (!have.Add(type.FullName) || !Refs.IsGameType(Refs.InteropType(c))) continue;
                try { to.gameObject.AddComponent(type); added.Add(type.Name); }
                catch (Exception e) { Plugin.L.LogWarning($"couldn't give a joined rider a {type.Name}: {e.Message}"); }
            }
            return added;
        }

        // Player 1's spawner learned the map's spawn points from the map-load event, before the joined rider existed,
        // so the joined rider's spawner knows only where it started and its respawn goes nowhere. It shares player 1's
        // instead: the spawn point list and the arrays kept alongside it. Each rider's chosen spawn point (a static
        // index into that list, and the spawner's own field) is its own (Drones), and so are its spawn markers; a new
        // rider starts with player 1's choice (withChoice).
        static int ShareSpawnPoints(Rider from, Rider to, bool withChoice)
        {
            if (from?.Spawner == null || to?.Spawner == null) return 0;
            const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            int n = 0;
            foreach (var p in typeof(RagdollSpawner).GetProperties(F))
            {
                var type = p.PropertyType;
                bool spawnPoints = withChoice && (type.FullName ?? "").Contains("SpawnPoint") && !(type.FullName ?? "").Contains("SpawnPointMenu");
                bool collection = typeof(Il2CppObjectBase).IsAssignableFrom(type) &&
                    (type.Name.StartsWith("Il2CppReferenceArray") || type.Name.StartsWith("Il2CppStructArray") || type.Name.StartsWith("Dictionary") || type.Name.StartsWith("List"));
                if (collection && type.IsGenericType && Array.Exists(type.GetGenericArguments(), a => a == typeof(SpawnPointMenu))) continue;
                // A Nullable field's interop getter throws when it holds no value; the pending spawn choice isn't needed.
                if (!(spawnPoints || collection) || type.Name.StartsWith("Nullable") || !Refs.HasNativeField(p)) continue;
                try { p.SetValue(to.Spawner, p.GetValue(from.Spawner)); n++; }
                catch (Exception e) { Plugin.L.LogWarning($"couldn't share the spawner's {p.Name}: {e.Message}"); }
            }
            return n;
        }

        static void RequestRebuild()
        {
            var scene = Mujoco.MjScene.Instance;
            lastBuild = BuildOf(scene);
            scene.RecreationRequester = "JibbersSplitscreen";
            scene.SceneRecreationAtLateUpdateRequested = true;
        }

        static unsafe (int builds, IntPtr data, double ms) BuildOf(Mujoco.MjScene scene) =>
            (scene.FullBuildCount, (IntPtr)scene.Data, scene.LastRebuildMs);

        static FollowCam FindPlayerOneCamera()
        {
            FollowCam any = null;
            foreach (var o in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<FollowCam>()))
            {
                var fc = o.Cast<FollowCam>();
                if (!fc.isActiveAndEnabled || fc.name.Contains("(P")) continue;
                if (fc.name == "WorldCamera") return fc;
                any ??= fc;
            }
            return any;
        }

        // Each joined rider's part of the screen, in joining order: the whole screen for one, halves for two (side by
        // side, or stacked with TopBottom), quarters for three or four (the fourth quarter is empty with three).
        internal static Rect[] Layout(int n)
        {
            if (n <= 1) return new[] { new Rect(0, 0, 1, 1) };
            if (n == 2)
                return Plugin.TopBottom.Value ? new[] { new Rect(0, 0.5f, 1, 0.5f), new Rect(0, 0, 1, 0.5f) }
                                              : new[] { new Rect(0, 0, 0.5f, 1), new Rect(0.5f, 0, 0.5f, 1) };
            return new[] { new Rect(0, 0.5f, 0.5f, 0.5f), new Rect(0.5f, 0.5f, 0.5f, 0.5f), new Rect(0, 0, 0.5f, 0.5f), new Rect(0.5f, 0, 0.5f, 0.5f) };
        }

        // The screen rect each rider is drawn in, by rider index (Rect zero for an absent rider), and the empty ones.
        // Several parts ask every frame; the answer is kept until the riders shown or the layout setting change, so
        // callers must not change what they get.
        internal static (Rect[] byRider, List<Rect> empty) Screens()
        {
            int mask = Plugin.TopBottom.Value ? 1 << Max : 0;
            for (int k = 0; k < Max; k++) if (k == 0 ? riders[0] != null : Has(k)) mask |= 1 << k;
            if (screens.byRider != null && mask == screensMask) return screens;
            var shown = new List<int>();
            for (int k = 0; k < Max; k++) if ((mask & (1 << k)) != 0) shown.Add(k);
            var rects = Layout(shown.Count);
            var byRider = new Rect[Max];
            for (int i = 0; i < shown.Count; i++) byRider[shown[i]] = rects[i];
            var empty = new List<Rect>();
            for (int i = shown.Count; i < rects.Length; i++) empty.Add(rects[i]);
            screensMask = mask;
            return screens = (byRider, empty);
        }

        static (Rect[] byRider, List<Rect> empty) screens;
        static int screensMask;

        static void ApplyLayout()
        {
            var (byRider, _) = Screens();
            for (int k = 0; k < Max; k++)
            {
                var r = riders[k];
                if (r == null || !Alive(r.Camera) || (k > 0 && !r.Joined)) continue;
                if (r.Camera.rect != byRider[k]) r.Camera.rect = byRider[k];
            }
        }

        static void KeepCameras()
        {
            var r0 = riders[0];
            for (int k = 1; k < Max; k++)
            {
                if (!Has(k)) continue;
                var r = riders[k];
                // The game retargets follow cameras on some events (PlayerSpawnEvent); keep each camera on its rider.
                if (!Same(r.Cam.target, r.Target)) r.Cam.target = r.Target;
                if (!Same(r.Cam.targetRagdoll, r.Ragdoll)) r.Cam.targetRagdoll = r.Ragdoll;
                if (Same(r0.Cam.targetRagdoll, r.Ragdoll)) { r0.Cam.targetRagdoll = r0.Ragdoll; r0.Cam.target = r0.Target; }
                if (cam0Tag != null && r.Camera.CompareTag(cam0Tag)) r.Camera.tag = "Untagged";
            }
            // Player 1's camera stays Camera.main, and no joined player's becomes it.
            if (cam0Tag != null && !r0.Camera.CompareTag(cam0Tag))
            {
                r0.Camera.tag = cam0Tag;
                if (retags++ == 0) Plugin.L.LogInfo($"the game moved the {cam0Tag} tag off player 1's camera; keeping it on player 1's");
            }
            ApplyLayout();
        }

        static void KeepRidersApart()
        {
            if (activeFrames < 30 || op != Op.None || Time.realtimeSinceStartup - lastShove < 1f) return;
            for (int a = 0; a < Max; a++)
                for (int b = a + 1; b < Max; b++)
                {
                    if (riders[a] == null || !Has(b) || (a > 0 && !Has(a))) continue;
                    if ((riders[a].Target.position - riders[b].Target.position).sqrMagnitude > 0.7f * 0.7f) continue;
                    var side = riders[b].Cam.transform.right; side.y = 0; side = side.normalized;
                    riders[b].Phys.Shift(side * Plugin.SpawnSpacing.Value + Vector3.up * 0.3f);
                    lastShove = Time.realtimeSinceStartup;
                    Plugin.L.LogInfo($"players {a + 1} and {b + 1} were inside each other (respawn?); moved player {b + 1} aside");
                    return;
                }
        }

        static void MuteListeners(GameObject go)
        {
            // Several FMOD listeners would mix every view; keep player 1's only.
            foreach (var c in go.GetComponentsInChildren(Il2CppType.Of<Behaviour>(), true))
            {
                var name = c.GetIl2CppType().Name;
                if (name == "StudioListener" || name == "AudioListener") c.Cast<Behaviour>().enabled = false;
            }
        }

        static void DestroyCamera(Rider r)
        {
            if (r == null || r.Index == 0) return;
            if (Alive(r.CamObject)) UnityEngine.Object.Destroy(r.CamObject);
            r.CamObject = null; r.Cam = null; r.Camera = null;
        }

        internal static bool Alive(UnityEngine.Object o)
        {
            // Unity's overloaded == treats destroyed objects as null.
            try { return o != null && o.Pointer != IntPtr.Zero && !o.WasCollected; }
            catch { return false; }
        }

        static bool Same(Il2CppObjectBase a, Il2CppObjectBase b) =>
            (a == null || a.Pointer == IntPtr.Zero) ? (b == null || b.Pointer == IntPtr.Zero) : (b != null && a.Pointer == b.Pointer);
    }
}
