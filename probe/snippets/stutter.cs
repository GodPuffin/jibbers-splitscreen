// What makes frames stutter: the first run puts timers (Harmony prefix and postfix: time and growth of the game's
// IL2CPP heap) on the mod's per-frame and per-step methods, on the game methods the mod patches for lifts, prompts and
// rumble (LiftLine.Update, the lift seat hand-out, the button glyph helper, Rumble.Update and its two requests,
// Rewired's GetLastActiveController) and on MuJoCo's step. Each later run prints, since the previous run: frame times,
// IL2CPP collections, each method's calls a frame, milliseconds a frame and heap growth, and the 8 slowest frames with
// whether a collection ran in them and which methods took the most time in them. Mode "off" removes the timers.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using SplitProbe;
using UnityEngine;
using UnityEngine.Profiling;

public static class Script
{
    const string Key = "stutter.meter1";
    static readonly string Mode = "";

    public class Meter
    {
        public readonly Dictionary<string, double[]> Of = new Dictionary<string, double[]>(); // calls, bytes, ticks
        public readonly Dictionary<string, long> FrameTicks = new Dictionary<string, long>();
        public readonly List<(float ms, bool gc, string top)> Slow = new List<(float, bool, string)>();
        public readonly List<float> Frames = new List<float>();
        public double Seconds;
        public int Gcs;
        public long LastGc = -1;
        public void Frame()
        {
            float ms = Time.unscaledDeltaTime * 1000f;
            Frames.Add(ms); Seconds += Time.unscaledDeltaTime;
            long gc = Il2CppSystem.GC.CollectionCount(0);
            bool ran = LastGc >= 0 && gc != LastGc;
            if (ran) Gcs += (int)(gc - LastGc);
            LastGc = gc;
            if (Slow.Count < 8 || ms > Slow.Min(s => s.ms))
            {
                var top = string.Join(", ", FrameTicks.OrderByDescending(kv => kv.Value).Take(4)
                    .Select(kv => $"{kv.Key} {kv.Value * 1000.0 / Stopwatch.Frequency:F1}"));
                Slow.Add((ms, ran, top));
                if (Slow.Count > 8) Slow.Remove(Slow.OrderBy(s => s.ms).First());
            }
            FrameTicks.Clear();
        }
    }

    static Meter M;
    public struct State { public long Used, Ticks; }

    public static void Pre(out State __state)
    {
        __state = new State { Used = Profiler.GetMonoUsedSizeLong(), Ticks = Stopwatch.GetTimestamp() };
    }

    public static void Post(State __state, MethodBase __originalMethod)
    {
        long ticks = Stopwatch.GetTimestamp() - __state.Ticks;
        long used = Profiler.GetMonoUsedSizeLong();
        string name = __originalMethod.DeclaringType.Name + "." + __originalMethod.Name;
        if (!M.Of.TryGetValue(name, out var v)) M.Of[name] = v = new double[3];
        v[0]++;
        if (used > __state.Used) v[1] += used - __state.Used;
        v[2] += ticks;
        M.FrameTicks.TryGetValue(name, out long t);
        M.FrameTicks[name] = t + ticks;
    }

    public static void Run(StringBuilder o)
    {
        var h = new Harmony("probe.stutter");
        if (Mode == "off")
        {
            h.UnpatchSelf();
            Api.Frame.Remove(Key);
            Api.Store.Remove(Key);
            o.AppendLine("timers off");
            return;
        }
        if (Api.Store.TryGetValue(Key, out var s)) { o.Append(((Func<string>)s)()); return; }
        h.UnpatchSelf();
        M = new Meter();
        Install(h, o);
        Api.Frame[Key] = M.Frame;
        Api.Store[Key] = (Func<string>)Report;
        o.AppendLine("timers on; run again to read them");
    }

