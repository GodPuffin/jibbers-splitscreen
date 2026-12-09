// Tries the grab prompt glyph fix in a running game without reinstalling: sets each rider's grab prompt glyph
// (WorldPrompt.glyph, Rewired's UnityUIPlayerControllerElementGlyph) to that rider's Rewired player, as Prompts.cs does
// from session 8 on, and reads it back. Writes only those glyphs' _playerId; a restart undoes it.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var mod = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "JibbersSplitscreen");
        var playerFor = mod?.GetType("JibbersSplitscreen.InputRouter")?.GetMethod("PlayerFor", BindingFlags.Static | BindingFlags.NonPublic);
        int k = 0;
        foreach (var r in H.All<RagdollController>().OrderBy(x => x.name.Contains("(P") ? x.name : ""))
        {
            int player = playerFor == null ? k : (int)playerFor.Invoke(null, new object[] { k });
            var g = r.transform.GetComponent<Grabber>();
            var glyph = g == null || !H.Alive(g.xvv) ? null : g.xvv.glyph;
            if (!H.Alive(glyph)) o.AppendLine($"rider {k + 1} ({r.name}): no grab prompt glyph");
            else
            {
                int was = glyph._playerId;
                glyph._playerId = player;
                o.AppendLine($"rider {k + 1} ({r.name}): glyph playerId {was} -> {glyph._playerId} (action '{glyph._actionName}')");
            }
            k++;
        }
    }
}
