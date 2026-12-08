// Removes the probe meters (alloc, perf, regwatch): unpatches their Harmony ids and drops their frame callbacks.
using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using SplitProbe;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        foreach (var id in new[] { "probe.alloc", "probe.perf", "probe.regwatch" }) new Harmony(id).UnpatchSelf();
        foreach (var k in new List<string>(Api.Frame.Keys)) if (k.StartsWith("alloc.") || k.StartsWith("perf.") || k == "regwatch") Api.Frame.Remove(k);
        foreach (var k in new List<string>(Api.Store.Keys)) if (k.StartsWith("alloc.") || k.StartsWith("perf.")) Api.Store.Remove(k);
        o.AppendLine("meters off");
    }
}
