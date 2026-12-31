using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

namespace VanillaPlus
{
    /// <summary>In-game editor for the BepInEx configs of all installed mods.</summary>
    internal static partial class ConfigMenu
    {
        private const int PageSize = 50;
        private static readonly Color Orange = new Color(1f, 0.45f, 0.1f), Dark = new Color(0.07f, 0.03f, 0.02f, 0.98f),
            RowColour = new Color(1f, 0.45f, 0.1f, 0.07f), Field = new Color(0.3f, 0.12f, 0.04f, 1f),
            Blue = new Color(0.35f, 0.65f, 0.9f), Grey = new Color(0.75f, 0.68f, 0.62f);

        private class Mod
        {
            internal string Name, Info = "";
            internal ConfigFile File;
            internal Sprite Icon;
        }

        // Config files that mods create on their own, besides the standard one.
        private static readonly List<ConfigFile> extraFiles = new List<ConfigFile>();
        private static GameObject root, owner;
        private static TMP_FontAsset font;
        private static TextMeshProUGUI title, subtitle;
        private static RectTransform window, header, modList, sectionList, settingList;
        private static SmoothScroll sectionScroll, settingScroll;
        private static Mod current;
        private static string currentSection;
        private static MenuManager menu;
        private static float nextTick;
        private static Sprite rounded;
        private static readonly Dictionary<string, Sprite> icons = new Dictionary<string, Sprite>();

        private static ConfigEntryBase capture;
        private static Action captureDone;
        private static int captureFrame;
        private static ConfigEntryBase pending;
        private static object pendingValue;
        private static float pendingAt;

        internal static void TrackFiles(Harmony h)
        {
            try
            {
                h.Patch(AccessTools.Constructor(typeof(ConfigFile), new[] { typeof(string), typeof(bool), typeof(BepInPlugin) }),
                    null, new HarmonyMethod(AccessTools.Method(typeof(ConfigMenu), "FileCreated")));
            }
            catch (Exception e) { Plugin.Log.LogWarning("Config menu: extra config files will not be listed. " + e.Message); }
        }

        private static void FileCreated(ConfigFile __instance) { extraFiles.Add(__instance); }

        // ---------------------------------------------------------------- menu button

        // Only in the main menu on purpose: nothing can be changed during a round.
        [HarmonyPatch(typeof(MenuManager), "Start"), HarmonyPostfix]
        private static void MainMenu(MenuManager __instance)
        {
            if (__instance.isInitScene) return;
            AddButton(__instance.menuButtons, "SettingsButton", 38.5f);
            if (!Cfg.HotbarPictures.Value) return;
            FindItems();
            MakePictures();
        }

        /// <summary>Puts a copy of the settings button below it. Settings and everything above move up one place.</summary>
        private static void AddButton(GameObject panel, string template, float step)
        {
            if (!Cfg.ConfigMenuEnabled.Value) return;
            try
            {
                Button src = panel == null ? null : panel.GetComponentsInChildren<Button>(true).FirstOrDefault(delegate(Button b) { return b.name == template; });
                if (src == null) { Plugin.Log.LogWarning("Config menu: button '" + template + "' not found."); return; }
                RectTransform sr = src.GetComponent<RectTransform>();
                Vector2 place = sr.anchoredPosition;
                foreach (Transform t in sr.parent)
                {
                    RectTransform r = t as RectTransform;
                    // Hidden ones too: the LAN button takes the place of the join button.
                    if (r != null && t.GetComponent<Button>() != null && r.anchorMin == sr.anchorMin && Mathf.Abs(r.anchoredPosition.x - place.x) < 20f
                        && r.anchoredPosition.y > place.y - 1f) r.anchoredPosition += new Vector2(0f, step);
                }
                GameObject g = UnityEngine.Object.Instantiate(src.gameObject, sr.parent);
                g.name = "VPS_ModConfig";
                g.GetComponent<RectTransform>().anchoredPosition = place;
                TextMeshProUGUI label = g.GetComponentInChildren<TextMeshProUGUI>(true);
                label.text = "> Mod config";
                Button button = g.GetComponent<Button>();
                button.onClick = new Button.ButtonClickedEvent(); // drops the copied "open settings"
                button.onClick.AddListener(delegate { Sound(false); Open(g, label.font); });
            }
            catch (Exception e) { Plugin.Log.LogError("Config menu button: " + e); }
        }

        // ---------------------------------------------------------------- window

        private static void Open(GameObject button, TMP_FontAsset f)
        {
            try
            {
                owner = button;
                font = f;
                if (root == null) BuildWindow();
                root.SetActive(true);
                items = FindItems();
                MakePictures();
                List<Mod> mods = Mods();
                if (current == null || !mods.Any(delegate(Mod m) { return m.File == current.File; }))
                    current = mods.FirstOrDefault(delegate(Mod m) { return m.File == Cfg.File; }) ?? mods.FirstOrDefault();
                ShowMods(mods);
                if (current != null) ShowSections(currentSection);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Config menu: " + e);
                Close();
            }
        }

