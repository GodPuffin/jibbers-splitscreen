// Prototype check: save every joint's qpos/qvel for both riders, force a full MuJoCo rebuild, write them back at the
// joints' new addresses straight after the rebuild, and log where the riders are. Also prints outfit candidates.
using System;
using System.Collections.Generic;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static unsafe class Script
{
    static readonly int[] NQ = { 7, 4, 1, 1 }, NV = { 6, 3, 1, 1 };

    class Saved { public Mujoco.MjBaseJoint J; public double[] Q; public double[] V; }

    static List<Saved> Capture(Transform root)
    {
        var sc = Mujoco.MjScene.Instance; var m = sc.Model; var d = sc.Data;
        var res = new List<Saved>();
        foreach (var c in root.GetComponentsInChildren(Il2CppType.Of<Mujoco.MjBaseJoint>(), true))
        {
            var j = c.Cast<Mujoco.MjBaseJoint>();
            int id = j.MujocoId; if (id < 0) continue;
            int type = ((int*)m->jnt_type)[id];
            var s = new Saved { J = j, Q = new double[NQ[type]], V = new double[NV[type]] };
            for (int k = 0; k < s.Q.Length; k++) s.Q[k] = ((double*)d->qpos)[j.QposAddress + k];
            for (int k = 0; k < s.V.Length; k++) s.V[k] = ((double*)d->qvel)[j.DofAddress + k];
            res.Add(s);
        }
        return res;
    }

    static int Restore(List<Saved> saved)
    {
        var sc = Mujoco.MjScene.Instance; var m = sc.Model; var d = sc.Data; int n = 0;
        foreach (var s in saved)
        {
            int id = s.J.MujocoId; if (id < 0) continue;
            int type = ((int*)m->jnt_type)[id];
            if (NQ[type] != s.Q.Length) continue;
            for (int k = 0; k < s.Q.Length; k++) ((double*)d->qpos)[s.J.QposAddress + k] = s.Q[k];
            for (int k = 0; k < s.V.Length; k++) ((double*)d->qvel)[s.J.DofAddress + k] = s.V[k];
            n++;
        }
        return n;
    }

    public static void Run(StringBuilder o)
    {
        foreach (var (name, f) in new (string, Func<hv>)[] { ("ClothEditMenu.nxb", () => ClothEditMenu.blwd), ("SkinEditMenu.qii", () => SkinEditMenu.blzn), ("GhostSpawner.hvb", () => GhostSpawner.hvb()) })
        {
            try { var h = f(); o.AppendLine($"{name}() = " + (h == null ? "null" : $"xhv={h.xhv} xhw={h.xhw} items={h.xhx?.Count}")); }
            catch (Exception e) { o.AppendLine($"{name}() threw {e.GetType().Name}: {e.Message}"); }
        }
        foreach (var con in H.All<Console>()) { try { var h = con.baex; o.AppendLine("Console.baex = " + (h == null ? "null" : $"xhv={h.xhv} xhw={h.xhw} items={h.xhx?.Count}")); } catch (Exception e) { o.AppendLine("Console.baex threw " + e.Message); } }

        FollowCam cam1 = null; foreach (var fc in H.All<FollowCam>()) if (fc.name == "WorldCamera") cam1 = fc;
        var root1 = cam1.targetRagdoll.transform; var hips1 = cam1.target;
        var root2 = (Transform)Api.Store["p2"]; var hips2 = root2.Find("QuickRigCharacter_Hips");
        var s1 = Capture(root1); var s2 = Capture(root2);
        var sc = Mujoco.MjScene.Instance; int b0 = sc.FullBuildCount;
        o.AppendLine($"saved {s1.Count} + {s2.Count} joints; hips1={hips1.position} hips2={hips2.position}; requesting rebuild");
        sc.SceneRecreationAtLateUpdateRequested = true; sc.RecreationRequester = "SplitProbe";
        bool done = false; float t0 = 0; int n = 0;
        // Runs from the probe's tick; the MjScene.LateUpdate postfix tick is the one right after RecreateScene.
        Api.Frame["keep"] = () =>
        {
            var s = Mujoco.MjScene.Instance;
            if (!done && s.FullBuildCount > b0)
            {
                int a = Restore(s1), b = Restore(s2);
                done = true; t0 = Time.realtimeSinceStartup;
                Api.Log($"keep: rebuilt in {s.LastRebuildMs:F0} ms, restored {a}+{b} joints; hips1={hips1.position} hips2={hips2.position}");
                return;
            }
            if (!done) return;
            float el = Time.realtimeSinceStartup - t0;
            if (el < n * 0.25f) return; n++;
            Api.Log($"keep t={el:F2} hips1={hips1.position} hips2={hips2.position}");
            if (el > 1.5f) Api.Frame.Remove("keep");
        };
    }
}
