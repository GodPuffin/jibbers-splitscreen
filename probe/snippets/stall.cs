// Stall watcher, left running: logs (BepInEx log, source "stall") every frame longer than 250 ms with the riders'
// positions and distance apart, how many physics steps ran, and the process memory; and once a minute a summary line
// (frames, average and worst frame, memory). Runs until the game closes or the probe "stalloff" removes it.
using System;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        Type session = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen") session = a.GetType("JibbersSplitscreen.Session");
        const BindingFlags S = BindingFlags.NonPublic | BindingFlags.Static, I = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var get = session.GetMethod("Get", S);
        Func<int, Vector3?> pos = k =>
        {
            try
            {
                var r = get.Invoke(null, new object[] { k });
                if (r == null) return null;
                var phys = r.GetType().GetField("Phys", I).GetValue(r);
                return phys.GetType().GetMethod("RootPosition").Invoke(phys, null) as Vector3?;
            }
            catch { return null; }
        };
        var log = BepInEx.Logging.Logger.CreateLogSource("stall");
        var proc = System.Diagnostics.Process.GetCurrentProcess();
        float start = Time.realtimeSinceStartup, next = start + 60;
        int frames = 0, fixedAt = Time.frameCount; float sum = 0, worst = 0;
        int lastFixed = 0;
        Func<string> where = () =>
        {
            var a = pos(0); var b = pos(1);
            if (!a.HasValue || !b.HasValue) return "riders ?";
            return $"p1 ({a.Value.x:F0}, {a.Value.y:F0}, {a.Value.z:F0}) p2 ({b.Value.x:F0}, {b.Value.y:F0}, {b.Value.z:F0}), {Vector2.Distance(new Vector2(a.Value.x, a.Value.z), new Vector2(b.Value.x, b.Value.z)):F0} m apart";
        };
        Func<string> mem = () => { proc.Refresh(); return $"process {proc.WorkingSet64 / 1048576} MB, il2cpp heap {UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() / 1048576} MB"; };
        Api.Frame["stall"] = () =>
        {
            float dt = Time.unscaledDeltaTime * 1000;
            frames++; sum += dt; if (dt > worst) worst = dt;
            if (dt > 250) log.LogWarning($"{DateTime.Now:HH:mm:ss} frame took {dt:F0} ms; {where()}; {mem()}");
            float t = Time.realtimeSinceStartup;
            if (t < next) return;
            next += 60;
            log.LogInfo($"{DateTime.Now:HH:mm:ss} last minute: {frames} frames, avg {sum / Math.Max(1, frames):F1} ms, worst {worst:F0} ms; {where()}; {mem()}");
            frames = 0; sum = 0; worst = 0;
        };
        o.AppendLine("stall watcher on; see the BepInEx log (stall)");
    }
}
