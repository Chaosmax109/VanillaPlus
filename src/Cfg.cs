using System;
using System.Collections.Generic;
using System.Text;
using BepInEx.Configuration;
using UnityEngine.InputSystem;

namespace VanillaPlus
{
    internal interface ISynced
    {
        string Key { get; }
        string Serialize();
        void SetRemote(string s);
        void ClearRemote();
    }

    /// <summary>Setting that always uses the host's value while playing as a client.</summary>
    internal class Synced<T> : ISynced
    {
        private readonly ConfigEntry<T> entry;
        private bool hasRemote;
        private T remote;

        public Synced(ConfigEntry<T> e)
        {
            entry = e;
            e.SettingChanged += delegate { Net.OnHostSettingChanged(); };
            Cfg.AllSynced.Add(this);
        }

        public T Value { get { return hasRemote ? remote : entry.Value; } }
        /// <summary>What this player set, whatever the host uses.</summary>
        public T Own { get { return entry.Value; } }
        public string Key { get { return entry.Definition.Section + "." + entry.Definition.Key; } }
        public string Serialize() { return entry.GetSerializedValue(); }
        public void SetRemote(string s) { remote = (T)TomlTypeConverter.ConvertToValue(s, typeof(T)); hasRemote = true; }
        public void ClearRemote() { hasRemote = false; }
    }

    internal enum ItemBehaviour { Drop, Keep }

    internal static class Cfg
    {
        internal static readonly List<ISynced> AllSynced = new List<ISynced>();
        private static ConfigFile file;
        internal static ConfigFile File { get { return file; } }

        // Reserved slots
        internal static Synced<bool>[] SlotEnabled;
        internal static Synced<string>[] SlotExtra;
        internal static ConfigEntry<Key>[] SlotKey;
        internal static ConfigEntry<Key> FlashlightToggle, WalkieTalk, SlotHold, SlotToggle;
        internal static ConfigEntry<float> SlotHudX, SlotHudY, SlotHudScale, SlotHudAlpha;
        // Spray paint
        internal static Synced<float> SprayTank, SprayShake;
        internal static ConfigEntry<int> SprayMaxDecals;
        internal static Synced<bool> SprayNoShake;
        internal static ConfigEntry<float> SprayVolume, SprayShakeVolume, SprayCloud;
        internal static ConfigEntry<bool> SprayAimSpot;
        internal static ConfigEntry<Key> SprayErase, SprayBigger, SpraySmaller, SprayNext, SprayPrevious, SprayWheel;
        internal static ConfigEntry<Key>[] SprayColour;
        // Dropship
        internal static Synced<float> ShipArrive, ShipStay, ShipLeaveAfterOpen;
        internal static Synced<bool> ShipAddLate, ShipStartEarly;
        // Teleporter
        internal static Synced<float> TeleCooldown, InverseCooldown;
        internal static Synced<ItemBehaviour> TeleItems, InverseItems;
        internal static Synced<string> TeleKeep, TeleDrop, InverseKeep, InverseDrop;
        internal static Synced<bool> TeleReset;
        // Shells
        internal static Synced<bool> LateJoinEnabled;
        internal static Synced<bool> PreStartGrab, HornetDoors, Storage, StorageScrap, Regen, TerminalCommands, LongSignals;
        internal static Synced<int> RegenShip, RegenOutside;
        internal static Synced<float> RegenSeconds, RegenDelay;
        internal static ConfigEntry<bool> StorageLeft, StorageDoors;
        internal static Synced<bool> ShellsEnabled;
        internal static Synced<int> ShellPrice, GunPrice, PreStartCredits;
        internal static Synced<bool> GunEnabled;
        internal static ConfigEntry<bool> GunDisplay, DeathNotes, ReportNotes;
        internal static ConfigEntry<Key> GunCheckKey;
        // HUD
        internal static ConfigEntry<bool> LootEnabled, HealthEnabled, ConfigMenuEnabled, HotbarPictures;
        internal static ConfigEntry<float> LootSeconds, HealthX, HealthY;
        // Cruiser
        internal static Synced<float> CruiserHp, CruiserAccel;
        internal static ConfigEntry<MagnetSpot> CruiserLever;
        internal static Synced<bool> CruiserUnload, CruiserToCloset;
        // Players
        internal static ConfigEntry<int> MaxPlayers, FootprintCount, PlayerColour;
        internal static ConfigEntry<Key> PlayerListKey;
        internal static ConfigEntry<bool> ColourNames, ColourSpray, Footprints;
        // Debug
        internal static Synced<bool> DebugCredits, DebugMenu;
        // Kits
        internal static Synced<bool> KitsEnabled;
        internal static Synced<float> KitDiscount;
        internal static Synced<string>[] KitName, KitItems;
        // Suits
        internal static ConfigEntry<bool> SuitMenu;
        internal static ConfigEntry<SuitGroups> SuitTabs;
        internal static ConfigEntry<string> SuitFavourites;
        internal static ConfigEntry<Key> CruiserCruiseKey, CruiserMapKey, CruiserParkKey;
        internal static ConfigEntry<float> CruiserMapFps;
        internal static ConfigEntry<bool> CruiserAuto, CruiserMap, CruiserAlign, CruiserSpeedo, CruiserLight, CruiserMuteEngine, CruiserMuteRadio;

