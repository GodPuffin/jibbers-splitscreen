// Joined players' soft clothes. The jacket, trousers and other cloth garments aren't part of the rider: one scene-wide
// cloth simulation (ClothManager, at Systems/Cloth) builds them on the GPU around the local rider, draws them with
// its own MeshRenderer, and hides the skin they cover (ix.Hide). It serves one rider. Each joined player gets a copy
// of it, bound to their rider through its bodyContainer, and then an outfit (player 1's until they pick their own).
//
// A copy is made under an inactive holder so it doesn't wake up before it's set up, and it runs as its rider (its
// Start, Update, OnDestroy and event handlers), so another player's respawn doesn't reset its clothes and the static
// "the cloth simulation" slot holds the copy only while its rider's code runs.
using System;
using System.Collections.Generic;
using System.Reflection;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace JibbersSplitscreen
{
    internal static class Cloth
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        const int Max = RiderStatics.Max;

        static ClothManager cloth0;
        static readonly ClothManager[] cloths = new ClothManager[Max];
        static readonly RagdollController[] riders = new RagdollController[Max];
        static readonly object[] pending = new object[Max];
        static readonly int[] waited = new int[Max];

        // ClothManager's rider and outfit fields, its static slots, and the method that puts an outfit on (doh(hv,
        // bool) in build 27195833). Found by type where the type pins them down.
        static PropertyInfo riderField, outfitField;
        static List<PropertyInfo> singletonFields;
        static MethodInfo dressMethod;
        static bool resolved;

        static bool Resolve()
        {
            if (resolved) return riderField != null && outfitField != null && dressMethod != null;
            resolved = true;
            var outfitType = typeof(GearSpawner).GetMethod("Apply")?.GetParameters()[0].ParameterType;
            riderField = Single(typeof(ClothManager).GetProperties(Instance), p => p.PropertyType == typeof(RagdollController) && Refs.HasNativeField(p));
            outfitField = outfitType == null ? null : Single(typeof(ClothManager).GetProperties(Instance), p => p.PropertyType == outfitType && Refs.HasNativeField(p));
            singletonFields = new List<PropertyInfo>();
            foreach (var p in typeof(ClothManager).GetProperties(Static))
                if (p.PropertyType == typeof(ClothManager) && Refs.HasNativeField(p) && Refs.IsWritableStatic(p)) singletonFields.Add(p);
            if (outfitType != null)
            {
                bool Dresses(MethodInfo m)
                {
                    var ps = m.GetParameters();
                    return m.ReturnType == typeof(void) && ps.Length == 2 && ps[0].ParameterType == outfitType && ps[1].ParameterType == typeof(bool);
                }
                var named = typeof(ClothManager).GetMethod("doh", Instance);
                dressMethod = named != null && Dresses(named) ? named : Single(typeof(ClothManager).GetMethods(Instance), Dresses);
            }
            if (riderField == null || outfitField == null || dressMethod == null)
                Plugin.L.LogWarning($"can't find ClothManager's rider field, outfit field or outfit method on this game build ({riderField?.Name ?? "?"}, {outfitField?.Name ?? "?"}, {dressMethod?.Name ?? "?"}); joined players get no jacket or trousers");
            return riderField != null && outfitField != null && dressMethod != null;
        }

        static T Single<T>(IEnumerable<T> items, Func<T, bool> match) where T : class
        {
            T found = null;
            foreach (var x in items)
            {
                if (!match(x)) continue;
                if (found != null) return null;
                found = x;
            }
            return found;
        }

        static RagdollController RiderOf(ClothManager c)
        {
            try { return riderField.GetValue(c) as RagdollController; } catch { return null; }
        }

        static bool Is(UnityEngine.Object a, UnityEngine.Object b) => a != null && b != null && a.Pointer == b.Pointer;

        // After rider k is in the simulation and has an outfit on its GearSpawner.
        internal static void Join(int k, RagdollController rider0, RagdollController riderK, RiderStatics statics, object outfit)
        {
            Leave(k);
            if (!Resolve()) return;
            if (cloth0 == null || !Session.Alive(cloth0) || !Is(RiderOf(cloth0), rider0))
            {
                cloth0 = null;
                foreach (var o in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<ClothManager>(), true))
                {
                    var c = o.Cast<ClothManager>();
                    if (Is(RiderOf(c), rider0)) { cloth0 = c; break; }
                }
            }
            if (cloth0 == null) { Plugin.L.LogWarning($"no cloth simulation follows player 1; player {k + 1} gets no jacket or trousers"); return; }

            riders[k] = riderK;
            pending[k] = outfit;
            var holder = new GameObject($"ClothHolder(P{k + 1})");
            holder.SetActive(false);
            try
            {
                var go = UnityEngine.Object.Instantiate(cloth0.gameObject, holder.transform);
                go.name = cloth0.gameObject.name + $"(P{k + 1})";
                var clothK = cloths[k] = go.GetComponent(Il2CppType.Of<ClothManager>()).Cast<ClothManager>();
                // Its setup takes the first rider under bodyContainer ("Bodies", which holds every rider).
                clothK.bodyContainer = riderK.transform;
                GuardCache();
                statics.AddExtra(k, go.transform);
                foreach (var p in singletonFields) statics.SetSlot(p, k, clothK);
                InputRouter.AddPart(cloth0, 0);
                InputRouter.AddPart(clothK, k);
                // Awake runs now; Start (as rider k) before the next frame's updates.
                go.transform.SetParent(cloth0.transform.parent, false);
                waited[k] = 0;
                Plugin.L.LogInfo($"made player {k + 1} a cloth simulation of their own ({(go.transform.parent == null ? "" : go.transform.parent.name + "/")}{go.name})");
            }
            catch (Exception e)
            {
                Plugin.L.LogWarning($"couldn't make player {k + 1} a cloth simulation: " + e.Message);
                if (cloths[k] != null && Session.Alive(cloths[k])) UnityEngine.Object.DestroyImmediate(cloths[k].gameObject);
                cloths[k] = null;
            }
            finally { UnityEngine.Object.Destroy(holder); }
        }

        // Player 1's current outfit as the cloth simulation knows it.
        internal static object PlayerOneOutfit()
        {
            if (!Resolve() || cloth0 == null || !Session.Alive(cloth0)) return null;
            try { return outfitField.GetValue(cloth0); } catch { return null; }
        }

        // Puts an outfit on rider k's cloth simulation, now if it has set itself up, or as soon as it has.
        internal static void Dress(int k, object outfit)
        {
            if (outfit == null) return;
            pending[k] = outfit;
            Frame();
        }

        // Each frame: once a joined rider's copy has set itself up around its rider, put the waiting outfit on it.
        internal static void Frame()
        {
            for (int k = 1; k < Max; k++)
            {
                var clothK = cloths[k];
                if (clothK == null || pending[k] == null) continue;
                if (!Session.Alive(clothK)) { Plugin.L.LogWarning($"player {k + 1}'s cloth simulation is gone"); cloths[k] = null; continue; }
                var bound = RiderOf(clothK);
                if (bound == null)
                {
                    if (++waited[k] == 300) Plugin.L.LogWarning($"player {k + 1}'s cloth simulation hasn't set itself up after 300 frames");
                    continue;
                }
                var outfit = pending[k];
                pending[k] = null;
                if (!Is(bound, riders[k])) { Plugin.L.LogWarning($"player {k + 1}'s cloth simulation took {bound.name} instead of player {k + 1}; leaving it undressed"); continue; }
                int rider = k;
                GuardOutfit();
                dressing = true;
                try
                {
                    // The outfit it wore may be the same cache entry as another player's: changing it must not free that.
                    Protected(clothK, () => InputRouter.RunAs(rider, () => dressMethod.Invoke(clothK, new[] { outfit, (object)false })));
                    wearing[k] = outfit;
                    Plugin.L.LogInfo($"dressed player {k + 1}'s cloth garments (jacket, trousers)");
                }
                catch (Exception e) { Plugin.L.LogWarning($"couldn't dress player {k + 1}'s cloth simulation: " + (e.InnerException ?? e).Message); }
                finally { dressing = false; }
                CheckOthers(k);
            }
        }

        // The game's outfit change (OutfitChangeEvent) reaches every cloth simulation, as its handler can't be wrapped
        // per rider (Refs.HasUnpatchableParameter). A joined player's copy keeps its outfit: a prefix on the outfit
        // method skips the change if the copy already wears that player's outfit, and otherwise puts theirs on.
        static readonly object[] wearing = new object[Max];
        static bool dressing, outfitGuarded, outfitKeptLogged;

        static void GuardOutfit()
        {
            if (outfitGuarded || dressMethod == null) return;
            outfitGuarded = true;
            if (Refs.HasUnpatchableParameter(dressMethod, out var why)) { Plugin.L.LogWarning($"can't guard ClothManager.{dressMethod.Name} ({why}); player 1 changing outfit changes everyone's jacket and trousers"); return; }
            if (!InputRouter.ClaimCode(dressMethod)) { Plugin.L.LogWarning($"ClothManager.{dressMethod.Name} shares code with a patched method; player 1 changing outfit changes everyone's jacket and trousers"); return; }
            try { Plugin.Patcher.Patch(dressMethod, prefix: new HarmonyLib.HarmonyMethod(typeof(Cloth), nameof(KeepOutfit))); }
            catch (Exception e) { Plugin.L.LogWarning($"couldn't guard ClothManager.{dressMethod.Name}: {e.Message}"); }
        }

        // The outfit is typed by its base class: its own type is obfuscated, so a game update renames it (tools\Names.cs).
        public static bool KeepOutfit(ClothManager __instance, ref Il2CppSystem.Object __0)
        {
            try
            {
                if (dressing || __instance == null) return true;
                int k = -1;
                for (int i = 1; i < Max; i++) if (cloths[i] != null && cloths[i].Pointer == __instance.Pointer) k = i;
                if (k < 1 || !(wearing[k] is Il2CppSystem.Object mine) || !Gear.IsOutfit(mine) || Gear.Same(__0, mine)) return true;
                if (!outfitKeptLogged) { outfitKeptLogged = true; Plugin.L.LogInfo($"player {k + 1}'s jacket and trousers stay theirs when the game changes player 1's outfit (logged once)"); }
                object now = null;
                try { now = outfitField.GetValue(__instance); } catch { }
                if (Gear.Same(now, mine)) return false;
                __0 = mine;
                return true;
            }
            catch (Exception e) { Plugin.L.LogError("cloth outfit guard: " + e); return true; }
        }

        // Runs `action` (removing or re-dressing one rider's copy) so that what that copy shares with the others'
        // survives it: it lets go of a garment mesh another simulation also draws, and the cache's clean-up is skipped.
        static void Protected(ClothManager c, Action action)
        {
            var mesh = MeshOf(c);
            if (mesh != null && SharedWithOthers(c, mesh))
            {
                c.GetComponent(Il2CppType.Of<MeshFilter>()).Cast<MeshFilter>().sharedMesh = null;
                Plugin.L.LogInfo("a cloth simulation let go of a garment mesh another player's also draws");
            }
            removing = true; keptLogged = false;
            try { action(); }
            finally { removing = false; }
        }

        static bool SharedWithOthers(ClothManager c, Mesh mesh)
        {
            if (cloth0 != null && !Is(cloth0, c) && Is(MeshOf(cloth0), mesh)) return true;
            for (int k = 1; k < Max; k++) if (cloths[k] != null && !Is(cloths[k], c) && Is(MeshOf(cloths[k]), mesh)) return true;
            return false;
        }

        static void CheckOthers(int changed)
        {
            if (cloth0 != null && Session.Alive(cloth0) && !Session.Alive(MeshOf(cloth0)))
                Plugin.L.LogWarning($"player 1's cloth simulation lost its garment mesh when player {changed + 1}'s changed; player 1's jacket and trousers are gone until the map is reloaded");
        }

        // The garments' meshes and GPU buffers live in a static cache keyed by outfit (gj in build 27195833), shared by
        // every cloth simulation wearing that outfit, so players in the same outfit use the same entry. A simulation
        // that goes empties the whole cache (gj.dyj from OnDestroy) and drops its outfit's entry (gj.dyi): fine for
        // the game, whose one simulation only goes with the map, but player 2 leaving took player 1's jacket and
        // trousers with it. While a joined player's simulation is removed or re-dressed, the cache's static clean-up
        // methods (the static void ones, taking nothing or a key) do nothing; its own GPU buffers are still released.
        static bool removing, guarded, keptLogged;

        static void GuardCache()
        {
            if (guarded) return;
            guarded = true;
            Type cache = null;
            foreach (var p in typeof(ClothManager).GetProperties(Instance))
            {
                var t = p.PropertyType;
                if (!Refs.IsGameType(t) || !Refs.HasNativeField(p)) continue;
                var byKey = typeof(Il2CppSystem.Collections.Generic.Dictionary<,>).MakeGenericType(typeof(string), t);
                foreach (var s in t.GetProperties(Static)) if (s.PropertyType == byKey) cache = t;
                if (cache != null) break;
            }
            if (cache == null) { Plugin.L.LogWarning("can't find the garment cache on this game build; a player leaving may take player 1's jacket and trousers with it"); return; }
            var code = new HashSet<IntPtr>();
            int n = 0;
            foreach (var m in cache.GetMethods(Static))
            {
                var ps = m.GetParameters();
                if (m.ReturnType != typeof(void) || m.IsGenericMethodDefinition) continue;
                if (!(ps.Length == 0 || (ps.Length == 1 && ps[0].ParameterType == typeof(string)))) continue;
                var native = InputRouter.NativeCode(m);
                if (native != IntPtr.Zero && !code.Add(native)) continue;
                try { Plugin.Patcher.Patch(m, prefix: new HarmonyLib.HarmonyMethod(typeof(Cloth), nameof(KeepCache))); n++; }
                catch (Exception e) { Plugin.L.LogWarning($"couldn't guard {cache.Name}.{m.Name}: {e.Message}"); }
            }
            Plugin.L.LogInfo($"guarding the garment cache ({cache.Name}, {n} clean-up methods) while a joined player's cloth simulation is removed or re-dressed");
        }

        public static bool KeepCache(MethodBase __originalMethod)
        {
            if (!removing) return true;
            if (!keptLogged) { keptLogged = true; Plugin.L.LogInfo($"kept the shared garment cache that a joined player's cloth simulation would have emptied ({__originalMethod.DeclaringType.Name}.{__originalMethod.Name})"); }
            return false;
        }

        static Mesh MeshOf(ClothManager c)
        {
            if (c == null || !Session.Alive(c)) return null;
            var filter = c.GetComponent(Il2CppType.Of<MeshFilter>())?.Cast<MeshFilter>();
            return filter == null ? null : filter.sharedMesh;
        }

        // When rider k leaves (call while input routing is still on, so the copy's OnDestroy runs as rider k).
        internal static void Leave(int k)
        {
            var clothK = cloths[k];
            if (clothK != null && Session.Alive(clothK))
            {
                try { Protected(clothK, () => UnityEngine.Object.DestroyImmediate(clothK.gameObject)); }
                catch (Exception e) { Plugin.L.LogWarning($"couldn't remove player {k + 1}'s cloth simulation: " + e.Message); }
                CheckOthers(k);
            }
            cloths[k] = null; riders[k] = null; pending[k] = null; wearing[k] = null;
        }

        // At the end of the session.
        internal static void End()
        {
            for (int k = 1; k < Max; k++) Leave(k);
            cloth0 = null;
        }
    }
}
