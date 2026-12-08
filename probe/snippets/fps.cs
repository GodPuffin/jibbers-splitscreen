// Frame times and garbage collections over Seconds: every 20 s logs (BepInEx log, source "fps") the frames, average,
// 95th percentile and worst frame time, collections a second, and the riders' distance apart.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    const float Seconds = 40;

    public static void Run(StringBuilder o)
    {
        Type session = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen") session = a.GetType("JibbersSplitscreen.Session");
        const BindingFlags S = BindingFlags.NonPublic | BindingFlags.Static, I = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var get = session.GetMethod("Get", S);
        Func<int, Vector3?> pos = k =>
        {
            var r = get.Invoke(null, new object[] { k });
            if (r == null) return null;
            var phys = r.GetType().GetField("Phys", I).GetValue(r);
            return phys.GetType().GetMethod("RootPosition").Invoke(phys, null) as Vector3?;
        };
        var log = BepInEx.Logging.Logger.CreateLogSource("fps");
        var frames = new List<float>();
        float start = Time.realtimeSinceStartup, next = start + 10;
        int gc0 = Il2CppSystem.GC.CollectionCount(0);
        long mono0 = GC.CollectionCount(0);
        Api.Frame["fps"] = () =>
        {
            frames.Add(Time.unscaledDeltaTime * 1000);
            float t = Time.realtimeSinceStartup;
            if (t < next) return;
            int gc = Il2CppSystem.GC.CollectionCount(0);
            long mono = GC.CollectionCount(0);
            var sorted = frames.OrderBy(x => x).ToList();
            var a = pos(0); var b = pos(1);
            string apart = a.HasValue && b.HasValue ? $"{Vector2.Distance(new Vector2(a.Value.x, a.Value.z), new Vector2(b.Value.x, b.Value.z)):F0} m apart" : "?";
            log.LogInfo($"t {t - start:F0}: {frames.Count} frames, avg {frames.Average():F1} ms, p95 {sorted[(int)(sorted.Count * 0.95)]:F1} ms, worst {sorted[sorted.Count - 1]:F1} ms; game GC {(gc - gc0) / 10f:F2}/s, BepInEx GC {(mono - mono0) / 10f:F2}/s; {apart}");
            frames.Clear();
            gc0 = gc; mono0 = mono;
            next += 10;
            if (t - start >= Seconds) Api.Frame.Remove("fps");
        };
        o.AppendLine($"measuring for {Seconds} s; see the BepInEx log (fps)");
    }
}