        private static Synced<T> S<T>(string sec, string key, T def, string desc)
        {
            return new Synced<T>(file.Bind(sec, key, def, "[Host] " + desc));
        }

        private static Synced<float> F(string sec, string key, float def, float min, float max, string desc)
        {
            return new Synced<float>(file.Bind(sec, key, def,
                new ConfigDescription("[Host] " + desc, new AcceptableValueRange<float>(min, max))));
        }

        private static ConfigEntry<T> L<T>(string sec, string key, T def, string desc)
        {
            return file.Bind(sec, key, def, "[Local] " + desc);
        }

        internal static void Bind(ConfigFile c)
        {
            file = c;
            const string s1 = "1. Reserved Slots", s2 = "2. Spray Paint", s3 = "3. Dropship", s4 = "4. Teleporter",
                         s6 = "6. HUD", s7 = "7. Cruiser", s8 = "8. Late Join", s9 = "9. Shotgun", s10 = "10. Pre Start", s11 = "11. Fixes", s12 = "12. Self Sorting Storage", s13 = "13. Regeneration", s14 = "14. Terminal", s15 = "15. Kits", s16 = "16. Suits", s17 = "17. Debug", s18 = "18. Players";

            string[] names = ReservedSlots.Names;
            SlotEnabled = new Synced<bool>[names.Length];
            SlotExtra = new Synced<string>[names.Length];
            SlotKey = new ConfigEntry<Key>[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                SlotEnabled[i] = S(s1, names[i] + " slot", true, "Adds a reserved inventory slot for: " + names[i] + ".");
                SlotExtra[i] = S(s1, names[i] + " extra items", "", "Additional item names (comma separated) that may use this slot.");
                SlotKey[i] = L(s1, names[i] + " slot key", Key.None, "Tap: select this slot, press again to return. Hold: only until you release it.");
            }
            FlashlightToggle = L(s1, "Toggle flashlight key", Key.F, "Toggles your flashlight even while it is pocketed.");
            WalkieTalk = L(s1, "Walkie push-to-talk key", Key.X, "Hold to talk through your walkie-talkie even while it is pocketed.");
            SlotHold = L(s1, "Extra slots hold key", Key.LeftAlt, "You are in the extra slots while this is held. Scroll meanwhile to switch between them.");
            SlotToggle = L(s1, "Extra slots toggle key", Key.RightAlt, "Switches to the extra slots until you press it again. Scroll meanwhile to switch between them.");
            SlotHudX = L(s1, "HUD shift X", 0.15f, "Extra distance to the normal slots, in slot widths.");
            SlotHudY = L(s1, "HUD shift Y", 0f, "Vertical shift, in slot widths.");
            SlotHudScale = file.Bind(s1, "HUD size", 0.55f, new ConfigDescription("[Local] Size of the reserved slots compared to normal ones.", new AcceptableValueRange<float>(0.3f, 1.2f)));
            SlotHudAlpha = file.Bind(s1, "HUD opacity", 0.8f, new ConfigDescription("[Local] Opacity of the reserved slots.", new AcceptableValueRange<float>(0.1f, 1f)));
            SlotHudScale.SettingChanged += delegate { SlotHud.Layout(); };
            SlotHudAlpha.SettingChanged += delegate { SlotHud.Layout(); };
            SlotHudX.SettingChanged += delegate { SlotHud.Layout(); };
            SlotHudY.SettingChanged += delegate { SlotHud.Layout(); };
            foreach (ConfigEntry<Key> k in SlotKey) k.SettingChanged += delegate { SlotHud.Layout(); };

            SprayTank = F(s2, "Capacity multiplier", 10f, 0f, 100f, "How much longer a can lasts. 0 = infinite.");
            SprayShake = F(s2, "Shake multiplier", 4f, 0f, 100f, "How much longer you can spray before shaking. 0 = never shake.");
            SprayNoShake = S(s2, "Disable shaking", false, "The can never has to be shaken, and shaking it does nothing.");
            SprayVolume = file.Bind(s2, "Spray volume", 0.3f, new ConfigDescription(
                "[Local] Volume of the spraying sound you hear. 1 = vanilla, 0 = silent.", new AcceptableValueRange<float>(0f, 1f)));
            SprayShakeVolume = file.Bind(s2, "Shake volume", 0.25f, new ConfigDescription(
                "[Local] Volume of the shaking sound you hear. 1 = vanilla, 0 = silent.", new AcceptableValueRange<float>(0f, 1f)));
            SprayAimSpot = L(s2, "Show where you spray", true, "A faint spot on the wall shows where the paint will land, in its colour and size, while you hold a spray can.");
            SprayCloud = file.Bind(s2, "Mist at the can", 0.3f, new ConfigDescription(
                "[Local] How much mist comes out of the can while spraying. 1 = vanilla, 0 = none. The paint on the wall stays the same.", new AcceptableValueRange<float>(0f, 1f)));
            SprayColour = new ConfigEntry<Key>[BetterSpray.Colours.Length];
            for (int i = 0; i < SprayColour.Length; i++)
                SprayColour[i] = L(s2, BetterSpray.Colours[i] + " key", Key.None, "Switches the can you are holding to this colour.");
            SprayMaxDecals = file.Bind(s2, "Max decals", 1000, new ConfigDescription(
                "[Local] How many spray spots stay visible before old ones vanish. Lower it if you lose FPS.", new AcceptableValueRange<int>(200, 4000)));
            SprayWheel = L(s2, "Colour wheel key", Key.C, "Hold while holding a spray can: point at a colour with the mouse and let go. The mouse wheel changes the size.");
            SprayPrevious = L(s2, "Previous colour key", Key.LeftArrow, "Previous colour of the can you are holding.");
            SprayNext = L(s2, "Next colour key", Key.RightArrow, "Next colour of the can you are holding. E does the same.");
            SprayErase = L(s2, "Erase paint key", Key.V, "Hold while holding a spray can to remove paint where you look.");
            SprayBigger = L(s2, "Bigger key", Key.PageUp, "Increases the spray size.");
            SpraySmaller = L(s2, "Smaller key", Key.PageDown, "Decreases the spray size.");

            ShipArrive = F(s3, "Arrival seconds", 10f, 1f, 120f, "Seconds until the dropship arrives (vanilla 40, first order 20).");
            ShipStay = F(s3, "Max stay seconds", 40f, 5f, 300f, "Longest time the dropship waits when nobody opens it (vanilla 30).");
            ShipLeaveAfterOpen = F(s3, "Leave after opening seconds", 3f, 1f, 60f, "Seconds until the dropship leaves after it was opened.");
            ShipAddLate = S(s3, "Add late orders", true, "Items bought while the dropship is still arriving are added to that delivery.");
            ShipStartEarly = S(s3, "Start during landing", true, "The timer already runs while your ship is landing.");

            const string tools = "Jetpack,Flashlight,Pro-flashlight,Walkie-talkie,Shovel,Lockpicker,Key,Zap gun,Shotgun,Ammo,Spray paint,TZP-Inhalant";
            TeleCooldown = F(s4, "Teleporter cooldown", 10f, 0f, 600f, "Cooldown in seconds (vanilla 10).");
            InverseCooldown = F(s4, "Inverse cooldown", 35f, 0f, 600f, "Cooldown in seconds (vanilla 210).");
            TeleReset = S(s4, "Reset cooldown in orbit", true, "Teleporters are ready again after every day.");
            TeleItems = S(s4, "Teleporter items", ItemBehaviour.Drop, "Drop or keep items when beamed up.");
            TeleKeep = S(s4, "Teleporter always keep", tools, "Kept although 'Teleporter items' is Drop.");
            TeleDrop = S(s4, "Teleporter always drop", "", "Dropped although 'Teleporter items' is Keep.");
            InverseItems = S(s4, "Inverse items", ItemBehaviour.Drop, "Drop or keep items when using the inverse teleporter.");
            InverseKeep = S(s4, "Inverse always keep", tools, "Kept although 'Inverse items' is Drop.");
            InverseDrop = S(s4, "Inverse always drop", "", "Dropped although 'Inverse items' is Keep.");

            LootEnabled = L(s6, "Ship loot", true, "Shows loot, planet, weather, quota, expected profit and deadline below the scan total when you scan inside the ship.");
            LootSeconds = L(s6, "Ship loot seconds", 5f, "How long the ship loot stays visible.");
            ConfigMenuEnabled = L(s6, "Mod config menu", true, "Adds 'Mod config' to the main menu. Needs a restart.");
            HotbarPictures = L(s6, "Item pictures in hotbar", true, "Shows a picture of the item instead of the shared scrap symbol. Items with their own icon keep it.");
            HotbarPictures.SettingChanged += delegate { ItemIcons.ApplyAll(); };
            DeathNotes = L(s6, "Cause of death in report", true, "Writes how somebody died into the notes of the performance report at the end of the day.");
            ReportNotes = L(s6, "Player notes in report", true, "Writes who was the most profitable, injured, laziest and most paranoid into the performance report, with the real numbers. Off: none of these notes.");
            HealthEnabled = L(s6, "Health display", true, "Shows your health as a number.");
            HealthX = L(s6, "Health position X", -92f, "Offset in pixels (1080p) from the body icon. Negative = left.");
            HealthY = L(s6, "Health position Y", -45f, "Offset in pixels (1080p) from the body icon. Negative = down.");

            CruiserHp = F(s7, "Health multiplier", 1.5f, 0.1f, 10f, "Multiplies the Cruiser's maximum health.");
            CruiserAccel = F(s7, "Acceleration multiplier", 1f, 0.25f, 3f, "Multiplies the Cruiser's acceleration.");
            CruiserUnload = S(s7, "Move cargo into ship", true, "Items in a Cruiser on the magnet are moved into the ship once you are in orbit.");
            CruiserToCloset = S(s7, "Move cargo into closet", true, "The cargo is sorted into the self sorting closet. Off, or when something does not fit: onto the ship's floor.");
            CruiserAuto = L(s7, "Automatic gears", true, "W drives forward, S brakes and then reverses. Shifts by itself and parks when you get out.");
            CruiserCruiseKey = L(s7, "Cruise control key", Key.C, "Holds the current speed. Press again or brake to stop.");
            CruiserMap = L(s7, "Dashboard screen", true, "The screen in the Cruiser's dashboard shows the car from behind while you sit in it.");
            CruiserMapKey = L(s7, "Dashboard screen key", Key.M, "Switches the screen in the dashboard on or off while you sit in the Cruiser.");
            CruiserParkKey = L(s7, "Park key", Key.P, "Puts the Cruiser into park while you drive it.");
            CruiserMapFps = file.Bind(s7, "Dashboard screen FPS", 24f, new ConfigDescription("[Local] How often the picture on the screen is drawn per second. Lower it if you lose FPS.", new AcceptableValueRange<float>(5f, 60f)));
            CruiserAlign = L(s7, "Align on magnet", true, "Always parks the Cruiser parallel to the ship. Applies when you are the driver.");
            CruiserSpeedo = L(s7, "Speedometer", true, "Builds a round speedometer into the Cruiser's dashboard. Applies to newly delivered or loaded Cruisers.");
            CruiserLight = L(s7, "Storage light", true, "Adds a light to the Cruiser's storage area.");
            CruiserLever = L(s7, "Magnet lever position", MagnetSpot.FrontOutside, "FrontOutside: next to the ladder at the ship's door. FrontInside: next to the door buttons. Vanilla: at the far end.");
            CruiserMuteEngine = L(s7, "Mute engine in orbit", true, "Silences the engine in orbit.");
            CruiserMuteRadio = L(s7, "Mute radio in orbit", false, "Silences the radio in orbit.");

            LateJoinEnabled = S(s8, "Enabled", true, "Players can still join after the first landing whenever the ship is in orbit. Set it before the first landing.");

            GunEnabled = S(s9, "Buyable shotgun", false, "Sells the shotgun in the terminal ('buy shotgun').");
            GunPrice = S(s9, "Price", 500, "Price of the shotgun.");
            ShellsEnabled = S(s9, "Buyable shells", true, "Sells shotgun shells in the terminal ('buy shells').");
            ShellPrice = S(s9, "Shell price", 20, "Price per shell.");
            GunDisplay = L(s9, "Show ammo and safety", true, "Shows the loaded shells and the safety below the controls at the top right while you hold a shotgun.");
            GunCheckKey = L(s9, "Check ammo key", Key.R, "Opens the shotgun, so you see the shells in it.");

            PreStartGrab = S(s10, "Pick up items before start", true, "Items can be picked up before the ship lands for the first time. Off: only the few items the game allows.");
            Storage = S(s12, "Self sorting closet", true, "Adds a box to the side of the ship's closet. Items put into it sort themselves onto the shelves, the same kind always goes to the same place.");
            StorageScrap = S(s12, "Sort scrap too", true, "Off: the box only takes tools and other equipment.");
            StorageLeft = L(s12, "Box on the left side", false, "Puts the box on the other side of the closet, for example when a wall is in the way. Applies when a lobby is loaded.");
            StorageDoors = L(s12, "Remove closet doors", true, "The closet is always open. Applies when a lobby is loaded.");
            Regen = S(s13, "Regenerate health", true, "Players slowly get their health back.");
            RegenShip = S(s13, "Health per tick in the ship", 5, "Health points per tick inside the ship. 0 = none.");
            RegenOutside = S(s13, "Health per tick elsewhere", 1, "Health points per tick outside and in the facility. 0 = only heal in the ship.");
            RegenSeconds = F(s13, "Seconds per tick", 5f, 0.5f, 60f, "Time between two ticks.");
            RegenDelay = F(s13, "Seconds after damage", 10f, 0f, 120f, "No regeneration for this long after taking damage.");
            TerminalCommands = S(s14, "Monitor and teleporter commands", true, "Terminal commands: n or next = next player on the monitor, tp = teleport the shown player, intp = start the inverse teleporter.");
            LongSignals = S(s14, "Unlimited signal messages", true, "The signal translator sends messages of any length, with characters like ! and ?. Off: 10 letters, as in the original game.");
            HornetDoors = S(s11, "Butler hornets cannot open doors", true, "The hornets that come out of a dead butler stay behind closed doors. Off: they slowly push doors open, as in the original game.");
            PreStartCredits = S(s10, "Extra credits per player", 60, "Start credits the crew gets on top for every player after the first, in a new game before the first landing. 0 = off.");

            KitsEnabled = S(s15, "Kits", true, "Sells several items at once for less in the terminal. 'kit' lists them, 'buy kit 2' orders two, 'buy kit all' one per player.");
            KitDiscount = F(s15, "Discount percent", 15f, 0f, 90f, "How much cheaper a kit is than its items on their own.");
            KitName = new Synced<string>[Kits.Count];
            KitItems = new Synced<string>[Kits.Count];
            for (int i = 0; i < Kits.Count; i++)
            {
                KitName[i] = S(s15, "Kit " + (i + 1) + " name", i == 0 ? "Starter kit" : "Kit " + (i + 1), "Shown in the terminal. Ordered with 'buy " + Kits.Word(i) + "'.");
                KitItems[i] = S(s15, "Kit " + (i + 1) + " items", i == 0 ? "Pro-flashlight,Walkie-talkie,Spray paint,Shovel" : "", "One of each is in the kit. Only items the shop sells. None: this kit does not exist.");
            }

            SuitMenu = L(s16, "Suit closet", true, "E at the suits in the ship opens a menu with a preview of every suit. Applies when a lobby is loaded.");
            SuitTabs = L(s16, "Tabs", SuitGroups.Mod, "Sorts the suits into tabs by the mod they come from, or by its author.");
            SuitFavourites = L(s16, "Favourite suits", "", "Separated by |. Set with the star in the menu.");

            DebugCredits = S(s17, "debug-credits", false, "Terminal command 'debug-credits': gives the crew 10000 credits. Only the host can use it.");
            DebugMenu = S(s17, "debug", false, "Terminal command 'debug': opens a menu to spawn items and enemies, hurt or heal players and more. Only for players who switched this on, and only if the host did too.");

            MaxPlayers = file.Bind(s18, "Max players", 8, new ConfigDescription("[Host] How many players fit into a lobby you host. 4 = as in the original game. Everybody in the lobby needs this mod. Applies to the next lobby.", new AcceptableValueRange<int>(BigLobby.Vanilla, BigLobby.Most)));
            PlayerListKey = L(s18, "Player list key", Key.L, "Opens the list of all players, where you choose your colour.");
            PlayerColour = file.Bind(s18, "My colour", -1, new ConfigDescription("[Local] Number of the colour you would like, chosen in the player list. -1 = no colour.", new AcceptableValueRange<int>(-1, BetterSpray.Colours.Length - 1)));
            ColourNames = L(s18, "Coloured names", true, "Names above players and their dots on the ship's monitor have the player's colour.");
            ColourSpray = L(s18, "Spray in my colour", true, "A spray can you pick up switches to your colour, so the others can tell who marked a way. You can still change it.");
            Footprints = L(s18, "Coloured footprints", true, "Players who chose a colour leave footprints in it outside the ship. Only changes what you see.");
            FootprintCount = file.Bind(s18, "Footprints per player", 250, new ConfigDescription("[Local] How many footprints of each player stay before the oldest ones vanish, about one per metre. Lower this if the game stutters.", new AcceptableValueRange<int>(20, 600)));

            DropOldEntries();
        }

