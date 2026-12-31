using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace VanillaPlus
{
    /// <summary>Own overlay canvas for numbers, plus the per-frame tick for all hotkeys.</summary>
    internal static class Hud
    {
        private static GameObject root, lootPanel;
        private static TextMeshProUGUI health, loot, flash, tips;
        private static float lootUntil, flashUntil;

        [HarmonyPatch(typeof(HUDManager), "Start"), HarmonyPostfix]
        private static void Build(HUDManager __instance)
        {
            root = new GameObject("VanillaPlusHUD");
            // Not a child of the game HUD: a nested canvas would ignore its own render mode.
            SceneManager.MoveGameObjectToScene(root, __instance.gameObject.scene);
            Canvas c = root.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 1; // hidden by Tick while a menu is open
            CanvasScaler s = root.AddComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            s.referenceResolution = new Vector2(1920f, 1080f);
            s.matchWidthOrHeight = 1f;

            health = Overlay("Health", __instance, 34f, new Vector2(0.09f, 0.85f), TextAlignmentOptions.Center);
            loot = BelowScanTotal(__instance);
            tips = BelowControlTips(__instance);
            SprayWheel.Build(root.transform, __instance.weightCounter);
            flash = Overlay("Flash", __instance, 28f, new Vector2(0.5f, 0.3f), TextAlignmentOptions.Center);
        }

        internal static TextMeshProUGUI NewText(string name, Transform parent, TextMeshProUGUI style, float size)
        {
            GameObject g = new GameObject("VPS_" + name, typeof(RectTransform));
            g.layer = parent.gameObject.layer;
            g.transform.SetParent(parent, false);
            TextMeshProUGUI t = g.AddComponent<TextMeshProUGUI>();
            t.font = style.font;
            t.color = style.color;
            t.fontSize = size;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Overflow;
            t.raycastTarget = false;
            return t;
        }

        /// <summary>Tilted three-line panel in the game's own scan display, below its "TOTAL" box.</summary>
        private static TextMeshProUGUI BelowScanTotal(HUDManager hud)
        {
            // GlobalScanInfo > AnimContainer > box > number. The first one never moves.
            RectTransform box = hud.totalValueText == null ? null : hud.totalValueText.transform.parent as RectTransform;
            if (box == null || box.parent == null || box.parent.parent == null)
            {
                Plugin.Log.LogWarning("Ship loot: scan display not found.");
                return null;
            }
            lootPanel = new GameObject("VPS_LootPanel", typeof(RectTransform));
            lootPanel.layer = box.gameObject.layer;
            lootPanel.transform.SetParent(box.parent.parent, false);
            Vector2 half = Vector2.Scale(box.rect.size, box.localScale) * 0.5f;
            RectTransform r = lootPanel.GetComponent<RectTransform>();
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
            r.pivot = new Vector2(0f, 1f);
            r.sizeDelta = Vector2.zero;
            r.anchoredPosition = box.anchoredPosition + new Vector2(-half.x, -half.y - 6f);
            r.localScale = Vector3.one * 0.6f;
            r.localEulerAngles = new Vector3(0f, 0f, -4f);

            Vector2 corner = Line(Vector2.zero, 66f, -54f);
            Line(corner, 135f, 0f);

            TextMeshProUGUI t = NewText("Loot", lootPanel.transform, hud.totalValueText, 19f);
            t.color = new Color32(0x19, 0xD5, 0x6C, 242);
            t.alignment = TextAlignmentOptions.TopLeft;
            t.characterSpacing = -6f;
            t.wordSpacing = -20f;
            RectTransform tr = t.rectTransform;
            tr.anchorMin = tr.anchorMax = tr.pivot = new Vector2(0f, 1f);
            tr.sizeDelta = new Vector2(420f, 60f);
            tr.anchoredPosition = new Vector2(18f, 2f);
            t.text = "";
            lootPanel.SetActive(false);
            return t;
        }

        /// <summary>Continues the game's list of control tips: same place, tilt and distance between lines.</summary>
        private static TextMeshProUGUI BelowControlTips(HUDManager hud)
        {
            if (hud.controlTipLines == null || hud.controlTipLines.Length < 2) return null;
            RectTransform last = hud.controlTipLines[hud.controlTipLines.Length - 1].rectTransform;
            RectTransform before = hud.controlTipLines[hud.controlTipLines.Length - 2].rectTransform;
            float step = before.anchoredPosition.y - last.anchoredPosition.y;
            TextMeshProUGUI t = NewText("ItemTips", last.parent, hud.controlTipLines[0], hud.controlTipLines[0].fontSize);
            t.alignment = TextAlignmentOptions.TopRight;
            t.color = Color.white;
            RectTransform r = t.rectTransform;
            r.anchorMin = last.anchorMin;
            r.anchorMax = last.anchorMax;
            r.pivot = new Vector2(last.pivot.x, 1f);
            r.sizeDelta = new Vector2(last.rect.width, step * 3f);
            r.anchoredPosition3D = last.anchoredPosition3D + new Vector3(0f, last.rect.height * (1f - last.pivot.y) - step, 0f);
            r.localRotation = last.localRotation;
            r.localScale = last.localScale;
            t.gameObject.SetActive(false);
            return t;
        }

        private static void UpdateTips(PlayerControllerB p)
        {
            if (tips == null) return;
            string s = p.isPlayerDead ? null : Shotgun.Tips(p) ?? BetterSpray.Tips(p);
            if (tips.gameObject.activeSelf != (s != null)) tips.gameObject.SetActive(s != null);
            if (s == null) return;
            s = "<line-height=20.8>" + s;
            if (tips.text != s) tips.text = s;
        }

        /// <summary>Draws a green line in the loot panel and returns where it ends.</summary>
        private static Vector2 Line(Vector2 start, float length, float angle)
        {
            GameObject g = new GameObject("Line", typeof(RectTransform));
            g.layer = lootPanel.layer;
            g.transform.SetParent(lootPanel.transform, false);
            Image i = g.AddComponent<Image>();
            i.color = new Color32(0x2D, 0x51, 0x22, 191);
            i.raycastTarget = false;
            RectTransform r = i.rectTransform;
            r.anchorMin = r.anchorMax = new Vector2(0f, 1f);
            r.pivot = new Vector2(0f, 0.5f);
            r.sizeDelta = new Vector2(length, 3.5f);
            r.anchoredPosition = start;
            r.localEulerAngles = new Vector3(0f, 0f, angle);
            float a = angle * Mathf.Deg2Rad;
            return start + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * length;
        }

        private static TextMeshProUGUI Overlay(string name, HUDManager hud, float size, Vector2 anchor, TextAlignmentOptions align)
        {
            TextMeshProUGUI t = NewText(name, root.transform, hud.weightCounter, size);
            t.alignment = align;
            t.rectTransform.anchorMin = t.rectTransform.anchorMax = anchor;
            t.rectTransform.sizeDelta = new Vector2(500f, 160f);
            t.rectTransform.anchoredPosition = Vector2.zero;
            t.text = "";
            return t;
        }

        internal static bool CanUseKeys(PlayerControllerB p)
        {
            return p != null && p.isPlayerControlled && !p.isPlayerDead && !p.isTypingChat && !p.inTerminalMenu && !p.inSpecialMenu
                && p.quickMenuManager != null && !p.quickMenuManager.isMenuOpen;
        }

        internal static void ShowLoot(string text, float seconds)
        {
            if (loot == null) return;
            loot.text = text;
            lootUntil = Time.time + seconds;
        }

        internal static void Flash(string text, float seconds)
        {
            if (flash == null) return;
            flash.text = text;
            flashUntil = Time.time + seconds;
        }

        [HarmonyPatch(typeof(HUDManager), "Update"), HarmonyPostfix]
        private static void Tick(HUDManager __instance)
        {
            if (root == null || GameNetworkManager.Instance == null) return;
            PlayerControllerB p = GameNetworkManager.Instance.localPlayerController;
            bool show = p != null && p.isPlayerControlled && !p.isPlayerDead && !__instance.hudHidden
                && p.quickMenuManager != null && !p.quickMenuManager.isMenuOpen;
            if (root.activeSelf != show) root.SetActive(show);
            if (p == null) return;

            bool keys = CanUseKeys(p);
            SlotHotkeys.Tick(p, keys);
            if (keys) BetterSpray.Tick(p);
            if (keys) CruiserDrive.Tick(p);
            Shotgun.Tick(p, keys);
            UpdateTips(p);
            SprayWheel.Tick(p, keys);
            SprayAim.Tick();
            Footprints.Tick();
            if (keys && SlotHotkeys.Pressed(Cfg.PlayerListKey.Value)) ConfigMenu.OpenPlayers(p);
            if (!show) return;

            if (lootPanel != null && lootPanel.activeSelf != Time.time < lootUntil) lootPanel.SetActive(Time.time < lootUntil);
            flash.enabled = Time.time < flashUntil;
            health.enabled = Plugin.Health && Cfg.HealthEnabled.Value;
            if (health.enabled) UpdateHealth(__instance, p);
        }

        private static void UpdateHealth(HUDManager hud, PlayerControllerB p)
        {
            // Next to the vanilla body icon, wherever the current HUD layout puts it.
            if (hud.UICamera != null && hud.selfRedCanvasGroup != null)
            {
                Vector3 v = hud.UICamera.WorldToViewportPoint(hud.selfRedCanvasGroup.transform.position);
                if (v.x > 0f && v.x < 1f && v.y > 0f && v.y < 1f)
                    health.rectTransform.anchorMin = health.rectTransform.anchorMax = new Vector2(v.x, v.y);
            }
            health.rectTransform.anchoredPosition = new Vector2(Cfg.HealthX.Value, Cfg.HealthY.Value);
            string s = p.health.ToString();
            if (health.text != s) health.text = s;
            float f = Mathf.Clamp01(p.health / 100f);
            health.color = f > 0.5f ? Color.Lerp(Color.yellow, Color.green, (f - 0.5f) * 2f) : Color.Lerp(Color.red, Color.yellow, f * 2f);
        }
    }

    internal static class ShipLoot
    {
        [HarmonyPatch(typeof(HUDManager), "PingScan_performed"), HarmonyPrefix]
        private static void Before(HUDManager __instance, out float __state) { __state = __instance.playerPingingScan; }

        [HarmonyPatch(typeof(HUDManager), "PingScan_performed"), HarmonyPostfix]
        private static void After(HUDManager __instance, float __state)
        {
            // The timer only jumps up when a scan was really started.
            if (!Cfg.LootEnabled.Value || __instance.playerPingingScan <= __state) return;
            PlayerControllerB p = GameNetworkManager.Instance.localPlayerController;
            if (p == null || (!p.isInHangarShipRoom && !StartOfRound.Instance.inShipPhase)) return;

            int ship = 0, shipCount = 0, moon = 0, moonCount = 0;
            foreach (GrabbableObject g in Object.FindObjectsOfType<GrabbableObject>())
            {
                if (g == null || g.itemProperties == null || !g.itemProperties.isScrap || g is RagdollGrabbableObject || g.deactivated) continue;
                if (g.isInShipRoom) { ship += g.scrapValue; shipCount++; }
                else { moon += g.scrapValue; moonCount++; }
            }
            StartOfRound sor = StartOfRound.Instance;
            TimeOfDay tod = TimeOfDay.Instance;
            LevelWeatherType w = sor.currentLevel.currentWeather;
            string planet = sor.currentLevel.PlanetName.TrimStart('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', ' ');
            if (planet == "Gordion") planet = "Company Building";
            int days = Mathf.Max(0, tod.daysUntilDeadline);

            Hud.ShowLoot("<line-height=17>Ship: $" + ship + "(" + shipCount + ") / $" + moon + "(" + moonCount + ") <i>["
                    + planet + ":" + (w == LevelWeatherType.None ? "Clear" : w.ToString()) + "]</i>"
                + "\n<space=11>Quota: $" + tod.quotaFulfilled + " / $" + tod.profitQuota + " - Profit: $"
                    + Mathf.RoundToInt(ship * sor.companyBuyingRate) + "(" + Mathf.RoundToInt(sor.companyBuyingRate * 100f) + "%)"
                + "\n<space=22>Deadline: " + (days == 0 ? "<b>NOW!</b>" : days.ToString()) + " - " + Ordinal(sor.gameStats.daysSpent + 1) + " day",
                Cfg.LootSeconds.Value);
        }

        private static string Ordinal(int n)
        {
            int last = n % 10, two = n % 100;
            if (two >= 11 && two <= 13) return n + "th";
            return n + (last == 1 ? "st" : last == 2 ? "nd" : last == 3 ? "rd" : "th");
        }
    }
}
