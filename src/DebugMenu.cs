using System;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace VanillaPlus
{
    /// <summary>The window behind the terminal command "debug".</summary>
    internal static partial class ConfigMenu
    {
        private static readonly string[] DebugTabs = { "Items", "Players", "Enemies", "Cheats" }, DebugFilters = { "All", "Tools", "Scrap" };
        private static readonly int[] DebugCounts = { 1, 5, 10 };
        private static GameObject debug;
        private static RectTransform debugHead, debugList;
        private static SmoothScroll debugScroll;
        private static TextMeshProUGUI debugInfo;
        private static string debugTab = "Items", debugFilter = "All", debugShown;
        private static int debugCount = 1;

        internal static bool DebugOpen { get { return debug != null && debug.activeSelf; } }

        internal static void OpenDebug(PlayerControllerB p)
        {
            try
            {
                font = p.cursorTip.font;
                if (debug == null) BuildDebug();
                p.inSpecialMenu = true; // stops looking around, using items and interacting; Esc closes it
                p.cursorIcon.enabled = false;
                p.cursorTip.text = "";
                Cursor.lockState = CursorLockMode.None;
                Cursor.SetCursor(HUDManager.Instance.defaultCursorTex, Vector2.zero, CursorMode.Auto);
                Cursor.visible = true;
                debug.SetActive(true);
                debugInfo.text = "";
                ShowDebug();
                Sound(false);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Debug menu: " + e);
                CloseDebug();
            }
        }

        internal static void CloseDebug()
        {
            if (debug != null) debug.SetActive(false);
            PlayerControllerB p = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            if (p != null && p.inSpecialMenu) p.SetInSpecialMenu(false, default(SpecialHUDMenu));
        }

        internal static void DebugMessage(string text)
        {
            if (DebugOpen) debugInfo.text = text;
            else Hud.Flash(text, 3f);
        }

        private static void BuildDebug()
        {
            debug = new GameObject("VanillaPlusDebug");
            Canvas c = debug.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 400;
            CanvasScaler s = debug.AddComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            s.referenceResolution = new Vector2(1920f, 1080f);
            s.matchWidthOrHeight = 1f;
            debug.AddComponent<GraphicRaycaster>();
            debug.AddComponent<DebugRunner>();

            RectTransform w = Round(debug.transform, "Window", new Color(Dark.r, Dark.g, Dark.b, 1f));
            Place(w, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-600f, -400f), new Vector2(600f, 400f));
            Place(Text(w, "Debug", 32f, Orange).rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(24f, -60f), new Vector2(-900f, -14f));
            debugInfo = Text(w, "", 20f, Orange);
            debugInfo.alignment = TextAlignmentOptions.MidlineRight;
            debugInfo.enableWordWrapping = false;
            debugInfo.overflowMode = TextOverflowModes.Ellipsis;
            Place(debugInfo.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(320f, -60f), new Vector2(-210f, -14f));
            Place(Btn(w, "Close", CloseDebug).GetComponent<RectTransform>(), Vector2.one, Vector2.one, new Vector2(-190f, -62f), new Vector2(-20f, -14f));
            debugHead = Horizontal(w, "Tabs");
            debugHead.GetComponent<HorizontalLayoutGroup>().padding = new RectOffset();
            Place(debugHead, new Vector2(0f, 1f), Vector2.one, new Vector2(20f, -122f), new Vector2(-20f, -76f));
            debugList = Scroll(w, new Vector2(20f, 20f), new Vector2(-20f, -134f), Vector2.one, 8f, out debugScroll);
        }

        /// <summary>A button that stays orange while it is the chosen one.</summary>
        private static void DebugChoice(Transform parent, string text, bool on, float width, Action click)
        {
            Button b = Btn(parent, text, delegate { click(); ShowDebug(); });
            Width(b.gameObject, width);
            Height(b.gameObject, 44f);
            if (!on) return;
            b.GetComponent<Image>().color = Orange;
            b.GetComponentInChildren<TextMeshProUGUI>().color = Color.black;
        }

        private static void ShowDebug()
        {
            Clear(debugHead);
            foreach (string t in DebugTabs)
            {
                string tab = t;
                DebugChoice(debugHead, tab, debugTab == tab, 180f, delegate { debugTab = tab; debugInfo.text = ""; });
            }
            Clear(debugList);
            debugScroll.Top();
            debugShown = DebugState();
            if (debugTab == "Items") DebugItems();
            else if (debugTab == "Players") DebugPlayers();
            else if (debugTab == "Enemies") DebugEnemies();
            else DebugCheats();
        }

        /// <summary>Changes when the players' list has to be drawn again.</summary>
        private static string DebugState()
        {
            return debugTab != "Players" ? "" : string.Join("|", DebugCrew().Select(delegate(PlayerControllerB p) { return p.playerUsername + p.health + p.isPlayerDead; }).ToArray());
        }

        private static List<PlayerControllerB> DebugCrew()
        {
            return StartOfRound.Instance.allPlayerScripts.Where(delegate(PlayerControllerB p) { return p.isPlayerControlled || p.isPlayerDead; }).ToList();
        }

        private static RectTransform DebugRow(string name)
        {
            RectTransform r = Horizontal(debugList, name);
            Rounded(r.gameObject.AddComponent<Image>(), RowColour);
            Height(r.gameObject, 64f);
            return r;
        }

        private static void DebugLabel(RectTransform row, string text, Color c)
        {
            TextMeshProUGUI t = Text(row, text, 22f, c);
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Ellipsis;
            LayoutElement l = Layout(t.gameObject);
            l.preferredWidth = 50f;
            l.flexibleWidth = 1f;
        }

        private static void DebugButton(RectTransform row, string text, float width, Action click)
        {
            Button b = Btn(row, text, click);
            Width(b.gameObject, width);
            Height(b.gameObject, 44f);
        }

        private static Transform DebugGrid(int columns, float width, float height)
        {
            GameObject grid = new GameObject("Grid", typeof(RectTransform));
            grid.transform.SetParent(debugList, false);
            GridLayoutGroup l = grid.AddComponent<GridLayoutGroup>();
            l.cellSize = new Vector2(width, height);
            l.spacing = new Vector2(8f, 8f);
            l.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            l.constraintCount = columns;
            return grid.transform;
        }

        private static void DebugItems()
        {
            RectTransform bar = DebugRow("Choice");
            foreach (string f in DebugFilters)
            {
                string filter = f;
                DebugChoice(bar, filter, debugFilter == filter, 110f, delegate { debugFilter = filter; });
            }
            DebugLabel(bar, "", Grey);
            Text(bar, "Amount:", 22f, Grey);
            foreach (int n in DebugCounts)
            {
                int count = n;
                DebugChoice(bar, count.ToString(), debugCount == count, 70f, delegate { debugCount = count; });
            }
            Transform grid = DebugGrid(4, 276f, 72f);
            foreach (KeyValuePair<int, Item> k in DebugTools.Items()
                .Where(delegate(KeyValuePair<int, Item> i) { return debugFilter == "All" || i.Value.isScrap == (debugFilter == "Scrap"); })
                .OrderBy(delegate(KeyValuePair<int, Item> i) { return i.Value.itemName; }, StringComparer.OrdinalIgnoreCase))
            {
                int index = k.Key;
                Button b = Btn(grid, k.Value.itemName, delegate { DebugTools.Do("item|" + index + "|" + debugCount); });
                TextMeshProUGUI t = b.GetComponentInChildren<TextMeshProUGUI>();
                t.color = Color.white;
                t.alignment = TextAlignmentOptions.MidlineLeft;
                t.overflowMode = TextOverflowModes.Ellipsis;
                Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(74f, 0f), new Vector2(-8f, 0f));
                RectTransform r = Box(b.transform, "Icon", Color.white);
                Place(r, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, -29f), new Vector2(66f, 29f));
                Image i2 = r.GetComponent<Image>();
                i2.preserveAspect = true;
                i2.raycastTarget = false;
                ItemPicture ip = r.gameObject.AddComponent<ItemPicture>();
                ip.Item = k.Value;
                ip.Image = i2;
                ip.Update();
            }
        }

        private static void DebugPlayers()
        {
            PlayerControllerB me = GameNetworkManager.Instance.localPlayerController;
            foreach (PlayerControllerB one in DebugCrew())
            {
                string id = one.playerClientId.ToString();
                RectTransform row = DebugRow("Player");
                DebugLabel(row, one.playerUsername + (one == me ? " (you)" : "") + (one.isPlayerDead ? "   dead" : "   " + one.health + " HP"), one.isPlayerDead ? Grey : Color.white);
                if (one.isPlayerDead) continue;
                DebugButton(row, "-10", 74f, delegate { DebugTools.Do("hurt|" + id + "|10"); });
                DebugButton(row, "-50", 74f, delegate { DebugTools.Do("hurt|" + id + "|50"); });
                DebugButton(row, "Kill", 84f, delegate { DebugTools.Do("kill|" + id); });
                DebugButton(row, "Heal", 84f, delegate { DebugTools.Do("heal|" + id); });
                DebugButton(row, "To ship", 116f, delegate { DebugTools.Do("tp|" + id + "|ship"); });
                if (one != me) DebugButton(row, "To me", 104f, delegate { DebugTools.Do("tp|" + id + "|me"); });
            }
        }

        private static void DebugEnemies()
        {
            RectTransform row = DebugRow("Remove");
            DebugLabel(row, "They appear in front of you, inside and outside.", Grey);
            DebugButton(row, "Remove all enemies", 270f, delegate { DebugTools.Do("clear"); });
            List<EnemyType> all = DebugTools.Enemies();
            foreach (bool outside in new[] { false, true })
            {
                Height(Text(debugList, outside ? "NORMALLY OUTSIDE" : "NORMALLY IN THE FACILITY", 18f, Grey).gameObject, 34f);
                Transform grid = DebugGrid(4, 276f, 52f);
                foreach (EnemyType e in all.Where(delegate(EnemyType x) { return DebugTools.Outside(x) == outside; }).OrderBy(delegate(EnemyType x) { return DebugTools.NameOf(x); }, StringComparer.OrdinalIgnoreCase))
                {
                    int index = all.IndexOf(e);
                    TextMeshProUGUI t = Btn(grid, DebugTools.NameOf(e), delegate { DebugTools.Do("enemy|" + index); }).GetComponentInChildren<TextMeshProUGUI>();
                    t.color = Color.white;
                    t.overflowMode = TextOverflowModes.Ellipsis;
                }
            }
        }

        private static void DebugCheats()
        {
            RectTransform credits = DebugRow("Credits");
            DebugLabel(credits, "Credits for the crew", Color.white);
            foreach (int n in new[] { 100, 1000, 10000 })
            {
                int amount = n;
                DebugButton(credits, "+" + amount, 120f, delegate { DebugTools.Do("credits|" + amount); });
            }
            RectTransform god = DebugRow("God");
            DebugLabel(god, "God mode (only you, no damage and no death)", Color.white);
            DebugChoice(god, DebugTools.God ? "ON" : "OFF", DebugTools.God, 100f, delegate { DebugTools.God = !DebugTools.God; });
            RectTransform run = DebugRow("Stamina");
            DebugLabel(run, "Endless stamina (only you)", Color.white);
            DebugChoice(run, DebugTools.Stamina ? "ON" : "OFF", DebugTools.Stamina, 100f, delegate { DebugTools.Stamina = !DebugTools.Stamina; });
        }

        private class DebugRunner : MonoBehaviour
        {
            private int opened;

            private void OnEnable() { opened = Time.frameCount; }

            private void Update()
            {
                PlayerControllerB p = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
                // Esc and dying already ended the menu state.
                if (p == null || !p.inSpecialMenu || p.isPlayerDead) { debug.SetActive(false); return; }
                bool key = Time.frameCount > opened + 1 && p.playerActions.Movement.Interact.WasPressedThisFrame();
                if (key || !DebugTools.On) { Sound(true); CloseDebug(); return; }
                if (debugShown != DebugState()) ShowDebug();
            }
        }
    }
}