        private static void Close()
        {
            ClosePicker();
            Flush();
            EndCapture();
            if (root != null) root.SetActive(false);
        }

        // ---------------------------------------------------------------- sounds

        /// <summary>The click sounds of the game's own menu.</summary>
        private static void Sound(bool back) { Play(back ? GameNetworkManager.Instance.buttonCancelSFX : GameNetworkManager.Instance.buttonPressSFX, 1f); }

        /// <summary>Quiet ticks while a slider moves.</summary>
        private static void Tick()
        {
            if (Time.unscaledTime < nextTick) return;
            nextTick = Time.unscaledTime + 0.07f;
            Play(GameNetworkManager.Instance.buttonSelectSFX, 0.5f);
        }

        private static void Play(AudioClip clip, float volume)
        {
            if (clip == null) return;
            if (menu == null) menu = UnityEngine.Object.FindObjectOfType<MenuManager>();
            if (menu != null && menu.MenuAudio != null) menu.MenuAudio.PlayOneShot(clip, volume);
            else if (HUDManager.Instance != null && HUDManager.Instance.UIAudio != null) HUDManager.Instance.UIAudio.PlayOneShot(clip, volume);
        }

        private static List<Mod> Mods()
        {
            List<Mod> l = new List<Mod>();
            foreach (PluginInfo p in Chainloader.PluginInfos.Values)
            {
                if ((object)p.Instance == null || p.Instance.Config == null || p.Instance.Config.Count == 0) continue;
                l.Add(new Mod { Name = p.Metadata.Name, Info = "v" + p.Metadata.Version, File = p.Instance.Config, Icon = Icon(p.Location) });
            }
            foreach (ConfigFile f in extraFiles)
            {
                ConfigFile file = f;
                if (f.Count == 0 || l.Any(delegate(Mod m) { return m.File == file; })) continue;
                l.Add(new Mod { Name = Path.GetFileNameWithoutExtension(f.ConfigFilePath), File = f });
            }
            return l.OrderBy(delegate(Mod m) { return m.Name; }, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static void BuildWindow()
        {
            root = new GameObject("VanillaPlusConfig");
            UnityEngine.Object.DontDestroyOnLoad(root);
            Canvas c = root.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 500;
            CanvasScaler s = root.AddComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            s.referenceResolution = new Vector2(1920f, 1080f);
            s.matchWidthOrHeight = 1f;
            root.AddComponent<GraphicRaycaster>();
            root.AddComponent<Runner>();

            // Covers the whole screen, so nothing behind the window can be clicked.
            Place(Box(root.transform, "Dim", new Color(0f, 0f, 0f, 0.8f)), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            RectTransform w = window = Round(root.transform, "Window", Dark);
            Place(w, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-880f, -500f), new Vector2(880f, 500f));

            header = new GameObject("Header", typeof(RectTransform)).GetComponent<RectTransform>();
            header.SetParent(w, false);
            Place(header, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -84f), new Vector2(92f, -12f));
            title = Text(w, "", 32f, Orange);
            Place(title.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(104f, -54f), new Vector2(-220f, -10f));
            subtitle = Text(w, "", 20f, Grey);
            Place(subtitle.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(104f, -84f), new Vector2(-220f, -54f));
            RectTransform close = Btn(w, "Close", Close).GetComponent<RectTransform>();
            Place(close, Vector2.one, Vector2.one, new Vector2(-190f, -68f), new Vector2(-20f, -20f));
            TextMeshProUGUI hint = Text(w, "Changes are saved at once. Some mods only read them after a restart.", 18f, Grey);
            Place(hint.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(24f, 8f), new Vector2(-24f, 40f));

            Heading(w, "MODS", 24f);
            Heading(w, "SECTIONS", 370f);
            Heading(w, "SETTINGS", 696f);
            SmoothScroll unused;
            modList = Scroll(w, new Vector2(20f, 48f), new Vector2(350f, -122f), new Vector2(0f, 1f), 5f, out unused);
            sectionList = Scroll(w, new Vector2(366f, 48f), new Vector2(676f, -122f), new Vector2(0f, 1f), 5f, out sectionScroll);
            settingList = Scroll(w, new Vector2(692f, 48f), new Vector2(-20f, -122f), Vector2.one, 8f, out settingScroll);
        }

        private static void Heading(Transform parent, string text, float x)
        {
            Place(Text(parent, text, 17f, Grey).rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, -120f), new Vector2(x + 300f, -94f));
        }

