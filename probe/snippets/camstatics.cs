// Shows the static fields of FollowCam (and of the camera types the spawner uses), with their values.
using System;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        const BindingFlags S = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        foreach (var t in new[] { typeof(FollowCam), typeof(Manager), typeof(RagdollController) })
            foreach (var p in t.GetProperties(S))
            {
                if (p.GetIndexParameters().Length > 0 || p.PropertyType.IsValueType || p.PropertyType == typeof(string)) continue;
                object v; try { v = p.GetValue(null); } catch (Exception e) { v = "!" + e.GetType().Name; }
                string shown = v is Component c ? (c.Pointer == IntPtr.Zero ? "dead" : $"{c.GetIl2CppType().Name}@{c.name}") : v?.ToString() ?? "null";
                o.AppendLine($"{t.Name}.{p.Name} ({p.PropertyType.Name}) = {shown}");
            }
        o.AppendLine($"Camera.main = {(Camera.main == null ? "null" : Camera.main.name)}");
    }
}
