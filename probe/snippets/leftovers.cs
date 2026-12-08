// Inspects the statics a leave leaves changed: ix.xzg's entries, and RagdollPart's Int32 fields (to see whether
// ymm is a part id counter).
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var list = ix.xzg;
        o.AppendLine($"ix.xzg type {list.GetType().FullName}, count {list.Count}");
        for (int i = 0; i < list.Count; i++)
        {
            object item = list[i];
            string s = item is UnityEngine.Object u ? (u.Pointer == IntPtr.Zero ? "null" : !u ? "DEAD" : $"{u.GetIl2CppType().Name}:{u.name}") : item?.ToString() ?? "null";
            o.AppendLine($"  [{i}] {s}");
        }
        foreach (var x in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<ix>(), true))
        {
            var c = x.Cast<ix>();
            o.AppendLine($"ix on {c.transform.root.name}/{c.name}");
        }
        var ints = typeof(RagdollPart).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(p => p.PropertyType == typeof(int) && p.GetIndexParameters().Length == 0).ToList();
        foreach (var x in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<RagdollPart>(), true))
        {
            var part = x.Cast<RagdollPart>();
            o.AppendLine($"{part.transform.root.name}/{part.name}: " + string.Join(" ", ints.Select(p => { try { return $"{p.Name}={p.GetValue(part)}"; } catch { return p.Name + "=!"; } })));
        }
        o.AppendLine($"RagdollPart.ymm = {RagdollPart.ymm}");
    }
}
