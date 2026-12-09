// Per-player input. Every gameplay input read in Jibbers goes through one static helper class (obfuscated, `bxo` in
// build 27195833) that loops over a cached Rewired Player[] and merges all players. While a method of one rider's
// components (or its camera) runs, this narrows that array to the rider's own Rewired player, then puts it back.
// The rider's own Update/FixedUpdate/LateUpdate and its physics-step callbacks are wrapped, which covers the input
// snapshot, respawn buttons, grabs, skis/poles and camera orbit without knowing their obfuscated names.
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Common;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Rewired;
using UnityEngine;

namespace JibbersSplitscreen
{
    internal static class InputRouter
    {
        const int Max = RiderStatics.Max;
        static PropertyInfo playersProp;
        static Il2CppReferenceArray<Player> all, none;
        static readonly Il2CppReferenceArray<Player>[] single = new Il2CppReferenceArray<Player>[Max];
        static readonly Dictionary<IntPtr, int> owner = new Dictionary<IntPtr, int>();
        // What each wrapped call replaced: the list's address (and the list itself if it isn't one of ours, to keep it
        // alive while the static doesn't hold it) and the rider whose code was running.
        static readonly Stack<(IntPtr players, Il2CppReferenceArray<Player> keep, int rider)> stack = new Stack<(IntPtr, Il2CppReferenceArray<Player>, int)>();
        // The list's IL2CPP field and our lists' addresses: the switch around every wrapped call reads and writes the
        // static raw, which allocates nothing (a wrapper per read made garbage hundreds of times a frame).
        static IntPtr playersField;
        static IntPtr allPtr, nonePtr;
        static readonly IntPtr[] singlePtr = new IntPtr[Max];
        static readonly HashSet<IntPtr> patchedCode = new HashSet<IntPtr>();
        static readonly HashSet<MethodBase> patched = new HashSet<MethodBase>();
        static readonly HashSet<MethodBase> unpatchable = new HashSet<MethodBase>();
        static int current = -1;
        static RiderStatics statics;

        // Testing aid: the rider that the keyboard's Rewired player (0) drives; that rider's Rewired player drives
        // rider 1 instead.
        internal static int KeyboardRider;
        // Riders whose game code gets no input (their outfit picker or menu is open).
        internal static readonly bool[] Blocked = new bool[Max];
        // The rider whose code is running, or -1.
        internal static int Current => current;
        internal static bool Active => statics != null;
        // The game's input class: the one holding the Player[] (after Resolve).
        internal static Type HelperType => playersProp?.DeclaringType;

        // Finds the static Player[] the game's input helpers read: by its old name first, else by its type.
        internal static bool Resolve()
        {
            if (playersProp != null) return true;
            const BindingFlags F = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            var known = Refs.GameAssembly.GetType("bxo")?.GetProperty("bjkd", F);
            if (known != null && known.PropertyType == typeof(Il2CppReferenceArray<Player>)) { playersProp = known; }
            else
            {
                Type[] types;
                try { types = Refs.GameAssembly.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types; }
                foreach (var t in types)
                {
                    if (t == null) continue;
                    foreach (var p in t.GetProperties(F))
                        if (p.PropertyType == typeof(Il2CppReferenceArray<Player>) && p.GetMethod != null && p.SetMethod != null)
                        {
                            if (playersProp != null) { Plugin.L.LogWarning($"more than one Player[] static: {playersProp.DeclaringType.Name}.{playersProp.Name} and {t.Name}.{p.Name}; using the first"); continue; }
                            playersProp = p;
                        }
                }
            }
            if (playersProp != null)
            {
                playersField = Refs.StaticRefField(playersProp);
                Plugin.L.LogInfo($"input player list: {playersProp.DeclaringType.Name}.{playersProp.Name}" + (playersField == IntPtr.Zero ? " (switched through Il2CppInterop)" : ""));
            }
            return playersProp != null;
        }

        static Il2CppReferenceArray<Player> Get() => (Il2CppReferenceArray<Player>)playersProp.GetValue(null);
        static void Set(Il2CppReferenceArray<Player> players) => playersProp.SetValue(null, players);

