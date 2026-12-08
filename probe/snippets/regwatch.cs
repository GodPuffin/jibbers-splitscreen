// Why the per-rider switch rereads the registry: counts, over 3 s, switches that find the registry's version count
// moved since the last switch left it (and by how much), and which riders' code ran in between.
using System;
using System.Reflection;
using System.Text;
using HarmonyLib;
using SplitProbe;

public static class Script
{
    static FieldInfo seenReg, seenVer, applied;
    static MethodInfo getReg, version;
    static int calls, changed, ptrChanged, unknown;
    static long jump;
    static readonly int[,] fromTo = new int[5, 5];

    public static void Pre(object __instance, int rider)
    {
        if ((int)applied.GetValue(__instance) == rider) return;
        calls++;
        var args = new object[] { IntPtr.Zero };
        getReg.Invoke(null, args);
        var p = (IntPtr)args[0];
        int ver = (int)version.Invoke(null, new object[] { p });
        int sv = (int)seenVer.GetValue(__instance);
        if (ver < 0) unknown++;
        else if (p != (IntPtr)seenReg.GetValue(__instance)) ptrChanged++;
        else if (ver != sv) { changed++; jump += ver - sv; fromTo[(int)applied.GetValue(__instance) + 1, rider + 1]++; }
    }

    public static void Run(StringBuilder o)
    {
        Assembly mod = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name == "JibbersSplitscreen") mod = a;
        var rs = mod.GetType("JibbersSplitscreen.RiderStatics");
        var gr = mod.GetType("JibbersSplitscreen.GameRegistry");
        const BindingFlags F = BindingFlags.NonPublic | BindingFlags.Instance;
        seenReg = rs.GetField("seenRegistry", F); seenVer = rs.GetField("seenVersion", F); applied = rs.GetField("applied", F);
        getReg = Array.Find(gr.GetMethods(BindingFlags.NonPublic | BindingFlags.Static), m => m.Name == "Get" && m.GetParameters().Length == 1);
        version = gr.GetMethod("Version", BindingFlags.NonPublic | BindingFlags.Static);
        var h = new Harmony("probe.regwatch");
        h.Patch(rs.GetMethod("Apply", F), prefix: new HarmonyMethod(typeof(Script).GetMethod(nameof(Pre))));
        float until = UnityEngine.Time.realtimeSinceStartup + 3;
        Api.Frame["regwatch"] = () =>
        {
            if (UnityEngine.Time.realtimeSinceStartup < until) return;
            Api.Frame.Remove("regwatch");
            h.UnpatchSelf();
            var s = new StringBuilder($"{calls} switches: {changed} found the version moved (by {(changed > 0 ? jump / (double)changed : 0):F1} on average), {ptrChanged} a new dictionary, {unknown} no version");
            for (int a = 0; a < 5; a++) for (int b = 0; b < 5; b++) if (fromTo[a, b] > 0) s.Append($"; from player {a} to {b}: {fromTo[a, b]}");
            Plugin_Log(s.ToString());
        };
        o.AppendLine("watching for 3 s; the result goes to the BepInEx log");
    }

    static void Plugin_Log(string s) => BepInEx.Logging.Logger.CreateLogSource("regwatch").LogInfo(s);
}
