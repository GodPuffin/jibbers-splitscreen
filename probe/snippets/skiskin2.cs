// What CustomizablePiece does with an outfit: its methods, the gt type (its xbl field, set on player 1's pieces and
// not on player 2's) with player 1's ski values, and the outfit type hv's fields.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static string Val(object x) => x == null ? "null" : x is UnityEngine.Object u ? $"{u.name}({u.GetIl2CppType().Name})" : x.ToString();

    static void Members(StringBuilder o, Type t, object inst)
    {
        o.AppendLine($"== {t.FullName} : {t.BaseType?.Name}");
        foreach (var p in t.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            if (p.GetMethod == null || p.GetIndexParameters().Length > 0) continue;
            string v = "";
            if (inst != null || p.GetMethod.IsStatic) { try { v = " = " + Val(p.GetValue(p.GetMethod.IsStatic ? null : inst)); } catch (Exception e) { v = " !" + e.GetType().Name; } }
            o.AppendLine($"   {(p.GetMethod.IsStatic ? "static " : "")}{p.PropertyType.Name} {p.Name}{v}");
        }
        foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            if (m.Name.StartsWith("get_") || m.Name.StartsWith("set_")) continue;
            string ps; try { ps = string.Join(",", m.GetParameters().Select(p => p.ParameterType.Name)); } catch { ps = "?"; }
            o.AppendLine($"   {(m.IsStatic ? "static " : "")}{m.ReturnType.Name} {m.Name}({ps})");
        }
    }

    public static void Run(StringBuilder o)
    {
        var p1 = GameObject.Find("Bodies/SkiCharacter(Clone)/LeftSki");
        var piece = p1 != null ? p1.GetComponent<CustomizablePiece>() : null;
        Members(o, typeof(CustomizablePiece), piece);
        var gt = typeof(CustomizablePiece).GetProperty("xbl").PropertyType;
        Members(o, gt, piece != null ? piece.xbl : null);
        Members(o, typeof(hv), null);
    }
}
