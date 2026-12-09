// Each player's own button prompts and skis menu.
//
// - The grab prompt (WorldPrompt: the button hint over a lift seat, a T-bar or a pair of skis) is made by each rider's
//   Grabber for itself, at the top of the scene. It turns and scales towards a camera that it looks up in the game's
//   service registry when it starts. That happens outside any rider's code, so every prompt turned towards player 1's
//   camera. Its button glyph (Rewired's UnityUIPlayerControllerElementGlyph, which the Grabber switches between the
//   left and right grab actions) showed Rewired player 0's controls. Each rider's prompt now gets its own camera
//   (WorldPrompt's one Transform field), and its glyph (WorldPrompt's one field of that type) gets the rider's Rewired
//   player in Rewired's own _playerId field, checked each frame. Player 1's too: while another player has the
//   keyboard, player 1 is another Rewired player, and their glyph goes back to player 0 when the session ends.
//   (WorldPrompt's one void(int) method sets the glyph's action, not its player: the Grabber calls it every frame.)
//
// - Button glyphs in texts name Rewired player 0 (`<rewiredElement playerId=0 ...>`); these texts are the skis menu and
//   the lift seat prompt. They now name the rider's player. The tags come from one helper on the input class, found by
//   its signature (static, three strings in and one out); a postfix renames them while a rider's code runs. The texts
//   are set through another helper there (static, a TMP_Text and a string), which adds Rewired's glyph component; a
//   prefix there renames the tags for the rider whose text it is (the rider whose code runs, else the rider the text
//   sits under), in case the tags were built outside that rider's code.
//
// - The skis menu (taking skis and poles off and putting them on) and the lift seat prompt (sit down, get off, POV) are
//   each on a canvas over the whole screen, which each rider's part makes under its rider. The skis menu is the ski and
//   pole part's field of the menu type (the type with the static helpers Shape, Text and Stretch). The seat prompt is
//   the one text field of the lift seat part (kb in build 27195833: once thought to be a knockout camera), the part
//   holding a seat carrier (the type with the static list WithSeats). The canvas's contents go in a frame that covers
//   the rider's part of the screen, shrunk in a half or a quarter like the trick announcer copies (Hud). The game shows
//   and hides each through its parent, which is now the frame. If the game makes a new one, that one is framed too.
//   When the session ends, player 1's go back on their canvas.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Rewired.Glyphs.UnityUI;
using Il2CppInterop.Runtime.InteropTypes;
using TMPro;
using UnityEngine;

namespace JibbersSplitscreen
{
    internal static class Prompts
    {
        const int Max = RiderStatics.Max;
        const BindingFlags I = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        const BindingFlags S = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        // The grab prompt: the Grabber's prompt field, and the prompt's camera and glyph fields.
        static PropertyInfo promptOf, promptCamera, promptGlyph;
        // Where those fields sit, to compare them each frame without making wrappers (-1: through the properties), and
        // where the glyph keeps its Rewired player (-1: unknown, the glyph is left alone).
        static int promptOffset = -1, cameraOffset = -1, glyphOffset = -1, glyphPlayerOffset = -1;
        static readonly Grabber[] grabbers = new Grabber[Max];
        static readonly WorldPrompt[] prompts = new WorldPrompt[Max];
        static readonly Transform[] cameras = new Transform[Max];

        // A menu or text that a rider part puts on a screen-wide canvas of its own: the rider part type that holds it, its
        // field there, and each rider's part, frame and refused item.
        sealed class Overlay
        {
            internal string Name;
            internal Func<Type, List<PropertyInfo>> FieldsOf;
            internal Type Part;
            internal PropertyInfo Field;
            internal int Offset = -1;
            internal bool Searched;
            internal float NextSearch;
            internal readonly Il2CppObjectBase[] Parts = new Il2CppObjectBase[Max];
            internal readonly IntPtr[] Refused = new IntPtr[Max];
            internal readonly Framed[] Framed = new Framed[Max];
        }

