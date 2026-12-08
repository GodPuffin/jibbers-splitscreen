// Worst case for two riders: both respawn in the same frame at the same spawn point (Manager.irx as player 1, then
// as player 2 through the mod's InputRouter.RunAs, as the mod's own player 2 respawn does). Reports where both are.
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
        var router = mod.GetType("JibbersSplitscreen.InputRouter");
        var runAs = router.GetMethod("RunAs", BindingFlags.Static | BindingFlags.NonPublic);
        var irx = typeof(Manager).GetMethod("irx", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
        var manager = H.All<Manager>().First();
        runAs.Invoke(null, new object[] { 0, (Action)(() => irx.Invoke(manager, null)) });
        runAs.Invoke(null, new object[] { 1, (Action)(() => irx.Invoke(manager, null)) });
        foreach (var fc in H.All<FollowCam>())
            o.AppendLine($"{fc.name}: hips {(fc.target == null ? "-" : fc.target.position.ToString("F2"))}");
    }
}