        // Starts routing when the splitscreen session starts, with player 1's rider. Joined riders are added as they're
        // created, so their first Start, physics callbacks and rebuild handlers already run as them: with their input
        // and their singletons.
        internal static void Begin(Transform root0, FollowCam cam0, RiderStatics riderStatics)
        {
            statics = riderStatics;
            all = Get();
            if (all == null || all.Length == 0)
            {
                // The game fills the list lazily; build it from Rewired's gameplay players.
                var list = new List<Player>();
                for (int i = 0; i < ReInput.players.playerCount; i++) list.Add(ReInput.players.GetPlayer(i));
                all = new Il2CppReferenceArray<Player>(list.ToArray());
            }
            none = new Il2CppReferenceArray<Player>(0);
            for (int i = 0; i < Max; i++)
                single[i] = i < ReInput.players.playerCount ? new Il2CppReferenceArray<Player>(new[] { ReInput.players.GetPlayer(i) }) : none;
            allPtr = all.Pointer;
            nonePtr = none.Pointer;
            for (int i = 0; i < Max; i++) singlePtr[i] = single[i].Pointer;
            for (int i = 0; i < Max; i++) Blocked[i] = false;
            KeyboardRider = 0;
            // Outside the riders' own code the game's input belongs to player 1: the pause menu, the phone, chat,
            // object placing. A joined player's buttons only drive their own rider and their own menu.
            Set(Base());

            owner.Clear();
            Own(root0, 0);
            owner[cam0.Pointer] = 0;
            // The scene's Manager reads the hold-to-respawn button and raises the reset; it is player 1's.
            foreach (var o in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<Manager>())) owner[o.Pointer] = 0;

            var types = Refs.GameTypesOn(root0);
            if (!types.Contains(typeof(FollowCam))) types.Add(typeof(FollowCam));
            if (!types.Contains(typeof(Manager))) types.Add(typeof(Manager));
            int before = patched.Count;
            foreach (var t in types) PatchType(t);
            Contexts.Install();
            Plugin.L.LogInfo($"input routing on for {owner.Count} components ({patched.Count - before} methods newly wrapped, {patched.Count} in total)");
        }

        internal static void AddRider(int rider, Transform root)
        {
            Own(root, rider);
            foreach (var t in Refs.GameTypesOn(root)) PatchType(t);
        }

        internal static void AddCamera(FollowCam cam, int rider) => owner[cam.Pointer] = rider;

        // A rider's part that lives outside the rider (a joined rider's cloth simulation): its code runs as that rider
        // too, and its handlers of one rider's events (respawns) only hear that rider's.
        internal static void AddPart(Component part, int rider)
        {
            if (statics == null || part == null) return;
            owner[part.Pointer] = rider;
            var type = Refs.InteropType(part);
            if (type != null) PatchType(type);
        }

        internal static void RemoveRider(int rider)
        {
            var gone = new List<IntPtr>();
            foreach (var kv in owner) if (kv.Value == rider) gone.Add(kv.Key);
            foreach (var p in gone) owner.Remove(p);
            Blocked[rider] = false;
            if (KeyboardRider == rider) KeyboardRider = 0;
        }

        static void Own(Transform root, int rider)
        {
            foreach (var c in root.GetComponentsInChildren(Il2CppType.Of<Component>(), true)) owner[c.Pointer] = rider;
        }

        internal static void End()
        {
            owner.Clear();
            stack.Clear();
            current = -1;
            if (all != null && playersProp != null) Set(all);
            statics?.Apply(0);
            statics = null;
            for (int i = 0; i < Max; i++) Blocked[i] = false;
            KeyboardRider = 0;
        }

        // What a rider's code reads: its Rewired player, or nothing while its menu is open.
        static Il2CppReferenceArray<Player> PlayersOf(int rider) => Blocked[rider] ? none : single[PlayerFor(rider)] ?? none;
        static IntPtr PlayersPtrOf(int rider) => Blocked[rider] ? nonePtr : singlePtr[PlayerFor(rider)] != IntPtr.Zero ? singlePtr[PlayerFor(rider)] : nonePtr;

        static bool Ours(IntPtr p)
        {
            if (p == nonePtr || p == allPtr) return true;
            for (int i = 0; i < Max; i++) if (p == singlePtr[i]) return true;
            return false;
        }

