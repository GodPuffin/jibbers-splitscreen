// Joined players' outfits: the game's own GearSpawner.Apply(outfit, notify) and each gear piece's outfit method (ski
// skin, colours) for the rider's gear (skis, boots, helmet, ...), and Cloth for the soft garments. A joined player
// starts in player 1's outfit and can pick any saved outfit from their menu (Menus). The outfit type is obfuscated (hv in build 27195833); it's Apply's parameter type.
// The patches take the outfit as Il2CppSystem.Object and check it against OutfitType, found at run time, so that a game
// update renaming hv can't break them (tools\Names.cs).
using System;
using System.Collections.Generic;
using System.Reflection;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace JibbersSplitscreen
{
    internal static class Gear
    {
        static readonly MethodInfo apply = typeof(GearSpawner).GetMethod("Apply");
        // The outfit type (hv in build 27195833): Apply's first parameter's.
        internal static readonly Type OutfitType = apply?.GetParameters()[0].ParameterType;
        static object lastOutfit;
        static bool applying;
        // The outfit each joined player wears.
        internal static readonly object[] Wearing = new object[RiderStatics.Max];

        // Postfix of every GearSpawner.Apply: remember player 1's outfit (the game dresses player 1 when it spawns them
        // and when they change outfit). Joined riders' outfits are their own.
        internal static void OnApply(GearSpawner spawner, object outfit)
        {
            if (applying || outfit == null || RiderOf(spawner) >= 1) return;
            lastOutfit = outfit;
        }

        // Prefix of every GearSpawner.Apply. The game's outfit change (OutfitChangeEvent) reaches every rider's
        // GearSpawner, as its handler can't be wrapped per rider (Refs.HasUnpatchableParameter): a joined rider's
        // gear goes on again in that player's own outfit, not player 1's.
        internal static void BeforeApply(GearSpawner spawner, ref Il2CppSystem.Object outfit)
        {
            if (applying || !Session.IsActive) return;
            int k = RiderOf(spawner);
            if (k < 1 || !Session.Has(k)) return;
            var mine = Wearing[k] as Il2CppSystem.Object;
            if (!IsOutfit(mine) || Same(outfit, mine)) return;
            if (!kept[k]) { kept[k] = true; Plugin.L.LogInfo($"player {k + 1} keeps their own outfit when the game changes player 1's (logged once)"); }
            outfit = mine;
        }

        static readonly bool[] kept = new bool[RiderStatics.Max];

        // An outfit as the game's own code handles them (an instance of the outfit type's wrapper class).
        internal static bool IsOutfit(object o) => o != null && OutfitType != null && OutfitType.IsInstanceOfType(o);

        // The joined rider a GearSpawner (or a gear piece, or any other part of a rider) belongs to, or -1.
        internal static int RiderOf(Component part)
        {
            if (part == null) return -1;
            for (int k = 1; k < Session.Max; k++)
            {
                var r = Session.Get(k);
                if (r != null && Session.Alive(r.Root) && part.transform.IsChildOf(r.Root)) return k;
            }
            return -1;
        }

        // Each gear piece's own look (the skis' top sheet skin, the colours of boots, gloves, bindings and poles):
        // CustomizablePiece.dyu(hv) in build 27195833, its one method that takes an outfit. GearSpawner.Apply(outfit,
        // false) puts the gear on but leaves the pieces to the game's outfit change event, which a joined rider never
        // got for its own outfit, so its skis had no skin. ApplyTo dresses the pieces too; and as that event reaches
        // every rider's pieces (its handler can't be wrapped per rider), a prefix keeps a joined rider's pieces in that
        // player's outfit.
        static readonly MethodInfo pieceApply = FindPieceApply();
        static bool piecesGuarded, piecesKeptLogged, piecesMissingLogged;

        static MethodInfo FindPieceApply()
        {
            var outfitType = apply?.GetParameters()[0].ParameterType;
            if (outfitType == null) return null;
            MethodInfo found = null;
            foreach (var m in typeof(CustomizablePiece).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                var ps = m.GetParameters();
                if (m.ReturnType != typeof(void) || ps.Length != 1 || ps[0].ParameterType != outfitType) continue;
                if (found != null) return null;
                found = m;
            }
            return found;
        }

        static void GuardPieces()
        {
            if (piecesGuarded || pieceApply == null) return;
            piecesGuarded = true;
            if (!InputRouter.ClaimCode(pieceApply)) { Plugin.L.LogWarning($"CustomizablePiece.{pieceApply.Name} shares code with a patched method; player 1 changing outfit changes everyone's ski skin"); return; }
            try { Plugin.Patcher.Patch(pieceApply, prefix: new HarmonyLib.HarmonyMethod(typeof(Gear), nameof(KeepPieceOutfit))); }
            catch (Exception e) { Plugin.L.LogWarning($"couldn't guard CustomizablePiece.{pieceApply.Name}: {e.Message}"); }
        }

        public static void KeepPieceOutfit(CustomizablePiece __instance, ref Il2CppSystem.Object __0)
        {
            try
            {
                if (applying || !Session.IsActive || __instance == null) return;
                int k = RiderOf(__instance);
                if (k < 1 || !Session.Has(k) || !(Wearing[k] is Il2CppSystem.Object mine) || !IsOutfit(mine) || Same(__0, mine)) return;
                if (!piecesKeptLogged) { piecesKeptLogged = true; Plugin.L.LogInfo($"player {k + 1}'s ski skin and gear colours stay theirs when the game changes player 1's outfit (logged once)"); }
                __0 = mine;
            }
            catch (Exception e) { Plugin.L.LogError("gear piece guard: " + e); }
        }

        static void DressPieces(int k, Transform root, object outfit)
        {
            if (pieceApply == null)
            {
                if (!piecesMissingLogged) { piecesMissingLogged = true; Plugin.L.LogWarning("can't find CustomizablePiece's outfit method; joined players' skis have no skin"); }
                return;
            }
            int n = 0;
            foreach (var c in root.GetComponentsInChildren(Il2CppType.Of<CustomizablePiece>(), true))
            {
                try { pieceApply.Invoke(c.Cast<CustomizablePiece>(), new[] { outfit }); n++; }
                catch (Exception e) { Plugin.L.LogWarning($"couldn't dress player {k + 1}'s {c.name}: " + (e.InnerException ?? e).Message); }
            }
            Plugin.L.LogDebug($"dressed {n} gear pieces of player {k + 1}");
        }

        // A rider left or the session ended.
        internal static void Forget(int k)
        {
            if (k >= 1 && k < Wearing.Length) { Wearing[k] = null; kept[k] = false; }
        }

        internal static object CurrentOutfit() => lastOutfit ?? FindCurrentOutfit();

        // A new rider: player 1's body (hair, face, skin) and the given outfit's gear.
        internal static void Dress(Transform root0, Transform rootK, object outfit, int k)
        {
            GiveBody(root0, rootK, k);
            GuardPieces();
            Wearing[k] = outfit;
            if (outfit == null) { Plugin.L.LogWarning($"couldn't find player 1's outfit; player {k + 1} keeps the default gear"); return; }
            ApplyTo(k, rootK, outfit, "joined");
        }

        // Player k picked an outfit: its gear now, its cloth garments as soon as their simulation is ready.
        internal static void Wear(int k, object outfit)
        {
            var r = Session.Get(k);
            if (k < 1 || r == null || outfit == null || !Session.Alive(r.Root)) return;
            Wearing[k] = outfit;
            ApplyTo(k, r.Root, outfit, "picked " + NameOf(outfit));
            Cloth.Dress(k, outfit);
        }

        // The saved outfits, in the game's order, with their names. Read from the game's outfit list (pp.blmc in build
        // 27195833), else from its outfit dictionary.
        internal static List<(object outfit, string name)> SavedOutfits()
        {
            var list = new List<(object, string)>();
            try
            {
                var arr = pp.blmc;
                if (arr != null) foreach (var o in arr) if (o != null) list.Add((o, NameOf(o)));
            }
            catch (Exception e) { Plugin.L.LogDebug("outfit list: " + e.Message); }
            if (list.Count == 0)
            {
                try
                {
                    var d = pp.bauj;
                    if (d != null) foreach (var kv in d) if (kv.Value != null) list.Add((kv.Value, NameOf(kv.Value)));
                }
                catch (Exception e) { Plugin.L.LogDebug("outfit dictionary: " + e.Message); }
            }
            // Saved outfits can share a name; number the repeats so they can be told apart.
            var seen = new Dictionary<string, int>();
            for (int i = 0; i < list.Count; i++)
            {
                var (o, n) = list[i];
                seen[n] = seen.TryGetValue(n, out int c) ? c + 1 : 1;
                if (seen[n] > 1) list[i] = (o, $"{n} ({seen[n]})");
            }
            return list;
        }

        internal static string NameOf(object outfit)
        {
            try
            {
                var o = outfit as hv;
                if (o != null && !string.IsNullOrEmpty(o.xhw)) return o.xhw;
            }
            catch { }
            return "Outfit";
        }

        internal static bool Same(object a, object b) =>
            a is Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase x && b is Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase y && x.Pointer == y.Pointer;

        // The game gives the local rider its body data (character creator: hair, face, skin, body shape) when it spawns
        // it; a joined rider's copy of the prefab has none and showed the bare default body. BaseRagdollController.evw(ee,
        // bool) in build 27195833 takes a copy of player 1's. (The jacket and trousers are cloth, which Cloth adds. The
        // player can pick another saved character from their menu: Characters.) Looked up on first use, not in the
        // class's setup: it names the obfuscated character type, and Gear's patches must still work when an update
        // renames that.
        static MethodInfo setBody;
        static bool setBodyLooked;

        static MethodInfo FindSetBody()
        {
            var m = typeof(BaseRagdollController).GetMethod("evw", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(ee), typeof(bool) }, null);
            return m != null && m.ReturnType == typeof(void) ? m : null;
        }

        static void GiveBody(Transform root0, Transform rootK, int k)
        {
            var r0 = root0.GetComponent(Il2CppType.Of<BaseRagdollController>())?.Cast<BaseRagdollController>();
            var rk = rootK.GetComponent(Il2CppType.Of<BaseRagdollController>())?.Cast<BaseRagdollController>();
            if (r0 == null || rk == null || r0.xyi == null || rk.xyi != null) return;
            if (!setBodyLooked) { setBodyLooked = true; setBody = FindSetBody(); }
            if (setBody == null) { Plugin.L.LogWarning($"couldn't find the game's body setter; player {k + 1} keeps the default body"); return; }
            try { setBody.Invoke(rk, new object[] { r0.xyi, false }); Plugin.L.LogInfo($"gave player {k + 1} player 1's body (hair, face, skin)"); }
            catch (Exception e) { Plugin.L.LogWarning($"couldn't give player {k + 1} a body: " + (e.InnerException ?? e).Message); }
        }

        // As rider k, so whatever Apply raises or registers is that rider's.
        static void ApplyTo(int k, Transform root, object outfit, string why)
        {
            var gs = root.GetComponent(Il2CppType.Of<GearSpawner>());
            if (gs == null) { Plugin.L.LogWarning($"player {k + 1}'s rider has no GearSpawner"); return; }
            applying = true;
            try
            {
                InputRouter.RunAs(k, () =>
                {
                    apply.Invoke(gs.Cast<GearSpawner>(), new[] { outfit, (object)false });
                    DressPieces(k, root, outfit);
                });
                Plugin.L.LogInfo($"dressed player {k + 1} ({why})");
            }
            catch (Exception e) { Plugin.L.LogWarning($"couldn't dress player {k + 1}: " + (e.InnerException ?? e).Message); }
            finally { applying = false; }
        }

        // Fallback when no Apply was seen since the plugin loaded: a static field of the outfit type on the outfit
        // editor holds the player's current outfit.
        static object FindCurrentOutfit()
        {
            var outfitType = apply?.GetParameters()[0].ParameterType;
            if (outfitType == null) return null;
            foreach (var holder in new[] { "ClothEditMenu", "SkinEditMenu" })
            {
                var t = Refs.GameAssembly.GetType(holder);
                if (t == null) continue;
                foreach (var p in t.GetProperties(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (p.PropertyType != outfitType || p.GetMethod == null) continue;
                    try { var v = p.GetValue(null); if (v != null) { Plugin.L.LogInfo($"outfit from {holder}.{p.Name}"); return v; } } catch { }
                }
            }
            return null;
        }
    }
}
