// Blows up a rider's simulation on purpose, to test how the mod and the game recover: sets the velocity of every
// joint of rider K (0 = player 1) to V (MuJoCo wipes its state on values over 1e10; 1e5 is like a real explosion).
using System;
using System.Reflection;
using System.Text;
using SplitProbe;
using Mujoco;
using UnityEngine;

public static class Script
{
    const int K = 0;
    const double V = 1e11;

    public static unsafe void Run(StringBuilder o)
    {
        Type session = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen") session = a.GetType("JibbersSplitscreen.Session");
        const BindingFlags S = BindingFlags.NonPublic | BindingFlags.Static, I = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public;
        var r = session.GetMethod("Get", S).Invoke(null, new object[] { K });
        var root = (Transform)(r.GetType().GetField("Root", I)?.GetValue(r));
        var d = MjScene.Instance.Data;
        var m = MjScene.Instance.Model;
        var qvel = (double*)d->qvel;
        int n = 0;
        foreach (var c in root.GetComponentsInChildren(Il2CppInterop.Runtime.Il2CppType.Of<MjBaseJoint>(), true))
        {
            var j = c.Cast<MjBaseJoint>();
            int va = j.DofAddress;
            if (va < 0 || va >= m->nv) continue;
            int dofs = j.MujocoId >= 0 && j.MujocoId < m->njnt && ((int*)m->jnt_type)[j.MujocoId] == 0 ? 6 : 1;
            for (int i = 0; i < dofs && va + i < m->nv; i++) qvel[va + i] = (i % 2 == 0 ? V : -V);
            n++;
        }
        o.AppendLine($"set the velocities of {n} joints of player {K + 1} to {V:G3}");
    }
}
