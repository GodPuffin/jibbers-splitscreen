// The main menu: MainMenu's window fields, and every active game Button with its label, path and click actions.
using System;
using System.Linq;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static string Act(Il2CppSystem.Delegate d)
    {
        if (d == null) return "null";
        try { return d.Method?.DeclaringType?.Name + "." + d.Method?.Name + " target=" + H.Fmt(d.Target); } catch (Exception e) { return "<" + e.GetType().Name + ">"; }
    }

    public static void Run(StringBuilder o)
    {
        foreach (var m in H.All<MainMenu>())
        {
            o.AppendLine("MainMenu " + H.Path(m.transform));
            o.AppendLine($"  bgkn(options)={H.Fmt(m.bgkn)} bgko={H.Fmt(m.bgko)} bgkp={H.Fmt(m.bgkp)} bgkq={H.Fmt(m.bgkq)} bgkr={H.Fmt(m.bgkr)} bgll={H.Fmt(m.bgll)} bglm={H.Fmt(m.bglm)} bgln={H.Fmt(m.bgln)}");
            if (m.bglk != null) foreach (var s in m.bglk) o.AppendLine("  bglk: " + H.Fmt(s));
        }
        foreach (var b in H.All<Button>())
        {
            if (!b.isActiveAndEnabled) continue;
            o.AppendLine($"button '{b.bluk}' label={H.Fmt(b.bdvi)} at {H.Path(b.transform)} sibling={b.transform.GetSiblingIndex()}");
            o.AppendLine($"    click={Act(b.bdvf)} | g={Act(b.bdvg)} | h={Act(b.bdvh)}");
            var comps = b.GetComponents(Il2CppType.Of<Component>()).Select(c => c.GetIl2CppType().Name);
            o.AppendLine("    comps: " + string.Join(",", comps) + " parent: " + b.transform.parent.name + " [" + string.Join(",", b.transform.parent.GetComponents(Il2CppType.Of<Component>()).Select(c => c.GetIl2CppType().Name)) + "]");
        }
        foreach (var w in H.All<UIWindow>())
            o.AppendLine($"window {w.GetIl2CppType().Name} at {H.Path(w.transform)} active={w.isActiveAndEnabled}");
    }
}
