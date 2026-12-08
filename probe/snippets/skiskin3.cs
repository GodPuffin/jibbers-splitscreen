// Test: apply player 2's outfit (the mod's Gear.Wearing[1]) to each CustomizablePiece on player 2's rider through
// dyu(hv), then read the ski textures again.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static string Tex(Renderer r)
    {
        var m = r.sharedMaterial;
        if (m == null) return "null";
        var t = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : m.mainTexture;
        return $"{m.name}[{(t != null ? t.name : "-")}]";
    }

    public static void Run(StringBuilder o)
    {
        var mod = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "JibbersSplitscreen");
        var gear = mod?.GetType("JibbersSplitscreen.Gear");
        var wearing = gear?.GetField("Wearing", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(null) as object[];
        var outfit = wearing?[1] as hv;
        if (outfit == null) { o.AppendLine("no outfit for player 2"); return; }
        o.AppendLine($"player 2 wears '{outfit.xhw}'");
        var root = GameObject.Find("Bodies/SkiCharacter(P2)");
        if (root == null) { o.AppendLine("no P2"); return; }
        var ski = root.transform.Find("LeftSki/Mesh")?.GetComponent<Renderer>();
        o.AppendLine("before: " + (ski != null ? Tex(ski) : "?"));
        foreach (var p in root.GetComponentsInChildren<CustomizablePiece>(true))
        {
            try { p.dyu(outfit); o.AppendLine($"  {p.id}: xbl {(p.xbl != null ? p.xbl.xcj : "null")}"); }
            catch (Exception e) { o.AppendLine($"  {p.id}: {e.GetType().Name} {e.Message}"); }
        }
        o.AppendLine("after: " + (ski != null ? Tex(ski) : "?"));
    }
}
