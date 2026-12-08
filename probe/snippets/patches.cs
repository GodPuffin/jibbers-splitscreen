// Lists the methods the splitscreen plugin has Harmony-patched, and every ResetEvent handler on the rider types.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using SplitProbe;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        foreach (var m in Harmony.GetAllPatchedMethods())
        {
            var info = Harmony.GetPatchInfo(m);
            var owners = string.Join(",", info.Owners);
            if (!owners.Contains("splitscreen")) continue;
            o.AppendLine($"{m.DeclaringType?.Name}.{m.Name}({string.Join(",", m.GetParameters().Select(p => p.ParameterType.Name))}) pre={info.Prefixes.Count} post={info.Postfixes.Count}");
        }
        o.AppendLine("-- ResetEvent / rebuild handlers in Assembly-CSharp:");
        Type[] types;
        try { types = typeof(RagdollController).Assembly.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
        foreach (var t in types)
            foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                var ps = m.GetParameters();
                if (ps.Length == 1 && (ps[0].ParameterType.Name == "ResetEvent" || ps[0].ParameterType.Name == "MjSceneRebuildEvent" || ps[0].ParameterType.Name == "PlayerSpawnEvent"))
                    o.AppendLine($"  {t.Name}.{m.Name}({ps[0].ParameterType.Name})");
            }
    }
}
