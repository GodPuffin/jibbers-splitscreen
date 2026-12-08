// Who starts and stops the ski ride sounds. Mode "on" patches yz's (RideAudio, RideAudio, Single) methods, yz's
// GUID-and-parameters sound methods and AudioManager's EventInstance creators and stoppers, counting calls per yz (rider
// model) and the splitscreen rider that was current; "read" prints the counts since "on" and removes the patches.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using SplitProbe;
using UnityEngine;

public static class Script
{
    const string Mode = "read";
    static Dictionary<string, int> counts;
    static Dictionary<IntPtr, string> who;
    static Func<int> current;
    static Stopwatch since;

    static string Who(yz y)
    {
        if (y == null) return "static";
        if (!who.TryGetValue(y.Pointer, out var s))
        {
            Vector3 p = default; try { p = y.bcyg.position; } catch { }
            who[y.Pointer] = s = $"yz{who.Count} at ({p.x:F0}, {p.y:F0}, {p.z:F0})";
        }
        return s;
    }
    static void Count(string key) { counts[key] = counts.TryGetValue(key, out var c) ? c + 1 : 1; }

    public static void RidePre(MethodBase __originalMethod, yz __instance, AudioManager.RideAudio __0, AudioManager.RideAudio __1, float __2)
    {
        try { Count($"yz.{__originalMethod.Name} {Who(__instance)} rider {current()} {__0} -> {__1}"); } catch { }
    }
    public static void YzPre(MethodBase __originalMethod, yz __instance)
    {
        try { Count($"yz.{__originalMethod.Name} {Who(__instance)} rider {current()}"); } catch { }
    }
    public static void StaticPre(MethodBase __originalMethod)
    {
        try { Count($"AudioManager.{__originalMethod.Name}({string.Join(",", __originalMethod.GetParameters().Select(p => p.ParameterType.Name))}) rider {current()}"); } catch { }
    }

    public static void Run(StringBuilder o)
    {
        var old = AppDomain.CurrentDomain.GetData("ridetrace.unpatch") as Action;
        if (Mode == "read")
        {
            var data = AppDomain.CurrentDomain.GetData("ridetrace.counts") as Dictionary<string, int>;
            var clock = AppDomain.CurrentDomain.GetData("ridetrace.clock") as Stopwatch;
            if (data == null) { o.AppendLine("not on"); return; }
            o.AppendLine($"over {clock.Elapsed.TotalSeconds:F1} s:");
            foreach (var kv in data.OrderByDescending(k => k.Value).Take(60)) o.AppendLine($"  {kv.Value,7} {kv.Key}");
            int removed = 0;
            foreach (var m in Harmony.GetAllPatchedMethods().ToList())
            {
                var info = Harmony.GetPatchInfo(m);
                if (info == null || !info.Owners.Contains("probe.ridetrace")) continue;
                try { new Harmony("probe.ridetrace").Unpatch(m, HarmonyPatchType.All, "probe.ridetrace"); removed++; }
                catch (Exception e) { o.AppendLine($"unpatch {m.Name}: {e.GetType().Name}"); }
            }
            AppDomain.CurrentDomain.SetData("ridetrace.unpatch", null);
            AppDomain.CurrentDomain.SetData("ridetrace.counts", null);
            o.AppendLine($"removed {removed} patches");
            return;
        }
        old?.Invoke();
        counts = new Dictionary<string, int>(); who = new Dictionary<IntPtr, string>(); since = Stopwatch.StartNew();
        AppDomain.CurrentDomain.SetData("ridetrace.counts", counts);
        AppDomain.CurrentDomain.SetData("ridetrace.clock", since);
        Type router = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen") router = a.GetType("JibbersSplitscreen.InputRouter");
        var cur = router.GetProperty("Current", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        var curF = router.GetField("current", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        current = () => Convert.ToInt32(cur != null ? cur.GetValue(null) : curF.GetValue(null));

        var harmony = new Harmony("probe.ridetrace");
        int n = 0;
        var ra = typeof(AudioManager.RideAudio);
        foreach (var m in typeof(yz).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            var ps = m.GetParameters();
            try
            {
                if (ps.Length == 3 && ps[0].ParameterType == ra && ps[1].ParameterType == ra && ps[2].ParameterType == typeof(float))
                { harmony.Patch(m, prefix: new HarmonyMethod(typeof(Script), nameof(RidePre))); n++; }
                else if (ps.Length == 2 && ps[0].ParameterType.Name == "GUID")
                { harmony.Patch(m, prefix: new HarmonyMethod(typeof(Script), nameof(YzPre))); n++; }
            }
            catch (Exception e) { o.AppendLine($"yz.{m.Name}: {e.Message}"); }
        }
        foreach (var m in typeof(AudioManager).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            var ps = m.GetParameters();
            bool hit = m.ReturnType.Name == "EventInstance" || (ps.Length > 0 && ps[0].ParameterType.Name == "EventInstance") || (ps.Length > 0 && ps[0].ParameterType.Name == "EventReference" && m.ReturnType == typeof(void));
            if (!hit) continue;
            try { harmony.Patch(m, prefix: new HarmonyMethod(typeof(Script), nameof(StaticPre))); n++; }
            catch (Exception e) { o.AppendLine($"AudioManager.{m.Name}: {e.Message}"); }
        }
        AppDomain.CurrentDomain.SetData("ridetrace.unpatch", (Action)(() => harmony.UnpatchSelf()));
        o.AppendLine($"tracing {n} methods");
    }
}