        sealed class Framed
        {
            internal RectTransform Frame, Canvas;
            // The menu or text it holds.
            internal IntPtr Item;
        }

        static readonly Overlay[] overlays =
        {
            new Overlay { Name = "skis menu", FieldsOf = SkisMenuFields },
            new Overlay { Name = "lift seat prompt", FieldsOf = SeatPromptFields },
        };
        static readonly HashSet<string> logged = new HashSet<string>();

        internal static void Install()
        {
            try
            {
                foreach (var p in typeof(Grabber).GetProperties(I))
                    if (p.PropertyType == typeof(WorldPrompt) && Refs.HasNativeField(p)) { promptOf = p; break; }
                var cams = new List<PropertyInfo>();
                foreach (var p in typeof(WorldPrompt).GetProperties(I))
                    if (p.PropertyType == typeof(Transform) && Refs.HasNativeField(p)) cams.Add(p);
                var glyphs = new List<PropertyInfo>();
                foreach (var p in typeof(WorldPrompt).GetProperties(I))
                    if (p.PropertyType == typeof(UnityUIPlayerControllerElementGlyph) && Refs.HasNativeField(p)) glyphs.Add(p);
                // Rewired's own serialized field, behind its playerId property.
                var glyphPlayer = typeof(UnityUIPlayerControllerElementGlyph).GetProperty("_playerId", I);
                if (promptOf == null) Plugin.L.LogWarning("can't find the Grabber's grab prompt; every player's grab prompt faces player 1 and shows player 1's controls");
                if (cams.Count == 1) promptCamera = cams[0];
                else Plugin.L.LogWarning($"can't tell which WorldPrompt field is its camera ({cams.Count} candidates); every player's grab prompt faces player 1's camera");
                if (glyphs.Count == 1) promptGlyph = glyphs[0];
                else Plugin.L.LogWarning($"can't tell which WorldPrompt field is its button glyph ({glyphs.Count} candidates); every player's grab prompt shows player 1's controls");
                promptOffset = Refs.InstanceOffset(promptOf);
                cameraOffset = Refs.InstanceOffset(promptCamera);
                glyphOffset = Refs.InstanceOffset(promptGlyph);
                if (glyphPlayer != null && glyphPlayer.PropertyType == typeof(int) && Refs.HasNativeField(glyphPlayer)) glyphPlayerOffset = Refs.InstanceOffset(glyphPlayer);
                if (promptGlyph != null && glyphPlayerOffset < 0)
                    Plugin.L.LogWarning("can't find the player field (_playerId) of Rewired's UnityUIPlayerControllerElementGlyph; every player's grab prompt shows player 1's controls");
            }
            catch (Exception e) { Plugin.L.LogWarning("couldn't look at the grab prompt: " + e.Message); }
            InstallGlyphTags(false);
        }

        // At load, and again in the first session if the game's input class couldn't be found at load.
        static bool glyphsTried;

        static void InstallGlyphTags(bool late)
        {
            const string limitation = "button glyphs in the skis menu show player 1's controls for every player";
            try
            {
                var helper = InputRouter.Resolve() ? InputRouter.HelperType : null;
                if (helper == null)
                {
                    if (late) { glyphsTried = true; Plugin.L.LogWarning("can't find the game's input class; " + limitation); }
                    return;
                }
                glyphsTried = true;
                var found = new List<MethodInfo>();
                foreach (var m in helper.GetMethods(S))
                {
                    var ps = m.GetParameters();
                    if (m.ReturnType == typeof(string) && ps.Length == 3 && Array.TrueForAll(ps, p => p.ParameterType == typeof(string))) found.Add(m);
                }
                if (found.Count != 1) { Plugin.L.LogWarning($"can't tell which {helper.Name} method builds button glyph tags ({found.Count} candidates); {limitation}"); return; }
                if (!InputRouter.ClaimCode(found[0])) { Plugin.L.LogWarning($"{helper.Name}.{found[0].Name} shares code with a method already patched; {limitation}"); return; }
                Plugin.Patcher.Patch(found[0], postfix: new HarmonyMethod(typeof(Prompts), nameof(AfterGlyphTag)));
                Plugin.L.LogInfo($"prompts: {helper.Name}.{found[0].Name} builds button glyph tags; in a joined player's code they name that player");
                InstallSetText(helper);
            }
            catch (Exception e)
            {
                if (!late && !glyphsTried) return;
                glyphsTried = true;
                Plugin.L.LogWarning($"couldn't hook the button glyph tags: {e.Message}; {limitation}");
            }
        }