        /// <summary>The mod's own icon, or its first letter if it has none.</summary>
        private static void Picture(Transform parent, Mod m, float size, float x)
        {
            RectTransform r = Round(parent, "Icon", m.Icon != null ? Color.white : Field);
            Place(r, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(x, -size / 2f), new Vector2(x + size, size / 2f));
            Image i = r.GetComponent<Image>();
            i.raycastTarget = false;
            if (m.Icon != null)
            {
                i.type = Image.Type.Simple;
                i.sprite = m.Icon;
                return;
            }
            TextMeshProUGUI t = Text(r, m.Name.Length > 0 ? m.Name.Substring(0, 1).ToUpperInvariant() : "?", size * 0.6f, Orange);
            t.alignment = TextAlignmentOptions.Center;
            Place(t.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        }

        /// <summary>Mod managers put icon.png into the mod's folder, sometimes above the DLL.</summary>
        private static Sprite Icon(string dll)
        {
            if (string.IsNullOrEmpty(dll)) return null;
            Sprite s;
            if (icons.TryGetValue(dll, out s)) return s;
            try
            {
                string plugins = Path.GetFullPath(Paths.PluginPath);
                DirectoryInfo d = Directory.GetParent(Path.GetFullPath(dll));
                for (int i = 0; i < 4 && d != null && !string.Equals(d.FullName, plugins, StringComparison.OrdinalIgnoreCase); i++, d = d.Parent)
                {
                    string file = Path.Combine(d.FullName, "icon.png");
                    if (!File.Exists(file)) continue;
                    Texture2D t = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                    if (ImageConversion.LoadImage(t, File.ReadAllBytes(file), true))
                        s = Sprite.Create(t, new Rect(0f, 0f, t.width, t.height), new Vector2(0.5f, 0.5f));
                    break;
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("Config menu: no icon for " + Path.GetFileName(dll) + ": " + e.Message); }
            icons[dll] = s;
            return s;
        }

        private static void ShowMods(List<Mod> mods)
        {
            Clear(modList);
            foreach (Mod m in mods)
            {
                Mod mod = m;
                Button b = Btn(modList, m.Name, delegate { current = mod; ShowMods(mods); ShowSections(null); });
                Height(b.gameObject, 52f);
                TextMeshProUGUI t = b.GetComponentInChildren<TextMeshProUGUI>();
                t.alignment = TextAlignmentOptions.MidlineLeft;
                t.overflowMode = TextOverflowModes.Ellipsis;
                Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(56f, 0f), new Vector2(-8f, 0f));
                Picture(b.transform, m, 40f, 6f);
                if (m.File == current.File) { b.image.color = Orange; t.color = Color.black; }
            }
        }

        /// <summary>Lists the sections of the current mod and opens one of them (null = the first).</summary>
        private static void ShowSections(string open)
        {
            Clear(header);
            Picture(header, current, 72f, 0f);
            title.text = current.Name;

            List<IGrouping<string, ConfigDefinition>> all = current.File.Keys.ToList()
                .GroupBy(delegate(ConfigDefinition d) { return d.Section; })
                .OrderBy(delegate(IGrouping<string, ConfigDefinition> g) { return Number(g.Key); })
                .ThenBy(delegate(IGrouping<string, ConfigDefinition> g) { return g.Key; }, StringComparer.OrdinalIgnoreCase).ToList();
            bool keep = all.Any(delegate(IGrouping<string, ConfigDefinition> g) { return g.Key == open; });
            currentSection = keep ? open : all.Count > 0 ? all[0].Key : null;

            Clear(sectionList);
            foreach (IGrouping<string, ConfigDefinition> g in all)
            {
                string name = g.Key;
                Button b = Btn(sectionList, Nice(name), delegate { ShowSections(name); });
                Height(b.gameObject, 46f);
                TextMeshProUGUI t = b.GetComponentInChildren<TextMeshProUGUI>();
                t.alignment = TextAlignmentOptions.MidlineLeft;
                t.overflowMode = TextOverflowModes.Ellipsis;
                Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(14f, 0f), new Vector2(-52f, 0f));
                TextMeshProUGUI n = Text(b.transform, g.Count().ToString(CultureInfo.InvariantCulture), 17f, Grey);
                n.alignment = TextAlignmentOptions.MidlineRight;
                Place(n.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 0f), new Vector2(-12f, 0f));
                if (name == currentSection) { b.image.color = Orange; t.color = n.color = Color.black; }
            }
            if (!keep) sectionScroll.Top();
            ShowSettings(current, currentSection, 0);
        }

        /// <summary>"10. HUD" belongs after "2. Spray"; sections without a number come first.</summary>
        private static int Number(string section)
        {
            int end = 0, n;
            while (end < section.Length && char.IsDigit(section[end])) end++;
            return int.TryParse(section.Substring(0, end), out n) ? n : -1;
        }

