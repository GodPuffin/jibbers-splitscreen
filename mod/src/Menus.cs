// Each joined player's own menu, in their part of the screen, with two tabs: their saved characters to play as
// (Characters) and their saved outfits to wear (Gear), each ending with leaving the game. Left and right switch tabs;
// picking a character or outfit puts it on and leaves the menu open, so a player can pick both; B (Backspace on the
// keyboard) closes it. It opens when they join and when they press Back/View (Backspace when the keyboard drives them),
// and their rider gets no input while it's open. Player 1 has the game's own menus.
//
// A gamepad player's menu reads their UI actions (Controllers turns their UI maps on while it's open); the keyboard
// player's reads keys directly, as the game's input context owns the keyboard's maps.
using System;
using System.Collections.Generic;
using System.Text;
using Il2CppInterop.Runtime;
using Rewired;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace JibbersSplitscreen
{
    internal static class Menus
    {
        const int Max = RiderStatics.Max;
        const int Rows = 8;
        const int CharacterTab = 0, OutfitTab = 1;
        static readonly string[] TabNames = { "CHARACTER", "OUTFIT" };

        sealed class Menu
        {
            internal int Rider;
            internal RectTransform Panel;
            internal TMP_Text Title, List, Help;
            // Per tab: the items (characters, outfits) and the selected row.
            internal readonly List<(object item, string name)>[] Items = new List<(object, string)>[2];
            internal readonly int[] Selected = new int[2];
            internal int Tab;
            internal float OpenedAt;
            internal bool Keyboard;
        }

        static readonly Menu[] menus = new Menu[Max];
        static readonly float[] closedAt = new float[Max];
        static bool actionsChecked, hasSelect, hasTabs;

        internal static bool IsOpen(int k) => k >= 0 && k < Max && menus[k] != null;

        internal static void OpenPicker(int k) => Open(k);

        // What player k has now on a tab: their character or their outfit.
        static bool Current(int k, int tab, object item) =>
            tab == CharacterTab ? Characters.Same(item, Characters.Playing(k)) : Gear.Same(item, Gear.Wearing[k]);

        static void Open(int k)
        {
            if (k < 1 || IsOpen(k) || !Session.Has(k)) return;
            var area = Hud.AreaOf(k);
            if (area == null || !Session.Alive(area)) { Plugin.L.LogWarning($"player {k + 1} has no part of the screen to show a menu in"); return; }
            var m = new Menu { Rider = k, OpenedAt = Time.unscaledTime };
            m.Items[CharacterTab] = Characters.Saved();
            m.Items[OutfitTab] = Gear.SavedOutfits();
            for (int t = 0; t < 2; t++)
                for (int i = 0; i < m.Items[t].Count; i++) if (Current(k, t, m.Items[t][i].item)) m.Selected[t] = i;
            m.Tab = m.Items[CharacterTab].Count > 0 ? CharacterTab : OutfitTab;

            var go = new GameObject($"Menu(P{k + 1})");
            m.Panel = go.AddComponent(Il2CppType.Of<RectTransform>()).Cast<RectTransform>();
            m.Panel.SetParent(area, false);
            m.Panel.anchorMin = m.Panel.anchorMax = m.Panel.pivot = new Vector2(0.5f, 0.5f);
            // As tall as the longer tab, so it doesn't change size when the tab does.
            int rows = Mathf.Min(Rows, Mathf.Max(m.Items[0].Count, m.Items[1].Count) + 1);
            m.Panel.sizeDelta = new Vector2(560, 150 + rows * 42 + 60);
            var bg = go.AddComponent(Il2CppType.Of<Image>()).Cast<Image>();
            bg.color = new Color(0.05f, 0.06f, 0.09f, 0.86f);
            bg.raycastTarget = false;

            m.Title = Text(m.Panel, 36, TextAlignmentOptions.Top, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -24), 110);
            m.List = Text(m.Panel, 32, TextAlignmentOptions.TopLeft, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -140), rows * 42);
            m.Help = Text(m.Panel, 22, TextAlignmentOptions.Bottom, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 18), 40);
            if (m.List == null) { UnityEngine.Object.Destroy(go); Plugin.L.LogWarning($"couldn't build player {k + 1}'s menu (no text to copy)"); return; }
            m.List.richText = true;
            menus[k] = m;
            InputRouter.Blocked[k] = true;
            Render(m);
            Plugin.L.LogInfo($"player {k + 1}'s menu is open ({m.Items[CharacterTab].Count} saved characters, {m.Items[OutfitTab].Count} saved outfits)");
        }

        static TMP_Text Text(RectTransform parent, float size, TextAlignmentOptions align, Vector2 anchorMin, Vector2 anchorMax, Vector2 offset, float height)
        {
            var t = Hud.NewText(parent, "", size, Color.white, align);
            if (t == null) return null;
            var rt = t.rectTransform;
            rt.anchorMin = anchorMin; rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(0.5f, anchorMin.y);
            rt.sizeDelta = new Vector2(-Mathf.Abs(offset.x) * 2, height);
            rt.anchoredPosition = new Vector2(0, offset.y);
            return t;
        }

        static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        static void Render(Menu m)
        {
            int k = m.Rider;
            string color = Hex(Hud.Colors[k]);
            if (m.Title != null)
            {
                var tabs = new StringBuilder();
                for (int t = 0; t < 2; t++)
                {
                    if (t > 0) tabs.Append("<color=#5C6670>   |   </color>");
                    tabs.Append(t == m.Tab ? $"<color=#{color}>{TabNames[t]}</color>" : $"<color=#9AA3AD>{TabNames[t]}</color>");
                }
                m.Title.text = $"<color=#{color}>PLAYER {k + 1}</color>\n<size=70%>{tabs}</size>";
            }
            var items = m.Items[m.Tab];
            int count = items.Count + 1;
            int selected = m.Selected[m.Tab];
            int first = Mathf.Clamp(selected - Rows / 2, 0, Mathf.Max(0, count - Rows));
            string mark = m.Tab == CharacterTab ? "current" : "wearing";
            var sb = new StringBuilder();
            for (int i = first; i < Mathf.Min(count, first + Rows); i++)
            {
                bool leave = i == items.Count;
                string name = leave ? "Leave game" : items[i].name;
                string note = !leave && Current(k, m.Tab, items[i].item) ? $" <size=65%><color=#9AA3AD>{mark}</color></size>" : "";
                if (i == selected) sb.Append($"<color=#{color}>> {name}</color>{note}\n");
                else sb.Append($"<color=#{(leave ? "C8CDD2" : "FFFFFF")}>  {name}</color>{note}\n");
            }
            if (m.List != null) m.List.text = sb.ToString();
            if (m.Help != null)
                m.Help.text = m.Keyboard ? "<color=#9AA3AD>Arrows: choose, tab   Enter: pick   Backspace: done</color>"
                                         : "<color=#9AA3AD>D-pad: choose, switch tab   A: pick   B: done</color>";
        }

        internal static void Frame()
        {
            CheckActions();
            for (int k = 1; k < Max; k++)
            {
                var m = menus[k];
                if (!Session.Has(k)) { if (m != null) Close(k); continue; }
                int pid = InputRouter.PlayerFor(k);
                var input = Read(pid, m != null);
                if (m == null)
                {
                    // Not straight after closing, or the button that closed it opens it again.
                    if (input.open && Time.unscaledTime - closedAt[k] > 0.3f && !Session.InSelector(k)) Open(k);
                    continue;
                }
                if (m.Keyboard != (pid == 0)) { m.Keyboard = pid == 0; Render(m); }
                if (m.Panel == null || !Session.Alive(m.Panel)) { Close(k); continue; }
                if (Time.unscaledTime - m.OpenedAt < 0.25f) continue;
                int count = m.Items[m.Tab].Count + 1;
                if (input.left || input.right) { m.Tab = 1 - m.Tab; Render(m); continue; }
                if (input.up) { m.Selected[m.Tab] = (m.Selected[m.Tab] + count - 1) % count; Render(m); }
                if (input.down) { m.Selected[m.Tab] = (m.Selected[m.Tab] + 1) % count; Render(m); }
                if (input.select) Choose(k, m);
                else if (input.back) Close(k);
            }
        }

        static void Choose(int k, Menu m)
        {
            var items = m.Items[m.Tab];
            int i = m.Selected[m.Tab];
            if (i >= items.Count)
            {
                Close(k);
                Plugin.L.LogInfo($"player {k + 1} chose to leave");
                Session.RequestLeave(k);
                return;
            }
            var item = items[i].item;
            // Never put on what they already have: the cloth simulation doesn't rebuild a garment mesh it shares with
            // another player for the outfit it already wears.
            if (!Current(k, m.Tab, item))
            {
                if (m.Tab == CharacterTab) Characters.Become(k, item);
                else Gear.Wear(k, item);
            }
            Render(m);
        }

        internal static void Close(int k)
        {
            var m = menus[k];
            menus[k] = null;
            if (k >= 0 && k < Max) { InputRouter.Blocked[k] = false; closedAt[k] = Time.unscaledTime; }
            if (m?.Panel != null && Session.Alive(m.Panel)) UnityEngine.Object.Destroy(m.Panel.gameObject);
        }

        internal static void End()
        {
            for (int k = 0; k < Max; k++) Close(k);
        }

        struct Input { internal bool up, down, left, right, select, back, open; }

        static Input Read(int pid, bool open)
        {
            var i = new Input();
            if (!ReInput.isReady) return i;
            if (pid == 0)
            {
                var kb = ReInput.controllers.Keyboard;
                if (kb == null) return i;
                i.up = kb.GetKeyDown(KeyboardKeyCode.UpArrow) || kb.GetKeyDown(KeyboardKeyCode.W);
                i.down = kb.GetKeyDown(KeyboardKeyCode.DownArrow) || kb.GetKeyDown(KeyboardKeyCode.S);
                i.left = kb.GetKeyDown(KeyboardKeyCode.LeftArrow) || kb.GetKeyDown(KeyboardKeyCode.A);
                i.right = kb.GetKeyDown(KeyboardKeyCode.RightArrow) || kb.GetKeyDown(KeyboardKeyCode.D);
                i.select = kb.GetKeyDown(KeyboardKeyCode.Return) || kb.GetKeyDown(KeyboardKeyCode.KeypadEnter) || kb.GetKeyDown(KeyboardKeyCode.Space);
                // Backspace as well as Esc: the game's pause menu also hears Esc (on player 1's screen).
                i.back = kb.GetKeyDown(KeyboardKeyCode.Escape) || kb.GetKeyDown(KeyboardKeyCode.Backspace);
                i.open = i.back;
                return i;
            }
            if (pid >= ReInput.players.playerCount) return i;
            var p = ReInput.players.GetPlayer(pid);
            if (p == null) return i;
            if (!open)
            {
                i.open = hasSelect && p.GetButtonDown("Select");
                return i;
            }
            i.up = Down(p, "UI Up");
            i.down = Down(p, "UI Down");
            // The D-pad, or the bumpers.
            i.left = Down(p, "UI Left") || (hasTabs && Down(p, "UI TabLeft"));
            i.right = Down(p, "UI Right") || (hasTabs && Down(p, "UI TabRight"));
            i.select = Down(p, "UI Select") || Down(p, "UI Submit");
            i.back = Down(p, "UI Back") || (hasSelect && p.GetButtonDown("Select"));
            return i;
        }

        static bool Down(Player p, string action)
        {
            try { return p.GetButtonDown(action); } catch { return false; }
        }

        // Once: the actions the menus read exist in this game's input setup.
        static void CheckActions()
        {
            if (actionsChecked || !ReInput.isReady) return;
            actionsChecked = true;
            hasSelect = ReInput.mapping.GetAction("Select") != null;
            hasTabs = ReInput.mapping.GetAction("UI TabLeft") != null && ReInput.mapping.GetAction("UI TabRight") != null;
            var missing = new List<string>();
            foreach (var a in new[] { "Select", "UI Up", "UI Down", "UI Left", "UI Right", "UI Select", "UI Back" })
                if (ReInput.mapping.GetAction(a) == null) missing.Add(a);
            if (missing.Count > 0) Plugin.L.LogWarning($"input actions not found: {string.Join(", ", missing)}; gamepad players' menus may not open or respond");
        }
    }
}
