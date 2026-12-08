// How a jn input snapshot is built from Rewired, and where the Rewired player comes from.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Common.XrefScans;
using Il2CppInterop.Runtime.XrefScans;

public static class Script
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    static string Sig(MethodBase c) => c == null ? "?" : c.DeclaringType?.FullName + "." + c.Name + "(" + string.Join(",", c.GetParameters().Select(p => p.ParameterType.Name)) + ")";

    static void Calls(StringBuilder o, Type t, string name)
    {
        foreach (var m in t.GetMethods(All).Where(x => x.Name == name))
        {
            o.AppendLine("calls from " + Sig(m) + ":");
            try { foreach (var x in XrefScanner.XrefScan(m)) if (x.Type == XrefType.Method) o.AppendLine("   " + Sig(x.TryResolve())); }
            catch (Exception e) { o.AppendLine("   error " + e.Message); }
        }
    }

    static void UsedBy(StringBuilder o, Type t, string name)
    {
        foreach (var m in t.GetMethods(All).Where(x => x.Name == name))
        {
            var callers = new SortedSet<string>();
            try { foreach (var x in XrefScanner.UsedBy(m)) callers.Add(Sig(x.TryResolve())); } catch (Exception e) { callers.Add("error " + e.Message); }
            o.AppendLine("callers of " + Sig(m) + ": " + string.Join(" | ", callers));
        }
    }

    public static void Run(StringBuilder o)
    {
        var asm = typeof(RagdollController).Assembly;
        var jn = asm.GetType("jn");
        var bxo = asm.GetType("bxo");
        Calls(o, jn, "fhg");
        Calls(o, jn, "mtj");
        Calls(o, typeof(RagdollController), "fdy");
        Calls(o, typeof(RagdollController), "fdz");

        o.AppendLine("== type bxo : " + bxo.BaseType?.Name);
        H.Methods(o, bxo);
        foreach (var p in bxo.GetProperties(All)) o.AppendLine("  prop " + (p.GetMethod?.IsStatic == true ? "static " : "") + H.Pretty(p.PropertyType) + " " + p.Name);
        H.Statics(o, bxo);
        Calls(o, bxo, "sai");
        Calls(o, bxo, "sag");
        Calls(o, bxo, "sah");
        UsedBy(o, bxo, "sai");
        UsedBy(o, bxo, "sag");
        UsedBy(o, bxo, "sah");
    }
}
