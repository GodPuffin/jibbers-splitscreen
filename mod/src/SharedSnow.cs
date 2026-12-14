// Powder tracks around more than one rider. The snow painter (TerrainPainter) draws the tracks skis carve in powder only
// in a window of 16 x 16 cells of 16 m, 256 m across, centred on the camera it follows: player 1's. A rider outside it
// leaves no tracks, and their legs vanish into smooth snow. Riding is the same inside and outside the window (the same
// speeds and depth in an A/B test, docs/NOTES.md, session 8): skis carve tiles wherever they go; the window only decides
// which tiles are drawn.
//
// In a splitscreen game:
// - The window is bigger: PowderWindow cells (64 by default, 1024 m). The painter reads its size (windowDim) once, in
//   Awake, to size its window map, so a prefix there sets it; the painter is made with the map, after SPLITSCREEN is
//   picked. Tiles still come from the same pool of 64, given out where skis carve and taken back oldest first, and the
//   shaders read the window's size from the painter's global vector, so the size costs only the window map (no
//   change in frame time measured).
// - The window is centred on the riders: on all of them when they fit in it (within the window less 32 m on each
//   side), else on the largest group that fits, preferring groups with lower-numbered players (player 1 first). It
//   does that by moving the followed camera to that centre while the painter's LateUpdate runs, and back at once:
//   nothing renders from there.
using System;
using HarmonyLib;
using UnityEngine;

namespace JibbersSplitscreen
{
    internal static class SharedSnow
    {
        const string Limitation = "powder tracks show only within about 128 m of player 1's camera";
        const string SizeLimitation = "powder tracks show only within the game's 256 m window, so riders more than about 190 m apart don't all leave them";
        const float Cell = 16f;
        // Room left around the riders inside the window, in metres on each side (the window moves in whole cells).
        const float Margin = 32f;

        static bool installed, broken, moved, loggedFirst;
        static Transform movedCam;
        static Vector3 saved;
        static readonly Vector3[] at = new Vector3[Session.Max];
        static readonly bool[] has = new bool[Session.Max];

        internal static void Install()
        {
            try
            {
                var lateUpdate = AccessTools.Method(typeof(TerrainPainter), "LateUpdate");
                if (lateUpdate == null) { Plugin.L.LogWarning($"can't find TerrainPainter.LateUpdate; {Limitation}"); return; }
                if (!InputRouter.ClaimCode(lateUpdate)) { Plugin.L.LogWarning($"TerrainPainter.LateUpdate shares code with a method already patched; {Limitation}"); return; }
                Plugin.Patcher.Patch(lateUpdate, prefix: new HarmonyMethod(typeof(SharedSnow), nameof(BeforePaint)),
                    finalizer: new HarmonyMethod(typeof(SharedSnow), nameof(AfterPaint)));
                installed = true;
                Plugin.L.LogInfo("snow: the painter's window is centred on the riders in splitscreen");
            }
            catch (Exception e) { Plugin.L.LogWarning($"couldn't set up powder around every rider: {e.Message}; {Limitation}"); }
            InstallSize();
        }

        static void InstallSize()
        {
            try
            {
                var awake = AccessTools.Method(typeof(TerrainPainter), "Awake");
                if (awake == null) { Plugin.L.LogWarning($"can't find TerrainPainter.Awake; {SizeLimitation}"); return; }
                if (!InputRouter.ClaimCode(awake)) { Plugin.L.LogWarning($"TerrainPainter.Awake shares code with a method already patched; {SizeLimitation}"); return; }
                Plugin.Patcher.Patch(awake, prefix: new HarmonyMethod(typeof(SharedSnow), nameof(BeforeAwake)));
                Plugin.L.LogInfo($"snow: the painter's window is {Plugin.PowderWindow.Value} cells across in a splitscreen game");
            }
            catch (Exception e) { Plugin.L.LogWarning($"couldn't make the powder window bigger: {e.Message}; {SizeLimitation}"); }
        }

