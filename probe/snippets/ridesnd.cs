// Each rider's ride sound (yz.bczd instance, yz.bczf state) and AudioManager's zij/zii lists of (instance, float, bool):
// sizes, a tally of event path and playback state, and a few sample entries. Reads only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static string Path(FMOD.Studio.EventInstance e)
    {
        if (!e.isValid()) return "(invalid)";
        e.getDescription(out var d); d.getPath(out string p);
        return p?.Replace("event:/PLAYER/Ski/1 Ski_Ride/", "ride/");
    }
    static string State(FMOD.Studio.EventInstance e)
    {
        if (!e.isValid()) return "-";
        e.getPlaybackState(out var s); e.isVirtual(out bool v);
        e.get3DAttributes(out var a);
        return $"{s}{(v ? " virtual" : "")}";
    }
    static string Pos(FMOD.Studio.EventInstance e)
    {
        if (!e.isValid()) return "";
        e.get3DAttributes(out var a);
        return $"({a.position.x:F0}, {a.position.y:F0}, {a.position.z:F0})";
    }

    public static void Run(StringBuilder o)
    {
        var asm = typeof(RagdollController).Assembly;
        var yzT = asm.GetType("yz");
        o.AppendLine($"yz statics: bcwt={(yzT.GetProperty("bcwt")?.GetValue(null) as Component)?.name}, bcwu={(yzT.GetProperty("bcwu")?.GetValue(null) as Component)?.name}");
        foreach (var cm in UnityEngine.Object.FindObjectsOfType<ClothManager>(true))
        {
            var y = cm.GetType().GetProperty("wra")?.GetValue(cm);
            if (y == null) continue;
            var inst = (FMOD.Studio.EventInstance)yzT.GetProperty("bczd").GetValue(y);
            var ra = yzT.GetProperty("bczf").GetValue(y);
            var nul = yzT.GetProperty("bcze").GetValue(y);
            string path = cm.transform.name; for (var p = cm.transform.parent; p != null; p = p.parent) path = p.name + "/" + path;
            o.AppendLine($"rider {path}: ride {ra}, bcze {nul}, instance {Path(inst)} {State(inst)} at {Pos(inst)}, transform {cm.transform.position}");
        }
        var am = asm.GetType("AudioManager");
        var live = UnityEngine.Object.FindObjectsOfType(Il2CppInterop.Runtime.Il2CppType.From(am), true).FirstOrDefault();
        var mgr = Activator.CreateInstance(am, live.Pointer);
        foreach (var name in new[] { "zij", "zii" })
        {
            dynamic list = am.GetProperty(name).GetValue(mgr);
            int n = list.Count;
            o.AppendLine($"{name}: {n} entries");
            var tally = new Dictionary<string, int>();
            for (int i = 0; i < n; i++)
            {
                var item = list[i];
                FMOD.Studio.EventInstance e = item.Item1;
                var key = $"{Path(e)} {State(e)} bool={item.Item3}";
                tally[key] = tally.TryGetValue(key, out var c) ? c + 1 : 1;
                if (i < 4 || i >= n - 4) o.AppendLine($"  [{i}] {Path(e)} {State(e)} at {Pos(e)} float={item.Item2:F2} bool={item.Item3}");
            }
            foreach (var kv in tally.OrderByDescending(k => k.Value).Take(10)) o.AppendLine($"  {kv.Value,6} {kv.Key}");
        }
    }
}