        // The texts are set through the input class's one static method taking a TMP_Text and a string.
        static void InstallSetText(Type helper)
        {
            const string limitation = "button glyphs in texts made outside a joined player's code show player 1's controls";
            try
            {
                var found = new List<MethodInfo>();
                foreach (var m in helper.GetMethods(S))
                {
                    var ps = m.GetParameters();
                    if (ps.Length == 2 && ps[0].ParameterType == typeof(TMP_Text) && ps[1].ParameterType == typeof(string)) found.Add(m);
                }
                if (found.Count != 1) { Plugin.L.LogWarning($"can't tell which {helper.Name} method sets texts with glyphs ({found.Count} candidates); {limitation}"); return; }
                if (!InputRouter.ClaimCode(found[0])) { Plugin.L.LogWarning($"{helper.Name}.{found[0].Name} shares code with a method already patched; {limitation}"); return; }
                Plugin.Patcher.Patch(found[0], prefix: new HarmonyMethod(typeof(Prompts), nameof(BeforeSetText)));
                Plugin.L.LogInfo($"prompts: {helper.Name}.{found[0].Name} sets texts with button glyphs; a text under a joined player names that player");
            }
            catch (Exception e) { Plugin.L.LogWarning($"couldn't hook the texts with button glyphs: {e.Message}; {limitation}"); }
        }

        // Finds each overlay's field among player 1's rider parts. The parts that hold them are added while playing, so
        // this looks again every few seconds until each is there.
        static void FindOverlays(Transform root0)
        {
            List<Type> types = null;
            for (int i = 0; i < overlays.Length; i++)
            {
                var o = overlays[i];
                if (o.Searched || Time.realtimeSinceStartup < o.NextSearch) continue;
                o.NextSearch = Time.realtimeSinceStartup + 3f;
                try
                {
                    if (types == null) types = Refs.GameTypesOn(root0);
                    var found = new List<(Type part, PropertyInfo field)>();
                    foreach (var t in types)
                        foreach (var p in o.FieldsOf(t)) found.Add((t, p));
                    if (found.Count == 0) { Once($"none{i}", $"player 1's rider has no part holding a {o.Name} yet; looking again every few seconds"); continue; }
                    o.Searched = true;
                    if (found.Count > 1) Plugin.L.LogWarning($"more than one field holds a {o.Name} ({string.Join(", ", found.ConvertAll(f => f.part.Name + "." + f.field.Name))}); using the first");
                    (o.Part, o.Field) = found[0];
                    o.Offset = Refs.InstanceOffset(o.Field);
                    Plugin.L.LogInfo($"prompts: {o.Part.Name}.{o.Field.Name} is a rider's {o.Name} ({o.Field.PropertyType.Name}); it goes in that rider's part of the screen");
                }
                catch (Exception e) { o.Searched = true; Plugin.L.LogWarning($"couldn't find the {o.Name}: {e.Message}; it stays in the middle of the screen"); }
            }
        }

        static List<PropertyInfo> SkisMenuFields(Type t)
        {
            var list = new List<PropertyInfo>();
            foreach (var p in t.GetProperties(I))
                if (typeof(MonoBehaviour).IsAssignableFrom(p.PropertyType) && IsMenuType(p.PropertyType) && Refs.HasNativeField(p)) list.Add(p);
            return list;
        }

