// Lists the fields where player 1's and player 2's RagdollSpawner (and RagdollController) differ.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Il2CppInterop.Common;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static string Show(object v)
    {
        if (v == null) return "null";
        if (v is UnityEngine.Object u)
        {
            if (u.Pointer == IntPtr.Zero) return "dead";
            var c = u.TryCast<Component>();
            if (c != null) return $"{u.GetIl2CppType().Name}@{c.transform.name}";
            return $"{u.GetIl2CppType().Name}:{u.name}";
        }
        if (v is Il2CppObjectBase b)
        {
            if (b.Pointer == IntPtr.Zero) return "null";
            var t = v.GetType();
            var count = t.GetProperty("Count") ?? t.GetProperty("Length");
            if (count != null) { try { return $"{t.Name}[{count.GetValue(v)}]"; } catch { } }
            return t.Name;
        }
        return v.ToString();
    }

    static void Diff(StringBuilder o, Type t, object a, object b)
    {
        o.AppendLine($"== {t.Name}");
        for (var k = t; k != null && k.Assembly == t.Assembly; k = k.BaseType)
            foreach (var p in k.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (p.GetMethod == null || p.GetIndexParameters().Length > 0) continue;
                FieldInfo native = null;
                try { native = Il2CppInteropUtils.GetIl2CppFieldInfoPointerFieldForGeneratedFieldAccessor(p.GetMethod); } catch { }
                if (native == null) continue;
                string va, vb;
                try { va = Show(p.GetValue(a)); } catch (Exception e) { va = "!" + e.GetType().Name; }
                try { vb = Show(p.GetValue(b)); } catch (Exception e) { vb = "!" + e.GetType().Name; }
                if (va.Replace("(P2)", "(Clone)") == vb.Replace("(P2)", "(Clone)")) continue;
                o.AppendLine($"  {p.PropertyType.Name} {p.Name}: p1={va} p2={vb}");
            }
    }

    public static void Run(StringBuilder o)
    {
        RagdollSpawner s1 = null, s2 = null;
        foreach (var s in H.All<RagdollSpawner>()) if (s.transform.name.EndsWith("(P2)")) s2 = s; else s1 = s;
        Diff(o, typeof(RagdollSpawner), s1, s2);
        Diff(o, typeof(RagdollController), s1.GetComponent<RagdollController>(), s2.GetComponent<RagdollController>());
    }
}
