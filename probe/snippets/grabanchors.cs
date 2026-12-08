// Which rider owns each mocap body (grab anchor): every Grabber's fields that hold a MjMocapBody, MjBaseBody,
// Transform or GameObject, with their names, and every MjMocapBody with its MujocoId and position. Reads only.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using Mujoco;
using SplitProbe;
using UnityEngine;

public static class Script
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    public static void Run(StringBuilder o)
    {
        foreach (var mb in UnityEngine.Object.FindObjectsOfType<MjMocapBody>(true))
            o.AppendLine($"mocap body {mb.name} id {mb.MujocoId} at {mb.transform.position} active {mb.isActiveAndEnabled}");
        var gt = typeof(RagdollController).Assembly.GetType("Grabber");
        foreach (var g in UnityEngine.Object.FindObjectsOfType(Il2CppInterop.Runtime.Il2CppType.From(gt), true))
        {
            var c = g.Cast<Component>();
            var inst = Activator.CreateInstance(gt, g.Pointer);
            var root = c.transform.root;
            o.AppendLine($"Grabber on {c.name} under {root.name}:");
            foreach (var p in gt.GetProperties(All))
            {
                if (p.GetMethod == null || p.GetIndexParameters().Length > 0) continue;
                var t = p.PropertyType;
                if (!(typeof(Component).IsAssignableFrom(t) || t == typeof(GameObject) || t.Name.Contains("Mocap") || t.Name.Contains("List") || t.IsArray)) continue;
                object v; try { v = p.GetValue(inst); } catch { continue; }
                string s = v is UnityEngine.Object u ? (u == null ? "null" : $"{u.name} ({u.GetIl2CppType().Name})") : v?.ToString() ?? "null";
                o.AppendLine($"    {t.Name} {p.Name} = {s}");
            }
        }
    }
}
