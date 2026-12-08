// Lists Manager's instance object fields and what they point at (dead objects included).
using System;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        foreach (var m in H.All<Manager>())
            foreach (var p in typeof(Manager).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (p.GetIndexParameters().Length > 0 || !typeof(UnityEngine.Object).IsAssignableFrom(p.PropertyType)) continue;
                object v; try { v = p.GetValue(m); } catch (Exception e) { v = "!" + e.GetType().Name; }
                string shown = v is UnityEngine.Object u ? (u.Pointer == IntPtr.Zero ? "null" : !u ? "DEAD" : u.name) : v?.ToString() ?? "null";
                o.AppendLine($"Manager.{p.Name} ({p.PropertyType.Name}) = {shown}");
            }
    }
}
