using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace VanillaPlus
{
    internal enum SuitGroups { Mod, Author }

    /// <summary>E at the ship's clothes rack opens a menu to choose a suit; wearing it works the vanilla way.</summary>
    internal static class SuitCloset
    {
        internal struct Source { internal string Mod, Author; }

        private static readonly string[] vanilla = { "Orange suit", "Green suit", "Hazard suit", "Pajama suit", "Purple Suit", "Bee Suit", "Bunny Suit" };
        private static Dictionary<string, Source> sources;
        private static GameObject root;
        private static BoxCollider touch;
        private static int shown, aimed = -1;
        private static float next;

        internal static List<UnlockableSuit> All()
        {
            List<UnlockableItem> known = StartOfRound.Instance.unlockablesList.unlockables;
            return UnityEngine.Object.FindObjectsOfType<UnlockableSuit>()
                .Where(delegate(UnlockableSuit s) { return s.IsSpawned && s.suitID >= 0 && s.suitID < known.Count && known[s.suitID].suitMaterial != null; })
                .GroupBy(delegate(UnlockableSuit s) { return s.suitID; }).Select(delegate(IGrouping<int, UnlockableSuit> g) { return g.First(); })
                .OrderBy(delegate(UnlockableSuit s) { return s.suitID; }).ToList();
        }

        internal static UnlockableItem Info(UnlockableSuit s) { return StartOfRound.Instance.unlockablesList.unlockables[s.suitID]; }

        // ---------------------------------------------------------------- where a suit comes from

        internal static Source From(string suit)
        {
            if (sources == null) sources = Scan();
            Source s;
            if (sources.TryGetValue(suit, out s)) return s;
            if (vanilla.Contains(suit, StringComparer.OrdinalIgnoreCase)) return new Source { Mod = "Lethal Company", Author = "Zeekerss" };
            return new Source { Mod = "Other", Author = "Unknown" };
        }

        /// <summary>
        /// Suit packs are pictures in a folder "moresuits", named like the suit. Mod managers name the folder
        /// of every mod "Author-Mod".
        /// </summary>
        private static Dictionary<string, Source> Scan()
        {
            Dictionary<string, Source> found = new Dictionary<string, Source>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string dir in Directory.GetDirectories(Paths.PluginPath, "moresuits", SearchOption.AllDirectories))
                {
                    string owner = dir.Substring(Paths.PluginPath.Length).Trim('\\', '/').Split('\\', '/')[0];
                    int dash = owner.IndexOf('-');
                    Source s = owner.Equals("moresuits", StringComparison.OrdinalIgnoreCase) ? new Source { Mod = "Other", Author = "Unknown" }
                        : dash > 0 ? new Source { Mod = owner.Substring(dash + 1).Replace('_', ' '), Author = owner.Substring(0, dash) }
                        : new Source { Mod = owner.Replace('_', ' '), Author = "Unknown" };
                    foreach (string png in Directory.GetFiles(dir, "*.png")) found[Path.GetFileNameWithoutExtension(png)] = s;
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("Suit closet: " + e.Message); }
            return found;
        }

        // ---------------------------------------------------------------- favourites

        internal static List<string> Favourites()
        {
            return Cfg.SuitFavourites.Value.Split(new[] { '|' }).Where(delegate(string s) { return s.Length > 0; }).ToList();
        }

        internal static void ToggleFavourite(string suit)
        {
            List<string> all = Favourites();
            if (!all.Remove(suit)) all.Add(suit);
            Cfg.SuitFavourites.Value = string.Join("|", all.ToArray());
        }

        // ---------------------------------------------------------------- clothes rack

        internal static bool InReach(PlayerControllerB p)
        {
            return touch != null && (p.transform.position - touch.bounds.center).sqrMagnitude < 25f;
        }

        // In ship space, measured in the game: the clothes rack stands in front of the wall.
        private const float Left = -2.86f, Right = -0.14f, Bottom = -0.03f, Top = 3.06f, Back = -8.84f, Front = -7.93f;
        private const float FirstSuit = -2.45f, SuitStep = 0.18f;
        private const int Room = 12;

        [HarmonyPatch(typeof(HUDManager), "Update"), HarmonyPostfix]
        private static void Tick()
        {
            if (Time.time < next && next - Time.time < 2f) return;
            next = Time.time + 1f;
            if (StartOfRound.Instance == null || (root == null && !Cfg.SuitMenu.Value)) return;
            if (root == null) { Build(); shown = 0; }
            // New suits arrive when somebody buys one.
            UnlockableSuit[] suits = UnityEngine.Object.FindObjectsOfType<UnlockableSuit>();
            if (suits.Length == shown) return;
            shown = suits.Length;
            Arrange(suits.OrderBy(delegate(UnlockableSuit s) { return s.suitID; }).ToArray());
        }

        /// <summary>As many suits as fit hang on the rack, the others are only in the menu.</summary>
        private static void Arrange(UnlockableSuit[] suits)
        {
            for (int i = 0; i < suits.Length; i++)
            {
                AutoParentToShip place = suits[i].GetComponent<AutoParentToShip>();
                if (place != null) place.positionOffset = new Vector3(FirstSuit + SuitStep * Mathf.Min(i, Room - 1), place.positionOffset.y, place.positionOffset.z);
                foreach (Renderer r in suits[i].GetComponentsInChildren<Renderer>(true)) r.enabled = i < Room;
                foreach (Collider c in suits[i].GetComponentsInChildren<Collider>(true)) c.enabled = i < Room;
            }
        }

        private static void Build()
        {
            root = new GameObject("VPS_SuitCloset");
            root.transform.SetParent(StartOfRound.Instance.elevatorTransform, false);
            GameObject t = new GameObject("VPS_SuitClosetTouch") { layer = 9 };
            t.transform.SetParent(root.transform, false);
            t.transform.localPosition = new Vector3((Left + Right) / 2f, (Bottom + Top) / 2f, (Back + Front) / 2f);
            touch = t.AddComponent<BoxCollider>();
            touch.isTrigger = true;
            touch.size = new Vector3(Right - Left, Top - Bottom, Front - Back);
        }

        [HarmonyPatch(typeof(PlayerControllerB), "SetHoverTipAndCurrentInteractTrigger"), HarmonyPostfix]
        private static void Hover(PlayerControllerB __instance)
        {
            PlayerControllerB p = __instance;
            if (touch == null || p.isGrabbingObjectAnimation || p.inSpecialMenu || p.quickMenuManager.isMenuOpen || !InReach(p)) return;
            RaycastHit hit;
            if (!Physics.Raycast(p.interactRay, out hit, p.grabDistance, p.interactableObjectsMask) || hit.collider != touch) return;
            aimed = Time.frameCount;
            p.cursorTip.text = "Choose suit : [E]";
            p.cursorIcon.enabled = true;
            p.cursorIcon.sprite = p.grabItemIcon;
        }

        [HarmonyPatch(typeof(PlayerControllerB), "Interact_performed"), HarmonyPrefix]
        private static bool Use(PlayerControllerB __instance)
        {
            PlayerControllerB p = __instance;
            if (touch == null || p != GameNetworkManager.Instance.localPlayerController || Time.frameCount - aimed > 1) return true;
            if (p.isPlayerDead || p.isTypingChat || p.inTerminalMenu || p.inSpecialInteractAnimation || p.isGrabbingObjectAnimation
                || p.quickMenuManager.isMenuOpen || p.inSpecialMenu) return true;
            ConfigMenu.OpenSuits(p);
            return false;
        }

        [HarmonyPatch(typeof(PlayerControllerB), "ScrollMouse_performed"), HarmonyPrefix]
        private static bool Scroll() { return !ConfigMenu.SuitsOpen; }
    }
}