        // Before the painter sizes its window map from windowDim. Only in a game started from SPLITSCREEN.
        public static void BeforeAwake(TerrainPainter __instance)
        {
            try
            {
                if (!Mode.On || __instance == null) return;
                int want = Plugin.PowderWindow.Value, was = __instance.windowDim;
                if (want <= was) return;
                __instance.windowDim = want;
                Plugin.L.LogInfo($"snow: the powder window is {want} cells of 16 m ({want * 16} m) in this game; the game's is {was}");
            }
            catch (Exception e) { Plugin.L.LogWarning($"couldn't make the powder window bigger: {e.Message}; {SizeLimitation}"); }
        }

        public static void BeforePaint(TerrainPainter __instance)
        {
            moved = false;
            if (!installed || broken || !Session.Shared || __instance == null) return;
            try
            {
                var cam = PainterCamera(__instance);
                if (cam == null) return;
                int n = 0;
                for (int k = 0; k < Session.Max; k++)
                {
                    has[k] = false;
                    if (k > 0 && !Session.Has(k)) continue;
                    var r = Session.Get(k);
                    var p = r?.Phys.RootPosition();
                    if (p == null) continue;
                    at[k] = p.Value;
                    has[k] = true;
                    n++;
                }
                if (n < 2 || !has[0]) return;
                float fit = __instance.windowDim * Cell - 2 * Margin;
                if (!Centre(fit, out var centre, out int group)) return;
                // Only player 1 in the group: the game's own centre (the camera) is right.
                if (group == 1) return;
                var t = cam.transform;
                saved = t.position;
                t.position = new Vector3(centre.x, saved.y, centre.z);
                movedCam = t;
                moved = true;
                if (!loggedFirst)
                {
                    loggedFirst = true;
                    Plugin.L.LogInfo($"snow: first window centred on more than player 1 (players mask {group}, centre {centre.x:F0}, {centre.z:F0})");
                }
            }
            catch (Exception e)
            {
                broken = true;
                Plugin.L.LogWarning($"powder around every rider failed: {e.Message}; {Limitation} from now on");
            }
        }

        // Runs even if LateUpdate threw, and passes the exception on.
        // The camera the painter follows (wet in build 27195833). In its own method, so a game update that renames it
        // throws in BeforePaint's try, and the game's own painting still runs (tools\Names.cs).
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static Component PainterCamera(TerrainPainter painter) => painter.wet;

        public static Exception AfterPaint(Exception __exception)
        {
            if (moved)
            {
                moved = false;
                try { if (movedCam != null) movedCam.position = saved; }
                catch (Exception e) { broken = true; Plugin.L.LogWarning($"couldn't put the camera back after the snow painter: {e.Message}"); }
                movedCam = null;
            }
            return __exception;
        }

        // The largest group of riders whose extent (x and z) fits, preferring groups with lower-numbered players; its
        // centre and members (bit k = player k + 1).
        static bool Centre(float fit, out Vector3 centre, out int group)
        {
            centre = Vector3.zero;
            group = 0;
            int best = 0, bestCount = 0;
            for (int mask = 1; mask < 1 << Session.Max; mask++)
            {
                if ((mask & 1) == 0) continue; // the window always keeps player 1, whose camera it follows
                int count = 0;
                bool ok = true;
                float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
                for (int k = 0; k < Session.Max && ok; k++)
                {
                    if ((mask & (1 << k)) == 0) continue;
                    if (!has[k]) { ok = false; break; }
                    count++;
                    minX = Mathf.Min(minX, at[k].x); maxX = Mathf.Max(maxX, at[k].x);
                    minZ = Mathf.Min(minZ, at[k].z); maxZ = Mathf.Max(maxZ, at[k].z);
                }
                if (!ok || maxX - minX > fit || maxZ - minZ > fit) continue;
                // More riders wins; at a tie, the group whose missing players have the higher numbers (a lower mask
                // complement reads as "keeps player 2 over player 3").
                if (count > bestCount || (count == bestCount && Prefer(mask, best)))
                {
                    best = mask; bestCount = count;
                    centre = new Vector3((minX + maxX) / 2, 0, (minZ + maxZ) / 2);
                }
            }
            group = best;
            return best != 0;
        }

        // Whether group a keeps a lower-numbered player than group b where they differ.
        static bool Prefer(int a, int b)
        {
            int diff = a ^ b;
            if (diff == 0) return false;
            int lowest = diff & -diff;
            return (a & lowest) != 0;
        }
    }
}
