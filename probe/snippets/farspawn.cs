// Respawns splitscreen rider K at a spawn point of the map: Pick is an index into the spawner's spawn point list, or -1
// for the one farthest from player 1. Selects it by name as that rider (RagdollSpawner.ftc in build 27195833), then
// respawns the rider through the mod (Session.Respawn). Lists the spawn points with their distance from player 1.
using System;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    const int K = 1;
    const int Pick = 999;

    public static void Run(StringBuilder o)
    {
        Type session = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen") session = a.GetType("JibbersSplitscreen.Session");
        const BindingFlags S = BindingFlags.NonPublic | BindingFlags.Static, I = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var get = session.GetMethod("Get", S);
        var r0 = get.Invoke(null, new object[] { 0 });
        var rk = get.Invoke(null, new object[] { K });
        if (r0 == null || rk == null) { o.AppendLine("no such riders"); return; }
        var rag0 = r0.GetType().GetField("Ragdoll", I).GetValue(r0) as RagdollController;
        var spawner = rk.GetType().GetField("Spawner", I).GetValue(rk) as RagdollSpawner;
        var p1 = (rag0.transform.Find("QuickRigCharacter_Hips") ?? rag0.transform).position;
        var points = spawner.yqu;
        int best = Pick;
        float bestDist = -1;
        for (int i = 0; i < points.Length; i++)
        {
            var sp = points[i];
            float d = Vector3.Distance(sp.position, p1);
            o.AppendLine($"  [{i}] '{sp.name}' at {sp.position} {d:F0} m from player 1{(sp.onFoot ? " (on foot)" : "")}");
            if (Pick < 0 && !sp.onFoot && d > bestDist) { bestDist = d; best = i; }
        }
        if (best < 0 || best >= points.Length) { o.AppendLine("no spawn point picked"); return; }
        var chosen = points[best];
        o.AppendLine($"player 1 at {p1}; was '{spawner.yre?.name}'; respawning player {K + 1} at [{best}] '{chosen.name}' {chosen.position}");
        // Select it by name as that rider (RagdollSpawner.ftc(String) in build 27195833), then respawn.
        Type router = session.Assembly.GetType("JibbersSplitscreen.InputRouter");
        var runAs = router.GetMethod("RunAs", S, null, new[] { typeof(int), typeof(Action) }, null);
        Action select = () => spawner.ftc(chosen.name);
        runAs.Invoke(null, new object[] { K, select });
        o.AppendLine($"after selecting: spawner says '{spawner.yre?.name}', index {spawner.yqs}");
        session.GetMethod("Respawn", S).Invoke(null, new object[] { K });
        var ragk = rk.GetType().GetField("Ragdoll", I).GetValue(rk) as RagdollController;
        o.AppendLine($"player {K + 1} hips now {(ragk.transform.Find("QuickRigCharacter_Hips") ?? ragk.transform).position}; spawner says '{spawner.yre?.name}'");
    }
}
