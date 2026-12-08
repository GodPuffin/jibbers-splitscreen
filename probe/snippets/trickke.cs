// The trick type ke: constructors, fields, and any ke instances reachable from player 1's trick recognizer (ki and its
// kg), to build a test TrickPerformedEvent.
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
        var ke = typeof(TrickPerformedEvent).GetProperty("trick").PropertyType;
        o.AppendLine($"ke : {ke.BaseType?.Name}");
        foreach (var c in ke.GetConstructors()) o.AppendLine($"  ctor({string.Join(",", c.GetParameters().Select(p => p.ParameterType.Name))})");
        foreach (var p in ke.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Take(40))
            o.AppendLine($"  {p.PropertyType.Name} {p.Name}");
        var rc = GameObject.Find("Bodies/SkiCharacter(Clone)")?.GetComponent<RagdollController>();
        var ki = rc?.yge;
        if (ki == null) { o.AppendLine("no ki"); return; }
        foreach (var p in ki.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            if (p.PropertyType != ke) continue;
            object v = null; try { v = p.GetValue(ki); } catch { }
            o.AppendLine($"ki.{p.Name} = {(v == null ? "null" : "a trick")}");
        }
        var kg = ki.zaf;
        if (kg != null)
            foreach (var p in kg.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                object v = null; try { v = p.GetValue(kg); } catch { }
                o.AppendLine($"kg.{p.Name} ({p.PropertyType.Name}) = {(v == null ? "null" : v is Il2CppSystem.Collections.Generic.List<ke> l ? "list of " + l.Count : v.ToString())}");
            }
    }
}