        /// <summary>Section name without a leading "3. ".</summary>
        private static string Nice(string section)
        {
            int i = 0;
            while (i < section.Length && char.IsDigit(section[i])) i++;
            if (i == 0 || i + 1 >= section.Length || (section[i] != '.' && section[i] != ')')) return section;
            string rest = section.Substring(i + 1).Trim();
            return rest.Length == 0 ? section : rest;
        }

        private static void ShowSettings(Mod mod, string section, int page)
        {
            Flush();
            EndCapture();
            Clear(settingList);
            List<ConfigEntryBase> all = mod.File.Keys.ToList().Where(delegate(ConfigDefinition d) { return d.Section == section; })
                .Select(delegate(ConfigDefinition d) { return mod.File[d]; }).ToList();
            int pages = Mathf.Max(1, (all.Count + PageSize - 1) / PageSize);
            page = Mathf.Clamp(page, 0, pages - 1);
            subtitle.text = mod.Info + (mod.Info.Length > 0 ? "   " : "") + (section == null ? "" : Nice(section))
                + (pages > 1 ? "   (page " + (page + 1) + " of " + pages + ")" : "");

            foreach (ConfigEntryBase e in all.Skip(page * PageSize).Take(PageSize)) Row(e);
            if (pages > 1)
            {
                RectTransform nav = Horizontal(settingList, "Pages");
                Height(nav.gameObject, 58f);
                int p = page;
                if (page > 0) Height(Btn(nav, "< Previous page", delegate { ShowSettings(mod, section, p - 1); }).gameObject, 42f);
                if (page < pages - 1) Height(Btn(nav, "Next page >", delegate { ShowSettings(mod, section, p + 1); }).gameObject, 42f);
            }
            settingScroll.Top();
        }

        private static void Row(ConfigEntryBase e)
        {
            RectTransform row = Horizontal(settingList, "Row");
            row.GetComponent<HorizontalLayoutGroup>().padding = new RectOffset(22, 12, 12, 12);
            Rounded(row.gameObject.AddComponent<Image>(), RowColour);

            // Orange bar at the left edge = differs from the default.
            RectTransform mark = Round(row, "Changed", Orange);
            Layout(mark.gameObject).ignoreLayout = true;
            Place(mark, Vector2.zero, new Vector2(0f, 1f), new Vector2(5f, 8f), new Vector2(11f, -8f));

            GameObject info = new GameObject("Info", typeof(RectTransform));
            info.transform.SetParent(row, false);
            VerticalLayoutGroup v = info.AddComponent<VerticalLayoutGroup>();
            v.childForceExpandHeight = false;
            v.spacing = 3f;
            LayoutElement le = info.AddComponent<LayoutElement>();
            le.preferredWidth = 100f;
            le.flexibleWidth = 1f;

            string d = e.Description == null || e.Description.Description == null ? "" : e.Description.Description.Trim();
            bool host = d.StartsWith("[Host]"), local = d.StartsWith("[Local]");
            if (host || local) d = d.Substring(d.IndexOf(']') + 1).Trim();
            RectTransform head = Horizontal(info.transform, "Name");
            head.GetComponent<HorizontalLayoutGroup>().padding = new RectOffset();
            Text(head, e.Definition.Key, 22f, Color.white);
            if (host) Badge(head, "HOST", Orange);
            if (local) Badge(head, "ONLY YOU", Blue);
            if (d.Length > 0) Text(info.transform, d, 16f, Grey);

            RectTransform ctl = Horizontal(row, "Control");
            ctl.GetComponent<HorizontalLayoutGroup>().padding = new RectOffset();
            Width(ctl.gameObject, 380f);
            Action refresh;
            try { refresh = Control(e, ctl); }
            catch (Exception x)
            {
                Plugin.Log.LogWarning("Config menu: cannot show " + e.Definition + ": " + x.Message);
                refresh = delegate { };
            }
            Button reset = Btn(row, "Reset", delegate
            {
                pending = null;
                EndCapture();
                Set(e, e.DefaultValue);
                refresh();
            });
            Width(reset.gameObject, 84f);
            Height(reset.gameObject, 40f);

            RowState st = row.gameObject.AddComponent<RowState>();
            st.Entry = e;
            st.Mark = mark.gameObject;
            st.Reset = reset.gameObject.AddComponent<CanvasGroup>();
            st.Refresh();
        }

