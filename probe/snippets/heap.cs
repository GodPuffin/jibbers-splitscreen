// Memory now: the game's IL2CPP heap (Unity's managed heap figures and IL2CPP's GC counters) and BepInEx's CoreCLR
// heap, plus the change since the previous run of this probe, to spot a leak.
using System;
using System.Text;
using SplitProbe;
using UnityEngine;
using UnityEngine.Profiling;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        long il2Used = Profiler.GetMonoUsedSizeLong(), il2Heap = Profiler.GetMonoHeapSizeLong();
        long il2Gc = Il2CppSystem.GC.CollectionCount(0);
        long clr = GC.GetTotalMemory(false);
        int clrGc0 = GC.CollectionCount(0), clrGc2 = GC.CollectionCount(2);
        long handles = 0;
        try { handles = GC.GetGCMemoryInfo().PinnedObjectsCount; } catch { }
        float t = Time.realtimeSinceStartup;
        var now = new double[] { il2Used, il2Heap, il2Gc, clr, clrGc0, clrGc2, t };
        o.AppendLine($"t {t:F0} s: IL2CPP heap used {il2Used / 1048576.0:F1} MB of {il2Heap / 1048576.0:F1} MB, {il2Gc} collections; CoreCLR {clr / 1048576.0:F1} MB, {clrGc0} gen0 / {clrGc2} gen2 collections, {handles} pinned");
        if (Api.Store.TryGetValue("heap.prev", out var p) && p is double[] prev)
        {
            double dt = Math.Max(0.1, t - prev[6]);
            o.AppendLine($"  per second since the last run ({dt:F0} s): IL2CPP used {(il2Used - prev[0]) / 1048576.0 / dt:+0.00;-0.00} MB, heap {(il2Heap - prev[1]) / 1048576.0 / dt:+0.00;-0.00} MB, {(il2Gc - prev[2]) / dt:F2} collections; CoreCLR {(clr - prev[3]) / 1048576.0 / dt:+0.00;-0.00} MB, {(clrGc0 - prev[4]) / dt:F2} gen0 collections");
        }
        Api.Store["heap.prev"] = now;
    }
}
