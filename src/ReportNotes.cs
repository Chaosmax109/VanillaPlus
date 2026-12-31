using System;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace VanillaPlus
{
    /// <summary>
    /// Notes of the performance report, from real numbers. The game counts steps and turns differently on every
    /// machine, never counts your own damage and never resets the profit of earlier days. Here everybody measures
    /// themselves, and the host compares and sends the result, so all see the same.
    /// </summary>
    internal static class ReportNotes
    {
        private class Stats { public float Metres, Degrees; public int Damage; }

        private static readonly string[] vanilla = { "The laziest employee.", "The most paranoid employee.", "Sustained the most injuries.", "Most profitable" };

        private static Stats mine = new Stats();
        private static readonly Dictionary<int, Stats> all = new Dictionary<int, Stats>(); // host
        private static readonly Dictionary<int, int> profitBefore = new Dictionary<int, int>(); // host: earlier days
        private static readonly List<KeyValuePair<int, string>> written = new List<KeyValuePair<int, string>>();
        private static bool reportDone;
        private static string[] result;

        private static Transform lastParent;
        private static Vector3 lastPosition;
        private static float lastYaw, nextSend;
        private static bool tracking;

        internal static void Reset()
        {
            mine = new Stats();
            all.Clear();
            profitBefore.Clear();
            written.Clear();
            reportDone = false;
            result = null;
            tracking = false;
        }

        [HarmonyPatch(typeof(StartOfRound), "ResetStats"), HarmonyPostfix]
        private static void NewDay(StartOfRound __instance)
        {
            Reset();
            DeathNotes.Reset();
            for (int i = 0; i < __instance.gameStats.allPlayerStats.Length; i++) profitBefore[i] = __instance.gameStats.allPlayerStats[i].profitable;
        }

        // ---------------------------------------------------------------- measuring the own player

        [HarmonyPatch(typeof(HUDManager), "Update"), HarmonyPostfix]
        private static void Measure()
        {
            StartOfRound s = StartOfRound.Instance;
            PlayerControllerB p = GameNetworkManager.Instance == null ? null : GameNetworkManager.Instance.localPlayerController;
            if (!Net.Active || s == null || p == null) return;
            bool moving = !s.inShipPhase && !p.isPlayerDead && p.isPlayerControlled && !p.inVehicleAnimation && !p.inSpecialInteractAnimation;
            Transform t = p.transform;
            if (moving && tracking && t.parent == lastParent)
            {
                Vector3 d = t.localPosition - lastPosition;
                d.y = 0f;
                if (d.magnitude < 2f) mine.Metres += d.magnitude; // more in one frame is a teleport
                mine.Degrees += Mathf.Abs(Mathf.DeltaAngle(lastYaw, t.eulerAngles.y));
            }
            tracking = moving;
            lastParent = t.parent;
            lastPosition = t.localPosition;
            lastYaw = t.eulerAngles.y;
            if (!s.inShipPhase && Time.realtimeSinceStartup > nextSend) Send(p);
        }

        [HarmonyPatch(typeof(PlayerControllerB), "DamagePlayer"), HarmonyPrefix]
        private static void BeforeDamage(PlayerControllerB __instance, out int __state) { __state = __instance.health; }

        [HarmonyPatch(typeof(PlayerControllerB), "DamagePlayer"), HarmonyPostfix]
        private static void AfterDamage(PlayerControllerB __instance, int __state)
        {
            if (!__instance.IsOwner || __instance.health >= __state) return;
            mine.Damage += __state - Mathf.Max(0, __instance.health);
            Send(__instance);
        }

        private static void Send(PlayerControllerB p)
        {
            nextSend = Time.realtimeSinceStartup + 4f;
            if (!Net.Active) return;
            int id = (int)p.playerClientId;
            if (Net.IsHost) all[id] = mine;
            else Net.Share("N" + id + "|" + Net.Str(mine.Metres) + "|" + Net.Str(mine.Degrees) + "|" + mine.Damage);
        }

        /// <summary>Host: numbers of another player.</summary>
        internal static void ReceiveStats(string[] p, ulong sender)
        {
            int id = int.Parse(p[0]);
            PlayerControllerB[] players = StartOfRound.Instance.allPlayerScripts;
            if (id < 0 || id >= players.Length || players[id].actualClientId != sender) return;
            all[id] = new Stats { Metres = Net.Float(p[1]), Degrees = Net.Float(p[2]), Damage = int.Parse(p[3]) };
        }

        // ---------------------------------------------------------------- the report

        [HarmonyPatch(typeof(StartOfRound), "WritePlayerNotes"), HarmonyPostfix]
        private static void Write(StartOfRound __instance)
        {
            try
            {
                if (Net.IsHost && Net.Active)
                {
                    result = Compare(__instance).ToArray();
                    Net.Share("R" + string.Join("|", result));
                }
                reportDone = true;
                Compose(__instance);
            }
            catch (Exception e) { Plugin.Log.LogError("Report notes: " + e); }
        }

        /// <summary>The host's result; it can arrive before or after our own report was filled in.</summary>
        internal static void ReceiveResult(string[] p)
        {
            result = p;
            if (!reportDone) return;
            StartOfRound s = StartOfRound.Instance;
            Compose(s);
            HUDManager.Instance.FillEndGameStats(s.gameStats, s.scrapCollectedLastRound);
        }

        private static List<string> Compare(StartOfRound s)
        {
            List<int> crew = new List<int>();
            for (int i = 0; i < s.allPlayerScripts.Length && i < s.gameStats.allPlayerStats.Length; i++)
            {
                PlayerControllerB p = s.allPlayerScripts[i];
                if (!p.disconnectedMidGame && (p.isPlayerDead || p.isPlayerControlled)) crew.Add(i);
            }
            List<string> r = new List<string>();
            if (crew.Count < 2) return r; // nobody to compare with
            List<int> known = crew.Where(delegate(int i) { return all.ContainsKey(i); }).ToList();
            // Whoever died early did not walk much either, so only survivors can be lazy.
            List<int> alive = known.Where(delegate(int i) { return !s.allPlayerScripts[i].isPlayerDead; }).ToList();

            Best(r, "P", crew, delegate(int i) { int b; profitBefore.TryGetValue(i, out b); return s.gameStats.allPlayerStats[i].profitable - b; });
            Best(r, "I", known, delegate(int i) { return all[i].Damage; });
            Best(r, "L", alive, delegate(int i) { return -Mathf.RoundToInt(all[i].Metres); });
            Best(r, "T", known, delegate(int i) { return Mathf.RoundToInt(all[i].Degrees / 360f); });
            return r;
        }

        /// <summary>Only a clear winner gets the note; nobody on a tie or when there is nothing to count.</summary>
        private static void Best(List<string> r, string kind, List<int> players, Func<int, int> value)
        {
            if (players.Count == 0 || (kind == "L" && players.Count < 2)) return;
            List<int> order = players.OrderByDescending(value).ToList();
            int best = value(order[0]);
            if (kind != "L" && best <= 0) return;
            if (order.Count > 1 && value(order[1]) == best) return;
            r.Add(order[0] + ";" + kind + ";" + Mathf.Abs(best));
        }

        private static void Compose(StartOfRound s)
        {
            PlayerStats[] stats = s.gameStats.allPlayerStats;
            foreach (KeyValuePair<int, string> w in written) stats[w.Key].playerNotes.Remove(w.Value);
            written.Clear();

            if (Net.Active)
                foreach (PlayerStats st in stats) st.playerNotes.RemoveAll(delegate(string n) { return vanilla.Contains(n); });

            // In front of notes from other mods, because the report only shows three per player.
            for (int i = 0; i < stats.Length && i < s.allPlayerScripts.Length; i++)
            {
                int at = 0;
                if (Cfg.DeathNotes.Value && s.allPlayerScripts[i].isPlayerDead) Add(stats, i, at++, DeathNotes.For(i));
                if (!Cfg.ReportNotes.Value || result == null) continue;
                foreach (string entry in result)
                {
                    string[] e = entry.Split(';');
                    int id;
                    if (e.Length == 3 && int.TryParse(e[0], out id) && id == i) Add(stats, i, at++, Text(e[1], e[2]));
                }
            }
        }

        private static void Add(PlayerStats[] stats, int player, int at, string note)
        {
            stats[player].playerNotes.Insert(at, note);
            written.Add(new KeyValuePair<int, string>(player, note));
        }

        private static string Text(string kind, string n)
        {
            switch (kind)
            {
                case "P": return /* no $ in this font */ "Most profit: " + n + " credits.";
                case "I": return "Most injured: lost " + n + " HP.";
                case "L": return "Laziest: walked " + n + " m.";
                default: return "Most paranoid: " + n + (n == "1" ? " turn." : " turns.");
            }
        }
    }
}
