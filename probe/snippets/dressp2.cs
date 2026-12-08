// Player 2's full look: player 1's body data through BaseRagdollController.evw(ee, false), GearSpawner.xff set like
// player 1's (Api.Store["dress.xff"], default true), then the mod's Gear.Dress again.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        RagdollController r1 = null, r2 = null;
        foreach (var x in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<RagdollController>(), true))
        {
            var r = x.Cast<RagdollController>();
            if (r.name.EndsWith("(P2)")) r2 = r; else r1 = r;
        }
        var g1 = r1.GetComponent<GearSpawner>(); var g2 = r2.GetComponent<GearSpawner>();
        o.AppendLine($"before: p1 xff={g1.xff} p2 xff={g2.xff} p2 xyi={(r2.xyi == null ? "null" : "set")}");
        typeof(BaseRagdollController).GetMethod("evw", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(r2, new object[] { r1.xyi, false });
        bool xff = !Api.Store.TryGetValue("dress.xff", out var v) || (bool)v;
        if (xff) g2.xff = true;
        var mod = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "JibbersSplitscreen");
        mod.GetType("JibbersSplitscreen.Gear").GetMethod("Dress", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { r1.transform, r2.transform });
        o.AppendLine($"after: p2 xff={g2.xff} xyi={(r2.xyi == null ? "null" : "set")}");
    }
}
