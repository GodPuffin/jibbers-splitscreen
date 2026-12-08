// Each joined player's own menu, in their part of the screen: their saved outfits to wear, and leaving the game. It
// opens when they join and when they press Back/View (Backspace when the keyboard drives them), and their rider gets no
// input while it's open. Player 1 has the game's own menus.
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

        sealed class Menu
        {
            internal int Rider;
            internal bool AtJoin;
            internal RectTransform Panel;
            internal TMP_Text Title, List, Help;
            internal List<(object outfit, string name)> Outfits;
            internal int Selected;
            internal float OpenedAt;
            internal bool Keyboard;
        }

        static readonly Menu[] menus = new Menu[Max];
        static readonly float[] closedAt = new float[Max];
        static bool actionsChecked, hasSelect;

        internal static bool IsOpen(int k) => k >= 0 && k < Max && menus[k] != null;

        internal static void OpenPicker(int k) => Open(k, true);

        static void Open(int k, bool atJoin)
        {
            if (k < 1 || IsOpen(k) || !Session.Has(k)) return;
            var area = Hud.AreaOf(k);
            if (area == null || !Session.Alive(area)) { Plugin.L.LogWarning($"player {k + 1} has no part of the screen to show a menu in"); return; }
            var m = new Menu { Rider = k, AtJoin = atJoin, Outfits = Gear.SavedOutfits(), OpenedAt = Time.unscaledTime };
            m.Selected = 0;
            for (int i = 0; i < m.Outfits.Count; i++) if (Gear.Same(m.Outfits[i].outfit, Gear.Wearing[k])) m.Selected = i;

            var go = new GameObject($"Menu(P{k + 1})");
            m.Panel = go.AddComponent(Il2CppType.Of<RectTransform>()).Cast<RectTransform>();
            m.Panel.SetParent(area, false);
            m.Panel.anchorMin = m.Panel.anchorMax = m.Panel.pivot = new Vector2(0.5f, 0.5f);
            int rows = Mathf.Min(Rows, m.Outfits.Count + 1);
            m.Panel.sizeDelta = new Vector2(560, 150 + rows * 42 + 60);
            var bg = go.AddComponent(Il2CppType.Of<Image>()).Cast<Image>();
            bg.color = new Color(0.05f, 0.06f, 0.09f, 0.86f);
            bg.raycastTarget = false;

            m.Title = Text(m.Panel, 36, TextAlignmentOptions.Top, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -24), 110);
            m.List = Text(m.Panel, 32, TextAlignmentOptions.TopLeft, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -140), rows * 42);
            m.Help = Text(m.Panel, 22, TextAlignmentOptions.Bottom, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 18), 40);
            if (m.List == null) { UnityEngine.Object.Destroy(go); Plugin.L.LogWarning($"couldn't build player {k + 1}'s menu (no text to copy)"); return; }
            if (m.List != null) m.List.richText = true;
            menus[k] = m;
            InputRouter.Blocked[k] = true;
            Render(m);
            Plugin.L.LogInfo($"player {k + 1}'s menu is open ({m.Outfits.Count} saved outfits)");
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
                m.Title.text = $"<color=#{color}>PLAYER {k + 1}</color>\n<size=70%>{(m.AtJoin ? "Pick an outfit to ride in" : "Change outfit")}</size>";
            int count = m.Outfits.Count + 1;
            int first = Mathf.Clamp(m.Selected - Rows / 2, 0, Mathf.Max(0, count - Rows));
            var sb = new StringBuilder();
            for (int i = first; i < Mathf.Min(count, first + Rows); i++)
            {
                bool leave = i == m.Outfits.Count;
                string name = leave ? "Leave game" : m.Outfits[i].name;
                string note = !leave && Gear.Same(m.Outfits[i].outfit, Gear.Wearing[k]) ? " <size=65%><color=#9AA3AD>wearing</color></size>" : "";
                if (i == m.Selected) sb.Append($"<color=#{color}>> {name}</color>{note}\n");
                else sb.Append($"<color=#{(leave ? "C8CDD2" : "FFFFFF")}>  {name}</color>{note}\n");
            }
            if (m.List != null) m.List.text = sb.ToString();
            if (m.Help != null)
                m.Help.text = m.Keyboard ? "<color=#9AA3AD>Arrows: choose   Enter: select   Backspace: close</color>"
                                         : "<color=#9AA3AD>D-pad: choose   A: select   B: close</color>";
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
                    if (input.open && Time.unscaledTime - closedAt[k] > 0.3f && !Session.InSelector(k)) Open(k, false);
                    continue;
                }
                if (m.Keyboard != (pid == 0)) { m.Keyboard = pid == 0; Render(m); }
                if (m.Panel == null || !Session.Alive(m.Panel)) { Close(k); continue; }
                if (Time.unscaledTime - m.OpenedAt < 0.25f) continue;
                int count = m.Outfits.Count + 1;
                if (input.up) { m.Selected = (m.Selected + count - 1) % count; Render(m); }
                if (input.down) { m.Selected = (m.Selected + 1) % count; Render(m); }
                if (input.select) Choose(k, m);
                else if (input.back) Close(k);
            }
        }

        static void Choose(int k, Menu m)
        {
            if (m.Selected >= m.Outfits.Count)
            {
                Close(k);
                Plugin.L.LogInfo($"player {k + 1} chose to leave");
                Session.RequestLeave(k);
                return;
            }
            var (outfit, name) = m.Outfits[m.Selected];
            Close(k);
            if (!Gear.Same(outfit, Gear.Wearing[k])) Gear.Wear(k, outfit);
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

        struct Input { internal bool up, down, select, back, open; }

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
            var missing = new List<string>();
            foreach (var a in new[] { "Select", "UI Up", "UI Down", "UI Select", "UI Back" })
                if (ReInput.mapping.GetAction(a) == null) missing.Add(a);
            if (missing.Count > 0) Plugin.L.LogWarning($"input actions not found: {string.Join(", ", missing)}; gamepad players' menus may not open or respond");
        }
    }
}
