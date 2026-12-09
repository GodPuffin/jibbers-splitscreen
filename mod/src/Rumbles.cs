// Rumble per player. The game has one Rumble object (the static Rumble.bdor in build 27195833, made by Rumble.Create).
// Every rider's code asks it for vibration through two static methods: lce(Pulse, float, bool) for a pulse (landing,
// knockout, a hit) and lcf(Vibration, float) for a continuous one (skid, carve, grind), both found by signature. Each
// frame Rumble.Update plays what was asked on the gamepad Rewired last saw used (ReInput.controllers
// .GetLastActiveController()). In splitscreen that sent every player's rumble to one pad, which changed whenever
// someone pressed a button.
//
// During a splitscreen game:
// - Each joined player gets their own copy of the game's Rumble: a new GameObject with a Rumble that shares the game's
//   rumble settings, so it follows the game's rumble options, pause and focus handling as player 1's does.
// - While a Rumble updates, GetLastActiveController answers with the gamepad of the player it belongs to, or with none
//   for a player without one (so nothing vibrates). Player 1 keeps the game's Rumble, and their own pad.
// - A joined rider's requests are held and replayed once a frame with Rumble.bdor pointing at that player's copy.
//   Inside the physics step the game queues requests and plays them after the step on Rumble.bdor, which is player 1's
//   then; replaying from the frame keeps them with their player.
// Player 1's requests take the game's own path. If anything here is missing, rumble works as in the game.
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Rewired;
using UnityEngine;

namespace JibbersSplitscreen
{
    internal static class Rumbles
    {
        const int Max = RiderStatics.Max;
        const string Limitation = "every player's rumble plays on the gamepad used last";
        // At most this many pulses are held per frame (a rider asks for a few at a time).
        const int MaxPulses = 64;

        // Rumble.bdor (the game's Rumble), its IL2CPP field, Rumble.bdox (its settings), and the two requests.
        static PropertyInfo gameRumble, settings;
        static IntPtr gameRumbleField;
        static MethodInfo pulseRequest, vibrationRequest;
        static bool padsRouted, requestsRouted, replayBroken;

        // Each joined player's copy (by rider) and its address.
        static readonly Rumble[] copies = new Rumble[Max];
        static readonly IntPtr[] copyPtr = new IntPtr[Max];
        static bool active, loggedCopy;
        // The rider whose Rumble is updating, or -1; whether the held requests are being replayed.
        static int updating = -1;
        static bool replaying;
        static int mainThread = -1;

        // A joined rider's requests since the last frame: pulses in order, continuous vibrations at their strongest.
        static readonly List<(int rider, object pulse, float intensity, bool flag)> pulses = new List<(int, object, float, bool)>();
        static readonly Dictionary<(int rider, IntPtr vibration), (object vibration, float intensity)> vibrations =
            new Dictionary<(int, IntPtr), (object, float)>();
        static readonly List<(int rider, IntPtr vibration)> keys = new List<(int, IntPtr)>();

