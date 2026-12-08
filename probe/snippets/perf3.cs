// Where frame time goes: the first run patches timers (Harmony prefix and postfix) onto MuJoCo's step, the ski friction
// step and pre-batch handler, the snow painter's refresh and update methods and the props pool's methods, and starts a
// frame counter. Each later run prints, since the previous run: frames, average and worst frame time, physics steps a
// frame, and per method its calls a frame and milliseconds a frame (slowest first); then starts a new interval.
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
    const string Key = "perf.timers3"; // Api.Store holds this run's report function (each run is a new assembly)

    public class Timers
    {
        public readonly Dictionary<string, long[]> Of = new Dictionary<string, long[]>(); // name -> { calls, ticks }
        public int Frames;
        public double Seconds, Worst;
        public void Frame() { Frames++; float dt = Time.unscaledDeltaTime; Seconds += dt; if (dt > Worst) Worst = dt; }
    }

    static Timers T;

    public static void Pre(out long __state) => __state = Stopwatch.GetTimestamp();

    public static void Post(long __state, MethodBase __originalMethod)
    {
        var t = T;
        string name = __originalMethod.DeclaringType.Name + "." + __originalMethod.Name;
        if (!t.Of.TryGetValue(name, out var v)) t.Of[name] = v = new long[2];
        v[0]++;
        v[1] += Stopwatch.GetTimestamp() - __state;
    }

    public static void Run(StringBuilder o)
    {
        if (Api.Store.TryGetValue(Key, out var s)) { o.Append(((Func<string>)s)()); return; }
        T = new Timers();
        new Harmony("probe.perf").UnpatchSelf(); foreach (var k in new List<string>(Api.Frame.Keys)) if (k.StartsWith("perf.")) Api.Frame.Remove(k);
        var h = new Harmony("probe.perf");
        Install(h, o);
        Api.Frame[Key] = T.Frame;
        Api.Store[Key] = (Func<string>)Report;
        o.AppendLine("timers on; run again to read them");
    }

    static string Report()
    {
            var o = new StringBuilder();
            var t = T;
            int f = Math.Max(1, t.Frames);
            o.AppendLine($"{t.Frames} frames in {t.Seconds:F1} s: {t.Seconds * 1000 / f:F1} ms a frame on average, worst {t.Worst * 1000:F0} ms; time scale {Time.timeScale}, fixed step {Time.fixedDeltaTime * 1000:F1} ms, max delta {Time.maximumDeltaTime * 1000:F0} ms");
            foreach (var kv in t.Of.OrderByDescending(kv => kv.Value[1]))
                o.AppendLine($"  {kv.Key}: {kv.Value[0] / (double)f:F2} calls a frame, {kv.Value[1] * 1000.0 / Stopwatch.Frequency / f:F3} ms a frame");
            t.Of.Clear(); t.Frames = 0; t.Seconds = 0; t.Worst = 0;
            return o.ToString();
    }

    static void Install(Harmony h, StringBuilder o)
    {
        var pre = new HarmonyMethod(typeof(Script).GetMethod(nameof(Pre)));
        var post = new HarmonyMethod(typeof(Script).GetMethod(nameof(Post)));
        var targets = new List<MethodBase>();
        void Add(Type type, Func<MethodInfo, bool> which)
        {
            if (type == null) { o.AppendLine("missing a type"); return; }
            foreach (var m in type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                if (!m.IsGenericMethodDefinition && !m.IsSpecialName && which(m)) targets.Add(m);
        }
        Add(typeof(Mujoco.MjScene), m => m.Name == "FixedUpdate" || m.Name == "LateUpdate" || m.Name == "StepScene");
        Add(typeof(CustomContactFriction), m => m.Name == "hbb" || m.Name == "hbd");
        Add(typeof(TerrainPainter), m => m.Name == "dgf" || m.Name == "dgb" || m.Name == "LateUpdate" || m.Name == "dfw");
        var pool = typeof(RagdollController).Assembly.GetType("StaticColliderPool");
        Add(pool, m => m.Name != "rkk" && m.Name != "rkp");
        foreach (var m in targets)
        {
            try { h.Patch(m, prefix: pre, postfix: post); o.AppendLine($"timing {m.DeclaringType.Name}.{m.Name}"); }
            catch (Exception e) { o.AppendLine($"couldn't time {m.DeclaringType.Name}.{m.Name}: {e.Message}"); }
        }
    }
}
