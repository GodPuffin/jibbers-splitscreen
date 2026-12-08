// Records every rider's hips transform and MuJoCo root position (the step guard's PhysicsState.RootPosition) once per
// frame for 120 frames, from a prefix on Manager.irw (runs every frame), starting with player 1's respawn the way the
// game's hold-to-respawn does it (Manager.irx as player 1). The first run arms it; the next run prints the frames.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static readonly List<string> rows = new List<string>();
    static int left;
    static object[] riders;

    public static void Record()
    {
        if (left <= 0) return;
        left--;
        var sb = new StringBuilder($"{Time.frameCount}:");
        const BindingFlags I = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        for (int k = 0; k < riders.Length; k++)
        {
            var r = riders[k];
            if (r == null) continue;
            var rag = (r.GetType().GetField("Ragdoll", I)?.GetValue(r) ?? r.GetType().GetProperty("Ragdoll", I)?.GetValue(r)) as RagdollController;
            var phys = r.GetType().GetField("Phys", I).GetValue(r);
            var root = phys.GetType().GetMethod("RootPosition").Invoke(phys, null);
            var hips = rag.transform.Find("QuickRigCharacter_Hips") ?? rag.transform;
            var h = hips.position;
            sb.Append($"  P{k + 1} hips ({h.x:F1},{h.y:F1},{h.z:F1}) mj {(root is Vector3 v ? $"({v.x:F1},{v.y:F1},{v.z:F1})" : "-")}");
        }
        rows.Add(sb.ToString());
    }

    static string Dump()
    {
        var s = string.Join("\n", rows) + "\n";
        rows.Clear();
        return s;
    }

    public static void Run(StringBuilder o)
    {
        if (AppDomain.CurrentDomain.GetData("track.dump") is Func<string> dump) { o.Append(dump()); return; }
        var mod = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "JibbersSplitscreen");
        const BindingFlags S = BindingFlags.Static | BindingFlags.NonPublic;
        var get = mod.GetType("JibbersSplitscreen.Session").GetMethod("Get", S);
        riders = new object[4];
        for (int k = 0; k < 4; k++) riders[k] = get.Invoke(null, new object[] { k });
        var irw = typeof(Manager).GetMethod("irw", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
        new Harmony("probe.track").Patch(irw, prefix: new HarmonyMethod(typeof(Script), nameof(Record)));
        AppDomain.CurrentDomain.SetData("track.dump", (Func<string>)Dump);
        left = 120;
        var runAs = mod.GetType("JibbersSplitscreen.InputRouter").GetMethod("RunAs", S);
        var irx = typeof(Manager).GetMethod("irx", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
        var manager = H.All<Manager>().First();
        o.AppendLine($"recording from frame {Time.frameCount}; respawning player 1");
        runAs.Invoke(null, new object[] { 0, (Action)(() => irx.Invoke(manager, null)) });
    }
}
