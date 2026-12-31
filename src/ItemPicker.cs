using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace VanillaPlus
{
    /// <summary>Second page of the config menu: click items instead of typing their names.</summary>
    internal static partial class ConfigMenu
    {
        private class Tile
        {
            internal string Name, AssetName; // AssetName is null for names no installed item has
            internal bool Scrap;
            internal GameObject Object;
            internal Image Back;
            internal TextMeshProUGUI Label;

            internal bool Is(string part)
            {
                string n = Cfg.Norm(part);
                return n == Cfg.Norm(Name) || (AssetName != null && n == Cfg.Norm(AssetName));
            }
        }

        private static readonly string[] Filters = { "All", "Tools", "Scrap", "Selected" };
        private static List<Item> items = new List<Item>();
        private static readonly Dictionary<Item, GameObject> prefabOf = new Dictionary<Item, GameObject>();
        private static RectTransform picker;
        private static Action pickerDone;

        /// <summary>Shows an item's picture and swaps in the generated one when it is ready.</summary>
        private class ItemPicture : MonoBehaviour
        {
            internal Item Item;
            internal Image Image;

            internal void Update()
            {
                Sprite s = ItemIcons.Get(Item);
                if (Image.sprite != s) Image.sprite = s;
                Image.enabled = s != null;
            }
        }

        private static bool IsItemList(ConfigEntryBase e)
        {
            return e.ConfigFile == Cfg.File && e.SettingType == typeof(string) && items.Count > 0 && e != Cfg.SuitFavourites && !e.Definition.Key.EndsWith(" name");
        }

        /// <summary>
        /// The ship and its item list are not loaded in the main menu, but every item that can
        /// appear in the game, modded ones included, has to be registered as a network prefab.
        /// </summary>
        private static List<Item> FindItems()
        {
            List<Item> found = new List<Item>();
            try
            {
                NetworkManager nm = NetworkManager.Singleton;
                if (nm != null)
                {
                    IEnumerable<NetworkPrefab> prefabs = nm.NetworkConfig.Prefabs.Prefabs;
                    foreach (NetworkPrefabsList l in nm.NetworkConfig.Prefabs.NetworkPrefabsLists)
                        if (l != null) prefabs = prefabs.Concat(l.PrefabList);
                    foreach (NetworkPrefab p in prefabs)
                    {
                        GrabbableObject g = p == null || p.Prefab == null ? null : p.Prefab.GetComponent<GrabbableObject>();
                        if (g == null || g is RagdollGrabbableObject || g.itemProperties == null) continue;
                        found.Add(g.itemProperties);
                        prefabOf[g.itemProperties] = p.Prefab;
                    }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("Config menu: item list: " + e.Message); }
            return found.Where(delegate(Item i) { return i != null && Cfg.Norm(i.itemName).Length > 0; })
                .GroupBy(delegate(Item i) { return Cfg.Norm(i.itemName); })
                .Select(delegate(IGrouping<string, Item> g) { return g.First(); })
                .OrderBy(delegate(Item i) { return i.itemName; }, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>Every item, also those the picker hides because another one has the same name.</summary>
        private static void MakePictures()
        {
            ItemIcons.Request(prefabOf);
        }

        private static List<string> Parts(ConfigEntryBase e)
        {
            return ((string)e.BoxedValue ?? "").Split(new[] { ',' }).Select(delegate(string s) { return s.Trim(); })
                .Where(delegate(string s) { return Cfg.Norm(s).Length > 0; }).ToList();
        }

        private static Action ItemButton(ConfigEntryBase e, RectTransform parent)
        {
            Button b = null;
            Action show = delegate
            {
                int n = Parts(e).Count;
                b.GetComponentInChildren<TextMeshProUGUI>().text = (n == 0 ? "No items" : n == 1 ? "1 item" : n + " items") + "   >";
            };
            b = Btn(parent, "", delegate { OpenPicker(e, show); });
            Height(b.gameObject, 40f);
            show();
            return show;
        }

        private static void ClosePicker()
        {
            if (picker == null) return;
            Action done = pickerDone;
            picker.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(picker.gameObject);
            picker = null;
            pickerDone = null;
            if (done != null) done();
        }

        private static void OpenPicker(ConfigEntryBase e, Action done)
        {
            ClosePicker();
            EndCapture();
            Flush();
            pickerDone = done;
            picker = Round(window, "Items", new Color(Dark.r, Dark.g, Dark.b, 1f));
            Place(picker, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            // Two-handed items never go into an extra slot.
            bool slots = Cfg.SlotExtra.Any(delegate(Synced<string> s) { return s.Key == e.Definition.Section + "." + e.Definition.Key; });
            List<Tile> tiles = new List<Tile>();
            Dictionary<Tile, Item> pictures = new Dictionary<Tile, Item>();
            foreach (Item i in items)
            {
                Tile t = new Tile { Name = i.itemName, AssetName = i.name, Scrap = i.isScrap };
                if (slots && i.twoHanded && !Parts(e).Any(t.Is)) continue;
                tiles.Add(t);
                pictures[t] = i;
            }
            // Typed names of items that are not installed: keep them visible, so they can be removed.
            List<Tile> unknown = new List<Tile>();
            foreach (string part in Parts(e))
                if (!tiles.Concat(unknown).Any(delegate(Tile t) { return t.Is(part); })) unknown.Add(new Tile { Name = part });

            TextMeshProUGUI head = Text(picker, e.Definition.Key, 32f, Orange);
            Place(head.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(24f, -54f), new Vector2(-220f, -10f));
            TextMeshProUGUI count = Text(picker, "", 20f, Grey);
            Place(count.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(24f, -84f), new Vector2(-220f, -54f));
            Place(Btn(picker, "Done", ClosePicker).GetComponent<RectTransform>(), Vector2.one, Vector2.one, new Vector2(-190f, -68f), new Vector2(-20f, -20f));

            RectTransform bar = Horizontal(picker, "Filter");
            Place(bar, new Vector2(0f, 1f), Vector2.one, new Vector2(8f, -152f), new Vector2(-8f, -92f));
            SmoothScroll scroll;
            RectTransform list = Scroll(picker, new Vector2(20f, 20f), new Vector2(-20f, -156f), Vector2.one, 8f, out scroll);

            GameObject[] heads = new GameObject[3];
            List<Tile>[] groups =
            {
                tiles.Where(delegate(Tile t) { return !t.Scrap; }).ToList(),
                tiles.Where(delegate(Tile t) { return t.Scrap; }).ToList(),
                unknown
            };
            string[] names = { "TOOLS AND EQUIPMENT", "SCRAP", "NOT INSTALLED" };
            Button[] chips = new Button[Filters.Length];
            int filter = 0;
            string search = "";

            Action paint = delegate
            {
                List<string> parts = Parts(e);
                foreach (Tile t in tiles.Concat(unknown))
                {
                    bool on = parts.Any(t.Is);
                    t.Back.color = on ? Orange : RowColour;
                    t.Label.color = on ? Color.black : Color.white;
                }
                count.text = parts.Count + " selected.   " + (e.Description == null ? "" : e.Description.Description.Replace("[Host] ", ""));
            };
            Action apply = delegate
            {
                List<string> parts = Parts(e);
                string wanted = Cfg.Norm(search);
                for (int g = 0; g < groups.Length; g++)
                {
                    bool any = false;
                    foreach (Tile t in groups[g])
                    {
                        bool visible = (wanted.Length == 0 || Cfg.Norm(t.Name).Contains(wanted))
                            && (filter == 0 || (filter == 1 && g == 0) || (filter == 2 && g == 1) || (filter == 3 && parts.Any(t.Is)));
                        t.Object.SetActive(visible);
                        any |= visible;
                    }
                    if (heads[g] != null) heads[g].SetActive(any);
                }
                for (int i = 0; i < chips.Length; i++)
                {
                    chips[i].image.color = i == filter ? Orange : Field;
                    chips[i].GetComponentInChildren<TextMeshProUGUI>().color = i == filter ? Color.black : Orange;
                }
                scroll.Top();
            };
            Action<IEnumerable<Tile>, bool> choose = delegate(IEnumerable<Tile> which, bool on)
            {
                List<string> parts = Parts(e);
                foreach (Tile t in which)
                {
                    if (!on) parts.RemoveAll(t.Is);
                    else if (!parts.Any(t.Is)) parts.Add(t.AssetName != null && t.Name.Contains(",") ? t.AssetName : t.Name.Trim());
                }
                Set(e, string.Join(",", parts.ToArray()));
                paint();
            };
            Func<List<Tile>> shown = delegate
            {
                return tiles.Concat(unknown).Where(delegate(Tile t) { return t.Object.activeSelf; }).ToList();
            };

            for (int g = 0; g < groups.Length; g++)
            {
                if (groups[g].Count == 0) continue;
                // Heading and grid share one parent, so both vanish together.
                heads[g] = new GameObject("Group", typeof(RectTransform));
                heads[g].transform.SetParent(list, false);
                VerticalLayoutGroup v = heads[g].AddComponent<VerticalLayoutGroup>();
                v.childForceExpandHeight = false;
                v.spacing = 4f;
                v.padding = new RectOffset(4, 4, 0, 10);
                Height(Text(heads[g].transform, names[g], 18f, Grey).gameObject, 34f);
                GameObject grid = new GameObject("Grid", typeof(RectTransform));
                grid.transform.SetParent(heads[g].transform, false);
                GridLayoutGroup l = grid.AddComponent<GridLayoutGroup>();
                l.cellSize = new Vector2(328f, 54f);
                l.spacing = new Vector2(8f, 8f);
                l.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                l.constraintCount = 5;
                foreach (Tile t in groups[g])
                {
                    Tile tile = t;
                    Button b = Btn(grid.transform, t.Name, delegate { choose(new[] { tile }, !Parts(e).Any(tile.Is)); });
                    t.Object = b.gameObject;
                    t.Back = b.image;
                    t.Label = b.GetComponentInChildren<TextMeshProUGUI>();
                    t.Label.alignment = TextAlignmentOptions.MidlineLeft;
                    t.Label.overflowMode = TextOverflowModes.Ellipsis;
                    Item shownItem;
                    bool picture = pictures.TryGetValue(t, out shownItem);
                    Place(t.Label.rectTransform, Vector2.zero, Vector2.one, new Vector2(picture ? 58f : 14f, 0f), new Vector2(-8f, 0f));
                    if (!picture) continue;
                    RectTransform r = Box(b.transform, "Icon", Color.white);
                    Place(r, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, -21f), new Vector2(50f, 21f));
                    Image i = r.GetComponent<Image>();
                    i.preserveAspect = true;
                    i.raycastTarget = false;
                    ItemPicture ip = r.gameObject.AddComponent<ItemPicture>();
                    ip.Item = shownItem;
                    ip.Image = i;
                    ip.Update();
                }
            }

            TMP_InputField field = MakeField(bar);
            Width(field.gameObject, 420f);
            Height(field.gameObject, 42f);
            TextMeshProUGUI empty = Text(field.textViewport, "Search...", 20f, Grey);
            Place(empty.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            field.placeholder = empty;
            field.onValueChanged.AddListener(delegate(string s) { search = s; apply(); });
            for (int i = 0; i < Filters.Length; i++)
            {
                int n = i;
                chips[i] = Btn(bar, Filters[i], delegate { filter = n; apply(); });
                Width(chips[i].gameObject, 130f);
                Height(chips[i].gameObject, 42f);
            }
            RectTransform gap = new GameObject("Gap", typeof(RectTransform)).GetComponent<RectTransform>();
            gap.SetParent(bar, false);
            Layout(gap.gameObject).flexibleWidth = 1f;
            Button all = Btn(bar, "Select shown", delegate { choose(shown(), true); });
            Button none = Btn(bar, "Clear shown", delegate { choose(shown(), false); });
            foreach (Button b in new[] { all, none })
            {
                Width(b.gameObject, 190f);
                Height(b.gameObject, 42f);
            }
            paint();
            apply();
        }
    }
}
