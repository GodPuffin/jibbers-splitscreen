// Switches the mod's per-rider friction passes off (or back on with "on" in the first line's toggle below) at runtime,
// for an A/B test: sets JibbersSplitscreen.SharedFriction.broken. Prints the state of the riders' controllers.
using System;
using System.Reflection;
using System.Text;
using SplitProbe;

public static class Script
{
    const bool Off = false;

    public static void Run(StringBuilder o)
    {
        Type t = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen") t = a.GetType("JibbersSplitscreen.SharedFriction");
        if (t == null) { o.AppendLine("SharedFriction not found"); return; }
        var f = t.GetField("broken", BindingFlags.NonPublic | BindingFlags.Static);
        o.AppendLine("broken was " + f.GetValue(null));
        f.SetValue(null, Off);
        o.AppendLine("broken now " + f.GetValue(null));
    }
}
