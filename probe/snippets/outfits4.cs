// Dresses each joined player in a different saved outfit from player 1's (through the mod's Gear.Wear, as their menu
// does), for screenshots: the outfits named in Prefer if saved, else the saved outfits not worn by player 1, in order,
// one per joined player. Lists what each wears.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;

public static class Script
{
    static readonly string[] Prefer = { "Outfit 3", "Outfit 2", "Default" };

    public static void Run(StringBuilder o)
    {
        var asm = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "JibbersSplitscreen");
        var gear = asm.GetType("JibbersSplitscreen.Gear");
        var session = asm.GetType("JibbersSplitscreen.Session");
        const BindingFlags S = BindingFlags.Static | BindingFlags.NonPublic;
        var saved = (List<(object outfit, string name)>)gear.GetMethod("SavedOutfits", S).Invoke(null, null);
        var wearing = (object[])gear.GetField("Wearing", S).GetValue(null);
        var same = gear.GetMethod("Same", S);
        var wear = gear.GetMethod("Wear", S);
        var has = session.GetMethod("Has", S);
        var free = saved.Where(s => !(bool)same.Invoke(null, new[] { s.outfit, wearing[0] })).ToList();
        // Named picks first, if saved: outfits that look unlike each other.
        var named = Prefer.Select(n => saved.FirstOrDefault(s => s.name == n)).Where(s => s.outfit != null).ToList();
        if (named.Count > 0) free = named;
        o.AppendLine("saved: " + string.Join(", ", saved.Select(s => s.name)) + "; player 1 wears " + (saved.FirstOrDefault(s => (bool)same.Invoke(null, new[] { s.outfit, wearing[0] })).name ?? "?"));
        int next = 0;
        for (int k = 1; k < 4; k++)
        {
            if (!(bool)has.Invoke(null, new object[] { k }) || free.Count == 0) continue;
            var pick = free[next++ % free.Count];
            // Never put a player back into the outfit they wear: the mod's menu doesn't, and the cloth simulation then
            // lets go of a garment mesh it shares with another player without building it again (no jacket, no torso).
            if ((bool)same.Invoke(null, new[] { pick.outfit, wearing[k] })) { o.AppendLine($"player {k + 1} already wears {pick.name}"); continue; }
            wear.Invoke(null, new object[] { k, pick.outfit });
            o.AppendLine($"player {k + 1} -> {pick.name}");
        }
    }
}
