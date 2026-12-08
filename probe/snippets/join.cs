// Asks the mod's splitscreen session for a test player (as F9 does): JibbersSplitscreen.Session.RequestJoin(null, why).
using System;
using System.Reflection;
using System.Text;
using SplitProbe;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        Type t = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen") t = a.GetType("JibbersSplitscreen.Session");
        if (t == null) { o.AppendLine("Session not found"); return; }
        var m = t.GetMethod("RequestJoin", BindingFlags.NonPublic | BindingFlags.Static);
        m.Invoke(null, new object[] { null, "probe" });
        o.AppendLine("join requested");
    }
}
