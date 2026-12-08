// Every frame: MuJoCo's equality constraints that turned on or off since the last frame (index, owner, bodies), and
// grab anchors (mocap bodies) that jumped more than 0.5 m. Logged as source "eqwatch" for 60 s.
using System;
using System.Collections.Generic;
using System.Text;
using Mujoco;
using SplitProbe;
using UnityEngine;

public static unsafe class Script
{
    public static void Run(StringBuilder o)
    {
        var log = BepInEx.Logging.Logger.CreateLogSource("eqwatch");
        var names = new Dictionary<int, string>();
        foreach (var b in UnityEngine.Object.FindObjectsOfType<MjBaseBody>(true))
        {
            var t = b.transform; while (t.parent != null && !t.name.StartsWith("SkiCharacter")) t = t.parent;
            names[b.MujocoId] = (t.name.Contains("P2") ? "P2 " : t.name.Contains("Clone") ? "P1 " : "") + b.name;
        }
        var m = MjScene.Instance.Model;
        int neq = m->neq, nm = m->nmocap;
        var o1 = (int*)m->eq_obj1id; var o2 = (int*)m->eq_obj2id;
        var desc = new string[neq];
        for (int i = 0; i < neq; i++) desc[i] = $"{(names.TryGetValue(o1[i], out var a) ? a : "body " + o1[i])} -- {(names.TryGetValue(o2[i], out var b2) ? b2 : "body " + o2[i])}";
        var last = new byte[neq];
        var lastM = new double[nm * 3];
        bool first = true;
        float end = Time.realtimeSinceStartup + 60;
        Api.Frame["eqwatch"] = () =>
        {
            if (Time.realtimeSinceStartup > end) { Api.Frame.Remove("eqwatch"); log.LogInfo("done"); return; }
            var d = MjScene.Instance.Data;
            var act = (byte*)d->eq_active; var mp = (double*)d->mocap_pos;
            for (int i = 0; i < neq; i++)
            {
                if (!first && act[i] != last[i]) log.LogInfo($"frame {Time.frameCount}: eq {i} {desc[i]} -> {(act[i] == 1 ? "on" : "off")}");
                last[i] = act[i];
            }
            for (int k = 0; k < nm; k++)
            {
                double dx = mp[3 * k] - lastM[3 * k], dy = mp[3 * k + 1] - lastM[3 * k + 1], dz = mp[3 * k + 2] - lastM[3 * k + 2];
                if (!first && dx * dx + dy * dy + dz * dz > 0.25) log.LogInfo($"frame {Time.frameCount}: mocap {k} jumped {Math.Sqrt(dx * dx + dy * dy + dz * dz):F1} m to ({mp[3 * k]:F1}, {mp[3 * k + 1]:F1}, {mp[3 * k + 2]:F1})");
                for (int i = 0; i < 3; i++) lastM[3 * k + i] = mp[3 * k + i];
            }
            first = false;
        };
        o.AppendLine($"watching {neq} constraints and {nm} mocap bodies for 60 s");
    }
}
