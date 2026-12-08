// What ClothManager's setup methods call (forward scans only, one method at a time, written to xref7-out.txt as it
// goes in case a scan crashes the game). Methods from Api.Store["xref7.methods"] (comma-separated) or a default list.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Common.XrefScans;
using Il2CppInterop.Runtime.XrefScans;
using SplitProbe;

public static class Script
{
    static readonly string Out = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "probe", "out", "xref7-out.txt");
    static string Sig(MethodBase c) => c == null ? "?" : c.DeclaringType?.Name + "." + c.Name + "(" + string.Join(",", c.GetParameters().Select(p => p.ParameterType.Name)) + ")";
    const BindingFlags F = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    public static void Run(StringBuilder o)
    {
        var names = Api.Store.TryGetValue("xref7.methods", out var v) ? ((string)v).Split(',') : new[] { "dov", "gj.dyj", "gj.dyl", "gj.dyk" };
        foreach (var name in names)
            foreach (var m in (name.Contains(".") ? Type.GetType(name.Split('.')[0] + ", Assembly-CSharp").GetMethods(F).Where(x => x.Name == name.Split('.')[1]) : typeof(ClothManager).GetMethods(F).Where(x => x.Name == name)))
            {
                File.AppendAllText(Out, $"scanning {Sig(m)}\n");
                var callees = new System.Collections.Generic.List<string>();
                try
                {
                    foreach (var x in XrefScanner.XrefScan(m))
                    {
                        if (x.Type == XrefType.Method) { var c = x.TryResolve(); if (c != null) callees.Add(Sig(c)); }
                        else if (x.Type == XrefType.Global) { try { var s = x.ReadAsObject()?.ToString(); if (s != null) callees.Add("\"" + s + "\""); } catch { } }
                    }
                }
                catch (Exception e) { callees.Add("error " + e.Message); }
                var line = $"{Sig(m)} -> {string.Join(", ", callees.Distinct())}";
                File.AppendAllText(Out, line + "\n");
                o.AppendLine(line);
            }
    }
}
