using System;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace VanillaPlus
{
    /// <summary>Tabs on the left, a tile with a picture for every suit, and a preview that turns.</summary>
    internal static partial class ConfigMenu
    {
        private const string TabAll = "\n1", TabFavourites = "\n0"; // no mod can be called that
        private static GameObject suits;
        private static RectTransform suitTabs, suitTiles, suitPreview;
        private static SmoothScroll suitTabScroll, suitScroll;
        private static TextMeshProUGUI suitName, suitFrom, suitGroupBy;
        private static Button suitWear, suitStar;
        private static Image suitStarImage;
        private static Sprite star;
        private static string suitTab = TabAll;
        private static UnlockableSuit suitChosen;
        private static List<SuitFigure> suitFigure = new List<SuitFigure>();
        private static readonly Dictionary<int, Image> suitTile = new Dictionary<int, Image>();
        private static readonly Queue<KeyValuePair<UnlockableItem, Image>> suitWaiting = new Queue<KeyValuePair<UnlockableItem, Image>>();
        private static float suitYaw;

        internal static bool SuitsOpen { get { return suits != null && suits.activeSelf; } }

        internal static void OpenSuits(PlayerControllerB p)
        {
            try
            {
                font = p.cursorTip.font;
                SuitModels.Refresh(p);
                if (suits == null) BuildSuits();
                p.inSpecialMenu = true; // stops looking around, using items and interacting; Esc closes it
                p.cursorIcon.enabled = false;
                p.cursorTip.text = "";
                Cursor.lockState = CursorLockMode.None;
                Cursor.SetCursor(HUDManager.Instance.defaultCursorTex, Vector2.zero, CursorMode.Auto);
                Cursor.visible = true;
                suits.SetActive(true);
                suitChosen = SuitCloset.All().FirstOrDefault(delegate(UnlockableSuit s) { return s.suitID == p.currentSuitID; });
                ShowSuitTabs();
                ShowSuits();
                Choose(suitChosen);
                Sound(false);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Suit closet: " + e);
                CloseSuits();
            }
        }

        internal static void CloseSuits()
        {
            if (suits != null) suits.SetActive(false);
            PlayerControllerB p = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            if (p != null && p.inSpecialMenu) p.SetInSpecialMenu(false, default(SpecialHUDMenu));
        }

        private static void BuildSuits()
        {
            suits = new GameObject("VanillaPlusSuits");
            Canvas c = suits.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 400;
            CanvasScaler s = suits.AddComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            s.referenceResolution = new Vector2(1920f, 1080f);
            s.matchWidthOrHeight = 1f;
            suits.AddComponent<GraphicRaycaster>();
            suits.AddComponent<SuitRunner>();

            RectTransform w = Round(suits.transform, "Window", new Color(Dark.r, Dark.g, Dark.b, 1f));
            Place(w, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-700f, -410f), new Vector2(700f, 410f));
            Place(Text(w, "Suits", 32f, Orange).rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(24f, -60f), new Vector2(-300f, -14f));
            Place(Btn(w, "Close", CloseSuits).GetComponent<RectTransform>(), Vector2.one, Vector2.one, new Vector2(-190f, -62f), new Vector2(-20f, -14f));

            Button by = Btn(w, "", delegate
            {
                Cfg.SuitTabs.Value = Cfg.SuitTabs.Value == SuitGroups.Mod ? SuitGroups.Author : SuitGroups.Mod;
                suitTab = TabAll;
                ShowSuitTabs();
                ShowSuits();
            });
            Place(by.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -120f), new Vector2(290f, -76f));
            suitGroupBy = by.GetComponentInChildren<TextMeshProUGUI>();
            suitTabs = Scroll(w, new Vector2(20f, 20f), new Vector2(290f, -130f), new Vector2(0f, 1f), 6f, out suitTabScroll);
            suitTiles = Scroll(w, new Vector2(302f, 20f), new Vector2(-402f, -76f), Vector2.one, 8f, out suitScroll);

            RectTransform side = Round(w, "Preview", new Color(0f, 0f, 0f, 0.4f));
            Place(side, new Vector2(1f, 0f), Vector2.one, new Vector2(-390f, 20f), new Vector2(-20f, -76f));
            suitPreview = new GameObject("Model", typeof(RectTransform)).GetComponent<RectTransform>();
            suitPreview.SetParent(side, false);
            Place(suitPreview, Vector2.zero, Vector2.one, new Vector2(10f, 160f), new Vector2(-10f, -10f));
            suitName = Text(side, "", 26f, Color.white);
            suitName.overflowMode = TextOverflowModes.Ellipsis;
            suitName.enableWordWrapping = false;
            Place(suitName.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(16f, 118f), new Vector2(-72f, 154f));
            suitFrom = Text(side, "", 17f, Grey);
            suitFrom.overflowMode = TextOverflowModes.Ellipsis;
            suitFrom.enableWordWrapping = false;
            Place(suitFrom.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(16f, 90f), new Vector2(-72f, 118f));
            suitStar = Star(side, delegate { if (suitChosen != null) Favour(SuitCloset.Info(suitChosen).unlockableName); }, out suitStarImage);
            Place(suitStar.GetComponent<RectTransform>(), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-62f, 98f), new Vector2(-16f, 144f));
            suitWear = Btn(side, "Wear", delegate
            {
                PlayerControllerB p = GameNetworkManager.Instance.localPlayerController;
                if (suitChosen == null || p.isPlayerDead) return;
                suitChosen.SwitchSuitToThis(p); // as if it was taken from the rack
                Choose(suitChosen);
            });
            Place(suitWear.GetComponent<RectTransform>(), Vector2.zero, new Vector2(1f, 0f), new Vector2(16f, 16f), new Vector2(-16f, 74f));
        }

        // ---------------------------------------------------------------- star

        private static Button Star(Transform parent, Action click, out Image image)
        {
            RectTransform r = Box(parent, "Star", Grey);
            image = r.GetComponent<Image>();
            image.sprite = StarSprite();
            image.preserveAspect = true;
            Button b = r.gameObject.AddComponent<Button>();
            b.targetGraphic = image;
            Quiet(b);
            b.onClick.AddListener(delegate { Sound(false); click(); });
            return b;
        }

        /// <summary>The game's font has no star.</summary>
        private static Sprite StarSprite()
        {
            if (star != null) return star;
            const int size = 64;
            Vector2[] p = new Vector2[10];
            for (int i = 0; i < 10; i++)
            {
                float a = Mathf.PI / 2f + i * Mathf.PI / 5f, r = i % 2 == 0 ? 30f : 13f;
                p[i] = new Vector2(size / 2f + Mathf.Cos(a) * r, size / 2f - 1.5f + Mathf.Sin(a) * r);
            }
            Texture2D t = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int hits = 0;
                    for (int k = 0; k < 16; k++)
                    {
                        float sx = x + (k % 4 + 0.5f) / 4f, sy = y + (k / 4 + 0.5f) / 4f;
                        bool inside = false;
                        for (int i = 0, j = 9; i < 10; j = i++)
                            if (p[i].y > sy != p[j].y > sy && sx < (p[j].x - p[i].x) * (sy - p[i].y) / (p[j].y - p[i].y) + p[i].x) inside = !inside;
                        if (inside) hits++;
                    }
                    px[y * size + x] = new Color(1f, 1f, 1f, hits / 16f);
                }
            t.SetPixels(px);
            t.Apply(true);
            return star = Sprite.Create(t, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f));
        }

        private static void Favour(string name)
        {
            SuitCloset.ToggleFavourite(name);
            ShowSuitTabs();
            ShowSuits();
            Choose(suitChosen);
        }

        // ---------------------------------------------------------------- lists

        private static string GroupOf(UnlockableSuit s)
        {
            SuitCloset.Source f = SuitCloset.From(SuitCloset.Info(s).unlockableName);
            return Cfg.SuitTabs.Value == SuitGroups.Mod ? f.Mod : f.Author;
        }

        private static void ShowSuitTabs()
        {
            suitGroupBy.text = "Tabs by: " + (Cfg.SuitTabs.Value == SuitGroups.Mod ? "Mod" : "Author");
            Clear(suitTabs);
            List<UnlockableSuit> all = SuitCloset.All();
            List<string> liked = SuitCloset.Favourites();
            Tab(TabAll, "All", all.Count);
            Tab(TabFavourites, "Favourites", all.Count(delegate(UnlockableSuit s) { return liked.Contains(SuitCloset.Info(s).unlockableName); }));
            foreach (IGrouping<string, UnlockableSuit> g in all.GroupBy(delegate(UnlockableSuit s) { return GroupOf(s); })
                .OrderBy(delegate(IGrouping<string, UnlockableSuit> x) { return x.Key; }, StringComparer.OrdinalIgnoreCase)) Tab(g.Key, g.Key, g.Count());
        }

        private static void Tab(string id, string name, int count)
        {
            Button b = Btn(suitTabs, name, delegate { suitTab = id; ShowSuitTabs(); ShowSuits(); suitScroll.Top(); });
            Height(b.gameObject, 46f);
            bool on = suitTab == id;
            if (on) b.GetComponent<Image>().color = Orange;
            TextMeshProUGUI t = b.GetComponentInChildren<TextMeshProUGUI>();
            t.color = on ? Color.black : Color.white;
            t.alignment = TextAlignmentOptions.MidlineLeft;
            t.overflowMode = TextOverflowModes.Ellipsis;
            Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(12f, 0f), new Vector2(-52f, 0f));
            TextMeshProUGUI n = Text(b.transform, count.ToString(), 17f, on ? Color.black : Grey);
            n.alignment = TextAlignmentOptions.MidlineRight;
            Place(n.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 0f), new Vector2(-12f, 0f));
        }

        private static void ShowSuits()
        {
            Clear(suitTiles);
            suitTile.Clear();
            suitWaiting.Clear();
            List<string> liked = SuitCloset.Favourites();
            List<UnlockableSuit> some = SuitCloset.All().Where(delegate(UnlockableSuit s)
            {
                return suitTab == TabAll || (suitTab == TabFavourites ? liked.Contains(SuitCloset.Info(s).unlockableName) : GroupOf(s) == suitTab);
            }).ToList();
            if (some.Count == 0)
            {
                Height(Text(suitTiles, "Click the star of a suit to find it here.", 22f, Grey).gameObject, 60f);
                return;
            }
            GameObject grid = new GameObject("Grid", typeof(RectTransform));
            grid.transform.SetParent(suitTiles, false);
            GridLayoutGroup l = grid.AddComponent<GridLayoutGroup>();
            l.cellSize = new Vector2(158f, 226f);
            l.spacing = new Vector2(8f, 8f);
            l.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            l.constraintCount = 4;
            foreach (UnlockableSuit one in some)
            {
                UnlockableSuit s = one;
                UnlockableItem info = SuitCloset.Info(s);
                Button b = Btn(grid.transform, info.unlockableName, delegate { Choose(s); });
                suitTile[s.suitID] = b.GetComponent<Image>();
                TextMeshProUGUI t = b.GetComponentInChildren<TextMeshProUGUI>();
                t.color = Color.white;
                t.fontSize = 17f;
                t.overflowMode = TextOverflowModes.Ellipsis;
                Place(t.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(8f, 6f), new Vector2(-8f, 34f));
                RectTransform pic = new GameObject("Picture", typeof(RectTransform)).GetComponent<RectTransform>();
                pic.SetParent(b.transform, false);
                Place(pic, Vector2.zero, Vector2.one, new Vector2(8f, 36f), new Vector2(-8f, -8f));
                Image shown = pic.gameObject.AddComponent<Image>();
                shown.preserveAspect = true;
                shown.raycastTarget = false;
                shown.sprite = SuitModels.Picture(info);
                shown.enabled = shown.sprite != null;
                if (shown.sprite == null) suitWaiting.Enqueue(new KeyValuePair<UnlockableItem, Image>(info, shown));
                Image si;
                Button f = Star(b.transform, delegate { Favour(info.unlockableName); }, out si);
                Place(f.GetComponent<RectTransform>(), Vector2.one, Vector2.one, new Vector2(-34f, -34f), new Vector2(-6f, -6f));
                si.color = liked.Contains(info.unlockableName) ? Orange : new Color(1f, 1f, 1f, 0.22f);
            }
        }

        private static void Choose(UnlockableSuit s)
        {
            bool other = suitChosen != s || suitFigure.Count == 0 || suitFigure[0] == null;
            suitChosen = s;
            PlayerControllerB p = GameNetworkManager.Instance.localPlayerController;
            foreach (KeyValuePair<int, Image> t in suitTile) t.Value.color = s != null && t.Key == s.suitID ? new Color(0.62f, 0.28f, 0.06f) : Field;
            suitWear.gameObject.SetActive(s != null);
            suitStar.gameObject.SetActive(s != null);
            if (s == null) { suitName.text = suitFrom.text = ""; Clear(suitPreview); suitFigure.Clear(); return; }
            UnlockableItem info = SuitCloset.Info(s);
            SuitCloset.Source from = SuitCloset.From(info.unlockableName);
            suitName.text = info.unlockableName;
            suitFrom.text = from.Mod + (from.Author == "Unknown" ? "" : "  by " + from.Author);
            suitStarImage.color = SuitCloset.Favourites().Contains(info.unlockableName) ? Orange : Grey;
            bool worn = p.currentSuitID == s.suitID;
            suitWear.interactable = !worn;
            suitWear.GetComponentInChildren<TextMeshProUGUI>().text = worn ? "You are wearing this" : "Wear";
            if (!other) return;
            Clear(suitPreview);
            suitYaw = 160f;
            suitFigure = SuitModels.Draw(suitPreview, info, suitYaw);
        }

        private class SuitRunner : MonoBehaviour
        {
            private int opened;
            private bool dragging;

            private void OnEnable() { opened = Time.frameCount; dragging = false; }

            private void Update()
            {
                PlayerControllerB p = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
                // Esc and dying already ended the menu state.
                if (p == null || !p.inSpecialMenu || p.isPlayerDead) { suits.SetActive(false); return; }
                bool key = Time.frameCount > opened + 1 && p.playerActions.Movement.Interact.WasPressedThisFrame();
                if (key || !SuitCloset.InReach(p)) { Sound(true); CloseSuits(); return; }

                if (suitWaiting.Count > 0)
                {
                    KeyValuePair<UnlockableItem, Image> w = suitWaiting.Dequeue();
                    try
                    {
                        w.Value.sprite = SuitModels.Picture(w.Key) ?? SuitModels.MakePicture(w.Key);
                        w.Value.enabled = w.Value.sprite != null;
                    }
                    catch (Exception e) { Plugin.Log.LogWarning("Suit picture: " + w.Key.unlockableName + ": " + e.Message); }
                }

                Mouse m = Mouse.current;
                if (m != null)
                {
                    if (m.leftButton.wasPressedThisFrame && RectTransformUtility.RectangleContainsScreenPoint(suitPreview, m.position.ReadValue(), null)) dragging = true;
                    if (!m.leftButton.isPressed) dragging = false;
                }
                // Turns slowly by itself, or with the mouse.
                suitYaw += dragging ? -m.delta.ReadValue().x * 0.6f : 25f * Time.unscaledDeltaTime;
                for (int i = 0; i < suitFigure.Count; i++)
                {
                    SuitFigure f = suitFigure[i];
                    if (f == null) continue;
                    f.Turn(suitYaw);
                    if (i == 0) continue;
                    if (f.Behind) f.transform.SetAsFirstSibling();
                    else f.transform.SetAsLastSibling();
                }
            }
        }
    }
}
