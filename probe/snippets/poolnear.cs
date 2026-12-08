// How many of the props pool's 1024 collider slots sit near each rider: reads each slot geom's position from MuJoCo's
// model (the pool moves its geoms there) and counts the enabled ones within 50 m of each rider's root.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Mujoco;
using SplitProbe;
using UnityEngine;

public static unsafe class Script
{
    public static void Run(StringBuilder o)
    {
        var pool = UnityEngine.Object.FindObjectOfType<StaticColliderPool>();
        var scene = MjScene.Instance;
        if (pool == null || scene == null) { o.AppendLine("no pool or scene"); return; }
        var m = scene.Model;
        var geoms = pool.birr;
        Type session = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name == "JibbersSplitscreen") session = a.GetType("JibbersSplitscreen.Session");
        var get = session.GetMethod("Get", BindingFlags.NonPublic | BindingFlags.Static);
        var riderType = session.GetNestedType("Rider", BindingFlags.NonPublic);
        var phys = riderType.GetField("Phys", BindingFlags.NonPublic | BindingFlags.Instance);
        var pos = new List<Vector3>();
        for (int k = 0; k < 4; k++)
        {
            var r = get.Invoke(null, new object[] { k });
            var p = r == null ? null : phys.FieldType.GetMethod("RootPosition").Invoke(phys.GetValue(r), null) as Vector3?;
            if (p != null) pos.Add(p.Value);
        }
        var near = new int[pos.Count];
        int enabled = 0, total = 0;
        double* gpos = (double*)m->geom_pos;
        int* contype = (int*)m->geom_contype;
        for (int i = 0; i < geoms.Length; i++)
        {
            var g = geoms[i];
            if (g == null) continue;
            int id = g.MujocoId;
            if (id < 0 || id >= m->ngeom) continue;
            total++;
            if (contype[id] == 0) continue;
            enabled++;
            var v = new Vector3((float)gpos[id * 3], (float)gpos[id * 3 + 2], (float)gpos[id * 3 + 1]);
            for (int k = 0; k < pos.Count; k++) if ((v - pos[k]).magnitude < 50) near[k]++;
        }
        o.AppendLine($"{total} slot geoms, {enabled} enabled");
        for (int k = 0; k < pos.Count; k++) o.AppendLine($"  player {k + 1} at {pos[k]}: {near[k]} enabled slot geoms within 50 m");
    }
}
