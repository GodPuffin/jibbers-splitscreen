// Which dof and qpos indices each splitscreen rider's tracked joints cover (PhysicsState.Owns), as index ranges, plus
// MuJoCo's eight warning counters: to check that a bad-state warning's index names the right rider.
using System;
using System.Reflection;
using System.Text;
using SplitProbe;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        Type session = null, phys = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen") { session = a.GetType("JibbersSplitscreen.Session"); phys = a.GetType("JibbersSplitscreen.PhysicsState"); }
        const BindingFlags S = BindingFlags.NonPublic | BindingFlags.Static, I = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var get = session.GetMethod("Get", S);
        var owns = phys.GetMethod("Owns", I);
        for (int k = 0; k < 4; k++)
        {
            var r = get.Invoke(null, new object[] { k });
            if (r == null) continue;
            var p = r.GetType().GetField("Phys", I).GetValue(r);
            o.AppendLine($"player {k + 1}: dofs {Ranges(i => (bool)owns.Invoke(p, new object[] { i, true }))}; qpos {Ranges(i => (bool)owns.Invoke(p, new object[] { i, false }))}");
        }
        var warning = phys.GetMethod("Warning", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        var sb = new StringBuilder("warnings (number/lastinfo):");
        for (int i = 0; i < 8; i++)
        {
            var args = new object[] { i, 0, 0 };
            warning.Invoke(null, args);
            sb.Append($" {i}:{args[1]}/{args[2]}");
        }
        o.AppendLine(sb.ToString());
    }

    static string Ranges(Func<int, bool> owned)
    {
        var sb = new StringBuilder();
        int start = -1;
        for (int i = 0; i <= 2000; i++)
        {
            bool on = i < 2000 && owned(i);
            if (on && start < 0) start = i;
            if (!on && start >= 0) { sb.Append(sb.Length > 0 ? "," : "").Append(start == i - 1 ? $"{start}" : $"{start}-{i - 1}"); start = -1; }
        }
        return sb.Length > 0 ? sb.ToString() : "none";
    }
}