        internal static void Install()
        {
            try
            {
                const BindingFlags S = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                const BindingFlags I = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                var singletons = new List<PropertyInfo>();
                foreach (var p in typeof(Rumble).GetProperties(S))
                    if (p.PropertyType == typeof(Rumble) && Refs.HasNativeField(p)) singletons.Add(p);
                var settingsFields = new List<PropertyInfo>();
                foreach (var p in typeof(Rumble).GetProperties(I))
                    if (p.PropertyType == typeof(RumbleSettings) && Refs.HasNativeField(p)) settingsFields.Add(p);
                var pulseFound = new List<MethodInfo>();
                var vibrationFound = new List<MethodInfo>();
                foreach (var m in typeof(Rumble).GetMethods(S))
                {
                    if (m.ReturnType != typeof(void)) continue;
                    var ps = m.GetParameters();
                    if (ps.Length == 3 && ps[0].ParameterType.Name == "Pulse" && ps[1].ParameterType == typeof(float) && ps[2].ParameterType == typeof(bool))
                        pulseFound.Add(m);
                    if (ps.Length == 2 && ps[0].ParameterType.Name == "Vibration" && ps[1].ParameterType == typeof(float))
                        vibrationFound.Add(m);
                }
                if (singletons.Count != 1 || settingsFields.Count != 1)
                {
                    Plugin.L.LogWarning($"can't find the game's Rumble object or its settings ({singletons.Count} and {settingsFields.Count} candidates); {Limitation}");
                    return;
                }
                gameRumble = singletons[0];
                settings = settingsFields[0];
                gameRumbleField = Refs.StaticRefField(gameRumble);

                // Which pad each Rumble plays on.
                var update = AccessTools.Method(typeof(Rumble), "Update", Type.EmptyTypes);
                var helper = typeof(ReInput).GetProperty("controllers", BindingFlags.Static | BindingFlags.Public)?.PropertyType;
                // Not by name alone: there are also GetLastActiveController<T>() and GetLastActiveController(ControllerType).
                MethodInfo lastActive = null;
                if (helper != null)
                    foreach (var m in helper.GetMethods(I))
                        if (m.Name == "GetLastActiveController" && !m.IsGenericMethodDefinition && m.GetParameters().Length == 0 && m.ReturnType == typeof(Controller))
                            lastActive = m;
                if (update == null || lastActive == null) { Plugin.L.LogWarning($"can't find Rumble.Update or Rewired's GetLastActiveController(); {Limitation}"); return; }
                if (!InputRouter.ClaimCode(update) || !InputRouter.ClaimCode(lastActive))
                {
                    Plugin.L.LogWarning($"Rumble.Update or GetLastActiveController() shares code with a method already patched; {Limitation}");
                    return;
                }
                Plugin.Patcher.Patch(update, prefix: new HarmonyMethod(typeof(Rumbles), nameof(BeforeRumbleUpdate)),
                    finalizer: new HarmonyMethod(typeof(Rumbles), nameof(AfterRumbleUpdate)));
                Plugin.Patcher.Patch(lastActive, prefix: new HarmonyMethod(typeof(Rumbles), nameof(BeforeLastActive)));
                padsRouted = true;

                // Whose Rumble a request goes to.
                if (pulseFound.Count != 1 || vibrationFound.Count != 1 || gameRumbleField == IntPtr.Zero)
                {
                    Plugin.L.LogWarning($"can't find Rumble's pulse and vibration requests ({pulseFound.Count} and {vibrationFound.Count} candidates); "
                        + "player 1's gamepad plays every player's rumble");
                }
                else if (!InputRouter.ClaimCode(pulseFound[0]) || !InputRouter.ClaimCode(vibrationFound[0]))
                {
                    Plugin.L.LogWarning($"Rumble.{pulseFound[0].Name} or Rumble.{vibrationFound[0].Name} shares code with a method already patched; player 1's gamepad plays every player's rumble");
                }
                else
                {
                    pulseRequest = pulseFound[0];
                    vibrationRequest = vibrationFound[0];
                    Plugin.Patcher.Patch(pulseRequest, prefix: new HarmonyMethod(typeof(Rumbles), nameof(BeforePulse)));
                    Plugin.Patcher.Patch(vibrationRequest, prefix: new HarmonyMethod(typeof(Rumbles), nameof(BeforeVibration)));
                    requestsRouted = true;
                }
                Plugin.L.LogInfo($"rumble: each player's gamepad rumbles for their own rider (Rumble.{gameRumble.Name}, settings {settings.Name}"
                    + (requestsRouted ? $", requests {pulseRequest.Name} and {vibrationRequest.Name})" : ")"));
            }
            catch (Exception e) { Plugin.L.LogWarning($"couldn't set up rumble per player: {e.Message}; {Limitation}"); }
        }

        // ------------------------------------------------------------ session

        internal static void Begin()
        {
            active = padsRouted;
            mainThread = Environment.CurrentManagedThreadId;
            replayBroken = false;
            Drop(-1);
        }

        // Gives joined rider k their own Rumble.
        internal static void Join(int k)
        {
            if (!active || k <= 0 || k >= Max) return;
            Leave(k);
            try
            {
                var game = gameRumble.GetValue(null) as Rumble;
                if (!Refs.Alive(game)) { Plugin.L.LogWarning($"the game has no Rumble object; player {k + 1}'s gamepad won't rumble"); return; }
                var go = new GameObject($"Splitscreen rumble (P{k + 1})");
                var copy = go.AddComponent(Il2CppType.Of<Rumble>()).Cast<Rumble>();
                settings.SetValue(copy, settings.GetValue(game));
                copies[k] = copy;
                copyPtr[k] = copy.Pointer;
                if (!loggedCopy) { loggedCopy = true; Plugin.L.LogInfo($"rumble: player {k + 1} has their own copy of the game's Rumble, playing on their own gamepad"); }
            }
            catch (Exception e) { Plugin.L.LogWarning($"couldn't give player {k + 1} their own rumble: {e.Message}; their rumble plays on player 1's gamepad"); }
        }

