// Checks the mod's guards that keep a joined player's outfit when player 1's changes (Gear.BeforeApply,
// Gear.KeepPieceOutfit, Cloth.KeepOutfit): runs the game's three outfit methods on player K+1's rider with player 1's
// outfit, as the game's outfit change event does, and reports which outfit each part holds afterwards. Player K+1 must
// wear another outfit than player 1 first (outfits4). Log lines to expect, each once: "player 2 keeps their own outfit
// when the game changes player 1's", "player 2's ski skin and gear colours stay theirs ...", "player 2's jacket and
// trousers stay theirs ...".
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime;
using UnityEngine;

public static class Script
{
    const int K = 1;
    const BindingFlags S = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags I = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    public static void Run(StringBuilder o)
    {
        var asm = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "JibbersSplitscreen");
        var gear = asm.GetType("JibbersSplitscreen.Gear");
        var cloth = asm.GetType("JibbersSplitscreen.Cloth");
        var session = asm.GetType("JibbersSplitscreen.Session");
        string Name(object x) => x == null ? "null" : (string)gear.GetMethod("NameOf", S).Invoke(null, new[] { x });
        bool Same(object a, object b) => (bool)gear.GetMethod("Same", S).Invoke(null, new[] { a, b });
        var outfitType = (Type)gear.GetField("OutfitType", S).GetValue(null);
        var p1 = gear.GetMethod("CurrentOutfit", S).Invoke(null, null);
        var mine = ((object[])gear.GetField("Wearing", S).GetValue(null))[K];
        o.AppendLine($"outfit type {outfitType?.Name}; player 1 wears {Name(p1)}, player {K + 1} wears {Name(mine)}");
        if (p1 == null || mine == null || Same(p1, mine)) { o.AppendLine($"player {K + 1} must wear another outfit than player 1 first (outfits4)"); return; }
        string Whose(object x) => x == null ? "none" : Same(x, mine) ? $"player {K + 1}'s own ({Name(x)})" : Same(x, p1) ? $"PLAYER 1'S ({Name(x)})" : Name(x);
        // What an object holds in its fields of the outfit type.
        string Held(object obj) => string.Join(", ", obj.GetType().GetProperties(I).Where(p => p.PropertyType == outfitType && p.GetMethod != null)
            .Select(p => { try { return p.Name + "=" + Whose(p.GetValue(obj)); } catch (Exception e) { return p.Name + "=" + e.GetType().Name; } }));

        var rider = session.GetMethod("Get", S).Invoke(null, new object[] { K });
        var root = (Transform)rider.GetType().GetField("Root", I).GetValue(rider);

        var gs = root.GetComponent(Il2CppType.Of<GearSpawner>()).Cast<GearSpawner>();
        try { typeof(GearSpawner).GetMethod("Apply").Invoke(gs, new[] { p1, (object)false }); o.AppendLine("gear: Apply(player 1's) ran; spawner holds " + Held(gs)); }
        catch (Exception e) { o.AppendLine("gear: Apply threw " + (e.InnerException ?? e).Message); }

        var pieceApply = (MethodInfo)gear.GetField("pieceApply", S).GetValue(null);
        var piece = root.GetComponentsInChildren(Il2CppType.Of<CustomizablePiece>(), true).FirstOrDefault()?.Cast<CustomizablePiece>();
        if (pieceApply == null || piece == null) o.AppendLine("pieces: no piece method or no piece");
        else
        {
            try { pieceApply.Invoke(piece, new[] { p1 }); o.AppendLine($"pieces: {pieceApply.Name}(player 1's) ran on {piece.name}; it holds " + Held(piece)); }
            catch (Exception e) { o.AppendLine("pieces: threw " + (e.InnerException ?? e).Message); }
        }

        var cm = ((ClothManager[])cloth.GetField("cloths", S).GetValue(null))[K];
        var dress = (MethodInfo)cloth.GetField("dressMethod", S).GetValue(null);
        var outfitField = (PropertyInfo)cloth.GetField("outfitField", S).GetValue(null);
        if (cm == null || dress == null || outfitField == null) o.AppendLine("cloth: no copy or no outfit method");
        else
        {
            o.AppendLine("cloth before: " + Whose(outfitField.GetValue(cm)));
            try { dress.Invoke(cm, new[] { p1, (object)false }); o.AppendLine($"cloth: {dress.Name}(player 1's) ran; it wears " + Whose(outfitField.GetValue(cm))); }
            catch (Exception e) { o.AppendLine("cloth: threw " + (e.InnerException ?? e).Message); }
        }
    }
}
