// Each rider's prompts and the button glyphs in them: the grab prompt (Grabber's WorldPrompt: alive, shown, its camera
// and its glyph's player), the lift seat prompt (kb.yyx in build 27195833: its text, where its canvas is, whether the
// mod framed it) and the skis menu (in.xta). Also each Rewired player's last active controller, and what the game's
// glyph tag helper (bxo.sbs) returns, so a wrong glyph can be traced to the tag or to the player. Reads only (sbs only
// builds a string).
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime;
using Rewired;
using SplitProbe;
using TMPro;
using UnityEngine;

public static class Script
{
    const BindingFlags I = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    const BindingFlags S = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    public static void Run(StringBuilder o)
    {
        var mod = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "JibbersSplitscreen");
        var playerFor = mod?.GetType("JibbersSplitscreen.InputRouter")?.GetMethod("PlayerFor", BindingFlags.Static | BindingFlags.NonPublic);

        try
        {
            var sbs = typeof(bxo).GetMethod("sbs", S);
            o.AppendLine("bxo.sbs(\"Jump\", null, null) = " + Show(sbs?.Invoke(null, new object[] { "Jump", null, null }) as string));
        }
        catch (Exception e) { o.AppendLine("bxo.sbs threw: " + (e.InnerException ?? e).Message); }

        for (int i = 0; i < ReInput.players.playerCount; i++)
        {
            var p = ReInput.players.GetPlayer(i);
            var last = p.controllers.GetLastActiveController();
            o.AppendLine($"Rewired player {i}: keyboard {p.controllers.hasKeyboard}, mouse {p.controllers.hasMouse}, joysticks {p.controllers.joystickCount}, last active {(last == null ? "none" : last.type + " '" + last.name + "'")}");
        }

        int k = 0;
        foreach (var r in H.All<RagdollController>().OrderBy(x => x.name.Contains("(P") ? x.name : ""))
        {
            var root = r.transform;
            string player = playerFor == null ? "?" : playerFor.Invoke(null, new object[] { k }).ToString();
            o.AppendLine($"== rider {k + 1}: {root.name} (Rewired player {player})");

            var g = root.GetComponent<Grabber>();
            if (g == null) o.AppendLine("  no Grabber on the root");
            else
            {
                var pf = typeof(Grabber).GetProperties(I).FirstOrDefault(q => q.PropertyType == typeof(WorldPrompt));
                var wp = pf?.GetValue(g) as WorldPrompt;
                if (!H.Alive(wp)) o.AppendLine($"  grab prompt ({pf?.Name}): none");
                else
                {
                    var cf = typeof(WorldPrompt).GetProperties(I).FirstOrDefault(q => q.PropertyType == typeof(Transform));
                    var cam = cf?.GetValue(wp) as Transform;
                    o.AppendLine($"  grab prompt ({pf.Name}): {H.Path(wp.transform)} shown {wp.gameObject.activeInHierarchy}, faces {(H.Alive(cam) ? H.Path(cam) : "none")}");
                    foreach (var c in wp.GetComponentsInChildren<MonoBehaviour>(true))
                    {
                        var id = c.GetType().GetProperty("playerId");
                        if (id != null) o.AppendLine($"    {c.GetType().Name} playerId {id.GetValue(c)}");
                    }
                }
            }

            var seat = root.GetComponent<kb>();
            if (seat == null) o.AppendLine("  no kb (lift seat part) on the root");
            else Text(o, "seat prompt (kb.yyx)", seat.yyx);

            var skis = root.GetComponent<@in>();
            if (skis == null) o.AppendLine("  no in (skis part) on the root");
            else
            {
                var menu = skis.xta;
                o.AppendLine("  skis menu (in.xta): " + (H.Alive(menu) ? H.Path(menu.transform) + " shown " + menu.gameObject.activeInHierarchy : "none"));
                if (H.Alive(menu) && menu.transform.parent != null)
                    foreach (var t in menu.transform.parent.GetComponentsInChildren<TMP_Text>(true)) Text(o, "  skis menu text", t);
            }
            k++;
        }
    }

    static void Text(StringBuilder o, string what, TMP_Text t)
    {
        if (!H.Alive(t)) { o.AppendLine($"  {what}: none"); return; }
        var parent = t.transform.parent;
        var canvas = t.canvas;
        o.AppendLine($"  {what}: {H.Path(t.transform)} shown {t.gameObject.activeInHierarchy}, parent {(parent == null ? "none" : parent.name)}"
            + $", canvas {(canvas == null ? "none" : canvas.name + " " + canvas.renderMode + (canvas.isRootCanvas ? " root" : ""))}");
        o.AppendLine($"    text: {Show(t.text)}");
        foreach (var c in t.GetComponents<MonoBehaviour>())
            if (c.GetType().Name.Contains("Glyph")) o.AppendLine($"    has {c.GetType().Name}");
    }

    static string Show(string s) => s == null ? "null" : "\"" + (s.Length > 300 ? s.Substring(0, 300) + "..." : s).Replace("\n", "\\n") + "\"";
}
