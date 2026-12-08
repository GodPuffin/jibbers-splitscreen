// Asks the mod's splitscreen session to remove player K + 1 (as Leave game or F10 does): Session.RequestLeave(K).
using System;
using System.Reflection;
using System.Text;
using SplitProbe;

public static class Script
{
    const int K = 1;

    public static void Run(StringBuilder o)
    {
        Type t = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen") t = a.GetType("JibbersSplitscreen.Session");
        if (t == null) { o.AppendLine("Session not found"); return; }
        t.GetMethod("RequestLeave", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { K });
        o.AppendLine($"leave requested for player {K + 1}");
    }
}
