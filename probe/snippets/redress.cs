// Re-applies player 1's outfit to player 2 through the mod's Gear.Dress (after the body data was given).
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var mod = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "JibbersSplitscreen");
        var session = mod.GetType("JibbersSplitscreen.Session");
        var root1 = (Transform)session.GetProperty("Root1", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        var root2 = (Transform)session.GetProperty("Root2", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        mod.GetType("JibbersSplitscreen.Gear").GetMethod("Dress", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { root1, root2 });
        var g = root2.GetComponent<GearSpawner>();
        o.AppendLine($"redressed; p2 gear.xff={g.xff}");
    }
}
