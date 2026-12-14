// A notice on the main menu when the game isn't the build the mod was written for (Plugin.GameBuild): a game update
// renames the obfuscated code the mod uses, so parts of splitscreen may not work until the mod is updated. The log says
// the same at load (Plugin.CheckGameBuild), but players don't read the log.
//
// It has to work on exactly the builds the rest of the mod may not, so it uses none of the game's own code: Unity's UI
// and TextMeshPro, scene names as strings, and a Harmony postfix on Unity's EventSystem.Update (in every scene), which
// all keep their names across game updates. It borrows the font of any text on screen, and keeps its canvas across
// scene loads. It shows while the main menu scene ("MainMenu") is loaded. If no scene of that name has turned up a
// minute after the game started (an update renamed it), it shows in every scene instead, so it's never lost.
// The UpdateNotice setting turns it off.
using System;
using HarmonyLib;
using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace JibbersSplitscreen
{
    internal static class UpdateNotice
    {
        const string MenuScene = "MainMenu";
        const float MenuWait = 60f;
        static string text;
        static GameObject canvas;
        static bool menuSeen, failed, logged;
        static float nextLook;

        // build: the game's build, which isn't Plugin.GameBuild.
        internal static void Install(string build)
        {
            try
            {
                text = $"Jibbers Splitscreen {Plugin.Version} was made for game build {Plugin.GameBuild}, but this is build {build}.\n"
                    + "The game update may have broken parts of splitscreen. Check github.com/GodPuffin/jibbers-splitscreen for a newer version of the mod.";
                var update = AccessTools.Method(typeof(UnityEngine.EventSystems.EventSystem), "Update");
                if (update == null) { Plugin.L.LogWarning("can't show the game update notice: there's no EventSystem.Update"); return; }
                Plugin.Patcher.Patch(update, postfix: new HarmonyMethod(typeof(UpdateNotice), nameof(Frame)));
            }
            catch (Exception e) { Plugin.L.LogWarning("can't show the game update notice: " + e.Message); }
        }

        // Postfix of EventSystem.Update. Twice a second: show or hide the notice.
        public static void Frame()
        {
            if (failed || Time.unscaledTime < nextLook) return;
            nextLook = Time.unscaledTime + 0.5f;
            try { Show(Wanted()); }
            catch (Exception e) { failed = true; Plugin.L.LogWarning("the game update notice failed: " + e.Message); }
        }

        static bool Wanted()
        {
            bool menu = false;
            for (int i = 0; i < SceneManager.sceneCount; i++) if (SceneManager.GetSceneAt(i).name == MenuScene) menu = true;
            if (menu) menuSeen = true;
            return menu || (!menuSeen && Time.realtimeSinceStartup > MenuWait);
        }

        static void Show(bool show)
        {
            // Unity's overloaded == treats destroyed objects as null.
            if (canvas != null && (canvas.Pointer == IntPtr.Zero || canvas.WasCollected || canvas == null)) canvas = null;
            if (!show) { if (canvas != null && canvas.activeSelf) canvas.SetActive(false); return; }
            if (canvas == null) canvas = Build();
            if (canvas != null && !canvas.activeSelf) canvas.SetActive(true);
        }

        // A band at the top of the screen, over everything, that doesn't take clicks. Null while there's no text on
        // screen to take the font from (it looks again on the next try).
        static GameObject Build()
        {
            var font = FindFont();
            if (font == null) return null;
            var go = new GameObject("SplitscreenUpdateNotice");
            UnityEngine.Object.DontDestroyOnLoad(go);
            var c = go.AddComponent(Il2CppType.Of<Canvas>()).Cast<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 32000;
            var scaler = go.AddComponent(Il2CppType.Of<CanvasScaler>()).Cast<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            var band = NewRect("Band", go.transform);
            band.anchorMin = new Vector2(0.12f, 1); band.anchorMax = new Vector2(0.88f, 1); band.pivot = new Vector2(0.5f, 1);
            band.anchoredPosition = new Vector2(0, -12); band.sizeDelta = new Vector2(0, 84);
            var bg = band.gameObject.AddComponent(Il2CppType.Of<Image>()).Cast<Image>();
            bg.color = new Color(0f, 0f, 0f, 0.8f);
            bg.raycastTarget = false;

            var label = NewRect("Text", band);
            label.anchorMin = Vector2.zero; label.anchorMax = Vector2.one;
            label.offsetMin = new Vector2(24, 6); label.offsetMax = new Vector2(-24, -6);
            var t = label.gameObject.AddComponent(Il2CppType.Of<TextMeshProUGUI>()).Cast<TextMeshProUGUI>();
            t.font = font;
            t.enableAutoSizing = true;
            t.fontSizeMin = 12;
            t.fontSizeMax = 26;
            t.color = new Color(1f, 0.84f, 0.3f);
            t.alignment = TextAlignmentOptions.Center;
            t.enableWordWrapping = true;
            t.raycastTarget = false;
            t.text = text;
            if (!logged) { logged = true; Plugin.L.LogInfo("showing the game update notice on the main menu"); }
            return go;
        }

        static RectTransform NewRect(string name, Transform parent)
        {
            var rt = new GameObject(name).AddComponent(Il2CppType.Of<RectTransform>()).Cast<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        static TMP_FontAsset FindFont()
        {
            foreach (var o in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<TMP_Text>()))
            {
                var t = o.TryCast<TMP_Text>();
                if (t != null && t.font != null) return t.font;
            }
            try { return TMP_Settings.defaultFontAsset; } catch { return null; }
        }
    }
}
