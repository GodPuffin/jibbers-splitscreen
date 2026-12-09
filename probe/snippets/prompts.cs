// Each rider's prompts and the button glyphs in them:
// - the grab prompt (Grabber's WorldPrompt): alive, shown, its camera, its Rewired glyph components' player, actions and
//   controller choice, and its text;
// - the lift seat prompt (kb.yyx in build 27195833): its text, where its canvas is, every kb and in on the rider;
// - the skis menu (in.xta).
// Also every Rewired player glyph component in the scene, each Rewired player's last active controller and Rewired's
// overall one, and what the game's glyph tag helper (bxo.sbs) returns, so a wrong glyph can be traced to the tag, the
// component or the player. Reads only (sbs only builds a string).
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime;
using Rewired;
using Rewired.Glyphs;
using Rewired.Glyphs.UnityUI;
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

        var any = ReInput.controllers.GetLastActiveController();
        o.AppendLine("Rewired's last active controller (any player): " + (any == null ? "none" : any.type + " '" + any.name + "'"));
        var all = H.AllAssets<UnityUIPlayerControllerElementGlyph>().Where(c => c.gameObject.scene.IsValid()).ToArray();
        o.AppendLine($"{all.Length} player glyph components in the scene, shown or not:");
        foreach (var c in all) Glyph(o, c);
        for (int i = 0; i < ReInput.players.playerCount; i++)
        {
            var p = ReInput.players.GetPlayer(i);
            // The player's own GetLastActiveController can't be called through the interop: list its pads instead.
            var pads = new StringBuilder();
            var js = p.controllers.Joysticks;
            for (int j = 0; j < p.controllers.joystickCount; j++) pads.Append($" '{js[j].name}' (id {js[j].id})");
            o.AppendLine($"Rewired player {i}: keyboard {p.controllers.hasKeyboard}, mouse {p.controllers.hasMouse}, joysticks {p.controllers.joystickCount}{pads}");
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
                    o.AppendLine("    its glyph field: " + (H.Alive(wp.glyph) ? H.Path(wp.glyph.transform) : "none"));
                    foreach (var c in wp.GetComponentsInChildren<UnityUIPlayerControllerElementGlyph>(true)) Glyph(o, c);
                    if (H.Alive(wp.befz)) Text(o, "  prompt text (befz)", wp.befz);
                }
            }

            // The mod looks these parts up with GetComponent on the rider's root: list every copy, on the root or below.
            var seats = root.GetComponentsInChildren<kb>(true);
            var first = root.GetComponent<kb>();
            if (seats.Length == 0) o.AppendLine("  no kb (lift seat part) on the rider");
            foreach (var seat in seats)
                Text(o, $"seat prompt (kb.yyx) on {H.Path(seat.transform)}{(first != null && seat.Pointer == first.Pointer ? ", the root's first kb" : "")}", seat.yyx);
            o.AppendLine($"  in parts on the rider: {root.GetComponentsInChildren<@in>(true).Length}, on the root {root.GetComponents<@in>().Length}");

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

    // A Rewired glyph component: its player, actions and controller choice (from its options asset).
    static void Glyph(StringBuilder o, UnityUIPlayerControllerElementGlyph c)
    {
        string opts = "no options asset";
        var so = c._options?.TryCast<ControllerElementGlyphSelectorOptionsSO>();
        var x = so?._options;
        if (x != null)
            opts = $"options '{so.name}': last active {x._useLastActiveController}, first results {x._useFirstControllerResults}, default controllers {x._useDefaultControllers}"
                + ", type order " + (x._controllerTypeOrder == null ? "none" : string.Join("/", x._controllerTypeOrder));
        o.AppendLine($"    glyph {H.Path(c.transform)} shown {c.gameObject.activeInHierarchy}: playerId {c._playerId}, actions '{c._actionName}' '{c._actionName2}', {opts}");
    }

    static string Show(string s) => s == null ? "null" : "\"" + (s.Length > 300 ? s.Substring(0, 300) + "..." : s).Replace("\n", "\\n") + "\"";
}
