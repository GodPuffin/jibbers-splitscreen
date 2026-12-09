// Lamps and other lights for every rider. The game's DynamicLight checks its distance to player 1's camera ten times a
// second: it keeps that camera's transform (vih in build 27195833, taken from the scene's FollowCam), and past a set
// distance the light goes out, nearer it fades in. Only the nearest few lights marked as limited stay on, ranked by
// that distance. So lights near a joined player far from player 1 stayed dark. During a splitscreen game each check
// measures from the nearest player's camera: a prefix on the check (ckf in build 27195833, found as DynamicLight's one
// instance bool method without parameters) puts the nearest joined player's camera in that field when it is nearer
// than player 1's, and a finalizer puts the old one back. The field is DynamicLight's one Transform field, read and
// written raw at its offset (with IL2CPP's write barrier), so a check makes no wrapper for it.
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace JibbersSplitscreen
{
    internal static class Lights
    {
        const int Max = RiderStatics.Max;
        const string Limitation = "lights far from player 1 stay dark for the other players";

        static int cameraOffset = -1;
        static bool broken, logged;

        // Each player's camera this frame: where it is and its transform's IL2CPP object; player 1 first if it has one.
        static readonly Vector3[] at = new Vector3[Max];
        static readonly IntPtr[] transforms = new IntPtr[Max];
        static readonly int[] whose = new int[Max];
        static int frame = -1, count;

        // What a check changed: whether it put a joined player's camera in, and what was there before (maybe nothing).
        public struct Swap
        {
            public bool Done;
            public IntPtr Before;
        }

        internal static void Install()
        {
            try
            {
                const BindingFlags I = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                var checks = new List<MethodInfo>();
                foreach (var m in typeof(DynamicLight).GetMethods(I))
                    if (!m.IsSpecialName && m.ReturnType == typeof(bool) && m.GetParameters().Length == 0) checks.Add(m);
                var fields = new List<PropertyInfo>();
                foreach (var p in typeof(DynamicLight).GetProperties(I))
                    if (p.PropertyType == typeof(Transform) && Refs.HasNativeField(p)) fields.Add(p);
                if (checks.Count != 1 || fields.Count != 1)
                {
                    Plugin.L.LogWarning($"can't tell which DynamicLight method checks its distance ({checks.Count} candidates) or which field keeps the camera ({fields.Count} candidates); {Limitation}");
                    return;
                }
                cameraOffset = Refs.InstanceOffset(fields[0]);
                if (cameraOffset < 0) { Plugin.L.LogWarning($"can't find where DynamicLight.{fields[0].Name} sits; {Limitation}"); return; }
                if (!InputRouter.ClaimCode(checks[0])) { Plugin.L.LogWarning($"DynamicLight.{checks[0].Name} shares code with a method already patched; {Limitation}"); return; }
                Plugin.Patcher.Patch(checks[0], prefix: new HarmonyMethod(typeof(Lights), nameof(BeforeCheck)),
                    finalizer: new HarmonyMethod(typeof(Lights), nameof(AfterCheck)));
                Plugin.L.LogInfo($"lights: DynamicLight.{checks[0].Name} measures from the nearest player's camera in splitscreen (camera {fields[0].Name} at 0x{cameraOffset:X})");
            }
            catch (Exception e) { Plugin.L.LogWarning($"couldn't set up lights for every rider: {e.Message}; {Limitation}"); }
        }

        public static void BeforeCheck(DynamicLight __instance, out Swap __state)
        {
            __state = default;
            if (broken || __instance == null || !Session.Shared) return;
            try
            {
                if (Cameras() < 2) return;
                var p = __instance.transform.position;
                int best = 0;
                float bestD = (at[0] - p).sqrMagnitude;
                for (int i = 1; i < count; i++)
                {
                    float d = (at[i] - p).sqrMagnitude;
                    if (d < bestD) { bestD = d; best = i; }
                }
                if (whose[best] == 0) return;
                var before = Refs.ReadRef(__instance, cameraOffset);
                if (before == transforms[best]) return;
                Refs.WriteRef(__instance, cameraOffset, transforms[best]);
                __state = new Swap { Done = true, Before = before };
                if (!logged)
                {
                    logged = true;
                    Plugin.L.LogInfo($"a light is nearest player {whose[best] + 1}'s camera: it turns on and fades by their distance (logged once)");
                }
            }
            catch (Exception e)
            {
                broken = true;
                Plugin.L.LogWarning($"lights for every rider failed: {e.Message}; {Limitation} from now on");
            }
        }

        // Runs even if the check threw, and passes the exception on unchanged.
        public static Exception AfterCheck(DynamicLight __instance, Swap __state, Exception __exception)
        {
            if (__state.Done)
                try { Refs.WriteRef(__instance, cameraOffset, __state.Before); }
                catch (Exception e)
                {
                    broken = true;
                    Plugin.L.LogWarning($"couldn't put back a light's camera: {e.Message}; {Limitation} from now on");
                }
            return __exception;
        }

        // The players' cameras this frame (FollowCam transforms, like the game's); how many.
        static int Cameras()
        {
            int now = Time.frameCount;
            if (now == frame) return count;
            frame = now;
            count = 0;
            for (int k = 0; k < Max; k++)
            {
                var r = Session.Get(k);
                if (r == null || (k > 0 && !Session.Has(k)) || !Refs.Alive(r.Cam)) continue;
                var t = r.Cam.transform;
                at[count] = t.position;
                transforms[count] = t.Pointer;
                whose[count] = k;
                count++;
            }
            return count;
        }
    }
}
