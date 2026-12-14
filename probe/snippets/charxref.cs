// What the game's character code calls: the character-change handler, its coroutine and the body setters on
// BaseRagdollController, the ski, pole and gear methods they call, and ClothManager's body-shape handler (forward scans
// only, one method at a time, appended to charxref-out.txt as it goes in case a scan crashes the game). Methods from
// Api.Store["charxref.methods"] (comma-separated Type.method) or the default list.
// Scanning CharacterCustomizationMenu.Edit crashed the game (build 27195833); keep the menu's methods out. Scanning
// BaseRagdollController.ewg crashed it once too, after scanning fine in another run: prefer watching (charswap).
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
    static readonly string Out = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "probe", "out", "charxref-out.txt");
    static string Sig(MethodBase c) => c == null ? "?" : c.DeclaringType?.Name + "." + c.Name + "(" + string.Join(",", c.GetParameters().Select(p => p.ParameterType.Name)) + ")";
    const BindingFlags F = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    static readonly string[] Default =
    {
        "ClothManager.dql", "BaseRagdollController.ewg", "BaseRagdollController.evw", "BaseRagdollController.evy",
        "BaseRagdollController.evz", "BaseRagdollController.ewa", "BaseRagdollController.ewb", "BaseRagdollController.Start",
        "SegmentSki.ejo", "SegmentSki.ekt", "GearSpawner.ech", "Pole.ehe", "BaseRagdollController+it.MoveNext",
    };

    public static void Run(StringBuilder o)
    {
        var names = Api.Store.TryGetValue("charxref.methods", out var v) ? ((string)v).Split(',') : Default;
        foreach (var name in names)
        {
            var parts = name.Trim().Split('.');
            var t = Type.GetType(parts[0] + ", Assembly-CSharp");
            if (t == null) { o.AppendLine(name + ": no type"); continue; }
            foreach (var m in t.GetMethods(F).Where(x => x.Name == parts[1]))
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
}
