using System;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace VanillaPlus
{
    /// <summary>The list of everything in the closet. Built from the same parts as the config window.</summary>
    internal static partial class ConfigMenu
    {
        private static GameObject storage;
        private static RectTransform storageList;
        private static SmoothScroll storageScroll;
        private static TextMeshProUGUI storageInfo;
        private static Button storagePut;
        private static string storageShown;

        internal static bool StorageOpen { get { return storage != null && storage.activeSelf; } }

        internal static void OpenStorage(PlayerControllerB p)
        {
            try
            {
                font = p.cursorTip.font;
                if (storage == null) BuildStorage();
                p.inSpecialMenu = true; // stops looking around, using items and interacting; Esc closes it
                p.cursorIcon.enabled = false;
                p.cursorTip.text = "";
                Cursor.lockState = CursorLockMode.None;
                Cursor.SetCursor(HUDManager.Instance.defaultCursorTex, Vector2.zero, CursorMode.Auto);
                Cursor.visible = true;
                storage.SetActive(true);
                storageShown = null;
                RefreshStorage(p);
                storageScroll.Top();
                Sound(false);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Storage menu: " + e);
                CloseStorage();
            }
        }

        internal static void CloseStorage()
        {
            if (storage != null) storage.SetActive(false);
            PlayerControllerB p = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            if (p != null && p.inSpecialMenu) p.SetInSpecialMenu(false, default(SpecialHUDMenu)); // also gives the mouse back
        }

        /// <summary>Shown in the window, because it covers the messages of the HUD.</summary>
        internal static void StorageMessage(string text)
        {
            if (storageInfo == null) return;
            storageInfo.text = text;
            storageInfo.color = Orange;
        }

        private static void BuildStorage()
        {
            storage = new GameObject("VanillaPlusStorage");
            Canvas c = storage.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 400;
            CanvasScaler s = storage.AddComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            s.referenceResolution = new Vector2(1920f, 1080f);
            s.matchWidthOrHeight = 1f;
            storage.AddComponent<GraphicRaycaster>();
            storage.AddComponent<StorageRunner>();

            RectTransform w = Round(storage.transform, "Window", new Color(Dark.r, Dark.g, Dark.b, 0.94f));
            Place(w, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-600f, -380f), new Vector2(600f, 380f));
            Place(Text(w, "Storage", 32f, Orange).rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(24f, -54f), new Vector2(-480f, -10f));
            storageInfo = Text(w, "", 20f, Grey);
            Place(storageInfo.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(24f, -84f), new Vector2(-480f, -54f));
            storagePut = Btn(w, "Store held item", delegate { SmartStorage.PutHeld(); });
            Place(storagePut.GetComponent<RectTransform>(), Vector2.one, Vector2.one, new Vector2(-460f, -68f), new Vector2(-204f, -20f));
            Place(Btn(w, "Close", CloseStorage).GetComponent<RectTransform>(), Vector2.one, Vector2.one, new Vector2(-190f, -68f), new Vector2(-20f, -20f));
            storageList = Scroll(w, new Vector2(20f, 20f), new Vector2(-20f, -96f), Vector2.one, 8f, out storageScroll);
        }

        private static void RefreshStorage(PlayerControllerB p)
        {
            string problem = SmartStorage.PutProblem(p);
            storagePut.gameObject.SetActive(problem == null);

            List<KeyValuePair<Item, int>> all = SmartStorage.Contents();
            string now = string.Join("|", all.Select(delegate(KeyValuePair<Item, int> k) { return k.Key.GetInstanceID() + ":" + k.Value; }).ToArray());
            if (now == storageShown) return;
            storageShown = now;
            Clear(storageList);
            int value = SmartStorage.Value();
            storageInfo.color = Grey;
            storageInfo.text = all.Count == 0 ? "" : "Click an item to take it." + (value > 0 ? "   Scrap value: " + value : "");
            if (all.Count == 0)
            {
                Height(Text(storageList, "Nothing stored yet. Put items into the box on the side of the closet.", 22f, Grey).gameObject, 60f);
                return;
            }
            StorageGroup("TOOLS AND EQUIPMENT", all.Where(delegate(KeyValuePair<Item, int> k) { return !k.Key.isScrap; }));
            StorageGroup("SCRAP", all.Where(delegate(KeyValuePair<Item, int> k) { return k.Key.isScrap; }));
        }

        private static void StorageGroup(string name, IEnumerable<KeyValuePair<Item, int>> which)
        {
            List<KeyValuePair<Item, int>> kinds = which.OrderBy(delegate(KeyValuePair<Item, int> k) { return k.Key.itemName; }, StringComparer.OrdinalIgnoreCase).ToList();
            if (kinds.Count == 0) return;
            Height(Text(storageList, name, 18f, Grey).gameObject, 34f);
            GameObject grid = new GameObject("Grid", typeof(RectTransform));
            grid.transform.SetParent(storageList, false);
            GridLayoutGroup l = grid.AddComponent<GridLayoutGroup>();
            l.cellSize = new Vector2(276f, 72f);
            l.spacing = new Vector2(8f, 8f);
            l.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            l.constraintCount = 4;
            foreach (KeyValuePair<Item, int> k in kinds)
            {
                Item kind = k.Key;
                Button b = Btn(grid.transform, kind.itemName, delegate { SmartStorage.Take(kind); });
                TextMeshProUGUI t = b.GetComponentInChildren<TextMeshProUGUI>();
                t.color = Color.white;
                t.alignment = TextAlignmentOptions.MidlineLeft;
                t.overflowMode = TextOverflowModes.Ellipsis;
                Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(74f, 0f), new Vector2(k.Value > 1 ? -54f : -8f, 0f));
                if (k.Value > 1)
                {
                    TextMeshProUGUI n = Text(b.transform, "x" + k.Value, 22f, Orange);
                    n.alignment = TextAlignmentOptions.MidlineRight;
                    Place(n.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 0f), new Vector2(-12f, 0f));
                }
                RectTransform r = Box(b.transform, "Icon", Color.white);
                Place(r, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, -29f), new Vector2(66f, 29f));
                Image i = r.GetComponent<Image>();
                i.preserveAspect = true;
                i.raycastTarget = false;
                ItemPicture ip = r.gameObject.AddComponent<ItemPicture>();
                ip.Item = kind;
                ip.Image = i;
                ip.Update();
            }
        }

        private class StorageRunner : MonoBehaviour
        {
            private int opened;

            private void OnEnable() { opened = Time.frameCount; }

            private void Update()
            {
                PlayerControllerB p = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
                // Esc and dying already ended the menu state.
                if (p == null || !p.inSpecialMenu || p.isPlayerDead) { storage.SetActive(false); return; }
                bool key = Time.frameCount > opened + 1 && p.playerActions.Movement.Interact.WasPressedThisFrame();
                if (key || !SmartStorage.InReach(p)) { Sound(true); CloseStorage(); return; }
                RefreshStorage(p);
            }
        }
    }
}
