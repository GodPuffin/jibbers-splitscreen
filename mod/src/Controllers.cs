// Which physical controllers belong to which player in a splitscreen session, and which of each player's input maps
// are on.
//
// Rewired player k drives rider k (InputRouter). Player 1 keeps the keyboard and mouse, plus the gamepad that started
// the session if one did; every other gamepad is free until a button on it is pressed, which adds a player with it.
// The game defines three Rewired players; Plugin adds a fourth before Rewired starts.
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Rewired;
using UnityEngine;

namespace JibbersSplitscreen
{
    internal static class Controllers
    {
        static readonly int[] padOf = { -1, -1, -1, -1 };   // joystick id per rider
        static bool autoAssignBefore, started;

        static Player P(int id) => id < ReInput.players.playerCount ? ReInput.players.GetPlayer(id) : null;

        internal static int Count<T>(Il2CppSystem.Collections.Generic.IList<T> list) =>
            list == null ? 0 : list.Cast<Il2CppSystem.Collections.Generic.ICollection<T>>().Count;

        internal static bool HasPad(int rider) => padOf[rider] >= 0;
        internal static bool Owns(Joystick j) => j != null && Array.IndexOf(padOf, j.id) >= 0;

        // At the start of the session: player 1 keeps keyboard, mouse and the gamepad they last used (if the last thing
        // they touched was a gamepad); all other gamepads are taken off every player, so they're free to join with.
        internal static void Begin()
        {
            if (!ReInput.isReady) return;
            started = true;
            for (int i = 0; i < padOf.Length; i++) padOf[i] = -1;
            autoAssignBefore = ReInput.configuration.autoAssignJoysticks;
            ReInput.configuration.autoAssignJoysticks = false;
            Joystick mine = null;
            try { mine = ReInput.controllers.GetLastActiveController()?.TryCast<Joystick>(); } catch { }
            var all = ReInput.controllers.Joysticks;
            for (int j = 0; j < Count(all); j++)
                for (int id = 0; id < ReInput.players.playerCount; id++) P(id).controllers.RemoveController(all[j]);
            if (mine != null)
            {
                P(0).controllers.AddController(mine, true);
                EnsureMaps(P(0), ControllerType.Joystick, mine.id);
                padOf[0] = mine.id;
            }
            Plugin.L.LogInfo($"controllers: keyboard and mouse{(mine != null ? $" and '{mine.name}'" : "")} -> player 1; {Count(all) - (mine != null ? 1 : 0)} free gamepad(s) can join");
        }

        // A free gamepad on which a button went down this frame, or null.
        internal static Joystick PressedFreePad()
        {
            if (!ReInput.isReady) return null;
            var all = ReInput.controllers.Joysticks;
            for (int j = 0; j < Count(all); j++)
            {
                var joystick = all[j];
                if (Array.IndexOf(padOf, joystick.id) >= 0) continue;
                if (joystick.GetAnyButtonDown()) return joystick;
            }
            return null;
        }

        internal static void Assign(int rider, Joystick joystick)
        {
            var p = P(rider);
            if (p == null || joystick == null) return;
            p.controllers.AddController(joystick, true);
            EnsureMaps(p, ControllerType.Joystick, joystick.id);
            padOf[rider] = joystick.id;
            Plugin.L.LogInfo($"controllers: '{joystick.name}' -> player {rider + 1}");
            Sync();
        }

        internal static void Release(int rider)
        {
            var p = P(rider);
            if (p != null && padOf[rider] >= 0)
            {
                var all = ReInput.controllers.Joysticks;
                for (int j = 0; j < Count(all); j++) if (all[j].id == padOf[rider]) p.controllers.RemoveController(all[j]);
            }
            padOf[rider] = -1;
        }

        // Rewired loads default maps for a controller when it's assigned, if the player has them in the game's Rewired
        // data. If not, load the game's maps for that controller in every category.
        static void EnsureMaps(Player p, ControllerType type, int controllerId)
        {
            if (Count(p.controllers.maps.GetMaps(type, controllerId)) > 0) return;
            var categories = ReInput.mapping.MapCategories;
            for (int c = 0; c < Count(categories); c++)
            {
                var category = categories[c];
                try { p.controllers.maps.LoadMap(type, controllerId, category.id, 0, true); }
                catch (Exception e) { Plugin.L.LogDebug($"no {type} map in category {category.name}: {e.Message}"); }
            }
            Plugin.L.LogInfo($"player {p.id + 1} had no {type} maps; loaded {Count(p.controllers.maps.GetMaps(type, controllerId))} from the game's defaults");
        }

