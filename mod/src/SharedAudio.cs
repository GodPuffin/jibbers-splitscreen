// The game's looping sounds (ambience, ski ride, wind) are AudioManager loops: one FMOD event each, for "the player",
// which the rider's own code drives through AudioManager's static loop methods (void, first parameter an
// AudioManager.Loop: start, stop, volume, target, parameters). With several riders every rider's code drives them. In
// the first gamepad play test player 1 stood on piste while player 2 rode powder, so the ski ride loop changed surface
// at every physics step; each change starts a new surface event and fades the old one out. FMOD fell behind by
// thousands of instances (8,000-9,500 live ride sounds) and the game froze for 3-35 s at a time inside
// AudioManager.Update (see docs/NOTES.md, session 6 play test).
//
// In splitscreen the loops follow player 1, whose camera has the only listener (Session.MuteListeners): a loop call
// made while another rider's code runs (InputRouter.Current) is skipped. Players 2-4 keep their one-shot sounds
// (jumps, landings, hits), placed where they happen.
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace JibbersSplitscreen
{
    internal static class SharedAudio
    {
        const string Limitation = "with riders on different surfaces the game's ski ride sound restarts at every physics step and the game can freeze for seconds";
        static bool installed;
        // Which (rider, loop) skips have been logged, so each shows once a run.
        static readonly HashSet<(int, AudioManager.Loop)> logged = new HashSet<(int, AudioManager.Loop)>();
        // Skipped calls since the last report, per rider; reported once a minute while any are skipped.
        static readonly int[] skipped = new int[Session.Max];
        static float nextReport;

        internal static void Install()
        {
            try
            {
                const BindingFlags F = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                var names = new List<string>();
                foreach (var m in typeof(AudioManager).GetMethods(F))
                {
                    var ps = m.GetParameters();
                    if (m.ReturnType != typeof(void) || ps.Length == 0 || ps[0].ParameterType != typeof(AudioManager.Loop)) continue;
                    if (!InputRouter.ClaimCode(m)) { Plugin.L.LogInfo($"not guarding AudioManager.{m.Name}: its code is shared with a method already patched"); continue; }
                    try
                    {
                        Plugin.Patcher.Patch(m, prefix: new HarmonyMethod(typeof(SharedAudio), nameof(OnlyPlayerOne)));
                        names.Add($"{m.Name}({string.Join(", ", Array.ConvertAll(ps, p => p.ParameterType.Name))})");
                    }
                    catch (Exception e) { Plugin.L.LogWarning($"couldn't guard AudioManager.{m.Name}: {e.Message}"); }
                }
                if (names.Count == 0) { Plugin.L.LogWarning($"can't find AudioManager's loop methods; {Limitation}"); return; }
                installed = true;
                Plugin.L.LogInfo($"sound: the game's loops (ambience, ski ride, wind) follow player 1 in splitscreen ({string.Join(", ", names)})");
            }
            catch (Exception e) { Plugin.L.LogWarning($"couldn't set up the game's loop sounds for splitscreen: {e.Message}; {Limitation}"); }
        }

        public static bool OnlyPlayerOne(AudioManager.Loop __0)
        {
            int k = InputRouter.Current;
            if (!installed || k <= 0 || k >= Session.Max || !Session.Shared) return true;
            skipped[k]++;
            if (logged.Add((k, __0))) Plugin.L.LogInfo($"sound: player {k + 1}'s code drives the {__0} loop; skipped (the loops follow player 1)");
            return false;
        }

        // Once a minute, while any loop calls were skipped: how many, per player (a check that they keep coming).
        internal static void Frame()
        {
            if (!installed) return;
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (now < nextReport) return;
            nextReport = now + 60;
            string line = null;
            for (int k = 1; k < Session.Max; k++)
            {
                if (skipped[k] == 0) continue;
                line = (line == null ? "" : line + ", ") + $"player {k + 1} {skipped[k]}";
                skipped[k] = 0;
            }
            if (line != null) Plugin.L.LogDebug($"sound: loop calls skipped in the last minute: {line}");
        }
    }
}
