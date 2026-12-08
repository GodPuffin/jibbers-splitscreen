// Who allocates on the game's IL2CPP heap: the first run patches a prefix and postfix onto the mod's per-frame and
// per-step methods, MuJoCo's step and every game method the mod's input routing wraps (the riders' Unity messages), and
// charges each call the growth of IL2CPP's used heap (skipping calls a collection ran in). Each later run prints, since
// the previous run, the heap growth a second per method (largest first) next to the total, then starts a new interval.
// The heap grows a block at a time, so a method's figure is only right on average over many calls.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using SplitProbe;
using UnityEngine;
using UnityEngine.Profiling;

public static class Script
{
    const string Key = "alloc.meter3";
    static PropertyInfo currentProp;

    public class Meter
    {
        public readonly Dictionary<string, double[]> Of = new Dictionary<string, double[]>(); // name -> { calls, bytes, skipped }
        public double Seconds, Total;
        public int Frames, Gcs;
        public long LastUsed = -1, LastGc = -1;
        public void Frame()
        {
            Frames++; Seconds += Time.unscaledDeltaTime;
            long used = Profiler.GetMonoUsedSizeLong(), gc = Il2CppSystem.GC.CollectionCount(0);
            if (LastUsed >= 0 && gc == LastGc && used > LastUsed) Total += used - LastUsed;
            if (LastGc >= 0) Gcs += (int)(gc - LastGc);
            LastUsed = used; LastGc = gc;
        }
    }

    static Meter M;
    static int depth;

    public struct State { public long Used, Gc; public int Rider; }

    public static void Pre(out State __state)
    {
        depth++;
        int rider = currentProp != null ? (int)currentProp.GetValue(null) : -1;
        __state = new State { Used = Profiler.GetMonoUsedSizeLong(), Rider = rider };
    }

    public static void Post(State __state, MethodBase __originalMethod)
    {
        depth--;
        long used = Profiler.GetMonoUsedSizeLong();
        string name = __originalMethod.DeclaringType.Name + "." + __originalMethod.Name;
        if (__state.Rider >= 0) name += " p" + (__state.Rider + 1);
        if (!M.Of.TryGetValue(name, out var v)) M.Of[name] = v = new double[3];
        v[0]++;
        // A drop means a collection ran during the call (Il2CppSystem.GC.CollectionCount would box its result).
        if (used < __state.Used) v[2]++;
        else v[1] += used - __state.Used;
    }

    public static void Run(StringBuilder o)
    {
        if (Api.Store.TryGetValue(Key, out var s)) { o.Append(((Func<string>)s)()); return; }
        foreach (var k in new System.Collections.Generic.List<string>(Api.Frame.Keys)) if (k.StartsWith("alloc.")) Api.Frame.Remove(k);
        var h = new Harmony("probe.alloc");
        h.UnpatchSelf();
        M = new Meter();
        Install(h, o);
        Api.Frame[Key] = M.Frame;
        Api.Store[Key] = (Func<string>)Report;
        o.AppendLine("meters on; run again to read them");
    }

    static string Report()
    {
        var o = new StringBuilder();
        var m = M;
        double sec = Math.Max(0.1, m.Seconds);
        o.AppendLine($"{m.Frames} frames in {sec:F1} s, {m.Gcs / sec:F2} IL2CPP collections a second; heap growth between frames (no collection) {m.Total / sec / 1048576:F2} MB a second");
        foreach (var kv in m.Of.OrderByDescending(kv => kv.Value[1]).Take(40))
        {
            var v = kv.Value;
            if (v[1] <= 0 && v[0] / sec < 1) continue;
            o.AppendLine($"  {kv.Key}: {v[1] / sec / 1048576:F3} MB a second, {v[0] / Math.Max(1, m.Frames):F2} calls a frame{(v[2] > 0 ? $", {v[2]} with a collection" : "")}");
        }
        m.Of.Clear(); m.Seconds = 0; m.Total = 0; m.Frames = 0; m.Gcs = 0;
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
        Named("Session", "Frame", "AfterPhysics", "BeforeStep", "AfterStep");
        Named("Mode", "Frame"); Named("Cloth", "Frame"); Named("Drones", "Frame"); Named("Hud", "Frame"); Named("Menus", "Frame");
        Named("Controllers", "Sync", "Frame", "Update");
        Named("SharedFriction", "BeforeStep", "BeforeBatch");
        Named("RiderStatics", "Apply", "Adopt");
        Named("GameRegistry", "Read", "Write", "Entries");
        currentProp = mod.GetType("JibbersSplitscreen.InputRouter")?.GetProperty("Current", BindingFlags.NonPublic | BindingFlags.Static);
        foreach (var mi in typeof(Mujoco.MjScene).GetMethods(F))
            if (mi.Name == "FixedUpdate" || mi.Name == "LateUpdate" || mi.Name == "Update") targets.Add(mi);
        var router = mod.GetType("JibbersSplitscreen.InputRouter");
        var wrapped = router?.GetField("patched", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as HashSet<MethodBase>;
        if (wrapped != null) foreach (var mi in wrapped) targets.Add(mi);
        o.AppendLine($"{wrapped?.Count ?? 0} methods the input routing wraps");
        int n = 0;
        foreach (var mi in targets)
        {
            try { h.Patch(mi, prefix: pre, postfix: post); n++; }
            catch (Exception e) { o.AppendLine($"couldn't meter {mi.DeclaringType.Name}.{mi.Name}: {e.Message}"); }
        }
        o.AppendLine($"metering {n} methods");
    }
}
