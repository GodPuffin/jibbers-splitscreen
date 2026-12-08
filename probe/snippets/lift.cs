// Move rider 2 in MuJoCo state: shift every free joint of rider 2 so its hips end up above rider 1, add a spin, log the fall.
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
        var hips2 = t2.Find("QuickRigCharacter_Hips");
        var hips1 = cam.target;
        var off = (hips1.position + Vector3.up * 2.8f + Vector3.right * 0.25f) - hips2.position;
        var sc = Mujoco.MjScene.Instance;
        var d = sc.Data;
        var m = sc.Model;
        o.AppendLine($"nq={m->nq} nv={m->nv} nbody={m->nbody} njnt={m->njnt}");
        double* Q = (double*)d->qpos; double* V = (double*)d->qvel;
        var joints = t2.GetComponentsInChildren(Il2CppType.Of<Mujoco.MjFreeJoint>(), true);
        o.AppendLine("rider2 free joints: " + joints.Length + ", offset " + off);
        foreach (var jo in joints)
        {
            var j = jo.Cast<Mujoco.MjFreeJoint>();
            int adr = j.QposAddress, id = j.MujocoId, dof = ((int*)m->jnt_dofadr)[id];
            o.AppendLine($"  {j.name} id={id} qposadr={adr} dofadr={dof} type={((int*)m->jnt_type)[id]} before=({Q[adr]:F2},{Q[adr + 1]:F2},{Q[adr + 2]:F2})");
            // Unity (x,y,z) <-> MuJoCo (x,z,y)
            Q[adr] += off.x; Q[adr + 1] += off.z; Q[adr + 2] += off.y;
            for (int k = 0; k < 6; k++) V[dof + k] = 0;
            V[dof + 3] = 5; // tumble about local x
        }
        float t0 = Time.time; int n = 0;
        Api.Frame["p2watch"] = () =>
        {
            float dt = Time.time - t0;
            if (dt >= n * 0.15f)
            {
                n++;
                Api.Log($"lift t={dt:F2} hips2={hips2.position} up2={hips2.up} hips1={hips1.position} up1={hips1.up}");
            }
            if (n >= 30) Api.Frame.Remove("p2watch");
        };
    }
}

