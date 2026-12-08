// The live instances of the ski ride surface events: a tally by event, playback state, virtual flag, and position
// rounded to 100 m, plus their user data and timeline position spread. Reads only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SplitProbe;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var studio = FMODUnity.RuntimeManager.StudioSystem;
        studio.getBankList(out var banks);
        foreach (var bank in banks)
        {
            bank.getEventList(out var evs);
            if (evs == null) continue;
            foreach (var ev in evs)
            {
                ev.getPath(out string path);
                if (path == null || !path.Contains("Ski_Ride")) continue;
                ev.getInstanceCount(out int n);
                if (n == 0) continue;
                ev.getInstanceList(out var list);
                var tally = new Dictionary<string, int>();
                int minT = int.MaxValue, maxT = 0;
                foreach (var e in list)
                {
                    e.getPlaybackState(out var s); e.isVirtual(out bool v); e.get3DAttributes(out var a);
                    e.getTimelinePosition(out int t); minT = Math.Min(minT, t); maxT = Math.Max(maxT, t);
                    e.getVolume(out float vol); e.getPaused(out bool paused); e.getPitch(out float pitch);
                    e.getChannelGroup(out var cg); bool cgPaused = false; if (cg.hasHandle()) cg.getPaused(out cgPaused);
                    var key = $"{s}{(v ? " virtual" : "")}{(paused ? " PAUSED" : "")}{(cg.hasHandle() ? (cgPaused ? " group-paused" : " group") : " no-group")} pitch {pitch:F1} vol {vol:F1} at ({Math.Round(a.position.x / 100) * 100}, {Math.Round(a.position.y / 100) * 100}, {Math.Round(a.position.z / 100) * 100})";
                    tally[key] = tally.TryGetValue(key, out var c) ? c + 1 : 1;
                }
                o.AppendLine($"{path}: {n} instances, timeline {minT}..{maxT} ms");
                foreach (var kv in tally.OrderByDescending(k => k.Value).Take(8)) o.AppendLine($"  {kv.Value,6} {kv.Key}");
            }
            bank.getBusList(out var buses);
            if (buses == null) continue;
            foreach (var b in buses)
            {
                b.getPath(out string bp); b.getPaused(out bool bpaused); b.getMute(out bool bmute); b.getVolume(out float bvol);
                o.AppendLine($"bus {bp}: {(bpaused ? "PAUSED " : "")}{(bmute ? "muted " : "")}vol {bvol:F2}");
            }
        }
    }
}