        private static void Badge(Transform parent, string text, Color c)
        {
            RectTransform r = Round(parent, "Badge", new Color(c.r, c.g, c.b, 0.22f));
            Width(r.gameObject, 18f + text.Length * 9f);
            Height(r.gameObject, 22f);
            TextMeshProUGUI t = Text(r, text, 14f, c);
            t.alignment = TextAlignmentOptions.Center;
            t.enableWordWrapping = false;
            Place(t.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        }

        /// <summary>Highlights changed settings; Reset is only offered for those.</summary>
        private class RowState : MonoBehaviour
        {
            internal ConfigEntryBase Entry;
            internal GameObject Mark;
            internal CanvasGroup Reset;

            internal void Refresh()
            {
                bool changed = !Equals(Entry.BoxedValue, Entry.DefaultValue);
                if (Mark.activeSelf != changed) Mark.SetActive(changed);
                Reset.alpha = changed ? 1f : 0f;
                Reset.interactable = Reset.blocksRaycasts = changed;
            }

            private void Update() { if (Time.frameCount % 8 == 0) Refresh(); }
        }

        // ---------------------------------------------------------------- controls

        /// <summary>Builds the control for one setting and returns what updates its display.</summary>
        private static Action Control(ConfigEntryBase e, RectTransform parent)
        {
            Type t = e.SettingType;
            AcceptableValueBase av = e.Description == null ? null : e.Description.AcceptableValues;

            if (t == typeof(bool))
            {
                RectTransform track = Round(parent, "Switch", Field), knob = null;
                TextMeshProUGUI l = null;
                Action show = delegate
                {
                    bool on = (bool)e.BoxedValue;
                    l.text = on ? "ON" : "OFF";
                    l.color = on ? Orange : Grey;
                    track.GetComponent<Image>().color = on ? Orange : Field;
                    knob.GetComponent<Image>().color = on ? Color.white : Grey;
                    float x = on ? 40f : 4f;
                    Place(knob, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(x, -14f), new Vector2(x + 28f, 14f));
                };
                Width(track.gameObject, 72f);
                Height(track.gameObject, 36f);
                knob = Round(track, "Knob", Color.white);
                knob.GetComponent<Image>().raycastTarget = false;
                Button b = track.gameObject.AddComponent<Button>();
                b.targetGraphic = track.GetComponent<Image>();
                Quiet(b);
                b.onClick.AddListener(delegate { Sound(false); Set(e, !(bool)e.BoxedValue); show(); });
                l = Text(parent, "", 20f, Grey);
                show();
                return show;
            }

            if (t == typeof(Key))
            {
                Button b = null;
                Action show = delegate
                {
                    Key k = (Key)e.BoxedValue;
                    b.GetComponentInChildren<TextMeshProUGUI>().text = k == Key.None ? "-" : KeybindMenu.KeyName(k);
                };
                b = Btn(parent, "", delegate
                {
                    EndCapture();
                    capture = e;
                    captureDone = show;
                    captureFrame = Time.frameCount;
                    b.GetComponentInChildren<TextMeshProUGUI>().text = "Press a key (Del = none)";
                    EventSystem.current.SetSelectedGameObject(null);
                });
                Height(b.gameObject, 40f);
                show();
                return show;
            }

            object[] choices = Choices(t, av);
            if (choices != null && choices.Length > 0)
            {
                TextMeshProUGUI label = null;
                Action show = delegate { label.text = Convert.ToString(e.BoxedValue, CultureInfo.InvariantCulture); };
                Action<int> move = delegate(int dir)
                {
                    int i = Array.IndexOf(choices, e.BoxedValue);
                    Set(e, choices[((i < 0 ? 0 : i + dir) % choices.Length + choices.Length) % choices.Length]);
                    show();
                };
                Button prev = Btn(parent, "<", delegate { move(-1); });
                Width(prev.gameObject, 44f);
                Height(prev.gameObject, 40f);
                label = Text(parent, "", 20f, Color.white);
                label.alignment = TextAlignmentOptions.Center;
                label.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
                Button next = Btn(parent, ">", delegate { move(1); });
                Width(next.gameObject, 44f);
                Height(next.gameObject, 40f);
                show();
                return show;
            }

            if (IsItemList(e)) return ItemButton(e, parent);
            return Input(e, parent, av);
        }

        private static object[] Choices(Type t, AcceptableValueBase av)
        {
            if (av != null)
            {
                System.Reflection.PropertyInfo p = av.GetType().GetProperty("AcceptableValues");
                Array a = p == null ? null : p.GetValue(av, null) as Array;
                if (a != null) return a.Cast<object>().ToArray();
            }
            if (!t.IsEnum || t.IsDefined(typeof(FlagsAttribute), false)) return null;
            object[] all = Enum.GetValues(t).Cast<object>().Distinct().ToArray();
            return all.Length <= 30 ? all : null; // long ones like KeyCode are typed in
        }

        private static bool IsNumber(Type t)
        {
            return t.IsPrimitive && t != typeof(bool) && t != typeof(char) && t != typeof(IntPtr) && t != typeof(UIntPtr);
        }

        private static Action Input(ConfigEntryBase e, RectTransform parent, AcceptableValueBase av)
        {
            Type t = e.SettingType;
            bool number = IsNumber(t);
            Slider slider = null;
            bool quiet = false;
            TMP_InputField field = null;

            double min = 0, max = 0;
            if (number && av != null && av.GetType().IsGenericType && av.GetType().GetGenericTypeDefinition() == typeof(AcceptableValueRange<>))
            {
                min = Convert.ToDouble(av.GetType().GetProperty("MinValue").GetValue(av, null), CultureInfo.InvariantCulture);
                max = Convert.ToDouble(av.GetType().GetProperty("MaxValue").GetValue(av, null), CultureInfo.InvariantCulture);
            }
            // Ranges like int.MinValue..int.MaxValue are useless on a slider.
            if (max > min && max - min <= 100000)
            {
                bool whole = t != typeof(float) && t != typeof(double);
                slider = MakeSlider(parent, (float)min, (float)max, whole);
                int digits = whole ? 0 : max - min >= 100 ? 0 : max - min >= 10 ? 1 : 2;
                slider.onValueChanged.AddListener(delegate(float f)
                {
                    if (quiet) return;
                    double v = Math.Min(max, Math.Max(min, Math.Round(f, digits)));
                    if (pending != null && pending != e) Flush();
                    Tick();
                    // Applied when the slider rests: every change writes the file and may be sent to the lobby.
                    pending = e;
                    pendingValue = Convert.ChangeType(v, t, CultureInfo.InvariantCulture);
                    pendingAt = Time.unscaledTime + 0.3f;
                    field.text = Convert.ToString(pendingValue, CultureInfo.InvariantCulture);
                });
            }

            field = MakeField(parent);
            if (slider != null) Width(field.gameObject, 120f);
            else field.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            Height(field.gameObject, 40f);

            Action show = delegate
            {
                field.text = e.GetSerializedValue();
                if (slider == null) return;
                quiet = true;
                slider.value = Convert.ToSingle(e.BoxedValue, CultureInfo.InvariantCulture);
                quiet = false;
            };
            field.onEndEdit.AddListener(delegate(string s)
            {
                if (pending == e) Flush();
                if (number) s = s.Trim().Replace(',', '.');
                // Invalid input is ignored by BepInEx, then the old value comes back.
                if (s != e.GetSerializedValue()) e.SetSerializedValue(s);
                show();
            });
            show();
            return show;
        }

        private static void Set(ConfigEntryBase e, object value)
        {
            try { e.BoxedValue = value; }
            catch (Exception x) { Plugin.Log.LogError("Config menu: " + e.Definition + ": " + x); }
        }

        /// <summary>Stops waiting for a key and shows the current one again.</summary>
        private static void EndCapture()
        {
            Action done = captureDone;
            capture = null;
            captureDone = null;
            if (done != null) done();
        }

        private static void Flush()
        {
            if (pending == null) return;
            ConfigEntryBase e = pending;
            pending = null;
            Set(e, pendingValue);
        }

        private class Runner : MonoBehaviour
        {
            private void Update()
            {
                // The button disappears with its menu: when hosting or joining a lobby.
                if (owner == null || !owner.activeInHierarchy) { Close(); return; }
                if (pending != null && Time.unscaledTime > pendingAt) Flush();
                Keyboard kb = Keyboard.current;
                if (kb == null) return;
                if (capture == null)
                {
                    if (!kb.escapeKey.wasPressedThisFrame) return;
                    Sound(true);
                    if (picker != null) ClosePicker();
                    else Close();
                    return;
                }
                if (Time.frameCount <= captureFrame) return;
                Key pressed = Key.None;
                foreach (KeyControl k in kb.allKeys)
                    if (k != null && k.wasPressedThisFrame && (pressed == Key.None || k.keyCode == Key.RightAlt)) pressed = k.keyCode;
                if (pressed == Key.None) return;
                Sound(pressed == Key.Escape);
                if (pressed != Key.Escape) Set(capture, pressed == Key.Delete ? Key.None : pressed);
                EndCapture();
            }
        }

        // ---------------------------------------------------------------- building blocks

        private static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
            {
                GameObject g = t.GetChild(i).gameObject;
                g.SetActive(false); // Destroy waits until the end of the frame
                UnityEngine.Object.Destroy(g);
            }
        }

