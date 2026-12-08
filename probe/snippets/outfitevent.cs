// Calls player 2's GearSpawner.edd(OutfitChangeEvent) (the game's outfit-change handler) with player 1's outfit, as
// the mod's Gear remembered it.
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
        RagdollController r2 = null;
        foreach (var x in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<RagdollController>(), true))
        {
            var r = x.Cast<RagdollController>();
            if (r.name.EndsWith("(P2)")) r2 = r;
        }
        var mod = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "JibbersSplitscreen");
        var outfit = (hv)mod.GetType("JibbersSplitscreen.Gear").GetField("lastOutfit", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        o.AppendLine($"outfit: {(outfit == null ? "null" : outfit.xhv + " / " + outfit.xhw)}");
        if (outfit == null) return;
        var evt = new OutfitChangeEvent();
        evt.outfit = outfit;
        var g2 = r2.GetComponent<GearSpawner>();
        var edd = typeof(GearSpawner).GetMethod("edd", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        try { edd.Invoke(g2, new object[] { evt }); o.AppendLine($"edd ok; p2 xff={g2.xff}"); }
        catch (Exception e) { o.AppendLine("edd threw " + (e.InnerException ?? e).Message); }
    }
}