    static string Report()
    {
        var o = new StringBuilder();
        var m = M;
        double sec = Math.Max(0.1, m.Seconds);
        int frames = Math.Max(1, m.Frames.Count);
        var sorted = m.Frames.OrderBy(x => x).ToList();
        if (sorted.Count > 0)
            o.AppendLine($"{sorted.Count} frames in {sec:F1} s: average {sorted.Average():F1} ms, median {sorted[sorted.Count / 2]:F1}, p95 {sorted[(int)(sorted.Count * 0.95)]:F1}, worst {sorted[sorted.Count - 1]:F1}; "
                + $"{m.Gcs / sec:F2} IL2CPP collections a second; frames over 50 ms: {sorted.Count(x => x > 50)}");
        o.AppendLine("per method (inclusive): calls a frame, ms a frame, IL2CPP heap growth a second");
        foreach (var kv in m.Of.OrderByDescending(kv => kv.Value[2]).Take(30))
        {
            var v = kv.Value;
            o.AppendLine($"  {kv.Key}: {v[0] / frames:F1} calls, {v[2] * 1000.0 / Stopwatch.Frequency / frames:F2} ms, {v[1] / sec / 1048576:F3} MB/s");
        }
        o.AppendLine("slowest frames (ms, collection, top methods in ms):");
        foreach (var f in m.Slow.OrderByDescending(x => x.ms)) o.AppendLine($"  {f.ms:F0} ms{(f.gc ? " GC" : "")}: {f.top}");
        m.Of.Clear(); m.Slow.Clear(); m.Frames.Clear(); m.Seconds = 0; m.Gcs = 0;
        return o.ToString();
    }

    static void Install(Harmony h, StringBuilder o)
    {
        var pre = new HarmonyMethod(typeof(Script).GetMethod(nameof(Pre)));
        var post = new HarmonyMethod(typeof(Script).GetMethod(nameof(Post)));
        var targets = new HashSet<MethodBase>();
        const BindingFlags F = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        Assembly mod = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name == "JibbersSplitscreen") mod = a;
        if (mod == null) { o.AppendLine("mod not found"); return; }
        void Named(string type, params string[] names)
        {
            var t = mod.GetType("JibbersSplitscreen." + type);
            if (t == null) { o.AppendLine("no type " + type); return; }
            foreach (var mi in t.GetMethods(F))
                if (!mi.IsGenericMethodDefinition && Array.IndexOf(names, mi.Name) >= 0) targets.Add(mi);
        }
        object Field(string type, string name) =>
            mod.GetType("JibbersSplitscreen." + type)?.GetField(name, BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);

        // The mod's own work.
        Named("Session", "Frame", "AfterPhysics", "BeforeStep", "AfterStep", "Screens");
        Named("Mode", "Frame"); Named("Cloth", "Frame"); Named("Drones", "Frame"); Named("Hud", "Frame"); Named("Menus", "Frame");
        Named("Controllers", "Sync", "Frame", "PressedFreePad");
        Named("Prompts", "Frame", "AfterGlyphTag");
        Named("Lifts", "BeforeHandOut", "BeforeLineUpdate", "AfterLineUpdate");
        Named("Rumbles", "Frame", "BeforeRumbleUpdate", "BeforeLastActive", "BeforePulse", "BeforeVibration");
        Named("SharedFriction", "BeforeStep", "BeforeBatch");
        Named("RiderStatics", "Apply", "Adopt");
        Named("SharedAudio", "Frame");

        // The game methods the new code patches.
        foreach (var mi in typeof(LiftLine).GetMethods(F)) if (mi.Name == "Update") targets.Add(mi);
        if (Field("Lifts", "handOut") is MethodBase handOut) targets.Add(handOut);
        foreach (var name in new[] { "pulseRequest", "vibrationRequest" }) if (Field("Rumbles", name) is MethodBase r) targets.Add(r);
        foreach (var mi in typeof(Rumble).GetMethods(F)) if (mi.Name == "Update") targets.Add(mi);
        foreach (var mi in typeof(Rewired.ReInput.ControllerHelper).GetMethods(F))
            if (mi.Name == "GetLastActiveController" && !mi.IsGenericMethodDefinition && mi.GetParameters().Length == 0) targets.Add(mi);
        var helper = mod.GetType("JibbersSplitscreen.InputRouter")?.GetProperty("HelperType", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as Type;
        if (helper != null)
            foreach (var mi in helper.GetMethods(F))
            {
                var ps = mi.GetParameters();
                if (mi.IsStatic && mi.ReturnType == typeof(string) && ps.Length == 3 && ps.All(p => p.ParameterType == typeof(string))) targets.Add(mi);
            }
        foreach (var mi in typeof(Mujoco.MjScene).GetMethods(F))
            if (mi.Name == "FixedUpdate" || mi.Name == "LateUpdate") targets.Add(mi);

        int n = 0;
        foreach (var mi in targets)
        {
            try { h.Patch(mi, prefix: pre, postfix: post); n++; }
            catch (Exception e) { o.AppendLine($"couldn't time {mi.DeclaringType.Name}.{mi.Name}: {e.Message}"); }
        }
        o.AppendLine($"timing {n} methods: " + string.Join(", ", targets.Select(t => t.DeclaringType.Name + "." + t.Name).Distinct()));
    }
}
