// MuJoCo's equality constraints (type, objects, active now vs the model's default) and mocap bodies (position now vs
// the model's default), with the root object each body is under: what mj_resetData would change for a rider. Reads only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Mujoco;
using SplitProbe;
using UnityEngine;

public static unsafe class Script
{
    public static void Run(StringBuilder o)
    {
        var scene = MjScene.Instance;
        var m = scene.Model; var d = scene.Data;
        var owner = new Dictionary<int, string>();
        foreach (var b in UnityEngine.Object.FindObjectsOfType<MjBaseBody>(true))
        {
            var t = b.transform; while (t.parent != null && !t.name.StartsWith("SkiCharacter")) t = t.parent;
            owner[b.MujocoId] = $"{t.name}/{b.name} ({b.GetIl2CppType().Name}, parent {b.transform.parent?.name})";
        }
        string Own(int body) => owner.TryGetValue(body, out var s) ? s : $"body {body}";
        o.AppendLine($"nbody {m->nbody}, neq {m->neq}, nmocap {m->nmocap}, njnt {m->njnt}");
        var type = (int*)m->eq_type; var o1 = (int*)m->eq_obj1id; var o2 = (int*)m->eq_obj2id;
        var objtype = (int*)m->eq_objtype;
        var active0 = (byte*)m->eq_active0; var active = (byte*)d->eq_active;
        var jbody = (int*)m->jnt_bodyid;
        int differ = 0;
        for (int i = 0; i < m->neq; i++)
        {
            int t = type[i];
            // mjEQ_CONNECT 0, WELD 1, JOINT 2, TENDON 3, FLEX 4, DISTANCE 5
            string a = t == 2 ? Own(jbody[o1[i]]) + " (joint)" : Own(o1[i]);
            string b = t == 2 ? (o2[i] >= 0 ? Own(jbody[o2[i]]) + " (joint)" : "-") : Own(o2[i]);
            bool diff = active0[i] != active[i];
            if (diff) differ++;
            if (diff || i < 40) o.AppendLine($"  eq {i}: type {t} objtype {objtype[i]} {a} -- {b}, active now {active[i]}, default {active0[i]}{(diff ? "  <-- reset changes it" : "")}");
        }
        o.AppendLine($"{differ} equality constraints differ from the default");
        var mid = (int*)m->body_mocapid; var bpos = (double*)m->body_pos; var mpos = (double*)d->mocap_pos;
        for (int b = 0; b < m->nbody; b++)
        {
            int k = mid[b];
            if (k < 0) continue;
            double dx = mpos[3 * k] - bpos[3 * b], dy = mpos[3 * k + 1] - bpos[3 * b + 1], dz = mpos[3 * k + 2] - bpos[3 * b + 2];
            o.AppendLine($"  mocap {k}: {Own(b)} now ({mpos[3 * k]:F1}, {mpos[3 * k + 1]:F1}, {mpos[3 * k + 2]:F1}), {Math.Sqrt(dx * dx + dy * dy + dz * dz):F1} m from its default");
        }
        o.AppendLine($"nuserdata {m->nuserdata}");
    }
}