        /// <summary>Removes settings of older versions, so the config only lists what still works.</summary>
        private static void DropOldEntries()
        {
            System.Reflection.PropertyInfo p = HarmonyLib.AccessTools.Property(typeof(ConfigFile), "OrphanedEntries");
            Dictionary<ConfigDefinition, string> old = p == null ? null : p.GetValue(file, null) as Dictionary<ConfigDefinition, string>;
            if (old == null || old.Count == 0) return;
            // Moved to the shotgun's section in 1.17.0.
            foreach (KeyValuePair<ConfigDefinition, string> o in old)
            {
                if (o.Key.Section != "5. Shotgun Shells") continue;
                ConfigEntryBase now = o.Key.Key == "Enabled" ? file["9. Shotgun", "Buyable shells"] : o.Key.Key == "Price" ? file["9. Shotgun", "Shell price"] : null;
                if (now != null) now.SetSerializedValue(o.Value);
            }
            old.Clear();
            file.Save();
        }

        internal static string SerializeAll()
        {
            StringBuilder sb = new StringBuilder();
            foreach (ISynced s in AllSynced) sb.Append(s.Key).Append('\t').Append(s.Serialize()).Append('\n');
            return sb.ToString();
        }

        internal static void LoadRemote(string data)
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            foreach (string line in data.Split(new[] { '\n' }))
            {
                int i = line.IndexOf('\t');
                if (i > 0) d[line.Substring(0, i)] = line.Substring(i + 1);
            }
            foreach (ISynced s in AllSynced)
            {
                string v;
                if (d.TryGetValue(s.Key, out v)) s.SetRemote(v);
            }
        }

        internal static void ClearRemote()
        {
            foreach (ISynced s in AllSynced) s.ClearRemote();
        }

        // --- item name matching ---
        internal static string Norm(string s)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in s ?? "") if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            return sb.ToString();
        }

        internal static bool Matches(GrabbableObject item, string list)
        {
            if (item == null || item.itemProperties == null || string.IsNullOrEmpty(list)) return false;
            string a = Norm(item.itemProperties.itemName), b = Norm(item.itemProperties.name);
            foreach (string part in list.Split(new[] { ',' }))
            {
                string n = Norm(part);
                if (n.Length > 0 && (n == a || n == b)) return true;
            }
            return false;
        }
    }
}
