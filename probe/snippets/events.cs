// Lists who is subscribed to MjScene's step events, and whether each subscriber is still alive.
using System;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static void Dump(StringBuilder o, string name, Il2CppSystem.Delegate d)
    {
        if (d == null) { o.AppendLine($"{name}: none"); return; }
        var list = d.GetInvocationList();
        o.AppendLine($"{name}: {list.Length}");
        for (int i = 0; i < list.Length; i++)
        {
            var e = list[i];
            var t = e.Target;
            string who = "static";
            if (t != null)
            {
                var uo = t.TryCast<UnityEngine.Object>();
                if (uo != null)
                {
                    bool alive = uo != null && uo.m_CachedPtr != IntPtr.Zero;
                    string path = "";
                    var c = t.TryCast<Component>();
                    if (alive && c != null) { var tr = c.transform; path = tr.root.name + "/.../" + tr.name; }
                    who = $"{t.GetIl2CppType().Name} alive={alive} {path}";
                }
                else who = t.GetIl2CppType().Name;
            }
            o.AppendLine($"   {e.Method?.Name} <- {who}");
        }
    }

    public static void Run(StringBuilder o)
    {
        var s = Mujoco.MjScene.Instance;
        Dump(o, "postInitEvent", s.postInitEvent);
        Dump(o, "firstUpdateEvent", s.firstUpdateEvent);
        Dump(o, "preUpdateEvent", s.preUpdateEvent);
        Dump(o, "ctrlCallback", s.ctrlCallback);
        Dump(o, "postUpdateEvent", s.postUpdateEvent);
        Dump(o, "preDestroyEvent", s.preDestroyEvent);
        Dump(o, "preBatchEvent", s.preBatchEvent);
        Dump(o, "stepResultEvent", s.stepResultEvent);
        foreach (var rc in H.All<RagdollController>())
            o.AppendLine($"rider '{rc.transform.name}' parent={rc.transform.parent?.name}");
    }
}
