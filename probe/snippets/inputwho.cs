// Which input actions the game reads through bxo (sag button, sah button down, sai axis, nsm, cmw) and as which rider
// (InputRouter.Current; -1 = outside any rider's routed code, which merges every player's input). Counts for 25 s,
// then logs them (source "inputwho") with Rewired action names, and removes the patches.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static Dictionary<string, int> counts = new Dictionary<string, int>();
    static Func<int> current;
    static void Count(string m, int a) { var k = m + "|" + a + "|" + current(); counts[k] = counts.TryGetValue(k, out var c) ? c + 1 : 1; }
    public static void PreSag(int __0) { try { Count("sag", __0); } catch { } }
    public static void PreSah(int __0) { try { Count("sah", __0); } catch { } }
    public static void PreSai(int __0) { try { Count("sai", __0); } catch { } }
    public static void PreNsm(int __0) { try { Count("nsm", __0); } catch { } }
    public static void PreCmw(int __0) { try { Count("cmw", __0); } catch { } }

    public static void Run(StringBuilder o)
    {
        Type router = null;
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            if (asm.GetName().Name == "JibbersSplitscreen") router = asm.GetType("JibbersSplitscreen.InputRouter");
        var cur = router.GetProperty("Current", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        current = () => (int)cur.GetValue(null);
        var t = typeof(RagdollController).Assembly.GetType("bxo");
        var h = new Harmony("probe.inputwho");
        foreach (var (name, pre) in new[] { ("sag", "PreSag"), ("sah", "PreSah"), ("sai", "PreSai"), ("nsm", "PreNsm"), ("cmw", "PreCmw") })
        {
            var m = t.GetMethod(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            try { h.Patch(m, prefix: new HarmonyMethod(typeof(Script), pre)); }
            catch (Exception e) { o.AppendLine($"{name}: {e.Message}"); }
        }
        var log = BepInEx.Logging.Logger.CreateLogSource("inputwho");
        float end = Time.realtimeSinceStartup + 25;
        Api.Frame["inputwho"] = () =>
        {
            if (Time.realtimeSinceStartup < end) return;
            Api.Frame.Remove("inputwho");
            try { h.UnpatchSelf(); } catch (Exception e) { log.LogWarning("unpatch: " + e.Message); }
            foreach (var kv in counts.OrderBy(k => k.Key))
            {
                var p = kv.Key.Split('|');
                string action = p[1];
                try { var a = Rewired.ReInput.mapping.GetAction(int.Parse(p[1])); if (a != null) action = $"{p[1]} {a.name}"; } catch { }
                log.LogInfo($"{p[0]} action {action}, rider {p[2]}: {kv.Value}");
            }
            log.LogInfo("done");
        };
        o.AppendLine("counting input reads for 25 s");
    }
}