        private static void Place(RectTransform r, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            r.anchorMin = anchorMin;
            r.anchorMax = anchorMax;
            r.offsetMin = offsetMin;
            r.offsetMax = offsetMax;
        }

        private static LayoutElement Layout(GameObject g)
        {
            LayoutElement l = g.GetComponent<LayoutElement>();
            return l != null ? l : g.AddComponent<LayoutElement>();
        }

        private static void Width(GameObject g, float w)
        {
            LayoutElement l = Layout(g);
            l.minWidth = l.preferredWidth = w;
            l.flexibleWidth = 0f;
        }

        private static void Height(GameObject g, float h)
        {
            LayoutElement l = Layout(g);
            l.minHeight = l.preferredHeight = h;
        }

        private static RectTransform Box(Transform parent, string name, Color c)
        {
            GameObject g = new GameObject(name, typeof(RectTransform));
            g.transform.SetParent(parent, false);
            g.AddComponent<Image>().color = c;
            return g.GetComponent<RectTransform>();
        }

        private static RectTransform Horizontal(Transform parent, string name)
        {
            GameObject g = new GameObject(name, typeof(RectTransform));
            g.transform.SetParent(parent, false);
            HorizontalLayoutGroup h = g.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(12, 12, 8, 8);
            h.spacing = 10f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            return g.GetComponent<RectTransform>();
        }

