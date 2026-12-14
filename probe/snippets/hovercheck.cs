// Runs each player's RagdollSpawner method that picks the spawn marker under the crosshair (ftn in build 27195833,
// found as the mod finds it: no parameters, returns SpawnPointData), so the mod's hover patches (Drones.BeforeHover and
// AfterHover) run without opening the drone. A failure in them logs "spawn hover: ..." once.
using System;
using System.Linq;
using System.Reflection;
using System.Text;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var asm = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "JibbersSplitscreen");
        var session = asm.GetType("JibbersSplitscreen.Session");
        const BindingFlags S = BindingFlags.Static | BindingFlags.NonPublic;
        const BindingFlags I = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var pick = typeof(RagdollSpawner).GetMethods(I | BindingFlags.DeclaredOnly)
            .Single(m => !m.IsSpecialName && m.GetParameters().Length == 0 && m.ReturnType == typeof(Jibbers.MapTools.SpawnPointData));
        for (int k = 0; k < 4; k++)
        {
            var rider = session.GetMethod("Get", S).Invoke(null, new object[] { k });
            if (rider == null) continue;
            var spawner = (RagdollSpawner)rider.GetType().GetField("Spawner", I).GetValue(rider);
            if (spawner == null) { o.AppendLine($"player {k + 1}: no spawner"); continue; }
            try { var r = pick.Invoke(spawner, null); o.AppendLine($"player {k + 1}: {pick.Name}() returned {(r == null ? "null" : "a spawn point")}"); }
            catch (Exception e) { o.AppendLine($"player {k + 1}: {pick.Name} threw " + (e.InnerException ?? e).Message); }
        }
    }
}
