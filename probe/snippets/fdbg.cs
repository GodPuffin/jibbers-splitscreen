// Sets the testing aids of the mod's per-rider friction (JibbersSplitscreen.SharedFriction) at runtime. The line below
// names the bool fields to set true (dbgNoParts, dbgCross, broken); the others are set false.
using System;
using System.Reflection;
using System.Text;
using SplitProbe;

public static class Script
{
    const string On = "";

    public static void Run(StringBuilder o)
    {
        Type t = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen") t = a.GetType("JibbersSplitscreen.SharedFriction");
        if (t == null) { o.AppendLine("SharedFriction not found"); return; }
        const BindingFlags S = BindingFlags.NonPublic | BindingFlags.Static;
        var on = "," + On + ",";
        foreach (var n in new[] { "dbgNoParts", "dbgCross", "broken" })
            t.GetField(n, S).SetValue(null, on.Contains("," + n + ","));
        foreach (var n in new[] { "dbgNoParts", "dbgCross", "broken" })
            o.Append($"{n}={t.GetField(n, S).GetValue(null)} ");
        o.AppendLine();
    }
}
