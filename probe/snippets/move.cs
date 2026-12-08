// Shift rider 2 sideways in MuJoCo state (all its free joints), zero velocity.
using System;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static unsafe class Script
{
    public static void Run(StringBuilder o)
    {
        var cam = H.All<FollowCam>()[0];
        var t2 = (Transform)Api.Store["p2"];
        var right = cam.transform.right; right.y = 0; right.Normalize();
        var fwd = cam.transform.forward; fwd.y = 0; fwd.Normalize();
        var off = right * 7f + fwd * 4f + Vector3.up * 1.5f;
        var sc = Mujoco.MjScene.Instance;
        double* Q = (double*)sc.Data->qpos; double* V = (double*)sc.Data->qvel;
        foreach (var jo in t2.GetComponentsInChildren(Il2CppType.Of<Mujoco.MjFreeJoint>(), true))
        {
            var j = jo.Cast<Mujoco.MjFreeJoint>();
            int adr = j.QposAddress, dof = ((int*)sc.Model->jnt_dofadr)[j.MujocoId];
            Q[adr] += off.x; Q[adr + 1] += off.z; Q[adr + 2] += off.y;
            for (int k = 0; k < 6; k++) V[dof + k] = 0;
        }
        o.AppendLine("moved rider 2 by " + off);
    }
}