        // Switches the game's input and singletons to a rider's, remembering what was there.
        static void Push(int rider)
        {
            if (playersField != IntPtr.Zero)
            {
                IntPtr was = Refs.ReadStatic(playersField);
                stack.Push((was, was == IntPtr.Zero || Ours(was) ? null : new Il2CppReferenceArray<Player>(was), current));
                Refs.WriteStatic(playersField, PlayersPtrOf(rider));
            }
            else
            {
                var was = Get();
                stack.Push((Refs.PtrOf(was), was, current));
                Set(PlayersOf(rider));
            }
            current = rider;
            statics?.Apply(rider);
        }

        // Puts back what the matching Push replaced.
        static void Pop()
        {
            var (players, keep, prev) = stack.Pop();
            if (playersField != IntPtr.Zero) Refs.WriteStatic(playersField, players);
            else Set(keep);
            current = prev;
            statics?.Apply(prev < 0 ? 0 : prev);
        }

        // What the rest of the game reads during a session: player 1's Rewired player.
        static Il2CppReferenceArray<Player> Base() => single[PlayerFor(0)] ?? none;

        // At the start of each frame. If an exception skipped a postfix, the narrowed list would leak into the rest of
        // the game; and the game may have rebuilt its list.
        internal static void RecoverIfLeaked()
        {
            if (stack.Count > 0)
            {
                Plugin.L.LogWarning($"input routing stack wasn't empty at frame start ({stack.Count}); resetting");
                stack.Clear();
                current = -1;
                statics?.Apply(0);
            }
            if (playersProp == null) return;
            if (statics == null) return;
            if (playersField != IntPtr.Zero)
            {
                var wantPtr = singlePtr[PlayerFor(0)] != IntPtr.Zero ? singlePtr[PlayerFor(0)] : nonePtr;
                if (Refs.ReadStatic(playersField) != wantPtr) Refs.WriteStatic(playersField, wantPtr);
                return;
            }
            var want = Base();
            var now = Get();
            if (now == null || now.Pointer != want.Pointer) Set(want);
        }

        // The Rewired player that drives a rider.
        internal static int PlayerFor(int rider)
        {
            if (KeyboardRider != 0)
            {
                if (rider == KeyboardRider) return 0;
                if (rider == 0) return KeyboardRider;
            }
            return rider;
        }

        // Runs `action` as if the rider's own code were running: its input, its singletons, its resets.
        internal static void RunAs(int rider, Action action)
        {
            Push(rider);
            try { action(); }
            finally
            {
                Pop();
            }
        }

        // ------------------------------------------------------------ patches

        // Unity messages run as their rider. Start, OnEnable, OnDisable and OnDestroy matter for the singletons: a part
        // registers or unregisters itself there.
        static readonly string[] Messages = { "Update", "LateUpdate", "FixedUpdate", "Start", "OnEnable", "OnDisable", "OnDestroy" };

