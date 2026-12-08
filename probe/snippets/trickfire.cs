// Trick announcer test. Mode "show": turns the game's TrickTracker on (as its "trick-tracker" setting would; the mod's
// per-player copies follow it). Mode "fire": hands every TrickTracker a trick event as player 2's code would (the mod's
// InputRouter.RunAs(1)), then one as player 1's, and reports which trackers took each. Mode "hide": off again.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    const string Mode = "hide";

    static string PathOf(Transform p) { string path = p.name; while (p.parent != null) { p = p.parent; path = p.name + "/" + path; } return path; }

    static TrickPerformedEvent Event(string name, int seq)
    {
        var trick = new ke();
        trick.yzj = name;
        try { trick.yzi = (dynamic)Activator.CreateInstance(typeof(ke).GetProperty("yzi").PropertyType); } catch { }
        var e = new TrickPerformedEvent();
        e.name = name;
        e.details = "";
        e.trick = trick;
        e.sequenceId = seq;
        e.isUpdate = false;
        return e;
    }

    static string Entries(buf b)
    {
        var content = b.transform.childCount > 0 ? b.transform.GetChild(0) : null;
        if (content == null) return "?";
        var names = new System.Collections.Generic.List<string>();
        for (int i = 0; i < content.childCount; i++)
        {
            var c = content.GetChild(i);
            if (!c.gameObject.activeSelf) continue;
            var t = c.GetComponentInChildren<TMPro.TMP_Text>(true);
            names.Add(t != null ? t.text : c.name);
        }
        return names.Count + (names.Count > 0 ? " (" + string.Join(", ", names) + ")" : "");
    }

    public static void Run(StringBuilder o)
    {
        var trackers = UnityEngine.Object.FindObjectsOfType<buf>(true);
        var game = trackers.FirstOrDefault(b => PathOf(b.transform).StartsWith("UI/"));
        if (Mode == "show" || Mode == "hide")
        {
            if (game != null) game.gameObject.SetActive(Mode == "show");
            o.AppendLine($"game's tracker {(Mode == "show" ? "on" : "off")}");
            return;
        }
        var mod = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "JibbersSplitscreen");
        var runAs = mod.GetType("JibbersSplitscreen.InputRouter").GetMethod("RunAs", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        foreach (var (rider, name, seq) in new[] { (1, "P2 Test 360", 9001), (0, "P1 Test 180", 9002) })
        {
            var e = Event(name, seq);
            foreach (var b in trackers)
            {
                var path = PathOf(b.transform);
                try { runAs.Invoke(null, new object[] { rider, (Action)(() => b.qth(e)) }); }
                catch (Exception ex) { o.AppendLine($"{path}: {(ex.InnerException ?? ex).Message}"); }
            }
        }
        foreach (var b in trackers) o.AppendLine($"{PathOf(b.transform)} active {b.gameObject.activeInHierarchy}: {Entries(b)}");
    }
}
