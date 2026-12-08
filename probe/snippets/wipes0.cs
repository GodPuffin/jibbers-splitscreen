// Sets Session.wipes back to 0, so the next 20 step-guard restores are logged again.
using System;
using System.Reflection;
using System.Text;
using SplitProbe;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen")
            {
                var f = a.GetType("JibbersSplitscreen.Session").GetField("wipes", BindingFlags.NonPublic | BindingFlags.Static);
                o.AppendLine($"wipes was {f.GetValue(null)}");
                f.SetValue(null, 0);
            }
    }
}
