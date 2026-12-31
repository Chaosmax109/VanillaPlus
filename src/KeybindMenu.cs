using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace VanillaPlus
{
    /// <summary>
    /// Adds our keys to the game's own "change keybinds" screen. The input actions here only carry
    /// the rebinding and are never enabled; the config entries stay the single source of truth.
    /// </summary>
    internal static class KeybindMenu
    {
        private static readonly Dictionary<InputAction, ConfigEntry<Key>> keys = new Dictionary<InputAction, ConfigEntry<Key>>();
        private static readonly List<InputActionReference> refs = new List<InputActionReference>();
        private static readonly List<string> titles = new List<string>();
        private static readonly List<Vector2> cells = new List<Vector2>(); // column, row
        private static KepRemapPanel grown;

        private static void Create()
        {
            if (refs.Count > 0) return;
            InputActionAsset asset = ScriptableObject.CreateInstance<InputActionAsset>();
            asset.name = "VanillaPlus";
            asset.hideFlags = HideFlags.HideAndDontSave;
            InputActionMap map = asset.AddActionMap("Slots");
            for (int i = 0; i < ReservedSlots.Count; i++) Add(map, 0, ReservedSlots.Names[i] + " slot", Cfg.SlotKey[i]);
            Add(map, 1, "Extra slots (hold)", Cfg.SlotHold);
            Add(map, 1, "Extra slots (toggle)", Cfg.SlotToggle);
            Add(map, 1, "Flashlight on/off", Cfg.FlashlightToggle);
            Add(map, 1, "Walkie talk", Cfg.WalkieTalk);
            Add(map, 1, "Cruise control", Cfg.CruiserCruiseKey);
            Add(map, 1, "Dashboard screen", Cfg.CruiserMapKey);
            Add(map, 1, "Park Cruiser", Cfg.CruiserParkKey);
            Add(map, 1, "Check shotgun", Cfg.GunCheckKey);
            Add(map, 1, "Player list", Cfg.PlayerListKey);
            if (!Plugin.Spray) return;
            Add(map, 2, "Spray colour wheel", Cfg.SprayWheel);
            for (int i = 0; i < Cfg.SprayColour.Length; i++) Add(map, 2, "Spray " + BetterSpray.Colours[i].ToLowerInvariant(), Cfg.SprayColour[i]);
            Add(map, 2, "Spray previous colour", Cfg.SprayPrevious);
            Add(map, 2, "Spray next colour", Cfg.SprayNext);
            Add(map, 2, "Spray erase", Cfg.SprayErase);
            Add(map, 2, "Spray bigger", Cfg.SprayBigger);
            Add(map, 2, "Spray smaller", Cfg.SpraySmaller);
        }

        private static void Add(InputActionMap map, int column, string title, ConfigEntry<Key> entry)
        {
            InputAction a = map.AddAction("Key" + refs.Count, InputActionType.Button, "<Keyboard>/space");
            InputActionReference r = InputActionReference.Create(a);
            r.hideFlags = HideFlags.HideAndDontSave;
            keys[a] = entry;
            refs.Add(r);
            titles.Add(title);
            cells.Add(new Vector2(column, cells.FindAll(delegate(Vector2 c) { return c.x == column; }).Count));
        }

        private static ConfigEntry<Key> Entry(SettingsOption o)
        {
            ConfigEntry<Key> e;
            if (o == null || o.rebindableAction == null || o.rebindableAction.action == null) return null;
            return keys.TryGetValue(o.rebindableAction.action, out e) ? e : null;
        }

        internal static string KeyName(Key k)
        {
            if (k == Key.None) return "";
            if (k == Key.LeftAlt) return "ALT";
            if (k == Key.RightAlt) return "ALT GR";
            if (k == Key.PageUp) return "PG UP";
            if (k == Key.PageDown) return "PG DOWN";
            if (k == Key.UpArrow) return "UP";
            if (k == Key.DownArrow) return "DOWN";
            if (k == Key.LeftArrow) return "<";
            if (k == Key.RightArrow) return ">";
            // displayName follows the keyboard layout (Y and Z on a German one).
            string s = Keyboard.current == null ? null : Keyboard.current[k].displayName;
            return (string.IsNullOrEmpty(s) ? k.ToString() : s).ToUpperInvariant();
        }

        private static void ShowKey(SettingsOption o, ConfigEntry<Key> e)
        {
            o.currentlyUsedKeyText.text = e.Value == Key.None ? "-" : KeyName(e.Value);
        }

        // Own section below the controller keys; the scroll area grows to fit it.
        [HarmonyPatch(typeof(KepRemapPanel), "LoadKeybindsUI"), HarmonyPostfix]
        private static void AddRows(KepRemapPanel __instance)
        {
            if (!Plugin.Slots) return;
            try
            {
                Create();
                KepRemapPanel p = __instance;
                // The game shows blocks of maxVertical + 1 rows with one free row in between.
                int top = (int)(p.maxVertical + 2f) * 2;
                float rows = 0f;
                foreach (Vector2 c in cells) rows = Mathf.Max(rows, c.y + 1f);
                if (grown != p)
                {
                    grown = p;
                    Grow(p.keyRemapContainer.parent as RectTransform, (rows + 1f) * p.verticalOffset);
                }

                GameObject head = UnityEngine.Object.Instantiate(p.sectionTextPrefab, p.keyRemapContainer);
                p.keySlots.Add(head);
                head.GetComponent<RectTransform>().anchoredPosition = new Vector2(-40f, -p.verticalOffset * top);
                head.GetComponentInChildren<TextMeshProUGUI>().text = "VANILLA PLUS";

                for (int i = 0; i < refs.Count; i++)
                {
                    GameObject g = UnityEngine.Object.Instantiate(p.keyRemapSlotPrefab, p.keyRemapContainer);
                    p.keySlots.Add(g); // the game destroys everything in this list when the screen closes
                    g.GetComponentInChildren<TextMeshProUGUI>().text = titles[i];
                    g.GetComponent<RectTransform>().anchoredPosition = new Vector2(p.horizontalOffset * cells[i].x, -p.verticalOffset * (top + cells[i].y));
                    SettingsOption o = g.GetComponentInChildren<SettingsOption>();
                    o.rebindableAction = refs[i];
                    o.rebindableActionBindingIndex = -1;
                    o.gamepadOnlyRebinding = false;
                    ShowKey(o, keys[refs[i].action]);
                }
            }
            catch (Exception e) { Plugin.Log.LogError("Keybind menu: " + e); }
        }

        /// <summary>Makes the scroll content taller while everything in it stays where it was.</summary>
        private static void Grow(RectTransform content, float by)
        {
            if (content == null) return;
            content.sizeDelta += new Vector2(0f, by);
            foreach (Transform t in content)
            {
                RectTransform r = t as RectTransform;
                if (r != null && r.anchorMin.y == r.anchorMax.y) r.anchoredPosition += new Vector2(0f, by * (1f - r.anchorMin.y));
            }
        }

        [HarmonyPatch(typeof(SettingsOption), "SetBindingToCurrentSetting"), HarmonyPrefix]
        private static bool Refresh(SettingsOption __instance)
        {
            ConfigEntry<Key> e = Entry(__instance);
            if (e == null) return true;
            ShowKey(__instance, e);
            return false;
        }

        [HarmonyPatch(typeof(IngamePlayerSettings), "CompleteRebind"), HarmonyPostfix]
        private static void Store(SettingsOption __0)
        {
            ConfigEntry<Key> e = Entry(__0);
            if (e == null) return;
            InputAction a = __0.rebindableAction.action;
            KeyControl key = a.controls.Count > 0 ? a.controls[0] as KeyControl : null;
            // Mouse buttons are not supported here: the old key stays. Delete clears the key.
            if (key != null) e.Value = key.keyCode == Key.Delete ? Key.None : key.keyCode;
            ShowKey(__0, e);
        }

        [HarmonyPatch(typeof(IngamePlayerSettings), "ResetAllKeybinds"), HarmonyPrefix]
        private static void Reset()
        {
            foreach (ConfigEntry<Key> e in keys.Values) e.Value = (Key)e.DefaultValue;
        }
    }
}
