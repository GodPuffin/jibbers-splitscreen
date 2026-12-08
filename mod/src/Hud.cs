// Each player's speed and spawn point display, in their part of the screen. The game's HUD (UI/MainCanvas) is made for
// one full screen: a large speed readout in the bottom right and a SPAWNPOINT panel in the bottom left. During a
// splitscreen game each player gets a smaller copy of both in the corners of their own view, without the panel's
// title, plus a P1-P4 tag; the game's own are hidden (scaled to zero) and come back when the session ends.
//
// The copies sit on a canvas of the mod's, scaled like the game's, and show and hide with the game's in-game overlay
// (pause, replay, photo mode). A rider's speed text and its spawner's texts point at that rider's copies.
//
// The trick announcer (the TrickTracker, shown when the game's "trick-tracker" setting is on) gets a copy per player
// too, placed in their view where the game's sits on the full screen. The game raises one trick event for every
// rider; each copy is registered as a part of its rider, and InputRouter lets a part hear only its own rider's tricks.
using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace JibbersSplitscreen
{
    internal static class Hud
    {
        const int Max = RiderStatics.Max;
        internal static readonly Color[] Colors =
        {
            new Color(0.30f, 0.62f, 1.00f), new Color(1.00f, 0.38f, 0.33f), new Color(0.36f, 0.86f, 0.42f), new Color(1.00f, 0.80f, 0.25f),
        };

        sealed class Area
        {
            internal RectTransform Rect, Hud;
            internal GameObject Speed, Spawn;
            internal TMP_Text SpeedText, Title, Name, Tag;
            internal ReactiveText Direction, SpawnSpeed;
            internal Vector2 SpeedPos, SpawnPos;
            // A copy of the trick announcer in a box that clips it to the player's view.
            internal RectTransform TricksBox;
            internal GameObject Tricks;
        }

        static GameObject canvas;
        static RectTransform root;
        static readonly Area[] areas = new Area[Max];
        // The game's HUD and player 1's references to it.
        static GameObject speed0, spawn0, overlay;
        static Vector3 speed0Scale, spawn0Scale;
        static TMP_Text p1Speed, p1Title, p1Name;
        static ReactiveText p1Direction, p1SpawnSpeed;
        static string titlePath, namePath, directionPath, spawnSpeedPath;
        static TMP_Text hint;
        // The game's trick announcer: the "Dub Cork 1880" bars that slide in after a trick. It hears every rider's
        // tricks, so it is hidden too, and each player's copy hears only theirs.
        static GameObject tricks0;
        static Vector3 tricks0Scale;
        static Vector2 tricksPos;

        internal static RectTransform AreaOf(int k) => areas[k]?.Rect;
        internal static TMP_Text TextTemplate => areas[0]?.Name ?? p1Name;

        internal static void Begin()
        {
            End();
            var r0 = Session.Get(0);
            if (r0 == null) return;
            try
            {
                p1Speed = r0.Ragdoll.speedText;
                if (r0.Spawner != null)
                {
                    p1Title = r0.Spawner.spawnTitleText;
                    p1Name = r0.Spawner.spawnNameText;
                    p1Direction = r0.Spawner.spawnDirectionText;
                    p1SpawnSpeed = r0.Spawner.spawnSpeedText;
                }
            }
            catch (Exception e) { Plugin.L.LogWarning("couldn't read player 1's HUD: " + e.Message); }
            speed0 = p1Speed != null ? p1Speed.gameObject : null;
            spawn0 = p1Name != null ? SpawnPanelOf(p1Name.transform) : null;
            overlay = spawn0 != null && spawn0.transform.parent != null ? spawn0.transform.parent.gameObject : null;
            if (spawn0 != null)
            {
                titlePath = p1Title != null ? Refs.PathFrom(spawn0.transform, p1Title.transform) : null;
                namePath = Refs.PathFrom(spawn0.transform, p1Name.transform);
                directionPath = p1Direction != null ? Refs.PathFrom(spawn0.transform, p1Direction.transform) : null;
                spawnSpeedPath = p1SpawnSpeed != null ? Refs.PathFrom(spawn0.transform, p1SpawnSpeed.transform) : null;
            }
            if (speed0 == null && spawn0 == null) { Plugin.L.LogWarning("can't find the game's speed and spawn point HUD; players get none of their own"); return; }

            canvas = new GameObject("SplitscreenHUD");
            var c = canvas.AddComponent(Il2CppType.Of<Canvas>()).Cast<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = -1;
            var scaler = canvas.AddComponent(Il2CppType.Of<CanvasScaler>()).Cast<CanvasScaler>();
            var gameCanvas = (speed0 ?? spawn0).GetComponentInParent(Il2CppType.Of<Canvas>())?.Cast<Canvas>();
            var gameScaler = gameCanvas != null ? gameCanvas.rootCanvas.GetComponent(Il2CppType.Of<CanvasScaler>())?.Cast<CanvasScaler>() : null;
            if (gameScaler != null)
            {
                scaler.uiScaleMode = gameScaler.uiScaleMode;
                scaler.referenceResolution = gameScaler.referenceResolution;
                scaler.screenMatchMode = gameScaler.screenMatchMode;
                scaler.matchWidthOrHeight = gameScaler.matchWidthOrHeight;
                scaler.scaleFactor = gameScaler.scaleFactor;
            }
            else
            {
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1200);
            }
            root = canvas.GetComponent(Il2CppType.Of<RectTransform>()).Cast<RectTransform>();

            if (speed0 != null) { speed0Scale = speed0.transform.localScale; }
            if (spawn0 != null) { spawn0Scale = spawn0.transform.localScale; }
            tricks0 = FindTricks();
            if (tricks0 != null)
            {
                tricks0Scale = tricks0.transform.localScale;
                tricksPos = tricks0.transform.Cast<RectTransform>().anchoredPosition;
            }
            Plugin.L.LogInfo($"per-player HUD ready (speed '{(speed0 != null ? speed0.name : "-")}', spawn point '{(spawn0 != null ? spawn0.name : "-")}', tricks '{(tricks0 != null ? tricks0.name : "-")}')");
        }

        // The trick announcer: the object its "trick-tracker" setting shows and hides, else one named TrickTracker.
        static GameObject FindTricks()
        {
            try
            {
                foreach (var o in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<OnGlobalToggler>(), true))
                {
                    var t = o.Cast<OnGlobalToggler>();
                    if (t.globalName == "trick-tracker") return t.gameObject;
                }
                foreach (var o in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<RectTransform>(), true))
                {
                    var t = o.Cast<RectTransform>();
                    if (t.name == "TrickTracker") return t.gameObject;
                }
            }
            catch (Exception e) { Plugin.L.LogWarning("couldn't look for the trick announcer: " + e.Message); }
            Plugin.L.LogWarning("can't find the game's trick announcer; tricks show where the game puts them");
            return null;
        }

        // The spawn point panel: the ancestor of the spawn name text that sits in the game's in-game overlay.
        static GameObject SpawnPanelOf(Transform text)
        {
            for (var t = text; t != null; t = t.parent)
                if (t.name == "SpawnpointHUD") return t.gameObject;
            var p = text.parent;
            return p != null && p.parent != null ? p.parent.gameObject : null;
        }

        internal static void Add(int k)
        {
            if (canvas == null || !Session.Alive(canvas)) return;
            Remove(k);
            var r = Session.Get(k);
            if (r == null) return;
            var a = areas[k] = new Area();
            a.Rect = NewRect($"P{k + 1}", root);
            a.Hud = NewRect("HUD", a.Rect);

            if (speed0 != null)
            {
                a.Speed = UnityEngine.Object.Instantiate(speed0, a.Hud);
                a.Speed.name = speed0.name;
                a.Speed.transform.localScale = speed0Scale;
                a.SpeedPos = speed0.transform.Cast<RectTransform>().anchoredPosition;
                a.SpeedText = a.Speed.GetComponent(Il2CppType.Of<TMP_Text>())?.Cast<TMP_Text>();
            }
            if (spawn0 != null)
            {
                a.Spawn = UnityEngine.Object.Instantiate(spawn0, a.Hud);
                a.Spawn.name = spawn0.name;
                a.Spawn.transform.localScale = spawn0Scale;
                a.Spawn.SetActive(true);
                foreach (var t in a.Spawn.GetComponents(Il2CppType.Of<OnEventToggler>())) UnityEngine.Object.DestroyImmediate(t);
                a.SpawnPos = spawn0.transform.Cast<RectTransform>().anchoredPosition;
                a.Title = Find<TMP_Text>(a.Spawn.transform, titlePath);
                a.Name = Find<TMP_Text>(a.Spawn.transform, namePath);
                a.Direction = Find<ReactiveText>(a.Spawn.transform, directionPath);
                a.SpawnSpeed = Find<ReactiveText>(a.Spawn.transform, spawnSpeedPath);
                Minimal(a);
            }
            if (tricks0 != null && Session.Alive(tricks0)) AddTricks(a, k);
            a.Tag = NewText(a.Rect, $"P{k + 1}", 44, Colors[k], TextAlignmentOptions.TopLeft);
            if (a.Tag != null)
            {
                var rt = a.Tag.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
                rt.anchoredPosition = new Vector2(18, -10);
                rt.sizeDelta = new Vector2(120, 50);
            }
            Point(k);
            Layout();
            Plugin.L.LogInfo($"player {k + 1} has their own speed and spawn point display");
        }

        // The panel without its SPAWNPOINT title, shortened by the title's height.
        static void Minimal(Area a)
        {
            if (a.Title == null) return;
            var title = a.Title.rectTransform;
            float h = Mathf.Max(0, -title.anchoredPosition.y);
            a.Title.gameObject.SetActive(false);
            var panel = a.Spawn.transform.Cast<RectTransform>();
            var parent = title.parent;
            if (h <= 0 || parent == null) return;
            panel.sizeDelta = new Vector2(panel.sizeDelta.x, Mathf.Max(40, panel.sizeDelta.y - h));
            for (int i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i).TryCast<RectTransform>();
                if (child == null || child.Pointer == title.Pointer || child.anchorMin.y < 0.99f) continue;
                child.anchoredPosition += new Vector2(0, h);
            }
        }

        // Rider k's trick announcer: a copy of the game's in a box that clips it to the view (the game's bars run off the
        // screen edge on purpose), without the setting toggler (it follows the game's instead), and without bars the
        // game's was showing when it was copied. Its components belong to rider k, so they hear only k's tricks and resets.
        static void AddTricks(Area a, int k)
        {
            try
            {
                a.TricksBox = NewRect("Tricks", a.Hud);
                a.TricksBox.gameObject.AddComponent(Il2CppType.Of<RectMask2D>());
                a.Tricks = UnityEngine.Object.Instantiate(tricks0, a.TricksBox);
                a.Tricks.name = tricks0.name;
                foreach (var t in a.Tricks.GetComponents(Il2CppType.Of<OnGlobalToggler>())) UnityEngine.Object.DestroyImmediate(t);
                var root = a.Tricks.transform;
                for (int i = 0; i < root.childCount; i++)
                {
                    var list = root.GetChild(i);
                    for (int j = list.childCount - 1; j >= 0; j--)
                        if (list.GetChild(j).name.EndsWith("(Clone)")) UnityEngine.Object.DestroyImmediate(list.GetChild(j).gameObject);
                }
                a.Tricks.transform.localScale = tricks0Scale;
                foreach (var c in a.Tricks.GetComponents(Il2CppType.Of<MonoBehaviour>())) InputRouter.AddPart(c, k);
                Show(a.Tricks, tricks0.activeSelf);
            }
            catch (Exception e)
            {
                Plugin.L.LogWarning($"couldn't give player {k + 1} their own trick announcer: {e.Message}");
                if (a.TricksBox != null && Session.Alive(a.TricksBox)) UnityEngine.Object.Destroy(a.TricksBox.gameObject);
                a.TricksBox = null; a.Tricks = null;
            }
        }

        // Points rider k's speed text and spawner texts at its copies.
        static void Point(int k)
        {
            var r = Session.Get(k);
            var a = areas[k];
            if (r == null || a == null) return;
            try
            {
                if (a.SpeedText != null && Session.Alive(r.Ragdoll) && !Is(r.Ragdoll.speedText, a.SpeedText)) r.Ragdoll.speedText = a.SpeedText;
                var s = r.Spawner;
                if (s == null || !Session.Alive(s)) return;
                if (a.Title != null && !Is(s.spawnTitleText, a.Title)) s.spawnTitleText = a.Title;
                if (a.Name != null && !Is(s.spawnNameText, a.Name)) s.spawnNameText = a.Name;
                if (a.Direction != null && !Is(s.spawnDirectionText, a.Direction)) s.spawnDirectionText = a.Direction;
                if (a.SpawnSpeed != null && !Is(s.spawnSpeedText, a.SpawnSpeed)) s.spawnSpeedText = a.SpawnSpeed;
            }
            catch (Exception e) { Plugin.L.LogDebug($"player {k + 1}'s HUD: {e.Message}"); }
        }

        internal static void Frame()
        {
            if (canvas == null) return;
            if (!Session.Alive(canvas)) { canvas = null; return; }
            // The game's own stay hidden (it may scale or recreate them).
            if (speed0 != null && Session.Alive(speed0) && speed0.transform.localScale != Vector3.zero) speed0.transform.localScale = Vector3.zero;
            if (spawn0 != null && Session.Alive(spawn0) && spawn0.transform.localScale != Vector3.zero) spawn0.transform.localScale = Vector3.zero;
            bool tricksAlive = tricks0 != null && Session.Alive(tricks0);
            if (tricksAlive && tricks0.transform.localScale != Vector3.zero) tricks0.transform.localScale = Vector3.zero;
            bool tricksShown = tricksAlive && tricks0.activeSelf;
            bool shown = overlay == null || !Session.Alive(overlay) || overlay.activeInHierarchy;
            bool spawnShown = spawn0 == null || !Session.Alive(spawn0) || spawn0.activeSelf;
            for (int k = 0; k < Max; k++)
            {
                var a = areas[k];
                if (a == null) continue;
                if (!Session.Alive(a.Rect)) { areas[k] = null; continue; }
                if (a.Hud.gameObject.activeSelf != shown) a.Hud.gameObject.SetActive(shown);
                if (a.Spawn != null && a.Spawn.activeSelf != spawnShown) a.Spawn.SetActive(spawnShown);
                if (a.Title != null && a.Title.gameObject.activeSelf) a.Title.gameObject.SetActive(false);
                if (a.Tricks != null && Session.Alive(a.Tricks)) Show(a.Tricks, tricksShown);
                Point(k);
            }
            Layout();
        }

        // Areas follow the riders' cameras; the HUD shrinks with them.
        static void Layout()
        {
            var (rects, empty) = Session.Screens();
            int n = 0;
            for (int k = 0; k < Max; k++) if (areas[k] != null) n++;
            float s = (n <= 1 ? 0.8f : n == 2 ? 0.7f : 0.6f) * Plugin.HudScale.Value;
            for (int k = 0; k < Max; k++)
            {
                var a = areas[k];
                if (a == null) continue;
                var rect = rects[k];
                if (rect.width <= 0) continue;
                Stretch(a.Rect, rect.min, rect.max);
                if (a.Speed != null) Scale(a.Speed.transform.Cast<RectTransform>(), a.SpeedPos, s);
                if (a.Spawn != null) Scale(a.Spawn.transform.Cast<RectTransform>(), a.SpawnPos, s);
                if (a.Tricks != null && Session.Alive(a.Tricks))
                {
                    // Where the game's sits on the full screen, in proportion to the view; the game's size alone, and
                    // shrunk with the rest of the HUD in a half or a quarter of the screen.
                    float ts = (n <= 1 ? 1f : n == 2 ? 0.7f : 0.6f) * Plugin.HudScale.Value;
                    var rt = a.Tricks.transform.Cast<RectTransform>();
                    var scale = new Vector3(tricks0Scale.x * ts, tricks0Scale.y * ts, 1);
                    if (rt.localScale != scale) rt.localScale = scale;
                    var p = new Vector2(tricksPos.x * rect.width, tricksPos.y * rect.height);
                    if (rt.anchoredPosition != p) rt.anchoredPosition = p;
                }
                if (a.Tag != null && a.Tag.gameObject.activeSelf != (n > 1)) a.Tag.gameObject.SetActive(n > 1);
            }
            Hint(n, empty);
        }

        // "Press a button to join": in the empty quarter with three players, at the top otherwise. No camera draws the
        // empty quarter, so it would keep showing whatever was drawn there last; a panel covers it.
        static void Hint(int n, List<Rect> empty)
        {
            bool room = n < Session.Limit;
            if (blank == null || !Session.Alive(blank))
            {
                var rect = NewRect("Empty", root);
                rect.SetAsFirstSibling();
                blank = rect.gameObject.AddComponent(Il2CppType.Of<Image>()).Cast<Image>();
                blank.color = new Color(0.07f, 0.08f, 0.11f, 1f);
                blank.raycastTarget = false;
            }
            if (empty.Count > 0) Stretch(blank.rectTransform, empty[0].min, empty[0].max);
            Show(blank.gameObject, empty.Count > 0);
            if (hint == null || !Session.Alive(hint))
            {
                hint = NewText(root, "Press any button on a gamepad to join", 30, new Color(1, 1, 1, 0.85f), TextAlignmentOptions.Center);
                if (hint == null) return;
            }
            var rt = hint.rectTransform;
            if (room && empty.Count > 0)
            {
                Stretch(rt, empty[0].min, empty[0].max);
                hint.fontSize = 40;
                Show(hint.gameObject, true);
            }
            else if (room)
            {
                // A line at the top: across the screen with one player or two stacked, over the right-hand view with
                // two side by side (clear of the P2 tag in that view's corner).
                bool sideBySide = n == 2 && !Plugin.TopBottom.Value;
                Stretch(rt, new Vector2(sideBySide ? 0.5f : 0, 0.93f), new Vector2(1, 1));
                hint.fontSize = n == 1 ? 28 : 24;
                Show(hint.gameObject, true);
            }
            else Show(hint.gameObject, false);
        }

        static Image blank;

        static void Show(GameObject go, bool on) { if (go.activeSelf != on) go.SetActive(on); }

        static void Scale(RectTransform rt, Vector2 pos, float s)
        {
            var scale = new Vector3(s, s, 1);
            if (rt.localScale != scale) rt.localScale = scale;
            var p = pos * s;
            if (rt.anchoredPosition != p) rt.anchoredPosition = p;
        }

        static void Stretch(RectTransform rt, Vector2 min, Vector2 max)
        {
            if (rt.anchorMin != min) rt.anchorMin = min;
            if (rt.anchorMax != max) rt.anchorMax = max;
            if (rt.offsetMin != Vector2.zero) rt.offsetMin = Vector2.zero;
            if (rt.offsetMax != Vector2.zero) rt.offsetMax = Vector2.zero;
        }

        static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent(Il2CppType.Of<RectTransform>()).Cast<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            return rt;
        }

        // A text in the game's font: a copy of player 1's spawn name text, without its styling.
        internal static TMP_Text NewText(Transform parent, string text, float size, Color color, TextAlignmentOptions align)
        {
            var template = p1Name;
            if (template == null || !Session.Alive(template)) return null;
            var go = UnityEngine.Object.Instantiate(template.gameObject, parent);
            go.name = "Text";
            go.SetActive(true);
            foreach (var c in go.GetComponents(Il2CppType.Of<MonoBehaviour>()))
            {
                var name = c.GetIl2CppType().Name;
                if (name != "TextMeshProUGUI" && name != "TextMeshPro") UnityEngine.Object.DestroyImmediate(c);
            }
            for (int i = go.transform.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(go.transform.GetChild(i).gameObject);
            var t = go.GetComponent(Il2CppType.Of<TMP_Text>()).Cast<TMP_Text>();
            t.text = text;
            t.fontSize = size;
            t.enableAutoSizing = false;
            t.color = color;
            t.alignment = align;
            t.enableWordWrapping = true;
            t.overflowMode = TextOverflowModes.Overflow;
            t.raycastTarget = false;
            var rt = t.rectTransform;
            rt.localScale = Vector3.one;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            return t;
        }

        static T Find<T>(Transform root, string path) where T : Component
        {
            if (path == null) return null;
            var t = path == "" ? root : root.Find(path);
            return t == null ? null : t.GetComponent(Il2CppType.Of<T>())?.Cast<T>();
        }

        static bool Is(UnityEngine.Object a, UnityEngine.Object b) => a != null && b != null && a.Pointer == b.Pointer;

        internal static void Remove(int k)
        {
            var a = areas[k];
            areas[k] = null;
            if (a != null && Session.Alive(a.Rect)) UnityEngine.Object.Destroy(a.Rect.gameObject);
        }

        internal static void End()
        {
            // Player 1's texts back to the game's HUD, and the game's HUD back in view.
            var r0 = Session.Get(0);
            try
            {
                if (r0 != null && Session.Alive(r0.Ragdoll) && p1Speed != null) r0.Ragdoll.speedText = p1Speed;
                var s = r0?.Spawner;
                if (s != null && Session.Alive(s))
                {
                    if (p1Title != null) s.spawnTitleText = p1Title;
                    if (p1Name != null) s.spawnNameText = p1Name;
                    if (p1Direction != null) s.spawnDirectionText = p1Direction;
                    if (p1SpawnSpeed != null) s.spawnSpeedText = p1SpawnSpeed;
                }
            }
            catch (Exception e) { Plugin.L.LogWarning("couldn't give player 1 the game's HUD back: " + e.Message); }
            if (speed0 != null && Session.Alive(speed0)) speed0.transform.localScale = speed0Scale == Vector3.zero ? Vector3.one : speed0Scale;
            if (spawn0 != null && Session.Alive(spawn0)) spawn0.transform.localScale = spawn0Scale == Vector3.zero ? Vector3.one : spawn0Scale;
            if (tricks0 != null && Session.Alive(tricks0)) tricks0.transform.localScale = tricks0Scale == Vector3.zero ? Vector3.one : tricks0Scale;
            tricks0 = null;
            for (int k = 0; k < Max; k++) areas[k] = null;
            if (canvas != null && Session.Alive(canvas)) UnityEngine.Object.Destroy(canvas);
            canvas = null; root = null; hint = null; blank = null;
            speed0 = spawn0 = overlay = null;
            p1Speed = p1Title = p1Name = null; p1Direction = p1SpawnSpeed = null;
        }
    }
}
