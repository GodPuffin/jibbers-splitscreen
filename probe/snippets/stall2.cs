// Stall watcher with timers: as stall.cs, and for each frame longer than 250 ms also the time spent in MuJoCo's
// FixedUpdate (and how many ran), MjScene.LateUpdate and the snow painter's LateUpdate, the game's collections in it,
// and what's left (rendering, loading, everything else). Timers are prefix/postfix pairs on static fields (no struct
// state). Mode "off" removes the patches and the watcher.
using System;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using HarmonyLib;
using SplitProbe;
using UnityEngine;

public static class Script
{
    const string Mode = "on";
    static readonly Stopwatch clock = Stopwatch.StartNew();
    static long fixedStart, fixedTicks, lateStart, lateTicks, paintStart, paintTicks;
    static int fixedCount;

    public static void FixedPre() { fixedStart = clock.ElapsedTicks; }
    public static void FixedPost() { fixedTicks += clock.ElapsedTicks - fixedStart; fixedCount++; }
    public static void LatePre() { lateStart = clock.ElapsedTicks; }
    public static void LatePost() { lateTicks += clock.ElapsedTicks - lateStart; }
    public static void PaintPre() { paintStart = clock.ElapsedTicks; }
    public static void PaintPost() { paintTicks += clock.ElapsedTicks - paintStart; }

    static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    public static void Run(StringBuilder o)
    {
        var harmony = new Harmony("probe.stall2");
        var old = AppDomain.CurrentDomain.GetData("stall2.unpatch") as Action;
        old?.Invoke();
        Api.Frame.Remove("stall");
        if (Mode == "off") { o.AppendLine("stall watcher off"); return; }

        var targets = new (MethodBase m, string pre, string post)[]
        {
            (AccessTools.Method(typeof(Mujoco.MjScene), "FixedUpdate"), nameof(FixedPre), nameof(FixedPost)),
            (AccessTools.Method(typeof(Mujoco.MjScene), "LateUpdate"), nameof(LatePre), nameof(LatePost)),
            (AccessTools.Method(typeof(TerrainPainter), "LateUpdate"), nameof(PaintPre), nameof(PaintPost)),
        };
        foreach (var (m, pre, post) in targets)
        {
            if (m == null) { o.AppendLine("missing a target"); continue; }
            harmony.Patch(m, prefix: new HarmonyMethod(typeof(Script), pre), postfix: new HarmonyMethod(typeof(Script), post));
        }
        AppDomain.CurrentDomain.SetData("stall2.unpatch", (Action)(() => harmony.UnpatchSelf()));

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
        Func<string> where = () =>
        {
            var a = pos(0); var b = pos(1);
            if (!a.HasValue || !b.HasValue) return "riders ?";
            return $"p1 ({a.Value.x:F0}, {a.Value.y:F0}, {a.Value.z:F0}) p2 ({b.Value.x:F0}, {b.Value.y:F0}, {b.Value.z:F0}), {Vector2.Distance(new Vector2(a.Value.x, a.Value.z), new Vector2(b.Value.x, b.Value.z)):F0} m apart";
        };
        var proc = Process.GetCurrentProcess();
        Func<string> mem = () => { proc.Refresh(); return $"process {proc.WorkingSet64 / 1048576} MB"; };
        var log = BepInEx.Logging.Logger.CreateLogSource("stall");
        float next = Time.realtimeSinceStartup + 60;
        int frames = 0; float sum = 0, worst = 0;
        int gcBefore = Il2CppSystem.GC.CollectionCount(0);
        Api.Frame["stall"] = () =>
        {
            float dt = Time.unscaledDeltaTime * 1000;
            frames++; sum += dt; if (dt > worst) worst = dt;
            if (dt > 250)
            {
                int gc = Il2CppSystem.GC.CollectionCount(0);
                double f = Ms(fixedTicks), l = Ms(lateTicks), p = Ms(paintTicks);
                log.LogWarning($"{DateTime.Now:HH:mm:ss} frame took {dt:F0} ms: MuJoCo FixedUpdate {f:F0} ms in {fixedCount} steps, MjScene.LateUpdate {l:F0} ms, snow painter {p:F0} ms, other {dt - f - l - p:F0} ms; {gc - gcBefore} game collections; {where()}; {mem()}");
                gcBefore = gc;
            }
            else if (frames % 64 == 0) gcBefore = Il2CppSystem.GC.CollectionCount(0);
            fixedTicks = lateTicks = paintTicks = 0; fixedCount = 0;
            float t = Time.realtimeSinceStartup;
            if (t < next) return;
            next += 60;
            log.LogInfo($"{DateTime.Now:HH:mm:ss} last minute: {frames} frames, avg {sum / Math.Max(1, frames):F1} ms, worst {worst:F0} ms; {where()}; {mem()}");
            frames = 0; sum = 0; worst = 0;
        };
        o.AppendLine("stall watcher with timers on; see the BepInEx log (stall)");
    }
}
