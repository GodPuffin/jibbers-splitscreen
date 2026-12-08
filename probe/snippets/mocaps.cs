// Lists every MjMocapBody (alive or not) with its path and whether it sits under a rider, plus Grabber's mocap fields.
using System;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static string Path(Transform t)
    {
        var s = t.name;
        for (var p = t.parent; p != null; p = p.parent) s = p.name + "/" + s;
        return s;
    }

    public static void Run(StringBuilder o)
    {
        foreach (var o2 in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<Mujoco.MjMocapBody>(), true))
        {
            var m = o2.Cast<Mujoco.MjMocapBody>();
            o.AppendLine($"mocap {Path(m.transform)} active={m.gameObject.activeInHierarchy} id={m.MujocoId}");
        }
        foreach (var g in H.All<Grabber>())
        {
            o.AppendLine($"Grabber on {g.transform.name}:");
            foreach (var p in typeof(Grabber).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (p.GetIndexParameters().Length > 0) continue;
                object v; try { v = p.GetValue(g); } catch { continue; }
                if (v is Component c && c.Pointer != IntPtr.Zero) o.AppendLine($"  {p.Name} -> {c.GetIl2CppType().Name} {Path(c.transform)}");
                else if (v is Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase b && b.Pointer != IntPtr.Zero && !(v is UnityEngine.Object))
                {
                    // io / kc helper objects: show their Unity object fields
                    foreach (var q in v.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        if (q.GetIndexParameters().Length > 0) continue;
                        object w; try { w = q.GetValue(v); } catch { continue; }
                        if (w is Component c2 && c2.Pointer != IntPtr.Zero) o.AppendLine($"  {p.Name}.{q.Name} -> {c2.GetIl2CppType().Name} {Path(c2.transform)}");
                    }
                }
            }
        }
    }
}