        // The game switches map categories (riding, UI, replay, spawn selector) for its one input context, which is
        // player 1's (Contexts keeps the joined riders' code from changing it). A joined player's maps follow their own
        // rider: the spawn selector while their drone is up, the UI while their menu is open, riding otherwise.
        internal static void Sync()
        {
            if (!ReInput.isReady || !started) return;
            for (int rider = 1; rider < padOf.Length; rider++)
            {
                if (!Session.Has(rider)) continue;
                int pid = InputRouter.PlayerFor(rider);
                var p = P(pid);
                if (p == null) continue;
                bool menu = Session.MenuOpen(rider), selector = !menu && Session.InSelector(rider);
                // The keyboard player driving a joined rider (testing aid): the game's input context switches its maps
                // (Contexts lets that rider's code do it), and its menu reads keys directly.
                if (pid == 0) continue;
                var joysticks = p.controllers.Joysticks;
                for (int j = 0; j < Count(joysticks); j++)
                {
                    int id = joysticks[j].id;
                    SetCategory(p, ControllerType.Joystick, id, "Default", true);
                    SetCategory(p, ControllerType.Joystick, id, "Ragdoll", !menu && !selector);
                    SetCategory(p, ControllerType.Joystick, id, "SpawnSelector", selector);
                    SetCategory(p, ControllerType.Joystick, id, "UI", menu);
                    SetCategory(p, ControllerType.Joystick, id, "Replay", false);
                }
            }
        }

        static void SetCategory(Player p, ControllerType type, int controllerId, string category, bool on)
        {
            var maps = p.controllers.maps.GetMaps(type, controllerId);
            var cat = ReInput.mapping.GetMapCategory(category);
            if (cat == null) return;
            for (int i = 0; i < Count(maps); i++)
            {
                var m = maps[i];
                if (m.categoryId == cat.id && m.enabled != on) m.enabled = on;
            }
        }

        // At the end of the session: gamepads back to the game's normal assignment.
        internal static void End()
        {
            if (!ReInput.isReady || !started) return;
            started = false;
            var all = ReInput.controllers.Joysticks;
            for (int j = 0; j < Count(all); j++)
                for (int id = 0; id < ReInput.players.playerCount; id++) P(id).controllers.RemoveController(all[j]);
            ReInput.configuration.autoAssignJoysticks = autoAssignBefore;
            ReInput.controllers.AutoAssignJoysticks();
            for (int i = 0; i < padOf.Length; i++) padOf[i] = -1;
        }
    }

    // The game's input context (riding, UI, replay, spawn selector) is one object (qa in build 27195833, found as the
    // type with a nested InputContext enum) that switches the keyboard player's maps (Rewired player 0). It belongs to
    // the rider that player drives (player 1, unless the testing aid moved the keyboard): requests to change it from
    // another rider's code (entering or leaving their spawn selector) are skipped, and Controllers switches that
    // rider's own maps instead.
    internal static class Contexts
    {
        static bool installed;

        internal static void Install()
        {
            if (installed) return;
            installed = true;
            Type owner = null, context = null;
            Type[] types;
            try { types = Refs.GameAssembly.GetTypes(); } catch (ReflectionTypeLoadException e) { types = Array.FindAll(e.Types, t => t != null); }
            foreach (var t in types)
            {
                var nested = t.GetNestedType("InputContext", BindingFlags.Public | BindingFlags.NonPublic);
                if (nested != null && nested.IsEnum && typeof(MonoBehaviour).IsAssignableFrom(t)) { owner = t; context = nested; break; }
            }
            if (owner == null) { Plugin.L.LogWarning("can't find the game's input context; a joined player's spawn selector will switch player 1's controls too"); return; }
            // Only its handlers of the spawn selector's enter and exit events. Its small methods that take a context
            // are one-liners whose native code IL2CPP shares with identical methods all over the game (patching them
            // crashed the game), and a piece of native code is patched once at most.
            int n = 0;
            foreach (var m in owner.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (m.IsGenericMethodDefinition || m.IsSpecialName) continue;
                var ps = m.GetParameters();
                if (ps.Length != 1 || (ps[0].ParameterType.Name != "EnterOrbitCamEvent" && ps[0].ParameterType.Name != "ExitOrbitCamEvent")) continue;
                if (Refs.HasUnpatchableParameter(m, out var why)) { Plugin.L.LogWarning($"not guarding {owner.Name}.{m.Name}: Il2CppInterop can't pass its {why} through a patch"); continue; }
                if (!InputRouter.ClaimCode(m)) { Plugin.L.LogInfo($"not guarding {owner.Name}.{m.Name}: its code is shared with a method already patched"); continue; }
                try { Plugin.Patcher.Patch(m, prefix: new HarmonyMethod(typeof(Contexts), nameof(OnlyPlayerOne))); n++; }
                catch (Exception e) { Plugin.L.LogWarning($"couldn't guard {owner.Name}.{m.Name}: {e.Message}"); }
            }
            Plugin.L.LogInfo($"the input context ({owner.Name}) is the keyboard player's: {n} methods skip requests from other riders");
        }

        public static bool OnlyPlayerOne() => InputRouter.Current < 0 || InputRouter.PlayerFor(InputRouter.Current) == 0;
    }
}