        static void PatchType(Type t)
        {
            foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (m.IsAbstract || m.IsGenericMethodDefinition || m.ReturnType != typeof(void)) continue;
                var ps = m.GetParameters();
                bool unityMessage = ps.Length == 0 && Array.IndexOf(Messages, m.Name) >= 0;
                bool stepCallback = (ps.Length == 2 && ps[1].ParameterType.Name.EndsWith("Args")) || (ps.Length == 1 && ps[0].ParameterType.Name.EndsWith("Args"));
                bool busEvent = ps.Length == 1 && Refs.IsGameType(ps[0].ParameterType) && ps[0].ParameterType.Name.EndsWith("Event");
                bool reset = busEvent && Array.IndexOf(RiderEvents, ps[0].ParameterType.Name) >= 0;
                if (!unityMessage && !stepCallback && !busEvent) continue;
                if (patched.Contains(m)) continue;
                if (Refs.HasUnpatchableParameter(m, out var why))
                {
                    if (unpatchable.Add(m)) Plugin.L.LogInfo($"not wrapping {t.Name}.{m.Name}: Il2CppInterop can't pass its {why} through a patch; it runs for every rider");
                    continue;
                }
                // IL2CPP can fold identical methods into one piece of native code; wrap each piece of code once.
                var code = NativeCode(m);
                if (code != IntPtr.Zero && !patchedCode.Add(code)) { Plugin.L.LogDebug($"skip {t.Name}.{m.Name}: shares code with a wrapped method"); continue; }
                try
                {
                    var prefix = busEvent ? nameof(EventPrefix) : nameof(Prefix);
                    Plugin.Patcher.Patch(m, prefix: new HarmonyMethod(typeof(InputRouter), prefix), postfix: new HarmonyMethod(typeof(InputRouter), nameof(Postfix)));
                    patched.Add(m);
                    Plugin.L.LogDebug($"wrapped {t.Name}.{m.Name}({string.Join(", ", Array.ConvertAll(ps, p => p.ParameterType.Name))})" + (reset ? " as a per-rider event handler" : busEvent ? " as an event handler" : ""));
                }
                catch (Exception e) { Plugin.L.LogWarning($"couldn't wrap {t.Name}.{m.Name}: {e.Message}"); }
            }
        }

        // Claims a method's native code for one patch: false if that code is already patched (or claimed).
        internal static bool ClaimCode(MethodBase m)
        {
            var code = NativeCode(m);
            return code == IntPtr.Zero || patchedCode.Add(code);
        }

        internal static unsafe IntPtr NativeCode(MethodBase m)
        {
            try
            {
                var f = Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(m);
                if (f == null) return IntPtr.Zero;
                var info = (IntPtr)f.GetValue(null);
                return info == IntPtr.Zero ? IntPtr.Zero : *(IntPtr*)info; // Il2CppMethodInfo starts with methodPointer
            }
            catch { return IntPtr.Zero; }
        }

        public static void Prefix(Il2CppObjectBase __instance, out bool __state)
        {
            __state = false;
            if (owner.Count == 0 || __instance == null) return;
            if (!owner.TryGetValue(__instance.Pointer, out int rider)) return;
            Push(rider);
            __state = true;
        }

        public static void Postfix(bool __state, Il2CppObjectBase __instance, MethodBase __originalMethod)
        {
            if (Diag.On) Diag.Moved($"{__originalMethod.DeclaringType.Name}.{__originalMethod.Name} of {(__instance != null && owner.TryGetValue(__instance.Pointer, out int r) ? "player " + (r + 1) : "?")}");
            if (!__state || stack.Count == 0) return;
            Pop();
        }

        // The game's event bus delivers each event to every rider's handlers. Events about one rider (a respawn and its
        // end) belong to the rider whose code raised them, and to player 1 when raised from elsewhere (menus). Other
        // events (pause, map load) go to every rider. Either way a handler runs as its own rider.
        // The spawn selector's (drone's) enter and exit, a changed spawn point and a rider's spawn are one rider's too.
        // Handlers of events that can't go through a patch (OutfitChangeEvent, see Refs.HasUnpatchableParameter) aren't
        // wrapped, so they hear every rider's; Gear and Cloth keep a joined player's outfit theirs instead.
        static readonly string[] RiderEvents = { "ResetEvent", "RagdollResetFinishedEvent", "EnterOrbitCamEvent", "ExitOrbitCamEvent", "SpawnChangedEvent", "PlayerSpawnEvent", "TrickPerformedEvent" };

        public static bool EventPrefix(Il2CppObjectBase __instance, MethodBase __originalMethod, out bool __state)
        {
            __state = false;
            if (owner.Count == 0 || __instance == null) return true;
            if (!owner.TryGetValue(__instance.Pointer, out int rider)) return true;
            // IL2CPP folds identical handlers into one piece of code, so the name seen here may be a twin's (kb's reset
            // and reset-finished handlers, for one); both are rider events, so the decision is the same.
            var evt = __originalMethod.GetParameters()[0].ParameterType.Name;
            if (Array.IndexOf(RiderEvents, evt) >= 0)
            {
                bool run = current >= 0 ? current == rider : rider == 0;
                string raisedBy = current >= 0 ? "player " + (current + 1) : "the game";
                if (eventLogs.Count < 200 && eventLogs.Add($"{evt}|{__instance.GetType().Name}|{rider}|{raisedBy}|{run}"))
                    Plugin.L.LogInfo($"{evt} at {__instance.GetType().Name} of player {rider + 1}, raised by {raisedBy}: {(run ? "applied" : "ignored")} (logged once)");
                if (!run) return false;
                if (evt == "ResetEvent") ResetsApplied++;
            }
            Prefix(__instance, out __state);
            return true;
        }

        static readonly HashSet<string> eventLogs = new HashSet<string>();
        internal static int ResetsApplied;
    }
}
