// Shows the mod's game update notice as if the game were another build (Build), to see it without a game update: calls
// UpdateNotice.Install(Build) through reflection. It then shows while the main menu is loaded. Restart the game to
// take it away.
using System;
using System.Linq;
using System.Reflection;
using System.Text;

public static class Script
{
    const string Build = "12345678";

    public static void Run(StringBuilder o)
    {
        var asm = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "JibbersSplitscreen");
        var notice = asm.GetType("JibbersSplitscreen.UpdateNotice");
        notice.GetMethod("Install", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { Build });
        o.AppendLine("update notice installed as if this were game build " + Build);
    }
}
