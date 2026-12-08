// Each ClothManager: where it is, its bodyContainer, its settings and plain fields, and its ComputeBuffers (count,
// stride), to pick the particle position buffer for clothwatch.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        const BindingFlags I = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        foreach (var cm in H.All<ClothManager>())
        {
            o.AppendLine($"{H.Path(cm.transform)} (id {cm.GetInstanceID()}), bodyContainer {H.Path(cm.bodyContainer)}");
            foreach (var p in typeof(ClothManager).GetProperties(I))
            {
                if (p.GetIndexParameters().Length > 0 || p.GetMethod == null) continue;
                var t = p.PropertyType;
                object v;
                try { v = p.GetValue(cm); } catch (Exception e) { v = "<" + (e.InnerException ?? e).GetType().Name + ">"; }
                if (t == typeof(ComputeBuffer))
                {
                    var b = v as ComputeBuffer;
                    o.AppendLine($"  buffer {p.Name}: {(b == null ? "null" : $"{b.count} x {b.stride} bytes{(b.IsValid() ? "" : " (invalid)")}")}");
                }
                else if (t.IsPrimitive || t == typeof(Vector3) || t == typeof(Vector4) || t.IsEnum)
                    o.AppendLine($"  {H.Pretty(t)} {p.Name} = {v}");
                else if (typeof(UnityEngine.Object).IsAssignableFrom(t) || t.Name.Contains("Array") || t.Name.Contains("List") || t.Name.Contains("Dictionary"))
                    o.AppendLine($"  {H.Pretty(t)} {p.Name} = {H.Fmt(v)}");
            }
        }
    }
}
