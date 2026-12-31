using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace VanillaPlus
{
    /// <summary>
    /// Players can join in orbit after the first landing. Vanilla gives up the Steam lobby at the
    /// first landing and rejects everybody afterwards; here the lobby stays and is only locked
    /// while the ship is not in orbit.
    /// </summary>
    internal static class LateJoin
    {
        /// <summary>Accepted players whose game is still loading in (host only).</summary>
        private static readonly HashSet<ulong> joining = new HashSet<ulong>();
        private static bool landing, joinable = true;

        private static bool On { get { return Plugin.LateJoining && Net.Active && Cfg.LateJoinEnabled.Value; } }
        private static bool Started { get { return GameNetworkManager.Instance != null && GameNetworkManager.Instance.gameHasStarted; } }

        /// <summary>In a calm orbit: not landing, not routing, not being fired.</summary>
        private static bool Open
        {
            get
            {
                StartOfRound s = StartOfRound.Instance;
                return On && s != null && s.inShipPhase && !landing && !s.beganLoadingNewLevel
                    && !s.travellingToNewLevel && !s.firingPlayersCutsceneRunning && !s.isChallengeFile;
            }
        }

        [HarmonyPatch(typeof(StartOfRound), "Awake"), HarmonyPostfix]
        private static void NewLobby()
        {
            joining.Clear();
            landing = false;
            joinable = true;
        }

        // ---------------------------------------------------------------- lobby

        [HarmonyPatch(typeof(GameNetworkManager), "LeaveLobbyAtGameStart"), HarmonyPrefix]
        private static bool KeepLobby() { return !On; }

        [HarmonyPatch(typeof(StartOfRound), "Update"), HarmonyPostfix]
        private static void UpdateLobby()
        {
            if (!Net.IsHost || !Started) return;
            bool open = Open;
            if (open == joinable) return;
            joinable = open;
            if (GameNetworkManager.Instance.currentLobby.HasValue) GameNetworkManager.Instance.SetLobbyJoinable(open);
            Plugin.Log.LogInfo("Late join: lobby " + (open ? "open" : "locked"));
        }

        // The vanilla checks (full, version, kicked) all stay; only "already started" is lifted.
        [HarmonyPatch(typeof(GameNetworkManager), "ConnectionApproval"), HarmonyPrefix]
        private static void Allow(GameNetworkManager __instance, out bool __state)
        {
            __state = Net.IsHost && __instance.gameHasStarted && Open;
            if (__state) __instance.gameHasStarted = false;
        }

        [HarmonyPatch(typeof(GameNetworkManager), "ConnectionApproval"), HarmonyFinalizer]
        private static void Restore(GameNetworkManager __instance, bool __state, NetworkManager.ConnectionApprovalRequest __0, NetworkManager.ConnectionApprovalResponse __1)
        {
            if (!__state) return;
            __instance.gameHasStarted = true;
            if (__1.Approved) joining.Add(__0.ClientNetworkId);
        }

        [HarmonyPatch(typeof(StartOfRound), "OnClientConnect"), HarmonyPostfix]
        private static void Arrived(ulong __0) { joining.Remove(__0); }

        [HarmonyPatch(typeof(StartOfRound), "OnClientDisconnect"), HarmonyPrefix]
        private static void Gone(ulong __0) { joining.Remove(__0); }

        [HarmonyPatch(typeof(StartOfRound), "StartGame"), HarmonyPostfix]
        private static void Landing(StartOfRound __instance)
        {
            if (!Net.IsHost || !__instance.beganLoadingNewLevel) return;
            landing = true;
            // Somebody still loading in would end up broken on the moon.
            foreach (ulong id in joining.ToArray())
            {
                try { NetworkManager.Singleton.DisconnectClient(id, "The ship is already landing. Join again when it is back in orbit."); }
                catch (Exception e) { Plugin.Log.LogWarning("Late join: could not turn away client " + id + ": " + e.Message); }
            }
            joining.Clear();
        }

        [HarmonyPatch(typeof(StartOfRound), "SetShipReadyToLand"), HarmonyPostfix]
        private static void BackInOrbit() { landing = false; }

        // ---------------------------------------------------------------- invite button

        [HarmonyPatch(typeof(QuickMenuManager), "InviteFriendsButton"), HarmonyPrefix]
        private static bool Invite()
        {
            if (!Started || !Open || !GameNetworkManager.Instance.currentLobby.HasValue) return true;
            GameNetworkManager.Instance.InviteFriendsUI();
            return false;
        }

        [HarmonyPatch(typeof(QuickMenuManager), "OpenQuickMenu"), HarmonyPostfix]
        private static void ShowInvite(QuickMenuManager __instance)
        {
            if (!Started || __instance.inviteFriendsTextAlpha == null) return;
            __instance.inviteFriendsTextAlpha.alpha = Open && GameNetworkManager.Instance.currentLobby.HasValue ? 1f : 0.2f;
        }

        // ---------------------------------------------------------------- shared state

        /// <summary>
        /// Every connection makes vanilla roll weather, sales and decor again and round the deadline
        /// down on all clients. Everyone already here keeps their values instead.
        /// </summary>
        [HarmonyPatch(typeof(StartOfRound), "OnPlayerConnectedClientRpc"), HarmonyPrefix]
        private static void BeforeConnect(out string __state)
        {
            __state = null;
            if (!On || !Started) return;
            try { __state = Capture(); }
            catch (Exception e) { Plugin.Log.LogError("Late join: " + e); }
        }

        [HarmonyPatch(typeof(StartOfRound), "OnPlayerConnectedClientRpc"), HarmonyPostfix]
        private static void AfterConnect(StartOfRound __instance, string __state, ulong __0, int __3)
        {
            if (__state == null) return;
            try
            {
                Apply(__state);
                if (__0 == NetworkManager.Singleton.LocalClientId) return;
                // The place may have belonged to somebody who died and left.
                PlayerControllerB p = __instance.allPlayerScripts[__3];
                p.disconnectedMidGame = false;
                p.isInsideFactory = false;
                p.health = 100;
                p.DisablePlayerModel(p.gameObject, true, true);
            }
            catch (Exception e) { Plugin.Log.LogError("Late join: " + e); }
        }

        /// <summary>What a new client has to know, or null before the first landing.</summary>
        internal static string ForNewClient() { return On && Started ? Capture() : null; }

        /// <summary>We are the one who joined late.</summary>
        internal static void Receive(string body)
        {
            Apply(body);
            GameNetworkManager.Instance.gameHasStarted = true; // otherwise most items cannot be picked up yet
            Plugin.Log.LogInfo("Late join: received the state of the running game.");
        }

        private static string Capture()
        {
            StartOfRound s = StartOfRound.Instance;
            TimeOfDay t = TimeOfDay.Instance;
            Terminal term = UnityEngine.Object.FindObjectOfType<Terminal>();
            List<UnlockableItem> all = s.unlockablesList.unlockables;
            List<int> decor = new List<int>();
            foreach (TerminalNode n in term.ShipDecorSelection)
            {
                int i = all.FindIndex(delegate(UnlockableItem u) { return u.shopSelectionNode == n; });
                if (n != null && i >= 0) decor.Add(i);
            }
            return string.Join("|", new[]
            {
                Net.Str(t.timeUntilDeadline), Int(t.daysUntilDeadline), Net.Str(s.companyBuyingRate), Net.Str(t.globalTime),
                Int(t.timesFulfilledQuota), Int(s.daysPlayersSurvivedInARow), Int(s.gameStats.daysSpent),
                Join(s.levels.Select(delegate(SelectableLevel l) { return (int)l.currentWeather; })),
                Join(term.itemSalesPercentages ?? new int[0]),
                Join(decor)
            });
        }

        private static void Apply(string state)
        {
            string[] p = state.Split(new[] { '|' });
            StartOfRound s = StartOfRound.Instance;
            TimeOfDay t = TimeOfDay.Instance;
            Terminal term = UnityEngine.Object.FindObjectOfType<Terminal>();
            t.timeUntilDeadline = Net.Float(p[0]);
            t.daysUntilDeadline = Int(p[1]);
            s.companyBuyingRate = Net.Float(p[2]);
            t.globalTime = Net.Float(p[3]);
            t.timesFulfilledQuota = Int(p[4]);
            s.daysPlayersSurvivedInARow = Int(p[5]);
            s.gameStats.daysSpent = Int(p[6]);

            // Different lengths mean different mods: then the vanilla values are the better guess.
            int[] weather = Ints(p[7]), sales = Ints(p[8]);
            if (weather.Length == s.levels.Length)
                for (int i = 0; i < weather.Length; i++) s.levels[i].currentWeather = (LevelWeatherType)weather[i];
            if (term.itemSalesPercentages != null && sales.Length == term.itemSalesPercentages.Length) term.itemSalesPercentages = sales;

            List<UnlockableItem> all = s.unlockablesList.unlockables;
            term.ShipDecorSelection.Clear();
            foreach (int i in Ints(p[9]))
                if (i < all.Count && all[i].shopSelectionNode != null) term.ShipDecorSelection.Add(all[i].shopSelectionNode);

            t.UpdateProfitQuotaCurrentTime();
            s.SetMapScreenInfoToCurrentLevel();
        }

        private static string Int(int i) { return i.ToString(CultureInfo.InvariantCulture); }
        private static int Int(string s) { return int.Parse(s, CultureInfo.InvariantCulture); }
        private static string Join(IEnumerable<int> v) { return string.Join(",", v.Select(delegate(int i) { return Int(i); }).ToArray()); }
        private static int[] Ints(string s) { return s.Length == 0 ? new int[0] : s.Split(new[] { ',' }).Select(delegate(string x) { return Int(x); }).ToArray(); }
    }
}
