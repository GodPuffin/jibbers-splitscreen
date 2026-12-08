// MuJoCo's load right now, averaged over the next 300 frames (a frame callback; the next run prints it): contacts (all,
// and per rider by the friction code's geom owners, plus the contacts of each rider's that touch no other rider and no
// rider-less geom with a body of its own... simply: rider-rider and rider-world split), constraint rows, solver
// iterations, islands, model size, and the arena's peak use.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Mujoco;
using SplitProbe;
using UnityEngine;

public static unsafe class Script
{
    const string Key = "mjstats";
    const int Frames = 300;

    static int frames;
    static double ncon, nefc, niter, nisland;
    static readonly double[] perRider = new double[5];
    static int maxCon, maxEfc;
    static string model = "";
    static int[] geomOwner;

    public static void Run(StringBuilder o)
    {
        if (Api.Store.TryGetValue(Key, out var s)) { o.Append(((Func<string>)s)()); return; }
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen")
                geomOwner = (int[])a.GetType("JibbersSplitscreen.SharedFriction").GetField("geomOwner", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        Api.Frame[Key] = Frame;
        Api.Store[Key] = (Func<string>)Report;
        o.AppendLine($"sampling {Frames} frames; run again to read");
    }

    static void Frame()
    {
        var scene = MjScene.Instance;
        if (scene == null) return;
        var d = scene.Data;
        var m = scene.Model;
        if (d == null || m == null) return;
        frames++;
        ncon += d->ncon; nefc += d->nefc; nisland += d->nisland;
        niter += ((int*)&d->solver_niter)[0];
        if (d->ncon > maxCon) maxCon = d->ncon;
        if (d->nefc > maxEfc) maxEfc = d->nefc;
        int stride = (sizeof(MujocoLib.mjContact_) + 7) & ~7;
        var con = (byte*)d->contact;
        for (int i = 0; i < d->ncon; i++)
        {
            var c = (MujocoLib.mjContact_*)(con + (long)i * stride);
            int g1 = c->geom1, g2 = c->geom2;
            int o1 = geomOwner != null && g1 >= 0 && g1 < geomOwner.Length ? geomOwner[g1] : -1;
            int o2 = geomOwner != null && g2 >= 0 && g2 < geomOwner.Length ? geomOwner[g2] : -1;
            int o = o1 >= 0 ? o1 : o2;
            perRider[o >= 0 && o < 4 ? o : 4]++;
        }
        model = $"model: {m->nbody} bodies, {m->ngeom} geoms, {m->njnt} joints, nv {m->nv}; arena peak {d->maxuse_arena / 1024} KB of {d->narena / 1024} KB, peak contacts {d->maxuse_con}, peak constraint rows {d->maxuse_efc}";
        if (frames >= Frames) Api.Frame.Remove(Key);
    }

    static string Report()
    {
        var sb = new StringBuilder();
        int f = Math.Max(1, frames);
        sb.AppendLine($"{frames} frames: contacts {ncon / f:F1} (max {maxCon}); per rider {perRider[0] / f:F1}, {perRider[1] / f:F1}, {perRider[2] / f:F1}, {perRider[3] / f:F1}, none {perRider[4] / f:F1}; constraint rows {nefc / f:F1} (max {maxEfc}); solver iterations {niter / f:F1}; islands {nisland / f:F1}");
        sb.AppendLine(model);
        frames = 0; ncon = nefc = niter = nisland = 0; maxCon = maxEfc = 0;
        Array.Clear(perRider, 0, perRider.Length);
        Api.Frame[Key] = Frame;
        return sb.ToString();
    }
}
