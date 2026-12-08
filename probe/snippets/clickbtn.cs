// Lists the active game Buttons (label and object name), and clicks the one whose label or name matches Click
// (case-insensitive substring; empty = list only) by invoking its click action with itself, as a real click does.
using System;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    const string Click = "";

    static string Label(Button b)
    {
        try { return b.bdvi != null ? b.bdvi.text : ""; } catch { return ""; }
    }

    public static void Run(StringBuilder o)
    {
        Button hit = null;
        foreach (var b in H.All<Button>())
        {
            if (!b.isActiveAndEnabled) continue;
            string label = Label(b);
            o.AppendLine($"button '{label}' ({b.name}) at {H.Path(b.transform)} click={(b.bdvf != null)}");
            if (Click.Length > 0 && hit == null && b.bdvf != null
                && (label.IndexOf(Click, StringComparison.OrdinalIgnoreCase) >= 0 || b.name.IndexOf(Click, StringComparison.OrdinalIgnoreCase) >= 0))
                hit = b;
        }
        if (Click.Length == 0) return;
        if (hit == null) { o.AppendLine($"no active button matches '{Click}'"); return; }
        o.AppendLine($"clicking '{Label(hit)}' ({hit.name})");
        hit.bdvf.Invoke(hit);
        o.AppendLine("clicked");
    }
}
