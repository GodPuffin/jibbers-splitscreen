// SPLITSCREEN in the main menu's PLAY menu, between SINGLEPLAYER and MULTIPLAYER. It's a copy of the SINGLEPLAYER
// button that starts a singleplayer game the same way; the mod only runs in a game started from it. SINGLEPLAYER,
// MULTIPLAYER and TUTORIAL turn it off again, so they play exactly as without the mod.
//
// The copy shares SINGLEPLAYER's click action (the mod can't make new IL2CPP delegates on this build). The action gets
// the clicked button, so a prefix on it (and on the other PLAY buttons' actions) tells which one was pressed.
//
// The mode goes off again when the main menu comes back after a splitscreen game, so the main menu's own screens
// (CUSTOMIZE has a rider and a follow camera of its own) never start a session.
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JibbersSplitscreen
{
    internal static class Mode
    {
        internal const string Label = "Splitscreen";
        static bool on;
        static global::Button button, single;
        static NavigatableMenu nav;
        static TMP_Text label;
        static float nextLook;
        static bool warned;
        static readonly HashSet<MethodBase> patched = new HashSet<MethodBase>();

        // A splitscreen game was picked in the PLAY menu.
        internal static bool On => on;

        // The game's scenes that aren't a map (build 27195833; a map is the scene "Main"). The Customize scene has a
        // rider and a follow camera like a map's.
        static readonly string[] menuScenes = { "MainMenu", "Customize", "Controls", "Startup", "LoadingScreen", "Server" };
        static bool played;
        static float nextSceneLook;

        // The first loaded scene that isn't a map, or null while only a map is loaded.
        internal static string MenuScene()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var name = SceneManager.GetSceneAt(i).name;
                if (Array.IndexOf(menuScenes, name) >= 0) return name;
            }
            return null;
        }

        // A splitscreen session started in the game that was picked.
        internal static void Played() => played = true;

        internal static void Off(string why)
        {
            if (on) Plugin.L.LogInfo("splitscreen mode off: " + why);
            on = false;
            played = false;
        }

        internal static void Frame()
        {
            if (on && played && Time.realtimeSinceStartup >= nextSceneLook)
            {
                nextSceneLook = Time.realtimeSinceStartup + 0.5f;
                if (MenuScene() == "MainMenu") Off("back at the main menu");
            }
            if (button != null && Session.Alive(button))
            {
                Keep();
                return;
            }
            button = null;
            if (Time.realtimeSinceStartup < nextLook) return;
            nextLook = Time.realtimeSinceStartup + 1f;
            try { AddButton(); }
            catch (Exception e) { if (!warned) { warned = true; Plugin.L.LogWarning("couldn't add SPLITSCREEN to the PLAY menu: " + e); } }
        }

        static void AddButton()
        {
            foreach (var o in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<MainMenu>(), true))
            {
                var menu = o.Cast<MainMenu>();
                var list = menu.transform.Find("PlayMenu/Content/VList");
                if (list == null) continue;
                var singleT = list.Find("SingleplayerButton");
                if (singleT == null)
                {
                    if (!warned) { warned = true; Plugin.L.LogWarning("the PLAY menu has no SingleplayerButton on this game build; no SPLITSCREEN button"); }
                    return;
                }
                single = singleT.GetComponent(Il2CppType.Of<global::Button>())?.Cast<global::Button>();
                if (single == null || single.bdvf == null) return; // not set up yet; look again later
                PatchPlayButtons(list);
                var existing = list.Find("SplitscreenButton");
                GameObject go;
                if (existing != null) go = existing.gameObject;
                else
                {
                    go = UnityEngine.Object.Instantiate(singleT.gameObject, list);
                    go.name = "SplitscreenButton";
                    go.transform.SetSiblingIndex(singleT.GetSiblingIndex() + 1);
                }
                button = go.GetComponent(Il2CppType.Of<global::Button>()).Cast<global::Button>();
                var labelT = go.transform.Find("LabelText");
                label = (labelT != null ? labelT.GetComponent(Il2CppType.Of<TMP_Text>()) : go.GetComponentInChildren(Il2CppType.Of<TMP_Text>(), true))?.Cast<TMP_Text>();
                if (label != null)
                {
                    // Anything on the label that could write it back to "Singleplayer" (a translation) goes.
                    foreach (var c in label.GetComponents(Il2CppType.Of<MonoBehaviour>()))
                    {
                        var name = c.GetIl2CppType().Name;
                        if (name != "TextMeshProUGUI" && name != "UIStyled") UnityEngine.Object.DestroyImmediate(c);
                    }
                    button.bdvi = label;
                }
                nav = list.GetComponent(Il2CppType.Of<NavigatableMenu>())?.Cast<NavigatableMenu>();
                // The list places its buttons one under another when it's set up (VerticalList's one method of its own,
                // lna in build 27195833); without it the copy sits on top of SINGLEPLAYER.
                try { list.GetComponent(Il2CppType.Of<VerticalList>())?.Cast<VerticalList>().lna(); }
                catch (Exception e) { Plugin.L.LogWarning("couldn't lay out the PLAY menu again: " + e.Message); }
                Keep();
                Plugin.L.LogInfo("added SPLITSCREEN to the PLAY menu");
                return;
            }
        }

        static void Keep()
        {
            if (single != null && Session.Alive(single) && button.bdvf == null && single.bdvf != null) button.bdvf = single.bdvf;
            if (label != null && Session.Alive(label) && label.text != Label) label.text = Label;
            KeepNavigation();
        }

        // The list keeps rows of its items for arrow keys and gamepads (bdxm in build 27195833), and its buttons only
        // take clicks while they're in a row; SPLITSCREEN gets the row after SINGLEPLAYER's.
        static void KeepNavigation()
        {
            if (nav == null || single == null || !Session.Alive(nav)) return;
            try
            {
                var rows = nav.bdxm;
                if (rows == null) return;
                int at = -1;
                for (int i = 0; i < rows.Count; i++)
                {
                    var row = rows[i];
                    if (row == null) continue;
                    for (int j = 0; j < row.Count; j++)
                    {
                        var item = row[j];
                        if (item == null) continue;
                        if (item.Pointer == button.Pointer) return;
                        if (item.Pointer == single.Pointer) at = i;
                    }
                }
                if (at < 0) return;
                var mine = new Il2CppSystem.Collections.Generic.List<global::UIBehaviour>();
                mine.Add(button);
                rows.Insert(at + 1, mine);
            }
            catch (Exception e) { if (!warned) { warned = true; Plugin.L.LogWarning("couldn't add SPLITSCREEN to the PLAY menu's navigation: " + e.Message); } }
        }

        // Every PLAY button's click action (SINGLEPLAYER's, which SPLITSCREEN shares, MULTIPLAYER's, TUTORIAL's) except
        // BACK's, which is the window's own close.
        static void PatchPlayButtons(Transform list)
        {
            for (int i = 0; i < list.childCount; i++)
            {
                var child = list.GetChild(i);
                if (child.name == "BackButton" || child.name == "SplitscreenButton") continue;
                var b = child.GetComponent(Il2CppType.Of<global::Button>())?.Cast<global::Button>();
                var d = b?.bdvf;
                if (d == null) continue;
                MethodInfo target = null;
                try
                {
                    var m = d.Method;
                    string typeName = m.DeclaringType.FullName, methodName = m.Name;
                    var type = Refs.GameAssembly.GetType(typeName.Replace('/', '+'));
                    if (type == null)
                    {
                        var shortName = typeName.Substring(Math.Max(typeName.LastIndexOf('+'), typeName.LastIndexOf('/')) + 1);
                        type = typeof(MainMenu).GetNestedType(shortName, BindingFlags.Public | BindingFlags.NonPublic);
                    }
                    if (type == null || type == typeof(SimpleWindow)) continue;
                    foreach (var mi in type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        var ps = mi.GetParameters();
                        if (mi.Name == methodName && ps.Length == 1 && ps[0].ParameterType == typeof(global::Button)) target = mi;
                    }
                }
                catch (Exception e) { Plugin.L.LogWarning($"couldn't read {child.name}'s click action: {e.Message}"); continue; }
                if (target == null || !patched.Add(target)) continue;
                if (!InputRouter.ClaimCode(target)) { Plugin.L.LogWarning($"{child.name}'s click action shares code with a patched method; not watching it"); continue; }
                try
                {
                    Plugin.Patcher.Patch(target, prefix: new HarmonyMethod(typeof(Mode), nameof(OnPlay)));
                    Plugin.L.LogDebug($"watching {child.name} ({target.DeclaringType.Name}.{target.Name})");
                }
                catch (Exception e) { Plugin.L.LogWarning($"couldn't watch {child.name}: {e.Message}"); }
            }
        }

        public static void OnPlay(global::Button __0)
        {
            bool mine = __0 != null && button != null && __0.Pointer == button.Pointer;
            string which = __0 == null ? "?" : __0.name;
            if (mine != on) Plugin.L.LogInfo(mine ? "SPLITSCREEN picked: splitscreen starts with the map" : $"{which} picked: splitscreen off");
            on = mine;
            played = false;
        }
    }
}
