using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Text.RegularExpressions;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace VanillaPlus
{
    /// <summary>Writes how somebody died into the notes of the performance report.</summary>
    internal static class DeathNotes
    {
        private static readonly Dictionary<int, string> killers = new Dictionary<int, string>(); // player -> what killed them
        private static int lastHitter = -1;

        private static readonly Dictionary<string, string> things = new Dictionary<string, string>
        {
            { "Landmine", "a landmine" }, { "Turret", "a turret" }, { "SpikeRoofTrap", "a spike trap" }, { "JetpackItem", "a jetpack" },
            { "VehicleController", "the Cruiser" }, { "VehicleCollisionTrigger", "the Cruiser" }, { "StormyWeather", "lightning" },
            { "ShotgunItem", "a shotgun" }, { "StunGrenadeItem", "a grenade" }, { "HauntedMaskItem", "a haunted mask" },
            { "ElevatorAnimationEvents", "the elevator" }, { "SprayPaintItem", "weed killer" }
        };

        [HarmonyPatch(typeof(PlayerControllerB), "DamagePlayerFromOtherClientClientRpc"), HarmonyPrefix]
        private static void Hit(int __2) { lastHitter = __2; }

        // Runs on the machine of whoever dies: only there the call comes straight from the monster or trap.
        [HarmonyPatch(typeof(PlayerControllerB), "KillPlayer"), HarmonyPrefix]
        private static void Before(PlayerControllerB __instance, out bool __state) { __state = __instance.isPlayerDead; }

        [HarmonyPatch(typeof(PlayerControllerB), "KillPlayer"), HarmonyPostfix]
        private static void After(PlayerControllerB __instance, bool __state)
        {
            if (__state || !__instance.isPlayerDead || !__instance.IsOwner) return;
            try
            {
                string killer = Clean(FindKiller(new StackTrace(false)));
                int id = (int)__instance.playerClientId;
                killers[id] = killer;
                Net.Share("D" + id + "|" + killer);
            }
            catch (Exception e) { Plugin.Log.LogWarning("Death notes: " + e); }
        }

        internal static bool Receive(string[] p, ulong sender, bool verify)
        {
            int id;
            PlayerControllerB[] all = StartOfRound.Instance.allPlayerScripts;
            if (p.Length != 2 || !int.TryParse(p[0], out id) || id < 0 || id >= all.Length) return false;
            if (verify && all[id].actualClientId != sender) return false;
            killers[id] = Clean(p[1]);
            return true;
        }

        internal static void Reset() { killers.Clear(); }

        /// <summary>The note for a dead player.</summary>
        internal static string For(int player)
        {
            string killer;
            killers.TryGetValue(player, out killer);
            return Text(StartOfRound.Instance.allPlayerScripts[player].causeOfDeath, killer);
        }

        internal static string Text(CauseOfDeath cause, string killer)
        {
            bool by = !string.IsNullOrEmpty(killer);
            string how = null, alone = "Died of unknown causes";
            switch (cause)
            {
                case CauseOfDeath.Bludgeoning: how = "Beaten to death"; break;
                case CauseOfDeath.Gravity: alone = "Fell to their death"; break;
                case CauseOfDeath.Blast: how = "Blown up"; break;
                case CauseOfDeath.Strangulation: how = "Strangled"; break;
                case CauseOfDeath.Suffocation: how = "Suffocated"; break;
                case CauseOfDeath.Mauling: how = "Mauled to death"; break;
                case CauseOfDeath.Gunshots: how = "Shot"; break;
                case CauseOfDeath.Crushing: how = "Crushed"; break;
                case CauseOfDeath.Drowning: alone = "Drowned"; break;
                case CauseOfDeath.Abandoned: return "Left behind.";
                case CauseOfDeath.Electrocution: how = "Electrocuted"; break;
                case CauseOfDeath.Kicking: how = "Kicked to death"; break;
                case CauseOfDeath.Burning: how = "Burned to death"; break;
                case CauseOfDeath.Stabbing: how = "Stabbed to death"; break;
                case CauseOfDeath.Fan: return "Shredded by a fan.";
                case CauseOfDeath.Inertia: alone = "Hit something at high speed"; break;
                case CauseOfDeath.Snipping: how = "Cut to pieces"; break;
                case CauseOfDeath.Scratching: how = "Scratched to death"; break;
            }
            // Short with a name, so it fits on one line of the report.
            return by ? (how ?? "Killed").Replace(" to death", "").Replace("Cut to pieces", "Cut up") + " by " + killer + "." : (how ?? alone) + ".";
        }

        /// <summary>The nearest monster in the chain of calls, otherwise the nearest known trap or item.</summary>
        internal static string FindKiller(StackTrace trace)
        {
            string thing = "";
            foreach (StackFrame f in trace.GetFrames())
            {
                MethodBase m = f.GetMethod();
                if (m == null) continue;
                Type t = m.DeclaringType;
                string name = m.Name;
                Match patched = Regex.Match(name, "DMD<(.+)::(.+)>"); // methods patched by any mod
                if (patched.Success)
                {
                    t = AccessTools.TypeByName(patched.Groups[1].Value);
                    name = patched.Groups[2].Value;
                }
                if (t == null) continue;
                if (t.DeclaringType != null) { name = t.Name; t = t.DeclaringType; } // coroutine
                if (typeof(EnemyAI).IsAssignableFrom(t)) return EnemyName(t);
                if (thing != "" || name == "SpawnExplosion") continue; // shared by everything that explodes
                if (t == typeof(PlayerControllerB) && name.Contains("DamagePlayerFromOtherClient")) thing = Player(lastHitter);
                else if (name.Contains("bloomPlayer")) thing = "Cadaver Bloom";
                else if (t.Name.Contains("Meteor")) thing = "a meteor";
                else if (t.Name.Contains("Chair")) thing = "an electric chair";
                else if (things.ContainsKey(t.Name)) thing = things[t.Name];
            }
            return thing;
        }

        private static string Player(int id)
        {
            PlayerControllerB[] all = StartOfRound.Instance.allPlayerScripts;
            return id >= 0 && id < all.Length ? all[id].playerUsername : "a crewmate";
        }

        /// <summary>The name players know from scanning; the internal ones are often different.</summary>
        internal static string EnemyName(Type t)
        {
            if (t.Name == "DressGirlAI") return "Ghost girl";
            if (t.Name == "CadaverBloomAI") return "Cadaver Bloom";
            foreach (EnemyAI e in Resources.FindObjectsOfTypeAll<EnemyAI>())
            {
                if (e.GetType() != t) continue;
                ScanNodeProperties scan = e.GetComponentInChildren<ScanNodeProperties>(true);
                if (scan != null && !string.IsNullOrEmpty(scan.headerText) && !scan.headerText.Contains("[")) return scan.headerText;
                if (e.enemyType != null && !string.IsNullOrEmpty(e.enemyType.enemyName)) return e.enemyType.enemyName;
            }
            return "a monster";
        }

        private static string Clean(string s)
        {
            s = Regex.Replace(s ?? "", "[|<>\\r\\n]", "").Trim();
            return s.Length > 32 ? s.Substring(0, 32) : s;
        }
    }
}
