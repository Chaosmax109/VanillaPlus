using HarmonyLib;
using UnityEngine;

namespace VanillaPlus
{
    /// <summary>Host only. Drives vanilla's shipTimer: arrival triggers above 40, departure above 30.</summary>
    internal static class FastDropship
    {
        private static float waiting, landed, open;

        [HarmonyPatch(typeof(ItemDropship), "Start"), HarmonyPostfix]
        private static void Started() { waiting = landed = open = 0f; }

        [HarmonyPatch(typeof(ItemDropship), "Update"), HarmonyPrefix]
        private static void Timer(ItemDropship __instance)
        {
            ItemDropship d = __instance;
            StartOfRound round = StartOfRound.Instance;
            if (!d.IsServer || d.terminalScript == null || round == null) return;
            Terminal t = d.terminalScript;

            if (!d.deliveringOrder)
            {
                landed = open = 0f;
                if (t.orderedItemsFromTerminal.Count == 0 && t.orderedVehicleFromTerminal == -1) { waiting = 0f; return; }
                d.playersFirstOrder = false;
                bool running = round.shipHasLanded || (Cfg.ShipStartEarly.Value && !round.inShipPhase);
                if (running && !round.shipIsLeaving) waiting += Time.deltaTime;
                d.shipTimer = waiting >= Cfg.ShipArrive.Value ? 41f : 0f;
                return;
            }

            waiting = 0f;
            if (d.deliveringVehicle) return; // vanilla timing, tied to the animation

            if (Cfg.ShipAddLate.Value && !d.shipDoorsOpened && !d.shipLanded && t.orderedItemsFromTerminal.Count > 0)
            {
                d.itemsToDeliver.AddRange(t.orderedItemsFromTerminal);
                t.orderedItemsFromTerminal.Clear();
                t.SyncGroupCreditsClientRpc(t.groupCredits, 0);
            }
            if (!d.shipLanded) return;
            landed += Time.deltaTime;
            if (d.shipDoorsOpened) open += Time.deltaTime;
            bool leave = open >= Cfg.ShipLeaveAfterOpen.Value || (!d.shipDoorsOpened && landed >= Cfg.ShipStay.Value);
            d.shipTimer = leave ? 31f : 0f;
        }
    }
}