        private static TextMeshProUGUI Text(Transform parent, string text, float size, Color c)
        {
            GameObject g = new GameObject("Text", typeof(RectTransform));
            g.transform.SetParent(parent, false);
            TextMeshProUGUI t = g.AddComponent<TextMeshProUGUI>();
            t.font = font;
            t.fontSize = size;
            t.color = c;
            t.richText = false;
            t.raycastTarget = false;
            t.alignment = TextAlignmentOptions.MidlineLeft;
            t.text = text;
            return t;
        }

        private static RectTransform Round(Transform parent, string name, Color c)
        {
            RectTransform r = Box(parent, name, c);
            Rounded(r.GetComponent<Image>(), c);
            return r;
        }

        /// <summary>Gives an image round corners with a small sprite drawn once in code.</summary>
        private static void Rounded(Image i, Color c)
        {
            if (rounded == null)
            {
                const int size = 32;
                const float radius = 14f;
                Texture2D t = new Texture2D(size, size, TextureFormat.RGBA32, false);
                t.wrapMode = TextureWrapMode.Clamp;
                Color[] px = new Color[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float dx = Mathf.Max(0f, Mathf.Abs(x + 0.5f - size / 2f) - (size / 2f - radius));
                        float dy = Mathf.Max(0f, Mathf.Abs(y + 0.5f - size / 2f) - (size / 2f - radius));
                        px[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(radius + 0.5f - Mathf.Sqrt(dx * dx + dy * dy)));
                    }
                t.SetPixels(px);
                t.Apply();
                rounded = Sprite.Create(t, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, Vector4.one * 15f);
            }
            i.sprite = rounded;
            i.type = Image.Type.Sliced;
            i.color = c;
        }

        /// <summary>No keyboard navigation, brighter under the mouse.</summary>
        private static void Quiet(Button b)
        {
            Navigation n = b.navigation;
            n.mode = Navigation.Mode.None;
            b.navigation = n;
            ColorBlock c = b.colors;
            c.normalColor = c.selectedColor = new Color(0.82f, 0.82f, 0.82f);
            c.highlightedColor = Color.white;
            c.pressedColor = new Color(0.6f, 0.6f, 0.6f);
            b.colors = c;
        }

