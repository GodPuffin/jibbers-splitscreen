// Counts calls of RagdollSpawner and Manager methods (patching all of RagdollController crashed the game) per rider for 8 seconds, then writes the counts
// to BepInEx/probe/out/respawntrace-<n>.txt. Run it, then hold R; run it again later to arm another window.
using System;
using System.Collections.Generic;
using System.IO;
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
    static float until = -1;
    static int window;
    static IntPtr p2a, p2b;
    static bool busy;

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
        if (until < 0 || busy) return;
        busy = true;
        try
        {
            if (Time.realtimeSinceStartup > until) { Dump(); return; }
            var who = __instance == null ? "?" : (__instance.Pointer == p2a || __instance.Pointer == p2b) ? "P2" : "P1";
            if (__originalMethod.DeclaringType == typeof(Manager)) who = "M";
            var key = $"{who} {__originalMethod.DeclaringType.Name}.{__originalMethod.Name}";
            counts.TryGetValue(key, out int n);
            counts[key] = n + 1;
        }
        finally { busy = false; }
    }

    static void Dump()
    {
        until = -1;
        var sb = new StringBuilder();
        foreach (var kv in counts.OrderBy(k => k.Key)) sb.AppendLine($"{kv.Value,6} {kv.Key}");
        File.WriteAllText(Path.Combine(Plugin.Dir, "out", $"respawntrace-{window}.txt"), sb.ToString());
        counts.Clear();
    }

    static void Arm()
    {
        foreach (var rc in H.All<RagdollController>())
            if (rc.transform.name.EndsWith("(P2)")) p2b = rc.GetComponent<RagdollSpawner>().Pointer;
        counts.Clear();
        window++;
        until = Time.realtimeSinceStartup + 8;
    }

    public static void Run(StringBuilder o)
    {
        var arm = AppDomain.CurrentDomain.GetData("respawntrace.arm") as Action;
        if (arm != null) { arm(); o.AppendLine("armed again for 8 s; hold R now"); return; }
        var h = new Harmony("probe.respawntrace");
        var codes = new HashSet<IntPtr>();
        foreach (var m in Harmony.GetAllPatchedMethods()) codes.Add(Code(m));
        int n = 0;
        foreach (var t in new[] { typeof(RagdollSpawner), typeof(Manager) })
            foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (m.IsGenericMethodDefinition || m.IsSpecialName || m.IsAbstract) continue;
                if (m.Name.StartsWith("get_") || m.Name.StartsWith("set_")) continue;
                if (m.GetParameters().Any(p => p.ParameterType.IsByRef || p.ParameterType.IsPointer)) continue;
                var code = Code(m);
                if (code == IntPtr.Zero || !codes.Add(code)) continue;
                try { h.Patch(m, prefix: new HarmonyMethod(typeof(Script), nameof(Count))); n++; }
                catch (Exception e) { o.AppendLine($"skip {t.Name}.{m.Name}: {e.Message}"); }
            }
        AppDomain.CurrentDomain.SetData("respawntrace.arm", (Action)Arm);
        Arm();
        o.AppendLine($"counting {n} methods for 8 s; hold R now");
    }
}
