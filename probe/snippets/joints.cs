// Prints each rider's first joints (MuJoCo id, qpos address) and the model's joint 0, to see where an unbound rider writes.
using System;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static unsafe class Script
{
    public static void Run(StringBuilder o)
    {
        var s = Mujoco.MjScene.Instance;
        var m = s.Model;
        o.AppendLine($"njnt={m->njnt} nq={m->nq} builds={s.FullBuildCount} lastMs={s.LastRebuildMs:F0} data={(IntPtr)s.Data}");
        foreach (var rc in H.All<RagdollController>())
        {
            var js = rc.GetComponentsInChildren(Il2CppType.Of<Mujoco.MjBaseJoint>(), true);
            int unbound = 0, minQ = int.MaxValue, maxQ = -1;
            for (int i = 0; i < js.Length; i++)
            {
                var j = js[i].Cast<Mujoco.MjBaseJoint>();
                if (j.MujocoId < 0) unbound++;
                minQ = Math.Min(minQ, j.QposAddress); maxQ = Math.Max(maxQ, j.QposAddress);
                if (i < 3) o.AppendLine($"  {rc.transform.name} {j.name} id={j.MujocoId} qadr={j.QposAddress} dadr={j.DofAddress}");
            }
            o.AppendLine($"  {rc.transform.name}: {js.Length} joints, {unbound} unbound, qpos addresses {minQ}..{maxQ}");
        }
        var fresh = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<PlayerSpawner>())[0].Cast<PlayerSpawner>().skiPrefab;
        var pj = fresh.GetComponentsInChildren(Il2CppType.Of<Mujoco.MjBaseJoint>(), true);
        o.AppendLine($"prefab joint 0: id={pj[0].Cast<Mujoco.MjBaseJoint>().MujocoId} qadr={pj[0].Cast<Mujoco.MjBaseJoint>().QposAddress}");
    }
}
