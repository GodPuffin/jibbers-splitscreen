// The MuJoCo contacts of splitscreen rider K right now: for each, its two geoms (name, type, body name) and depth,
// grouped by geom pair with a count.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Mujoco;
using SplitProbe;

public static unsafe class Script
{
    const int K = 1;

    static string Name(sbyte* names, int adr) => adr < 0 ? "" : new string(names + adr);

    public static void Run(StringBuilder o)
    {
        int[] geomOwner = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen")
                geomOwner = (int[])a.GetType("JibbersSplitscreen.SharedFriction").GetField("geomOwner", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        var scene = MjScene.Instance;
        var d = scene.Data;
        var m = scene.Model;
        var names = (sbyte*)m->names;
        var geomName = (int*)m->name_geomadr;
        var bodyName = (int*)m->name_bodyadr;
        var geomBody = (int*)m->geom_bodyid;
        var geomType = (int*)m->geom_type;
        string G(int g) => g < 0 ? "?" : $"{Name(names, geomName[g])}#{g} type {geomType[g]} body '{Name(names, bodyName[geomBody[g]])}'";
        int stride = (sizeof(MujocoLib.mjContact_) + 7) & ~7;
        var con = (byte*)d->contact;
        var pairs = new Dictionary<string, (int n, double depth)>();
        for (int i = 0; i < d->ncon; i++)
        {
            var c = (MujocoLib.mjContact_*)(con + (long)i * stride);
            int o1 = c->geom1 >= 0 && c->geom1 < geomOwner.Length ? geomOwner[c->geom1] : -1;
            int o2 = c->geom2 >= 0 && c->geom2 < geomOwner.Length ? geomOwner[c->geom2] : -1;
            if (o1 != K && o2 != K) continue;
            string key = $"{G(c->geom1)}  <->  {G(c->geom2)}";
            pairs[key] = pairs.TryGetValue(key, out var e) ? (e.n + 1, Math.Min(e.depth, c->dist)) : (1, c->dist);
        }
        o.AppendLine($"{d->ncon} contacts in all; player {K + 1}'s by geom pair:");
        foreach (var kv in pairs) o.AppendLine($"  {kv.Value.n} x {kv.Key} (deepest {kv.Value.depth:F3})");
    }
}
