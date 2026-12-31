using System;
using System.Collections.Generic;
using System.Security.Permissions;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using HarmonyLib;

// Needed because we compile against a publicized copy of Assembly-CSharp.
#pragma warning disable 618
[assembly: SecurityPermission(SecurityAction.RequestMinimum, SkipVerification = true)]
#pragma warning restore 618
[module: System.Security.UnverifiableCode]

namespace VanillaPlus
{
    [BepInPlugin(Guid, "VanillaPlus", Version)]
    [BepInDependency("FlipMods.ReservedItemSlotCore", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("FlipMods.FasterItemDropship", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("BetterBetterTeleporter", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("taffyko.BetterSprayPaint", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("MegaPiggy.BuyableShotgunShells", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("PXC.ShipLootPlus", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("Matsuura.HealthMetrics", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("4902.Cruiser_Additions", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("twig.latecompany", BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
        // Kept from the old name "VanillaPlusSuite": the settings file is called like this, and BepInEx loads only one
        // of both if somebody still has the old mod installed.
        public const string Guid = "vanillaplus.suite";
        public const string Version = "1.22.2";
        internal static ManualLogSource Log;
        internal static Harmony H;

        // True when the feature was patched in (no conflicting mod, no error).
        internal static bool Slots, Spray, Dropship, Teleporter, Shop, Shells, Loot, Health, Cruiser, LateJoining, Big;

        private void Awake()
        {
            Log = Logger;
            Cfg.Bind(Config);
            H = new Harmony(Guid);
            ConfigMenu.TrackFiles(H);

            Patch("Core", null, typeof(Net), typeof(Hud));
            Slots = Patch("Reserved slots", "FlipMods.ReservedItemSlotCore", typeof(ReservedSlots), typeof(SlotHud), typeof(SlotHotkeys));
            Spray = Patch("Better spray paint", "taffyko.BetterSprayPaint", typeof(BetterSpray), typeof(SprayWheel));
            if (Slots) Patch("Keybind menu", null, typeof(KeybindMenu)); // after both, it lists their keys
            Dropship = Patch("Faster dropship", "FlipMods.FasterItemDropship", typeof(FastDropship));
            Teleporter = Patch("Teleporters", "BetterBetterTeleporter", typeof(Teleporters));
            if (Teleporter) Teleporter = Teleporters.PatchCoroutine(H);
            Shop = Patch("Shop", null, typeof(VanillaPlus.Shop));
            Shells = !Conflicts("Buyable shells", "MegaPiggy.BuyableShotgunShells");
            Loot = Patch("Ship loot", "PXC.ShipLootPlus", typeof(ShipLoot));
            Health = !Conflicts("Health display", "Matsuura.HealthMetrics");
            Cruiser = Patch("Cruiser", "4902.Cruiser_Additions", typeof(BetterCruiser), typeof(CruiserDrive));
            Big = Patch("Big lobby", "me.swipez.melonloader.morecompany", typeof(BigLobby));
            if (Big) BigLobby.PatchLobby(H);
            Patch("Player list", null, typeof(PlayerColours));
            LateJoining = Patch("Late join", "twig.latecompany", typeof(LateJoin));
            Patch("Report notes", null, typeof(DeathNotes), typeof(ReportNotes));
            Patch("Pre start", null, typeof(PreStart));
            Patch("Fixes", null, typeof(Fixes));
            Patch("Regeneration", null, typeof(Regeneration));
            Patch("Terminal", null, typeof(TerminalPlus));
            Patch("Self sorting storage", "zigzag.SelfSortingStorage", typeof(SmartStorage));
            Patch("Kits", null, typeof(Kits));
            Patch("Suit closet", "verity.TooManySuits", typeof(SuitCloset));
            Patch("Mod config menu", null, typeof(ConfigMenu));
            Patch("Debug commands", null, typeof(DebugCommands), typeof(DebugTools));
            Log.LogInfo("VanillaPlus " + Version + " loaded.");
        }

        private static bool Conflicts(string feature, string guid)
        {
            if (guid == null || !Chainloader.PluginInfos.ContainsKey(guid)) return false;
            Log.LogWarning(feature + " disabled: '" + guid + "' already does this. Remove that mod to use the built-in version.");
            return true;
        }

        private static bool Patch(string feature, string conflict, params Type[] types)
        {
            if (Conflicts(feature, conflict)) return false;
            try
            {
                foreach (Type t in types) H.PatchAll(t);
                Log.LogInfo(feature + ": patched");
                return true;
            }
            catch (Exception e)
            {
                Log.LogError(feature + " could not be patched (game update?): " + e);
                return false;
            }
        }
    }
}
