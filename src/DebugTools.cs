using System;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace VanillaPlus
{
    /// <summary>
    /// What the debug menu does. A message is "player who asks | what | ...". The host spawns things; whatever
    /// changes a player is told to everybody, and the owner of that player does it.
    /// </summary>
    internal static class DebugTools
    {
        internal static bool God, Stamina;
        private static bool opening;
        private static TerminalNode node;
        private static readonly Dictionary<ulong, string[]> values = new Dictionary<ulong, string[]>();
        private static readonly Dictionary<ulong, float> valuesUntil = new Dictionary<ulong, float>();
        private static readonly HashSet<ulong> withoutNest = new HashSet<ulong>();
        private static readonly Dictionary<ulong, KeyValuePair<bool, float>> places = new Dictionary<ulong, KeyValuePair<bool, float>>(); // enemy: outside, waiting until

        private static PlayerControllerB Me { get { return GameNetworkManager.Instance == null ? null : GameNetworkManager.Instance.localPlayerController; } }
        internal static bool On { get { return Net.Active && Cfg.DebugMenu.Own && Cfg.DebugMenu.Value; } }

        internal static void Reset()
        {
            God = Stamina = opening = false;
            values.Clear();
            valuesUntil.Clear();
            places.Clear();
            withoutNest.Clear();
        }

        // ---------------------------------------------------------------- opening

        [HarmonyPatch(typeof(Terminal), "ParsePlayerSentence"), HarmonyPrefix]
        private static bool Command(Terminal __instance, ref TerminalNode __result)
        {
            Terminal t = __instance;
            if (!Net.Active || !Cfg.DebugMenu.Own) return true;
            string text = t.screenText.text;
            if (text.Substring(Mathf.Clamp(text.Length - t.textAdded, 0, text.Length)).Trim().ToLowerInvariant() != "debug") return true;
            if (node == null)
            {
                node = ScriptableObject.CreateInstance<TerminalNode>();
                node.name = "VPS_Debug";
                node.hideFlags = HideFlags.HideAndDontSave;
                node.clearPreviousText = true;
                node.maxCharactersToType = 35;
                node.terminalEvent = "";
            }
            opening = On;
            node.displayText = On ? "Opening the debug menu...\n\n" : "The host has to switch on 'debug' in the mod config, too.\n\n";
            __result = node;
            return false;
        }

        [HarmonyPatch(typeof(HUDManager), "Update"), HarmonyPostfix]
        private static void Tick()
        {
            PlayerControllerB p = Me;
            if (p == null) return;
            if (values.Count > 0) ApplyValues();
            if (places.Count > 0) ApplyPlaces();
            if (!On) { opening = false; return; }
            if (Stamina && !p.isPlayerDead) p.sprintMeter = 1f;
            if (!opening) return;
            if (p.isPlayerDead) { opening = false; return; }
            // The terminal has to let go of the player first.
            if (p.inTerminalMenu)
            {
                Terminal t = UnityEngine.Object.FindObjectOfType<Terminal>();
                if (t != null) t.QuitTerminal();
                return;
            }
            if (p.inSpecialInteractAnimation) return;
            opening = false;
            ConfigMenu.OpenDebug(p);
        }

        // The mouse wheel scrolls the list, not the hotbar behind it.
        [HarmonyPatch(typeof(PlayerControllerB), "ScrollMouse_performed"), HarmonyPrefix]
        private static bool Scroll() { return !ConfigMenu.DebugOpen; }

        // ---------------------------------------------------------------- messages

        internal static void Do(string what)
        {
            if (!On || Me == null) return;
            string msg = Me.playerClientId + "|" + what;
            if (Net.IsHost) Host(msg.Split(new[] { '|' }));
            else Net.Share("X" + msg);
        }

        internal static bool Receive(string[] m, ulong sender, bool verify)
        {
            if (!verify) { Everybody(m); return true; } // from the host
            PlayerControllerB who = Player(m[0]);
            if (Cfg.DebugMenu.Value && who != null && who.OwnerClientId == sender) Host(m);
            return false; // the host itself tells the others what they need to know
        }

        private static PlayerControllerB Player(string id)
        {
            int i = int.Parse(id);
            PlayerControllerB[] all = StartOfRound.Instance.allPlayerScripts;
            return i >= 0 && i < all.Length ? all[i] : null;
        }

        private static void Tell(string msg)
        {
            Net.Share("X" + msg);
            Everybody(msg.Split(new[] { '|' }));
        }

        private static void Answer(PlayerControllerB who, string text) { Tell(who.playerClientId + "|say|" + text); }

        private static void Host(string[] m)
        {
            PlayerControllerB who = Player(m[0]);
            if (who == null) return;
            switch (m[1])
            {
                case "item": SpawnItems(who, int.Parse(m[2]), Mathf.Clamp(int.Parse(m[3]), 1, 20)); break;
                case "enemy": SpawnEnemy(who, int.Parse(m[2])); break;
                case "clear": RemoveEnemies(who); break;
                case "credits":
                    Terminal t = UnityEngine.Object.FindObjectOfType<Terminal>();
                    t.groupCredits = Mathf.Clamp(t.groupCredits + int.Parse(m[2]), 0, 10000000);
                    t.SyncGroupCreditsClientRpc(t.groupCredits, t.numberOfItemsInDropship);
                    Answer(who, "The crew has " + t.groupCredits + " credits now.");
                    break;
                case "hurt":
                case "heal":
                case "kill":
                case "tp":
                    PlayerControllerB target = Player(m[2]);
                    if (target == null) break;
                    if (m[1] == "kill" && !StartOfRound.Instance.shipHasLanded) { Answer(who, "Killing only works after landing."); break; }
                    Tell(string.Join("|", m));
                    Answer(who, target.playerUsername + (m[1] == "hurt" ? ": -" + m[3] + " HP." : m[1] == "heal" ? " healed." : m[1] == "kill" ? " killed." : " teleported."));
                    break;
            }
        }

        private static void Everybody(string[] m)
        {
            PlayerControllerB who = Player(m[0]);
            if (who == null) return;
            switch (m[1])
            {
                case "say": if (who == Me) ConfigMenu.DebugMessage(m[2]); break;
                case "value":
                    values[ulong.Parse(m[2])] = m;
                    valuesUntil[ulong.Parse(m[2])] = Time.time + 10f;
                    break;
                case "place": places[ulong.Parse(m[2])] = new KeyValuePair<bool, float>(m[3] == "1", Time.time + 10f); break;
                case "hurt": if (Player(m[2]) == Me) Hurt(Me, int.Parse(m[3])); break;
                case "heal": if (Player(m[2]) == Me) Heal(Me); break;
                case "kill": if (Player(m[2]) == Me && !Protected(Me)) Me.KillPlayer(Vector3.zero, true, CauseOfDeath.Unknown, 0, Vector3.zero, false); break;
                case "tp": Teleport(who, Player(m[2]), m[3] == "ship"); break;
            }
        }

        // ---------------------------------------------------------------- items and enemies (host)

        /// <summary>All items, "place in the game's list" and item.</summary>
        internal static List<KeyValuePair<int, Item>> Items()
        {
            List<Item> all = StartOfRound.Instance.allItemsList.itemsList;
            List<KeyValuePair<int, Item>> l = new List<KeyValuePair<int, Item>>();
            for (int i = 0; i < all.Count; i++)
            {
                GrabbableObject g = all[i] == null || all[i].spawnPrefab == null ? null : all[i].spawnPrefab.GetComponent<GrabbableObject>();
                if (g == null || g is RagdollGrabbableObject || g is CaveDwellerPhysicsProp) continue; // parts of bodies and enemies
                l.Add(new KeyValuePair<int, Item>(i, all[i]));
            }
            return l;
        }

        private static void SpawnItems(PlayerControllerB who, int index, int count)
        {
            StartOfRound s = StartOfRound.Instance;
            if (!Items().Any(delegate(KeyValuePair<int, Item> k) { return k.Key == index; })) return;
            if (who.isPlayerDead) { Answer(who, "Dead players cannot spawn items."); return; }
            Item item = s.allItemsList.itemsList[index];
            bool ship = who.isInHangarShipRoom;
            for (int i = 0; i < count; i++)
            {
                Vector3 at = who.transform.position + who.transform.forward * 1.2f + Vector3.up * 0.8f
                    + (count == 1 ? Vector3.zero : new Vector3(UnityEngine.Random.Range(-0.6f, 0.6f), 0f, UnityEngine.Random.Range(-0.6f, 0.6f)));
                RaycastHit hit;
                if (Physics.Linecast(who.transform.position + Vector3.up * 0.8f, at, out hit, 268437761, QueryTriggerInteraction.Ignore)) at = who.transform.position + Vector3.up * 0.8f;
                if (Physics.Raycast(at, Vector3.down, out hit, 20f, 268437761, QueryTriggerInteraction.Ignore)) at = hit.point + Vector3.up * item.verticalOffset;
                GameObject o = UnityEngine.Object.Instantiate(item.spawnPrefab, at, Quaternion.identity, ship ? s.elevatorTransform : s.propsContainer);
                o.GetComponent<GrabbableObject>().fallTime = 0f;
                NetworkObject n = o.GetComponent<NetworkObject>();
                n.Spawn(false);
                int value = item.isScrap ? (int)(UnityEngine.Random.Range(item.minValue, Mathf.Max(item.minValue, item.maxValue) + 1) * RoundManager.Instance.scrapValueMultiplier) : 0;
                Tell(who.playerClientId + "|value|" + n.NetworkObjectId + "|" + value + "|" + (ship ? "1" : "0"));
            }
            Answer(who, "Spawned " + count + "x " + item.itemName + ".");
        }

        /// <summary>The value may arrive before the item itself.</summary>
        private static void ApplyValues()
        {
            foreach (ulong id in values.Keys.ToList())
            {
                NetworkObject o;
                GrabbableObject g = NetworkManager.Singleton != null && NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(id, out o) ? o.GetComponent<GrabbableObject>() : null;
                if (g == null && Time.time < valuesUntil[id]) continue;
                if (g != null)
                {
                    if (g.itemProperties.isScrap) g.SetScrapValue(int.Parse(values[id][3]));
                    if (values[id][4] == "1") g.isInElevator = g.isInShipRoom = true;
                }
                values.Remove(id);
                valuesUntil.Remove(id);
            }
        }

        internal static List<EnemyType> Enemies()
        {
            return StartOfRound.Instance.levels.Where(delegate(SelectableLevel l) { return l != null; })
                .SelectMany(delegate(SelectableLevel l) { return l.Enemies.Concat(l.OutsideEnemies).Concat(l.DaytimeEnemies); })
                .Where(delegate(SpawnableEnemyWithRarity e) { return e != null && e.enemyType != null && e.enemyType.enemyPrefab != null && e.enemyType.enemyName != "Lasso"; })
                .Select(delegate(SpawnableEnemyWithRarity e) { return e.enemyType; }).Distinct()
                .OrderBy(delegate(EnemyType e) { return e.enemyName; }, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>The name players know from scanning, for example Bracken instead of Flowerman.</summary>
        internal static string NameOf(EnemyType e)
        {
            if (e.enemyPrefab.GetComponent<DressGirlAI>() != null) return "Ghost girl";
            ScanNodeProperties scan = e.enemyPrefab.GetComponentInChildren<ScanNodeProperties>(true);
            return scan != null && !string.IsNullOrEmpty(scan.headerText) && !scan.headerText.Contains("[") ? scan.headerText.Replace("|", "") : e.enemyName;
        }

        internal static bool Outside(EnemyType e) { return e.isOutsideEnemy || e.isDaytimeEnemy; }

        private static void SpawnEnemy(PlayerControllerB who, int index)
        {
            List<EnemyType> all = Enemies();
            if (index < 0 || index >= all.Count) return;
            EnemyType e = all[index];
            StartOfRound s = StartOfRound.Instance;
            RoundManager r = RoundManager.Instance;
            string problem = who.isPlayerDead ? "Dead players cannot spawn enemies."
                : s.inShipPhase || !s.shipHasLanded ? "Enemies only work after landing on a moon."
                : null;
            if (problem != null) { Answer(who, problem); return; }
            NavMeshHit hit;
            Vector3 at = who.transform.position + who.transform.forward * 7f;
            if (!NavMesh.SamplePosition(at, out hit, 8f, -1) && !NavMesh.SamplePosition(who.transform.position, out hit, 15f, -1))
            {
                Answer(who, "No place for an enemy here.");
                return;
            }
            NetworkObject spawned;
            NetworkObjectReference made = r.SpawnEnemyGameObject(hit.position, who.transform.eulerAngles.y + 180f, -1, e);
            // Not where it belongs: everybody has to know, or it looks for players and ways in the wrong place.
            bool there = made.TryGet(out spawned), nest = e.enemyPrefab.GetComponent<GiantKiwiAI>() != null; // always moves to its nest outside
            if (there && e.requireNestObjectsToSpawn) withoutNest.Add(spawned.NetworkObjectId);
            if (there && !nest && Outside(e) == who.isInsideFactory)
                Tell(who.playerClientId + "|place|" + spawned.NetworkObjectId + "|" + (who.isInsideFactory ? "0" : "1"));
            // Taken off again when it dies or is removed.
            if (e.isOutsideEnemy) r.currentOutsideEnemyPower += e.PowerLevel;
            else if (e.isDaytimeEnemy) r.currentDaytimeEnemyPower += e.PowerLevel;
            else r.currentEnemyPower += e.PowerLevel;
            Answer(who, "Spawned " + NameOf(e) + (nest ? " at its nest outside." : "."));
        }

        // Old Birds remove themselves if the moon has none standing around. Not the ones from this menu; and on
        // other machines never, because the host decides about it.
        [HarmonyPatch(typeof(EnemyAI), "Start"), HarmonyPrefix]
        private static void NoNest(EnemyAI __instance, out bool __state)
        {
            __state = __instance.enemyType != null && __instance.enemyType.requireNestObjectsToSpawn && Net.Active
                && (!Net.IsHost || (__instance.NetworkObject != null && withoutNest.Remove(__instance.NetworkObjectId)));
            if (__state) __instance.enemyType.requireNestObjectsToSpawn = false;
        }

        [HarmonyPatch(typeof(EnemyAI), "Start"), HarmonyFinalizer]
        private static void NestAgain(EnemyAI __instance, bool __state)
        {
            if (__state) __instance.enemyType.requireNestObjectsToSpawn = true;
        }

        // Before the enemy's own start code, which already picks its nest or its first way.
        [HarmonyPatch(typeof(EnemyAI), "Start"), HarmonyPostfix]
        private static void Started(EnemyAI __instance)
        {
            if (places.Count > 0 && __instance.NetworkObject != null) Settle(__instance);
        }

        private static void Settle(EnemyAI e)
        {
            KeyValuePair<bool, float> p;
            ulong id = e.NetworkObjectId;
            if (!places.TryGetValue(id, out p)) return;
            places.Remove(id);
            e.SetEnemyOutside(p.Key);
        }

        /// <summary>For players who heard of it after the enemy had started.</summary>
        private static void ApplyPlaces()
        {
            foreach (ulong id in places.Keys.ToList())
            {
                NetworkObject o;
                EnemyAI e = NetworkManager.Singleton != null && NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(id, out o) ? o.GetComponentInChildren<EnemyAI>() : null;
                if (e != null && e.agent != null) Settle(e);
                else if (Time.time > places[id].Value) places.Remove(id);
            }
        }

        private static void RemoveEnemies(PlayerControllerB who)
        {
            int n = 0;
            foreach (EnemyAI e in UnityEngine.Object.FindObjectsOfType<EnemyAI>())
            {
                if (e == null || e.NetworkObject == null || !e.NetworkObject.IsSpawned) continue;
                RoundManager.Instance.DespawnEnemyGameObject(e.NetworkObject);
                n++;
            }
            Answer(who, n == 0 ? "There are no enemies." : "Removed " + n + (n == 1 ? " enemy." : " enemies."));
        }

        // ---------------------------------------------------------------- players

        private static bool Protected(PlayerControllerB p) { return God && On && p != null && p == Me; }

        [HarmonyPatch(typeof(PlayerControllerB), "DamagePlayer"), HarmonyPrefix]
        private static bool NoDamage(PlayerControllerB __instance) { return !Protected(__instance); }

        [HarmonyPatch(typeof(PlayerControllerB), "KillPlayer"), HarmonyPrefix]
        private static bool NoDeath(PlayerControllerB __instance) { return !Protected(__instance); }

        private static void Hurt(PlayerControllerB p, int amount)
        {
            if (p.isPlayerDead || !p.isPlayerControlled || amount <= 0 || Protected(p)) return;
            if (p.AllowPlayerDeath()) { p.DamagePlayer(amount, true, true, CauseOfDeath.Unknown, 0, false, Vector3.zero); return; }
            // In orbit the game allows no damage at all, because nobody may die there.
            SetHealth(p, Mathf.Max(1, p.health - amount), true);
        }

        private static void Heal(PlayerControllerB p)
        {
            if (p.isPlayerDead || !p.isPlayerControlled) return;
            if (p.criticallyInjured) p.MakeCriticallyInjured(false);
            SetHealth(p, 100, false);
        }

        private static void SetHealth(PlayerControllerB p, int hp, bool hurt)
        {
            p.health = hp;
            HUDManager.Instance.SetCracksOnVisor(hp);
            HUDManager.Instance.UpdateHealthUI(hp, hurt);
            Net.Share("G" + p.playerClientId + "|" + hp);
        }

        // Runs for everybody, like the game's teleporter.
        private static void Teleport(PlayerControllerB who, PlayerControllerB target, bool toShip)
        {
            if (target == null || target.isPlayerDead || !target.isPlayerControlled || (!toShip && (who == target || who.isPlayerDead))) return;
            target.isInElevator = toShip || who.isInElevator;
            target.isInHangarShipRoom = toShip || who.isInHangarShipRoom;
            target.isInsideFactory = !toShip && who.isInsideFactory;
            target.averageVelocity = 0f;
            target.velocityLastFrame = Vector3.zero;
            target.TeleportPlayer(toShip ? StartOfRound.Instance.middleOfShipNode.position : who.transform.position, false, 0f, false, true);
        }
    }
}