        // The lift seat part holds a seat carrier (the type with the static list WithSeats) and one text, its prompt.
        static List<PropertyInfo> SeatPromptFields(Type t)
        {
            var list = new List<PropertyInfo>();
            var texts = new List<PropertyInfo>();
            bool seats = false;
            foreach (var p in t.GetProperties(I))
            {
                if (!Refs.HasNativeField(p)) continue;
                if (typeof(TMP_Text).IsAssignableFrom(p.PropertyType)) texts.Add(p);
                else if (p.PropertyType.GetProperty("WithSeats", S) != null) seats = true;
            }
            if (seats && texts.Count == 1) list.Add(texts[0]);
            return list;
        }

        static bool IsMenuType(Type t)
        {
            bool shape = false, text = false, stretch = false;
            foreach (var m in t.GetMethods(S))
            {
                if (m.Name == "Shape") shape = true;
                else if (m.Name == "Text") text = true;
                else if (m.Name == "Stretch") stretch = true;
            }
            return shape && text && stretch;
        }

        // Once per frame during a session, after the HUD.
        internal static void Frame()
        {
            if (!glyphsTried) InstallGlyphTags(true);
            // Overlays are framed only once someone has joined; frames made then stay and follow the layout.
            bool any = Session.Shared, searching = false;
            foreach (var o in overlays)
            {
                if (!o.Searched) searching = true;
                if (!any) foreach (var f in o.Framed) if (f != null) { any = true; break; }
            }
            if (Session.Shared && searching) FindOverlays(Session.Root0);
            Rect[] rects = null;
            int shown = 0;
            if (any)
            {
                rects = Session.Screens().byRider;
                foreach (var v in rects) if (v.width > 0) shown++;
            }
            for (int k = 0; k < Max; k++)
            {
                var r = Session.Get(k);
                if (r == null || (k > 0 && !Session.Has(k)) || !Refs.Alive(r.Root)) continue;
                try { Prompt(k, r); }
                catch (Exception e) { Once($"prompt{k}", $"player {k + 1}'s grab prompt: {e.Message}", true); }
                if (rects == null) continue;
                for (int i = 0; i < overlays.Length; i++)
                {
                    if (overlays[i].Field == null) continue;
                    try { FrameOverlay(overlays[i], k, r, rects[k], shown); }
                    catch (Exception e) { Once($"overlay{i}|{k}", $"player {k + 1}'s {overlays[i].Name}: {e.Message}", true); }
                }
            }
        }

        // ------------------------------------------------------------ grab prompt

        static void Prompt(int k, Session.Rider r)
        {
            if (promptOf == null) return;
            var g = grabbers[k];
            if (!Refs.Alive(g))
            {
                g = grabbers[k] = r.Root.GetComponent(Il2CppType.Of<Grabber>())?.Cast<Grabber>();
                if (g == null) return;
            }
            // The same prompt as last frame unless the Grabber's field changed: no wrapper made.
            var prompt = prompts[k];
            IntPtr promptNow = promptOffset >= 0 ? Refs.ReadRef(g, promptOffset) : IntPtr.Zero;
            if (prompt == null || promptOffset < 0 || prompt.Pointer != promptNow)
                prompt = prompts[k] = promptOf.GetValue(g) as WorldPrompt;
            if (!Refs.Alive(prompt)) return;
            // Player 1's prompt already faces player 1's camera (whatever transform the game picked for it).
            if (k > 0 && promptCamera != null && Refs.Alive(r.Cam))
            {
                var want = cameras[k];
                if (!Refs.Alive(want)) want = cameras[k] = r.Cam.transform;
                IntPtr now = cameraOffset >= 0 ? Refs.ReadRef(prompt, cameraOffset) : Refs.PtrOf(promptCamera.GetValue(prompt));
                if (now != want.Pointer)
                {
                    promptCamera.SetValue(prompt, want);
                    Once($"camera{k}", $"player {k + 1}'s grab prompt faces their own camera (it faced player 1's)");
                }
            }
            int player = InputRouter.PlayerFor(k);
            int was = GlyphPlayer(prompt, player);
            if (was >= 0 && k > 0) Once($"glyph{k}|{player}", $"player {k + 1}'s grab prompt shows Rewired player {player}'s controls (it showed player {was}'s)");
        }

