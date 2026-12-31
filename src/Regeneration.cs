using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace VanillaPlus
{
    /// <summary>
    /// Slowly heals the local player, faster inside the ship. The game itself only heals up to 20 (1 per second
    /// while critically injured), that stays as it is.
    /// </summary>
    internal static class Regeneration
    {
        private const int Full = 100;
        private static int last = Full;
        private static float wait, tick;

        [HarmonyPatch(typeof(HUDManager), "Update"), HarmonyPostfix]
        private static void Tick(HUDManager __instance)
        {
            PlayerControllerB p = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            if (p == null || !Net.Active || !Cfg.Regen.Value) return;
            if (p.health < last) { wait = Cfg.RegenDelay.Value; tick = 0f; }
            last = p.health;
            if (p.isPlayerDead || !p.isPlayerControlled || p.health >= Full || p.health <= 0) { wait = tick = 0f; return; }
            if (wait > 0f) { wait -= Time.deltaTime; return; }
            tick += Time.deltaTime;
            if (tick < Cfg.RegenSeconds.Value) return;
            tick = 0f;
            int hp = p.isInHangarShipRoom ? Cfg.RegenShip.Value : Cfg.RegenOutside.Value;
            if (hp <= 0) return;

            last = p.health = Mathf.Min(Full, p.health + hp);
            if (p.criticallyInjured && p.health >= 20) p.MakeCriticallyInjured(false);
            __instance.UpdateHealthUI(p.health, false);
            Net.Share("G" + p.playerClientId + "|" + p.health); // turrets, bees and hits by others look at it too
        }

        internal static bool Receive(string[] m, ulong sender, bool verify)
        {
            PlayerControllerB[] all = StartOfRound.Instance.allPlayerScripts;
            int id = int.Parse(m[0]), hp = int.Parse(m[1]);
            if (id < 0 || id >= all.Length || hp < 1 || hp > Full || (verify && all[id].OwnerClientId != sender)) return false;
            if (all[id] != GameNetworkManager.Instance.localPlayerController && !all[id].isPlayerDead) all[id].health = hp;
            return true;
        }
    }
}
