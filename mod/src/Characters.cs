// Joined players' characters: the character creator's saved riders (face, hair, skin tone, models such as hats). A
// joined player starts as player 1's character (Gear gives them a copy of it) and can pick any saved character from
// their menu (Menus). The character type is obfuscated (ee in build 27195833); the saved ones are in pp.blme, else in
// pp.baun.
//
// Picking one runs the game's own character change on that player's rider: the coroutine that the game's
// CharacterChangeEvent handler starts (BaseRagdollController.ewc(ee), found by signature), which a few frames later
// puts the character's look on (evw, then ewa). Like the game's change during a level, it changes the look only, not
// the body shape or the ski and pole sizes (evy, which the game runs when it spawns a rider).
//
// The game's character change reaches every rider's handler, as that event can't be wrapped per rider
// (Refs.HasUnpatchableParameter), so a prefix on the look setter (evw) keeps a joined rider in that player's own
// character when player 1 changes theirs. That prefix takes the character as Il2CppSystem.Object and checks it against
// the look setter's parameter type, and the character's fields are read in helpers, so that a game update renaming ee
// can't break it (tools\Names.cs).
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace JibbersSplitscreen
{
    internal static class Characters
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        // The character each joined player plays as.
        static readonly object[] playing = new object[RiderStatics.Max];

        static MethodInfo change, setLook;
        // The character type (ee in build 27195833): the look setter's first parameter's.
        static Type characterType;
        static PropertyInfo running;
        static bool resolved, guarded, keptLogged;

        static bool Resolve()
        {
            if (resolved) return change != null || setLook != null;
            resolved = true;
            // The change coroutine: the one method that takes a character and returns an IEnumerator.
            change = Single(typeof(BaseRagdollController).GetMethods(Instance), m =>
            {
                var ps = m.GetParameters();
                return m.ReturnType.Name == "IEnumerator" && ps.Length == 1 && ps[0].ParameterType == typeof(ee);
            });
            // Where the game's handler keeps the change that is running, to stop it before starting another.
            running = Single(typeof(BaseRagdollController).GetProperties(Instance), p => p.PropertyType == typeof(Coroutine) && Refs.HasNativeField(p));
            // The look setter, which the coroutine calls: evw(ee, bool) in build 27195833. Its signature is shared with
            // the body shape setter, so it's found by name.
            var named = typeof(BaseRagdollController).GetMethod("evw", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(ee), typeof(bool) }, null);
            setLook = named != null && named.ReturnType == typeof(void) ? named : null;
            characterType = setLook?.GetParameters()[0].ParameterType;
            if (change == null) Plugin.L.LogWarning($"can't find the game's character change on this game build{(setLook != null ? "; joined players' characters are put on without it" : "; joined players keep player 1's character")}");
            if (setLook == null) Plugin.L.LogWarning("can't find the game's character look setter on this game build; player 1 changing character changes everyone's");
            return change != null || setLook != null;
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

        static BaseRagdollController ControllerOf(int k)
        {
            var r = Session.Get(k);
            if (r == null || !Session.Alive(r.Root)) return null;
            return r.Root.GetComponent(Il2CppType.Of<BaseRagdollController>())?.Cast<BaseRagdollController>();
        }

        // A new rider, after Gear gave it player 1's character: that is the one they keep until they pick another.
        internal static void Join(int k)
        {
            var rk = ControllerOf(k);
            playing[k] = rk?.xyi;
            if (Resolve()) Guard();
        }

        // A rider left or the session ended.
        internal static void Forget(int k)
        {
            if (k >= 1 && k < playing.Length) playing[k] = null;
        }

        // The character player k plays as (the one they picked last, even while the change is still on its way).
        internal static object Playing(int k)
        {
            if (k < 1 || k >= playing.Length) return null;
            return playing[k] ?? ControllerOf(k)?.xyi;
        }

        // Player k picked a character: the game's change, on their rider and as them.
        internal static void Become(int k, object character)
        {
            var c = character as ee;
            var rk = ControllerOf(k);
            if (k < 1 || c == null || rk == null) return;
            if (!Resolve()) { Plugin.L.LogWarning($"player {k + 1} can't change character on this game build"); return; }
            playing[k] = c;
            Guard();
            try
            {
                InputRouter.RunAs(k, () =>
                {
                    if (change != null)
                    {
                        // As the game's handler does: a change still running stops, and this one takes its place.
                        if (running != null && running.GetValue(rk) is Coroutine before) rk.StopCoroutine(before);
                        var co = rk.StartCoroutine((Il2CppSystem.Collections.IEnumerator)change.Invoke(rk, new object[] { c }));
                        running?.SetValue(rk, co);
                    }
                    else setLook.Invoke(rk, new object[] { c, true });
                });
                Plugin.L.LogInfo($"player {k + 1} picked {NameOf(c)} as their character");
            }
            catch (Exception e) { Plugin.L.LogWarning($"couldn't change player {k + 1}'s character: " + (e.InnerException ?? e).Message); }
        }

        static void Guard()
        {
            if (guarded || setLook == null) return;
            guarded = true;
            if (Refs.HasUnpatchableParameter(setLook, out var why)) { Plugin.L.LogWarning($"can't guard BaseRagdollController.{setLook.Name} ({why}); player 1 changing character changes everyone's"); return; }
            if (!InputRouter.ClaimCode(setLook)) { Plugin.L.LogWarning($"BaseRagdollController.{setLook.Name} shares code with a patched method; player 1 changing character changes everyone's"); return; }
            try { Plugin.Patcher.Patch(setLook, prefix: new HarmonyLib.HarmonyMethod(typeof(Characters), nameof(KeepCharacter))); }
            catch (Exception e) { Plugin.L.LogWarning($"couldn't guard BaseRagdollController.{setLook.Name}: {e.Message}"); }
        }

        // Prefix of the look setter: a joined rider's look stays that player's character.
        public static void KeepCharacter(BaseRagdollController __instance, ref Il2CppSystem.Object __0)
        {
            try
            {
                if (!Session.IsActive || __instance == null || __0 == null) return;
                int k = Gear.RiderOf(__instance);
                if (k < 1 || !Session.Has(k) || !(playing[k] is Il2CppSystem.Object mine)) return;
                if (characterType == null || !characterType.IsInstanceOfType(mine) || Same(__0, mine)) return;
                if (!keptLogged) { keptLogged = true; Plugin.L.LogInfo($"player {k + 1} keeps their own character when the game changes player 1's (logged once)"); }
                __0 = mine;
            }
            catch (Exception e) { Plugin.L.LogError("character guard: " + e); }
        }

        // The saved characters, in the game's order, with their names.
        internal static List<(object character, string name)> Saved()
        {
            var list = new List<(object, string)>();
            try
            {
                var arr = pp.blme;
                if (arr != null) foreach (var c in arr) if (c != null) list.Add((c, NameOf(c)));
            }
            catch (Exception e) { Plugin.L.LogDebug("character list: " + e.Message); }
            if (list.Count == 0)
            {
                try
                {
                    var d = pp.baun;
                    if (d != null) foreach (var kv in d) if (kv.Value != null) list.Add((kv.Value, NameOf(kv.Value)));
                }
                catch (Exception e) { Plugin.L.LogDebug("character dictionary: " + e.Message); }
            }
            // Saved characters can share a name; number the repeats so they can be told apart.
            var seen = new Dictionary<string, int>();
            for (int i = 0; i < list.Count; i++)
            {
                var (c, n) = list[i];
                seen[n] = seen.TryGetValue(n, out int count) ? count + 1 : 1;
                if (seen[n] > 1) list[i] = (c, $"{n} ({seen[n]})");
            }
            return list;
        }

        internal static string NameOf(object character)
        {
            try
            {
                var name = ReadName(character);
                if (!string.IsNullOrEmpty(name)) return name;
            }
            catch { }
            return "Character";
        }

        static string IdOf(object character)
        {
            try { return ReadId(character); } catch { return null; }
        }

        // The character's name and id fields (wia, whz in build 27195833). Each in its own method, so a game update that
        // renames them throws in the try of the caller, not in the look setter's prefix.
        [MethodImpl(MethodImplOptions.NoInlining)] static string ReadName(object character) => (character as ee)?.wia;
        [MethodImpl(MethodImplOptions.NoInlining)] static string ReadId(object character) => (character as ee)?.whz;

        // Riders hold copies of the saved characters, so characters are the same when their ids are.
        internal static bool Same(object a, object b)
        {
            if (Gear.Same(a, b)) return true;
            var x = IdOf(a);
            return !string.IsNullOrEmpty(x) && x == IdOf(b);
        }
    }
}