        // Makes the prompt's glyph show Rewired player `player`'s buttons; returns the player it showed before, or -1 if
        // nothing changed. Read and written raw each frame: an int compare, no wrapper. The game never sets the glyph's
        // player, so it stays once written.
        static unsafe int GlyphPlayer(WorldPrompt prompt, int player)
        {
            if (glyphPlayerOffset < 0) return -1;
            IntPtr glyph = glyphOffset >= 0 ? Refs.ReadRef(prompt, glyphOffset) : Refs.PtrOf(promptGlyph.GetValue(prompt));
            if (glyph == IntPtr.Zero) return -1;
            int* at = (int*)(glyph + glyphPlayerOffset);
            if (*at == player) return -1;
            int was = *at;
            *at = player;
            return was;
        }

        // ------------------------------------------------------------ glyph tags

        static readonly Regex tagWithPlayer = new Regex(@"(<rewiredElement\b[^>]*?\bplayerId\s*=\s*)""?\d+""?", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        static readonly Regex tagWithoutPlayer = new Regex(@"<(rewiredElement)\b(?![^>]*\bplayerId\s*=)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        public static void AfterGlyphTag(ref string __result)
        {
            int k = InputRouter.Current;
            if (k < 0 || __result == null) return;
            int player = InputRouter.PlayerFor(k);
            if (player == 0) return;
            try
            {
                var s = WithPlayer(__result, player);
                if (ReferenceEquals(s, __result)) return;
                __result = s;
                Once($"tags{k}|{player}", $"button glyphs in player {k + 1}'s texts show Rewired player {player}'s controls");
            }
            catch (Exception e) { Once("tags", "couldn't change a button glyph tag: " + e.Message, true); }
        }

        // A text set through the game's helper: its tags name the player whose code runs, else the rider it sits under.
        public static void BeforeSetText(TMP_Text __0, ref string __1)
        {
            if (__0 == null || __1 == null || !Session.Shared || __1.IndexOf("rewiredElement", StringComparison.OrdinalIgnoreCase) < 0) return;
            try
            {
                int k = InputRouter.Current;
                if (k < 0) k = RiderUnder(__0.transform);
                if (k < 0) return;
                int player = InputRouter.PlayerFor(k);
                if (player == 0) return;
                var s = WithPlayer(__1, player);
                if (ReferenceEquals(s, __1)) return;
                __1 = s;
                Once($"set{k}|{player}", $"button glyphs in a text under player {k + 1} show Rewired player {player}'s controls");
            }
            catch (Exception e) { Once("set", "couldn't change a text's button glyph tags: " + e.Message, true); }
        }

        // The rider a transform sits under (in their part of the screen or under their rider), or -1.
        static int RiderUnder(Transform t)
        {
            for (int depth = 0; t != null && depth < 32; depth++, t = t.parent)
            {
                var p = t.Pointer;
                for (int k = 0; k < Max; k++)
                {
                    var r = Session.Get(k);
                    if (r != null && (k == 0 || Session.Has(k)) && Refs.Alive(r.Root) && r.Root.Pointer == p) return k;
                }
            }
            return -1;
        }

        // The text with every glyph tag naming `player`; the same string if nothing changed.
        internal static string WithPlayer(string s, int player)
        {
            if (s.IndexOf("rewiredElement", StringComparison.OrdinalIgnoreCase) < 0) return s;
            var id = player.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var r = tagWithPlayer.Replace(s, m => m.Groups[1].Value + id);
            r = tagWithoutPlayer.Replace(r, m => "<" + m.Groups[1].Value + " playerId=" + id);
            return r == s ? s : r;
        }

        // ------------------------------------------------------------ skis menu and seat prompt

        static void FrameOverlay(Overlay o, int k, Session.Rider r, Rect view, int shown)
        {
            var part = o.Parts[k];
            if (!Refs.Alive(part))
            {
                part = o.Parts[k] = null;
                var c = r.Root.GetComponent(Il2CppType.From(o.Part));
                if (c != null) part = o.Parts[k] = (Il2CppObjectBase)Activator.CreateInstance(o.Part, c.Pointer);
            }
            // The item the part holds now, read raw: no wrapper unless it changed.
            IntPtr now = part == null ? IntPtr.Zero : o.Offset >= 0 ? Refs.ReadRef(part, o.Offset) : Refs.PtrOf(o.Field.GetValue(part));
            var f = o.Framed[k];
            if (f != null && (!Refs.Alive(f.Frame) || !Refs.Alive(f.Canvas) || (now != IntPtr.Zero && now != f.Item)))
            {
                // The game takes its menu down by destroying the menu's parent, which is the frame now: the empty
                // canvas is left over, so it goes too. A new item from the game leaves the old frame to the game.
                if (!Refs.Alive(f.Frame) && Refs.Alive(f.Canvas) && f.Canvas.childCount == 0) UnityEngine.Object.Destroy(f.Canvas.gameObject);
                f = o.Framed[k] = null;
                o.Refused[k] = IntPtr.Zero;
            }
            if (f == null)
            {
                if (!Session.Shared || part == null || now == IntPtr.Zero || now == o.Refused[k]) return;
                var item = o.Field.GetValue(part) as Component;
                if (!Refs.Alive(item)) return;
                // Whatever goes wrong, an item is wrapped at most once.
                o.Refused[k] = now;
                f = o.Framed[k] = Wrap(o, k, item);
                if (f == null) return;
                f.Item = now;
            }
            Place(f, view, shown);
        }

        // Puts the canvas's contents in a frame, which the game now shows and hides instead of the canvas.
        static Framed Wrap(Overlay o, int k, Component menu)
        {
            var holder = menu.transform.parent;
            var canvas = holder == null ? null : holder.GetComponent(Il2CppType.Of<Canvas>())?.Cast<Canvas>();
            if (canvas == null || !canvas.isRootCanvas || canvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                Once($"refused{o.Name}|{k}", $"player {k + 1}'s {o.Name} isn't on a screen-wide canvas of its own; it stays where the game puts it");
                return null;
            }
            var canvasRect = holder.TryCast<RectTransform>();
            if (canvasRect == null) return null;
            var go = new GameObject($"Splitscreen view (P{k + 1})");
            var contents = new List<Transform>();
            try
            {
                go.layer = holder.gameObject.layer;
                var frame = go.AddComponent(Il2CppType.Of<RectTransform>()).Cast<RectTransform>();
                frame.SetParent(holder, false);
                frame.anchorMin = frame.anchorMax = frame.pivot = new Vector2(0.5f, 0.5f);
                frame.anchoredPosition = Vector2.zero;
                for (int i = 0; i < holder.childCount; i++)
                {
                    var c = holder.GetChild(i);
                    if (c.Pointer != frame.Pointer) contents.Add(c);
                }
                foreach (var c in contents) c.SetParent(frame, false);
                bool visible = holder.gameObject.activeSelf;
                go.SetActive(visible);
                if (!visible) holder.gameObject.SetActive(true);
                Once($"framed{o.Name}|{k}", $"player {k + 1}'s {o.Name} sits in their part of the screen");
                return new Framed { Frame = frame, Canvas = canvasRect };
            }
            catch
            {
                // Back as it was: the contents on the canvas, no frame.
                foreach (var c in contents) try { if (Refs.Alive(c)) c.SetParent(holder, false); } catch { }
                UnityEngine.Object.Destroy(go);
                throw;
            }
        }

        // The frame covers the rider's view; its contents lay out as on a screen the view's shape, shrunk like the HUD.
        static void Place(Framed f, Rect view, int shown)
        {
            if (view.width <= 0) return;
            var canvasSize = f.Canvas.rect.size;
            float s = shown <= 1 ? 1f : shown == 2 ? 0.7f : 0.6f;
            var centre = view.center;
            var size = new Vector2(view.width * canvasSize.x / s, view.height * canvasSize.y / s);
            var scale = new Vector3(s, s, 1);
            var rt = f.Frame;
            if (rt.anchorMin != centre) rt.anchorMin = centre;
            if (rt.anchorMax != centre) rt.anchorMax = centre;
            if (rt.sizeDelta != size) rt.sizeDelta = size;
            if (rt.anchoredPosition != Vector2.zero) rt.anchoredPosition = Vector2.zero;
            if (rt.localScale != scale) rt.localScale = scale;
        }

        // Puts a menu back on its canvas, showing or hiding the canvas as the frame was.
        static void Unwrap(Framed f)
        {
            var holder = f.Canvas.transform;
            var contents = new List<Transform>();
            for (int i = 0; i < f.Frame.childCount; i++) contents.Add(f.Frame.GetChild(i));
            foreach (var c in contents) c.SetParent(holder, false);
            bool visible = f.Frame.gameObject.activeSelf;
            if (holder.gameObject.activeSelf != visible) holder.gameObject.SetActive(visible);
            UnityEngine.Object.Destroy(f.Frame.gameObject);
        }

        // ------------------------------------------------------------ session

        // Rider k is about to go, and its camera with it: if its prompt outlives it, it faces player 1's camera.
        internal static void Leave(int k)
        {
            try { FaceFirstCamera(k, k); }
            catch (Exception e) { Plugin.L.LogWarning($"couldn't turn player {k + 1}'s grab prompt back to player 1's camera: {e.Message}"); }
            Forget(k);
        }

        static void Forget(int k)
        {
            grabbers[k] = null;
            prompts[k] = null;
            cameras[k] = null;
            foreach (var o in overlays)
            {
                o.Parts[k] = null;
                o.Refused[k] = IntPtr.Zero;
                o.Framed[k] = null;
            }
        }

        // At the end of a session, before the joined players' cameras go: their prompts face player 1's camera again.
        internal static void End()
        {
            try { FaceFirstCamera(); }
            catch (Exception e) { Plugin.L.LogWarning("couldn't turn the joined players' grab prompts back to player 1's camera: " + e.Message); }
            // Player 1's glyph showed another Rewired player's buttons while someone else had the keyboard.
            try { if (Refs.Alive(prompts[0])) GlyphPlayer(prompts[0], 0); }
            catch (Exception e) { Plugin.L.LogWarning("couldn't give player 1's grab prompt their own buttons back: " + e.Message); }
            for (int k = 0; k < Max; k++)
            {
                foreach (var o in overlays)
                {
                    var f = o.Framed[k];
                    if (f != null && Refs.Alive(f.Frame) && Refs.Alive(f.Canvas))
                        try { Unwrap(f); }
                        catch (Exception e) { Plugin.L.LogWarning($"couldn't put player {k + 1}'s {o.Name} back: {e.Message}"); }
                }
                Forget(k);
            }
        }

        // Turns the prompts of the joined riders from `from` on back to the camera player 1's prompt faces.
        static void FaceFirstCamera(int from = 1, int to = Max - 1)
        {
            if (promptOf == null || promptCamera == null) return;
            Transform first = null;
            if (Refs.Alive(grabbers[0]) && promptOf.GetValue(grabbers[0]) is WorldPrompt p0 && Refs.Alive(p0))
                first = promptCamera.GetValue(p0) as Transform;
            if (!Refs.Alive(first))
            {
                var r0 = Session.Get(0);
                if (r0 == null || !Refs.Alive(r0.Cam)) return;
                first = r0.Cam.transform;
            }
            for (int k = Math.Max(from, 1); k <= to; k++)
                if (Refs.Alive(grabbers[k]) && promptOf.GetValue(grabbers[k]) is WorldPrompt p && Refs.Alive(p))
                    promptCamera.SetValue(p, first);
        }

        static void Once(string key, string message, bool warning = false)
        {
            if (logged.Count >= 200 || !logged.Add(key)) return;
            if (warning) Plugin.L.LogWarning(message + " (logged once)");
            else Plugin.L.LogInfo(message + " (logged once)");
        }
    }
}