        private static Button Btn(Transform parent, string label, Action click)
        {
            RectTransform r = Round(parent, "Button", Field);
            Button b = r.gameObject.AddComponent<Button>();
            b.targetGraphic = r.GetComponent<Image>();
            Quiet(b);
            bool back = label == "Close" || label == "Done";
            b.onClick.AddListener(delegate { Sound(back); click(); });
            Layout(r.gameObject).flexibleWidth = 1f;
            TextMeshProUGUI t = Text(r, label, 20f, Orange);
            t.alignment = TextAlignmentOptions.Center;
            t.enableWordWrapping = false;
            Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 0f), new Vector2(-10f, 0f));
            return b;
        }

        private static RectTransform Scroll(Transform parent, Vector2 offsetMin, Vector2 offsetMax, Vector2 anchorMax, float spacing, out SmoothScroll smooth)
        {
            RectTransform view = Round(parent, "Scroll", new Color(0f, 0f, 0f, 0.4f));
            Place(view, Vector2.zero, anchorMax, offsetMin, offsetMax);
            ScrollRect scroll = view.gameObject.AddComponent<ScrollRect>();

            RectTransform port = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            port.SetParent(view, false);
            Place(port, Vector2.zero, Vector2.one, new Vector2(6f, 6f), new Vector2(-20f, -6f));

            RectTransform content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(port, false);
            content.pivot = new Vector2(0.5f, 1f);
            Place(content, new Vector2(0f, 1f), Vector2.one, Vector2.zero, Vector2.zero);
            VerticalLayoutGroup v = content.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing;
            v.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            RectTransform bar = Round(view, "Scrollbar", Field);
            Place(bar, new Vector2(1f, 0f), Vector2.one, new Vector2(-14f, 6f), new Vector2(-4f, -6f));
            RectTransform handle = Round(bar, "Handle", Orange);
            Place(handle, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Scrollbar sb = bar.gameObject.AddComponent<Scrollbar>();
            sb.handleRect = handle;
            sb.targetGraphic = handle.GetComponent<Image>();
            sb.direction = Scrollbar.Direction.BottomToTop;

            scroll.viewport = port;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 0f; // the wheel is handled by SmoothScroll
            scroll.verticalScrollbar = sb;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            smooth = view.gameObject.AddComponent<SmoothScroll>();
            smooth.View = view;
            smooth.Port = port;
            smooth.Content = content;
            smooth.Rect = scroll;
            return content;
        }

        /// <summary>
        /// Same distance for every wheel notch. The game reports a notch as a large number, which made a
        /// normal ScrollRect jump from one end to the other, and text fields swallowed the wheel.
        /// </summary>
        private class SmoothScroll : MonoBehaviour
        {
            private const float Step = 130f;
            internal RectTransform View, Port, Content;
            internal ScrollRect Rect;
            private float target;
            private bool moving;

            internal void Top()
            {
                moving = false;
                Rect.StopMovement();
                Content.anchoredPosition = Vector2.zero;
            }

            private void Update()
            {
                Mouse m = Mouse.current;
                if (m == null || (picker != null && !transform.IsChildOf(picker))) return; // covered by the item list
                float y = Content.anchoredPosition.y, max = Mathf.Max(0f, Content.rect.height - Port.rect.height);
                float wheel = m.scroll.ReadValue().y;
                if (wheel != 0f && RectTransformUtility.RectangleContainsScreenPoint(View, m.position.ReadValue(), null))
                {
                    target = (moving ? target : y) - Mathf.Sign(wheel) * Step;
                    moving = true;
                }
                if (m.leftButton.isPressed) moving = false; // dragging the bar wins
                if (!moving) return;
                target = Mathf.Clamp(target, 0f, max);
                y = Mathf.Lerp(y, target, 1f - Mathf.Exp(-16f * Time.unscaledDeltaTime));
                if (Mathf.Abs(y - target) < 0.5f) { y = target; moving = false; }
                Rect.StopMovement();
                Content.anchoredPosition = new Vector2(Content.anchoredPosition.x, y);
            }
        }

        private static Slider MakeSlider(Transform parent, float min, float max, bool whole)
        {
            RectTransform r = Box(parent, "Slider", new Color(0f, 0f, 0f, 0f)); // invisible, but makes the full height draggable
            Layout(r.gameObject).flexibleWidth = 1f;
            Height(r.gameObject, 40f);
            RectTransform track = Round(r, "Track", Field);
            Place(track, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, -4f), new Vector2(0f, 4f));
            RectTransform fill = Round(track, "Fill", Orange);
            Place(fill, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            RectTransform area = new GameObject("Area", typeof(RectTransform)).GetComponent<RectTransform>();
            area.SetParent(r, false);
            Place(area, Vector2.zero, Vector2.one, new Vector2(7f, 6f), new Vector2(-7f, -6f));
            RectTransform handle = Round(area, "Handle", Color.white);
            handle.sizeDelta = new Vector2(14f, 0f);

            Slider s = r.gameObject.AddComponent<Slider>();
            s.fillRect = fill;
            s.handleRect = handle;
            s.targetGraphic = handle.GetComponent<Image>();
            s.minValue = min;
            s.maxValue = max;
            s.wholeNumbers = whole;
            return s;
        }

        private static TMP_InputField MakeField(Transform parent)
        {
            RectTransform r = Round(parent, "Input", Field);
            r.gameObject.SetActive(false); // the field wants its text parts before it wakes up
            RectTransform area = new GameObject("Area", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            area.SetParent(r, false);
            Place(area, Vector2.zero, Vector2.one, new Vector2(10f, 2f), new Vector2(-10f, -2f));
            TextMeshProUGUI t = Text(area, "", 20f, Color.white);
            t.enableWordWrapping = false;
            Place(t.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            TMP_InputField f = r.gameObject.AddComponent<TMP_InputField>();
            f.textViewport = area;
            f.textComponent = t;
            f.fontAsset = font;
            f.pointSize = 20f;
            f.richText = false;
            f.lineType = TMP_InputField.LineType.SingleLine;
            f.customCaretColor = true;
            f.caretColor = Color.white;
            f.selectionColor = new Color(1f, 0.45f, 0.1f, 0.5f);
            f.targetGraphic = r.GetComponent<Image>();
            r.gameObject.SetActive(true);
            return f;
        }
    }
}
