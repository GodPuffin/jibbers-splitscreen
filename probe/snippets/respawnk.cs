// Respawns splitscreen rider K through the mod (JibbersSplitscreen.Session.Respawn(k)); K = 0 respawns player 1 the
// way the game's hold-to-respawn does (Manager's respawn method as player 1).
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;

public static class Script
{
    const int K = 1;

    public static void Run(StringBuilder o)
    {
        var mod = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "JibbersSplitscreen");
        const BindingFlags S = BindingFlags.Static | BindingFlags.NonPublic;
        if (K > 0) { mod.GetType("JibbersSplitscreen.Session").GetMethod("Respawn", S).Invoke(null, new object[] { K }); o.AppendLine($"respawned player {K + 1}"); return; }
        var runAs = mod.GetType("JibbersSplitscreen.InputRouter").GetMethod("RunAs", S);
        var irx = typeof(Manager).GetMethod("irx", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
        var manager = H.All<Manager>().First();
        runAs.Invoke(null, new object[] { 0, (Action)(() => irx.Invoke(manager, null)) });
        o.AppendLine("respawned player 1");
    }
}
