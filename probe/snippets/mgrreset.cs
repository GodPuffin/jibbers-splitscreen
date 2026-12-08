// Calls Manager's ResetEvent handler as player 2 (through the splitscreen mod's InputRouter.RunAs, so Manager's static
// rider is player 2's), to see whether that is what actually respawns a rider.
using System;
using System.Collections.Generic;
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
        var mod = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "JibbersSplitscreen");
        var router = mod.GetType("JibbersSplitscreen.InputRouter");
        var owner = (Dictionary<IntPtr, int>)router.GetField("owner", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        var runAs = router.GetMethod("RunAs", BindingFlags.Static | BindingFlags.NonPublic);
        var isi = typeof(Manager).GetMethod("isi", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        var manager = H.All<Manager>().First();
        var bbbt = typeof(Manager).GetProperty("bbbt", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        o.AppendLine($"before: Manager.bbbt = {(bbbt.GetValue(null) as Component)?.name}");
        bool owned = owner.TryGetValue(manager.Pointer, out int was);
        owner.Remove(manager.Pointer);
        try
        {
            runAs.Invoke(null, new object[] { 1, (Action)(() =>
            {
                o.AppendLine($"as player 2: Manager.bbbt = {(bbbt.GetValue(null) as Component)?.name}");
                isi.Invoke(manager, new[] { Activator.CreateInstance(isi.GetParameters()[0].ParameterType) });
            }) });
        }
        finally { if (owned) owner[manager.Pointer] = was; }
        o.AppendLine($"after: Manager.bbbt = {(bbbt.GetValue(null) as Component)?.name}");
    }
}
