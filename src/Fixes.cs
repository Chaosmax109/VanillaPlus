using HarmonyLib;
using UnityEngine;

namespace VanillaPlus
{
    /// <summary>Small corrections of the game's own behaviour.</summary>
    internal static class Fixes
    {
        // Every enemy that touches a closed door slowly pushes it open, the butler's hornets too (about 12 seconds
        // for one swarm). Only the host counts, so skipping their touch here is enough: they wait at the door.
        [HarmonyPatch(typeof(DoorLock), "OnTriggerStay"), HarmonyPrefix]
        private static bool Door(Collider other)
        {
            if (!Cfg.HornetDoors.Value || other == null || !other.CompareTag("Enemy")) return true;
            EnemyAICollisionDetect part = other.GetComponent<EnemyAICollisionDetect>();
            return part == null || !(part.mainScript is ButlerBeesEnemyAI);
        }
    }
}
