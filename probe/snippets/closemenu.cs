// Closes player K's own menu (Menus.Close), e.g. the outfit picker a test player gets when it joins.
using System;
using System.Linq;
using System.Reflection;
using System.Text;

public static class Script
{
    const int K = 1;

    public static void Run(StringBuilder o)
    {
        var menus = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "JibbersSplitscreen").GetType("JibbersSplitscreen.Menus");
        const BindingFlags S = BindingFlags.Static | BindingFlags.NonPublic;
        bool open = (bool)menus.GetMethod("IsOpen", S).Invoke(null, new object[] { K });
        if (open) menus.GetMethod("Close", S).Invoke(null, new object[] { K });
        o.AppendLine($"player {K + 1}'s menu was {(open ? "open; closed it" : "closed")}");
    }
}
