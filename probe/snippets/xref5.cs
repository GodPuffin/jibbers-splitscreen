// What RagdollSpawner.fsx/fsq (rejoin errors) and DynamicLight.ckf (NRE since the leave) call, one level deep.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Common.XrefScans;
using Il2CppInterop.Runtime.XrefScans;

public static class Script
{
    static string Sig(MethodBase c) => c == null ? "?" : c.DeclaringType?.FullName + "." + c.Name + "(" + string.Join(",", c.GetParameters().Select(p => p.ParameterType.Name)) + ")";

    static void Calls(StringBuilder o, Type t, string name)
    {
        foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Where(m => m.Name == name))
        {
            o.AppendLine("calls from " + Sig(m));
            try
            {
                foreach (var x in XrefScanner.XrefScan(m))
                {
                    if (x.Type == XrefType.Method) { var c = x.TryResolve(); o.AppendLine("   " + (c != null ? Sig(c) : "unresolved @" + x.Pointer)); }
                    else if (x.Type == XrefType.Global) { try { o.AppendLine("   global: " + x.ReadAsObject()?.ToString()); } catch { o.AppendLine("   global"); } }
                }
            }
            catch (Exception e) { o.AppendLine("   error " + e.Message); }
        }
    }

    public static void Run(StringBuilder o)
    {
        Calls(o, typeof(RagdollSpawner), "fsx");
        Calls(o, typeof(RagdollSpawner), "fsq");
        Calls(o, typeof(DynamicLight), "ckf");
    }
}
