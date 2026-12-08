// Worst case: both riders respawn in the same frame from the same place, so both get the same nearest spawn point.
// Moves rider 2 (MuJoCo state, all free joints, velocities zeroed) to 3 m beside rider 1, then Manager.irx as
// player 1 and as player 2 (through the mod's InputRouter.RunAs). Watches both hips for 3 s.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static unsafe class Script
{
    public static void Run(StringBuilder o)
    {
        FollowCam c1 = null, c2 = null;
        foreach (var fc in H.All<FollowCam>()) if (fc.name.EndsWith("(P2)")) c2 = fc; else c1 = fc;
        var root2 = c2.targetRagdoll.transform;
        var right = c1.transform.right; right.y = 0; right.Normalize();
        var off = c1.target.position + right * 3f + Vector3.up * 0.5f - c2.target.position;
        var sc = Mujoco.MjScene.Instance;
        double* Q = (double*)sc.Data->qpos; double* V = (double*)sc.Data->qvel;
        foreach (var jo in root2.GetComponentsInChildren(Il2CppType.Of<Mujoco.MjFreeJoint>(), true))
        {
            var j = jo.Cast<Mujoco.MjFreeJoint>();
            int adr = j.QposAddress, dof = ((int*)sc.Model->jnt_dofadr)[j.MujocoId];
            Q[adr] += off.x; Q[adr + 1] += off.z; Q[adr + 2] += off.y;
            for (int k = 0; k < 6; k++) V[dof + k] = 0;
        }
        o.AppendLine($"moved rider 2 by {off.ToString("F1")}");

        var mod = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "JibbersSplitscreen");
        var runAs = mod.GetType("JibbersSplitscreen.InputRouter").GetMethod("RunAs", BindingFlags.Static | BindingFlags.NonPublic);
        var irx = typeof(Manager).GetMethod("irx", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
        var manager = H.All<Manager>().First();
        runAs.Invoke(null, new object[] { 0, (Action)(() => irx.Invoke(manager, null)) });
        runAs.Invoke(null, new object[] { 1, (Action)(() => irx.Invoke(manager, null)) });

        float t0 = Time.time; int n = 0;
        var t1 = c1.target; var t2 = c2.target;
        Api.Frame["overlapwatch"] = () =>
        {
            float dt = Time.time - t0;
            if (dt < n * 0.25f) return;
            n++;
            Api.Log($"overlap t={dt:F2} p1 {t1.position.ToString("F1")} p2 {t2.position.ToString("F1")} apart {(t1.position - t2.position).magnitude:F2}");
            if (dt > 3f) Api.Frame.Remove("overlapwatch");
        };
    }
}
