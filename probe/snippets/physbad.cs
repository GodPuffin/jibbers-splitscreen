// The step guard's saved joint state of each rider (Session riders' PhysicsState: q, v): the largest |qpos| and
// |qvel| per joint, flagging NaN or anything over 1e4, and MuJoCo's warning counters right now.
using System;
using System.Reflection;
using System.Text;
using SplitProbe;
using Mujoco;

public static class Script
{
    public static unsafe void Run(StringBuilder o)
    {
        Type session = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen") session = a.GetType("JibbersSplitscreen.Session");
        const BindingFlags S = BindingFlags.NonPublic | BindingFlags.Static, I = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public;
        var get = session.GetMethod("Get", S);
        for (int k = 0; k < 4; k++)
        {
            var r = get.Invoke(null, new object[] { k });
            if (r == null) continue;
            var phys = r.GetType().GetField("Phys", I)?.GetValue(r) ?? r.GetType().GetProperty("Phys", I)?.GetValue(r);
            var joints = (MjBaseJoint[])phys.GetType().GetField("joints", I).GetValue(phys);
            var q = (double[][])phys.GetType().GetField("q", I).GetValue(phys);
            var v = (double[][])phys.GetType().GetField("v", I).GetValue(phys);
            var has = (bool[])phys.GetType().GetField("has", I).GetValue(phys);
            int bad = 0, saved = 0; double mq = 0, mv = 0; string worst = "";
            for (int i = 0; i < joints.Length; i++)
            {
                if (!has[i]) continue;
                saved++;
                double jq = 0, jv = 0;
                foreach (var x in q[i]) jq = Math.Max(jq, double.IsNaN(x) ? double.PositiveInfinity : Math.Abs(x));
                foreach (var x in v[i]) jv = Math.Max(jv, double.IsNaN(x) ? double.PositiveInfinity : Math.Abs(x));
                if (jq > 1e4 || jv > 1e4) { bad++; if (bad <= 5) o.AppendLine($"  player {k + 1} joint {joints[i].name}: |q| {jq:G4} |v| {jv:G4}"); }
                if (jv > mv) { mv = jv; worst = joints[i].name; }
                mq = Math.Max(mq, jq);
            }
            o.AppendLine($"player {k + 1}: {saved}/{joints.Length} joints saved, {bad} bad, max |q| {mq:G4}, max |v| {mv:G4} ({worst})");
        }
        var d = MjScene.Instance.Data;
        var w = (int*)((byte*)d + 0x275F8);
        var sb = new StringBuilder();
        for (int i = 0; i < 8; i++) sb.Append($"{w[i * 2 + 1]}/{w[i * 2]} ");
        o.AppendLine($"warnings (number/lastinfo): {sb}");
    }
}