        internal static void Leave(int k)
        {
            if (k <= 0 || k >= Max) return;
            Drop(k);
            var copy = copies[k];
            copies[k] = null;
            copyPtr[k] = IntPtr.Zero;
            // Its OnDestroy stops its pad's motors and drops its settings and event subscriptions.
            if (Refs.Alive(copy)) UnityEngine.Object.Destroy(copy.gameObject);
        }

        internal static void End()
        {
            for (int k = 1; k < Max; k++)
            {
                try { Leave(k); } catch (Exception e) { Plugin.L.LogWarning($"couldn't remove player {k + 1}'s rumble: {e.Message}"); }
            }
            active = false;
            updating = -1;
            Drop(-1);
        }

        // Forgets held requests: rider k's, or everyone's (-1).
        static void Drop(int k)
        {
            if (k < 0) { pulses.Clear(); vibrations.Clear(); return; }
            pulses.RemoveAll(p => p.rider == k);
            keys.Clear();
            foreach (var key in vibrations.Keys) if (key.rider == k) keys.Add(key);
            foreach (var key in keys) vibrations.Remove(key);
        }

        // Once a frame, outside the physics step: plays the joined riders' requests on their own Rumbles.
        internal static void Frame()
        {
            if (pulses.Count == 0 && vibrations.Count == 0) return;
            if (!active || replayBroken) { Drop(-1); return; }
            var game = Refs.ReadStatic(gameRumbleField);
            replaying = true;
            try
            {
                foreach (var (k, pulse, intensity, flag) in pulses)
                {
                    if (!Refs.Alive(copies[k])) continue;
                    Refs.WriteStatic(gameRumbleField, copyPtr[k]);
                    pulseRequest.Invoke(null, new object[] { pulse, intensity, flag });
                }
                foreach (var kv in vibrations)
                {
                    int k = kv.Key.rider;
                    if (!Refs.Alive(copies[k])) continue;
                    Refs.WriteStatic(gameRumbleField, copyPtr[k]);
                    vibrationRequest.Invoke(null, new object[] { kv.Value.vibration, kv.Value.intensity });
                }
            }
            catch (Exception e)
            {
                replayBroken = true;
                Plugin.L.LogWarning($"playing a joined player's rumble failed: {(e as TargetInvocationException)?.InnerException?.Message ?? e.Message}; "
                    + "player 1's gamepad plays every player's rumble from now on");
            }
            finally
            {
                Refs.WriteStatic(gameRumbleField, game);
                replaying = false;
                Drop(-1);
            }
        }

        // ------------------------------------------------------------ patches

        public static void BeforeRumbleUpdate(Rumble __instance)
        {
            if (!active || __instance == null) return;
            var p = __instance.Pointer;
            updating = 0;
            for (int k = 1; k < Max; k++) if (copyPtr[k] == p) { updating = k; break; }
        }

        public static Exception AfterRumbleUpdate(Exception __exception)
        {
            updating = -1;
            return __exception;
        }

        // While a Rumble updates: its player's gamepad (or none) instead of the one used last.
        public static bool BeforeLastActive(ref Controller __result)
        {
            int k = updating;
            if (k < 0) return true;
            __result = Controllers.PadFor(k);
            return false;
        }

        // A joined rider's request (its code runs as that rider: InputRouter.Current) is held for its own Rumble.
        static int HoldFor()
        {
            if (!active || replaying || replayBroken) return -1;
            int k = InputRouter.Current;
            if (k <= 0 || k >= Max || copyPtr[k] == IntPtr.Zero) return -1;
            return Environment.CurrentManagedThreadId == mainThread ? k : -1;
        }

        public static bool BeforePulse(object __0, float __1, bool __2)
        {
            int k = HoldFor();
            if (k < 0 || __0 == null) return true;
            if (pulses.Count < MaxPulses) pulses.Add((k, __0, __1, __2));
            return false;
        }

        public static bool BeforeVibration(object __0, float __1)
        {
            int k = HoldFor();
            if (k < 0 || __0 == null) return true;
            var key = (k, Refs.PtrOf(__0));
            if (!vibrations.TryGetValue(key, out var held) || __1 > held.intensity) vibrations[key] = (__0, __1);
            return false;
        }
    }
}
