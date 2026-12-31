using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace VanillaPlus
{
    /// <summary>What is allowed before the ship lands for the first time.</summary>
    internal static class PreStart
    {
        private static bool CanGrab(Item item)
        {
            return item.canBeGrabbedBeforeGameStart || (Net.Active && Cfg.PreStartGrab.Value);
        }

        // The only two places that ask: grabbing, and the "(Cannot hold until ship has landed)" hint.
        [HarmonyPatch(typeof(PlayerControllerB), "BeginGrabObject"), HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Grab(IEnumerable<CodeInstruction> code) { return Replace(code); }

        [HarmonyPatch(typeof(PlayerControllerB), "SetHoverTipAndCurrentInteractTrigger"), HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Hint(IEnumerable<CodeInstruction> code) { return Replace(code); }

        private static IEnumerable<CodeInstruction> Replace(IEnumerable<CodeInstruction> code)
        {
            FieldInfo flag = AccessTools.Field(typeof(Item), "canBeGrabbedBeforeGameStart");
            foreach (CodeInstruction c in code)
            {
                if (c.LoadsField(flag))
                {
                    c.opcode = OpCodes.Call;
                    c.operand = AccessTools.Method(typeof(PreStart), "CanGrab");
                }
                yield return c;
            }
        }

        // ---------------------------------------------------------------- start credits per player

        private const string PaidKey = "VPS_PaidPlayers";
        private static bool newRun; // host: nobody has landed yet
        private static int paid;    // host: extra players the crew already got credits for, so rejoining pays nothing

        private static int Extra { get { return Mathf.Max(0, Cfg.PreStartCredits.Value); } }

        [HarmonyPatch(typeof(Terminal), "Start"), HarmonyPostfix]
        private static void Loaded(Terminal __instance)
        {
            newRun = false;
            paid = 0;
            if (!__instance.IsServer || StartOfRound.Instance.isChallengeFile) return;
            string save = GameNetworkManager.Instance.currentSaveFileName;
            newRun = ES3.Load<int>("Stats_DaysSpent", save, 0) == 0 && ES3.Load<int>("QuotasPassed", save, 0) == 0;
            paid = ES3.Load<int>(PaidKey, save, 0);
        }

        [HarmonyPatch(typeof(StartOfRound), "OnClientConnect"), HarmonyPostfix]
        private static void Joined(StartOfRound __instance)
        {
            if (!Net.IsHost || !newRun || Extra == 0) return;
            int players = __instance.ClientPlayerList.Count - 1;
            if (players <= paid) return;
            Terminal t = Object.FindObjectOfType<Terminal>();
            if (t == null) return;
            t.groupCredits += Extra * (players - paid);
            paid = players;
            t.SyncGroupCreditsClientRpc(t.groupCredits, t.numberOfItemsInDropship);
        }

        [HarmonyPatch(typeof(StartOfRound), "StartGame"), HarmonyPostfix]
        private static void Landing(StartOfRound __instance)
        {
            if (__instance.beganLoadingNewLevel) newRun = false;
        }

        // Fired: everybody resets the ship and its credits on their own, so everybody adds the same here.
        [HarmonyPatch(typeof(StartOfRound), "ResetShip"), HarmonyPostfix]
        private static void NewRun(StartOfRound __instance)
        {
            if (!Net.Active || __instance.isChallengeFile) return;
            newRun = true;
            paid = Extra == 0 ? 0 : __instance.connectedPlayersAmount;
            Terminal t = Object.FindObjectOfType<Terminal>();
            if (t != null) t.groupCredits += Extra * paid;
        }

        // Saved together with the credits, under the same conditions as the game's own values.
        [HarmonyPatch(typeof(GameNetworkManager), "SaveGameValues"), HarmonyPostfix]
        private static void Save(GameNetworkManager __instance)
        {
            StartOfRound s = StartOfRound.Instance;
            if (!__instance.isHostingGame || s == null || s.isChallengeFile || !s.inShipPhase || s.beganLoadingNewLevel || RoundManager.Instance.dungeonIsGenerating) return;
            ES3.Save<int>(PaidKey, paid, __instance.currentSaveFileName);
        }

        [HarmonyPatch(typeof(GameNetworkManager), "ResetSavedGameValues"), HarmonyPostfix]
        private static void SaveReset(GameNetworkManager __instance)
        {
            if (__instance.isHostingGame) ES3.Save<int>(PaidKey, 0, __instance.currentSaveFileName);
        }
    }
}
