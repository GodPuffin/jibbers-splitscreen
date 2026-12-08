// Counts calls of RagdollController.fej (the respawn) and of every RagdollSpawner and Manager method, per rider, with
// the managed stack of the first fej calls. The first run installs the patches; each later run returns the counts
// since the run before (and the frames they came in).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Il2CppInterop.Common;
using Il2CppInterop.Runtime.InteropTypes;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static readonly Dictionary<string, int> counts = new Dictionary<string, int>();
    static readonly Dictionary<string, (int first, int last)> frames = new Dictionary<string, (int, int)>();
    static readonly List<string> stacks = new List<string>();
    static bool busy;
    static Func<IntPtr, string> whoOf;

    static unsafe IntPtr Code(MethodBase m)
    {
        try
        {
            var f = Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(m);
            if (f == null) return IntPtr.Zero;
            var info = (IntPtr)f.GetValue(null);
            return info == IntPtr.Zero ? IntPtr.Zero : *(IntPtr*)info;
        }
        catch { return IntPtr.Zero; }
    }

    public static void Count(Il2CppObjectBase __instance, MethodBase __originalMethod)
    {
        if (busy || whoOf == null) return;
        busy = true;
        try
        {
            var who = __instance == null ? "static" : whoOf(__instance.Pointer);
            var key = $"{who} {__originalMethod.DeclaringType.Name}.{__originalMethod.Name}";
            counts.TryGetValue(key, out int n);
            counts[key] = n + 1;
            int f = Time.frameCount;
            frames[key] = frames.TryGetValue(key, out var r) ? (r.first, f) : (f, f);
            if (__originalMethod.Name == "fej" && stacks.Count < 3) stacks.Add($"frame {f} {who} fej:\n{Environment.StackTrace}");
        }
        finally { busy = false; }
    }

    static string Dump()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"now frame {Time.frameCount}");
        foreach (var kv in counts.OrderBy(k => k.Key)) sb.AppendLine($"{kv.Value,6} {kv.Key} (frames {frames[kv.Key].first}..{frames[kv.Key].last})");
        foreach (var s in stacks) sb.AppendLine(s);
        counts.Clear(); frames.Clear(); stacks.Clear();
        return sb.ToString();
    }

    static void Arm()
    {
        var mod = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "JibbersSplitscreen");
        var get = mod.GetType("JibbersSplitscreen.Session").GetMethod("Get", BindingFlags.Static | BindingFlags.NonPublic);
        var map = new Dictionary<IntPtr, string>();
        for (int k = 0; k < 4; k++)
        {
            var r = get.Invoke(null, new object[] { k });
            if (r == null) continue;
            var rag = (r.GetType().GetProperty("Ragdoll", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(r)
                ?? r.GetType().GetField("Ragdoll", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(r)) as RagdollController;
            if (rag == null) continue;
            map[rag.Pointer] = $"P{k + 1}";
            var sp = rag.GetComponent<RagdollSpawner>();
            if (sp != null) map[sp.Pointer] = $"P{k + 1}";
        }
        whoOf = p => map.TryGetValue(p, out var s) ? s : "other";
    }

    public static void Run(StringBuilder o)
    {
        // Each run is a new assembly: later runs call the first run's methods, which hold the counts.
        var dump = AppDomain.CurrentDomain.GetData("looptrace.dump") as Func<string>;
        if (dump != null) { o.Append(dump()); return; }
        if (AppDomain.CurrentDomain.GetData("looptrace.arm") is Action oldArm) // an earlier version's first run
        {
            var t = oldArm.Method.DeclaringType;
            o.Append(t.GetMethod("Dump", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null) as string ?? "(old dump wrote a file)");
            oldArm();
            return;
        }
        var h = new Harmony("probe.looptrace");
        var codes = new HashSet<IntPtr>();
        foreach (var m in Harmony.GetAllPatchedMethods()) codes.Add(Code(m));
        int n = 0;
        var targets = new List<MethodInfo>();
        targets.Add(typeof(RagdollController).GetMethod("fej", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null));
        foreach (var t in new[] { typeof(RagdollSpawner), typeof(Manager) })
            targets.AddRange(t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly));
        foreach (var m in targets)
        {
            if (m == null || m.IsGenericMethodDefinition || m.IsSpecialName || m.IsAbstract) continue;
            if (m.Name.StartsWith("get_") || m.Name.StartsWith("set_") || m.Name == "Update" && m.DeclaringType == typeof(Manager)) continue;
            if (m.GetParameters().Any(p => p.ParameterType.IsByRef || p.ParameterType.IsPointer || p.ParameterType.Name.StartsWith("Nullable"))) continue;
            var code = Code(m);
            if (code == IntPtr.Zero || !codes.Add(code)) { o.AppendLine($"already patched or shared: {m.DeclaringType.Name}.{m.Name}"); continue; }
            try { h.Patch(m, prefix: new HarmonyMethod(typeof(Script), nameof(Count))); n++; }
            catch (Exception e) { o.AppendLine($"skip {m.DeclaringType.Name}.{m.Name}: {e.Message}"); }
        }
        AppDomain.CurrentDomain.SetData("looptrace.dump", (Func<string>)(() => { var s = Dump(); Arm(); return s; }));
        Arm();
        o.AppendLine($"counting calls of {n} methods");
    }
}
