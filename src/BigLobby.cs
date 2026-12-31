using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.UI;

namespace VanillaPlus
{
    /// <summary>
    /// More than four players. The game has four bodies in the ship's scene; the host spawns more copies of the
    /// last one over the network, so everybody who joins gets as many as the host has set. All lists with one
    /// entry per player grow with them.
    /// </summary>
    internal static class BigLobby
    {
        internal const int Vanilla = 4, Most = 16;
        private const uint FirstHash = 3141592000; // one per additional body, tells the others which one it is
        private static readonly FieldInfo hash = AccessTools.Field(typeof(NetworkObject), "GlobalObjectIdHash");

        /// <summary>Bodies in the ship, so also the most players this lobby can have.</summary>
        internal static int Bodies { get { return StartOfRound.Instance == null ? Vanilla : Mathf.Max(Vanilla, StartOfRound.Instance.allPlayerScripts.Length); } }

        /// <summary>What the host has set.</summary>
        internal static int Limit() { return Mathf.Clamp(Cfg.MaxPlayers.Value, Vanilla, Most); }

        private static int Count() { return Bodies; }

        // ---------------------------------------------------------------- bodies

        private class Maker : INetworkPrefabInstanceHandler
        {
            internal int Index;

            public NetworkObject Instantiate(ulong ownerClientId, Vector3 position, Quaternion rotation)
            {
                MakeBodies(Index + 1);
                GameObject o = StartOfRound.Instance.allPlayerObjects[Index];
                o.transform.position = position;
                o.transform.rotation = rotation;
                return o.GetComponent<NetworkObject>();
            }

            public void Destroy(NetworkObject o) { if (o != null) UnityEngine.Object.Destroy(o.gameObject); }
        }

        /// <summary>
        /// Makes all bodies up to this number at once, so the lists never have gaps. On joining, the game's message
        /// about another new player can come before the bodies themselves; they are then taken over when they arrive.
        /// </summary>
        private static void MakeBodies(int n)
        {
            StartOfRound s = StartOfRound.Instance;
            for (int i = Bodies; i < Mathf.Min(n, Most); i++) Body(i, s.allPlayerObjects[Vanilla - 1].transform.position, Quaternion.identity);
        }

        [HarmonyPatch(typeof(StartOfRound), "OnPlayerConnectedClientRpc"), HarmonyPrefix]
        private static void BeforeNewPlayer(StartOfRound __instance, ulong[] __2)
        {
            if (!__instance.IsServer && __2 != null && __2.Length > Bodies) MakeBodies(__2.Length);
        }

        /// <summary>Before anybody hosts or joins.</summary>
        private static void Register()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || nm.PrefabHandler == null) return;
            for (int i = Vanilla; i < Most; i++) nm.PrefabHandler.AddHandler(FirstHash + (uint)i, new Maker { Index = i }); // does nothing when it is known
        }

        [HarmonyPatch(typeof(NetworkManager), "StartClient"), HarmonyPrefix]
        private static void Joining() { Register(); }

        [HarmonyPatch(typeof(NetworkManager), "StartHost"), HarmonyPrefix]
        private static void Hosting() { Register(); }

        private static void Body(int index, Vector3 at, Quaternion turn)
        {
            StartOfRound s = StartOfRound.Instance;
            GameObject like = s.allPlayerObjects[Vanilla - 1];
            GameObject o = UnityEngine.Object.Instantiate(like, at, turn, like.transform.parent);
            o.name = "Player (" + index + ")";
            // Its hands have network objects of their own in the scene, which cannot be spawned with it. Nothing uses them.
            foreach (NetworkObject n in o.GetComponentsInChildren<NetworkObject>(true)) if (n.gameObject != o) UnityEngine.Object.DestroyImmediate(n);
            hash.SetValue(o.GetComponent<NetworkObject>(), FirstHash + (uint)index);
            PlayerControllerB p = o.GetComponent<PlayerControllerB>();
            p.playerClientId = (ulong)index;
            p.playerUsername = "Player #" + index;
            p.isPlayerControlled = false;

            Grow(index + 1, o, p);
            ManualCameraRenderer map = s.mapScreen;
            if (map != null && map.radarTargets.Count > 0) Radar(map);
        }

        /// <summary>The host's bodies, before the ship starts to use its lists.</summary>
        [HarmonyPatch(typeof(StartOfRound), "Start"), HarmonyPrefix]
        private static void Spawn(StartOfRound __instance)
        {
            places.Clear();
            if (!__instance.IsServer || __instance.allPlayerScripts.Length != Vanilla) return;
            try
            {
                MakeBodies(Limit());
                for (int i = Vanilla; i < Bodies; i++) __instance.allPlayerObjects[i].GetComponent<NetworkObject>().Spawn(true);
                Plugin.Log.LogInfo("Big lobby: room for " + Bodies + " players.");
            }
            catch (Exception e) { Plugin.Log.LogError("Big lobby: " + e); }
        }

        // ---------------------------------------------------------------- lists

        private static T[] Longer<T>(T[] a, int n, Func<int, T> fill)
        {
            if (a == null || a.Length >= n) return a;
            int old = a.Length;
            Array.Resize(ref a, n);
            for (int i = old; i < n; i++) a[i] = fill(i);
            return a;
        }

        private static void Grow(int n, GameObject o, PlayerControllerB p)
        {
            StartOfRound s = StartOfRound.Instance;
            s.allPlayerObjects = Longer<GameObject>(s.allPlayerObjects, n, delegate { return o; });
            s.allPlayerScripts = Longer<PlayerControllerB>(s.allPlayerScripts, n, delegate { return p; });
            s.gameStats.allPlayerStats = Longer(s.gameStats.allPlayerStats, n, delegate { return new PlayerStats { playerNotes = new List<string>() }; });
            Transform[] spawns = s.playerSpawnPositions;
            s.playerSpawnPositions = Longer(spawns, n, delegate(int i) { return spawns[i % Vanilla]; });
            Sounds(SoundManager.Instance, n);
        }

        private static void Sounds(SoundManager m, int n)
        {
            if (m == null) return;
            m.playerVoicePitchLerpSpeed = Longer(m.playerVoicePitchLerpSpeed, n, delegate { return 3f; });
            m.playerVoicePitchTargets = Longer(m.playerVoicePitchTargets, n, delegate { return 1f; });
            m.playerVoicePitches = Longer(m.playerVoicePitches, n, delegate { return 1f; });
            m.playerVoiceVolumes = Longer(m.playerVoiceVolumes, n, delegate { return 0.5f; });
            m.pitchOffsets = Longer(m.pitchOffsets, n, delegate { return 0f; });
            // The mixer has four voice channels. More players share the main one and get their volume directly.
            m.volumeFilterNames = Longer(m.volumeFilterNames, n, delegate(int i) { return "VPS_Volume" + i; });
            m.pitchFilterNames = Longer(m.pitchFilterNames, n, delegate(int i) { return "VPS_Pitch" + i; });
            AudioMixerGroup main = m.playerVoiceMixers.Length >= n ? null : m.diageticMixer.FindMatchingGroups("Master").FirstOrDefault();
            m.playerVoiceMixers = Longer(m.playerVoiceMixers, n, delegate(int i) { return main ?? m.playerVoiceMixers[i % Vanilla]; });
        }

        // These create their lists with four entries.
        [HarmonyPatch(typeof(SoundManager), "Start"), HarmonyPostfix]
        private static void SoundsStarted(SoundManager __instance) { Sounds(__instance, Bodies); }

        [HarmonyPatch(typeof(SoundManager), "SetPlayerVoiceFilters"), HarmonyPrefix]
        private static void BeforeVoices(SoundManager __instance)
        {
            if (Bodies > Vanilla) Sounds(__instance, Bodies);
        }

        [HarmonyPatch(typeof(SoundManager), "SetPlayerVoiceFilters"), HarmonyPostfix]
        private static void Voices(SoundManager __instance)
        {
            PlayerControllerB[] all = StartOfRound.Instance.allPlayerScripts;
            for (int i = Vanilla; i < all.Length; i++)
            {
                AudioSource a = all[i] == null ? null : all[i].currentVoiceChatAudioSource;
                if (a == null) continue;
                float v = __instance.playerVoiceVolumes[i]; // -70 = silent, otherwise 16 dB up or down
                a.volume = v <= -10f ? 0f : Mathf.Clamp01(Mathf.Pow(10f, 16f * v / 20f));
            }
        }

        private static void Radar(ManualCameraRenderer map)
        {
            PlayerControllerB[] all = StartOfRound.Instance.allPlayerScripts;
            for (int i = Vanilla; i < all.Length; i++)
            {
                PlayerControllerB p = all[i];
                if (p == null || map.radarTargets.Any(delegate(TransformAndName t) { return t != null && t.transform == p.transform; })) continue;
                map.radarTargets.Insert(Mathf.Min(i, map.radarTargets.Count), new TransformAndName(p.transform, p.playerUsername, false));
            }
        }

        // ---------------------------------------------------------------- numbers in the game's code

        /// <summary>Replaces "4" where it means the number of players: the end of a loop or the size of a list.</summary>
        private static IEnumerable<CodeInstruction> Swap(IEnumerable<CodeInstruction> code, string with, params OpCode[] before)
        {
            List<CodeInstruction> all = code.ToList();
            for (int i = 0; i + 1 < all.Count; i++)
                if (all[i].opcode == OpCodes.Ldc_I4_4 && before.Contains(all[i + 1].opcode))
                {
                    all[i].opcode = OpCodes.Call;
                    all[i].operand = AccessTools.Method(typeof(BigLobby), with);
                }
            return all;
        }

        [HarmonyPatch(typeof(StartOfRound), "OnClientConnect"), HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> T1(IEnumerable<CodeInstruction> c) { return Swap(c, "Count", OpCodes.Blt, OpCodes.Blt_S); }

        [HarmonyPatch(typeof(StartOfRound), "SyncShipUnlockablesServerRpc"), HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> T2(IEnumerable<CodeInstruction> c) { return Swap(c, "Count", OpCodes.Blt, OpCodes.Blt_S, OpCodes.Newarr); }

        [HarmonyPatch(typeof(StartOfRound), "SyncShipUnlockablesClientRpc"), HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> T3(IEnumerable<CodeInstruction> c) { return Swap(c, "Count", OpCodes.Blt, OpCodes.Blt_S); }

        [HarmonyPatch(typeof(PlayerControllerB), "SendNewPlayerValuesServerRpc"), HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> T4(IEnumerable<CodeInstruction> c) { return Swap(c, "Count", OpCodes.Blt, OpCodes.Blt_S); }

        [HarmonyPatch(typeof(DressGirlAI), "ChoosePlayerToHaunt"), HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> T5(IEnumerable<CodeInstruction> c) { return Swap(c, "Count", OpCodes.Blt, OpCodes.Blt_S, OpCodes.Newarr); }

        [HarmonyPatch(typeof(EnemyAI), "GetClosestPlayer"), HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> T6(IEnumerable<CodeInstruction> c) { return Swap(c, "Count", OpCodes.Blt, OpCodes.Blt_S); }

        [HarmonyPatch(typeof(SpringManAI), "Update"), HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> T7(IEnumerable<CodeInstruction> c) { return Swap(c, "Count", OpCodes.Blt, OpCodes.Blt_S); }

        [HarmonyPatch(typeof(BushWolfEnemy), "GetClosestPlayerToNest"), HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> T8(IEnumerable<CodeInstruction> c) { return Swap(c, "Count", OpCodes.Blt, OpCodes.Blt_S); }

        [HarmonyPatch(typeof(ButlerEnemyAI), "Start"), HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> T9(IEnumerable<CodeInstruction> c) { return Swap(c, "Count", OpCodes.Newarr); }

        [HarmonyPatch(typeof(ForestGiantAI), "Start"), HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> T10(IEnumerable<CodeInstruction> c) { return Swap(c, "Count", OpCodes.Newarr); }

        [HarmonyPatch(typeof(QuickMenuManager), "AddUserToPlayerList"), HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> T11(IEnumerable<CodeInstruction> c) { return Swap(c, "Count", OpCodes.Ble, OpCodes.Ble_S); }

        [HarmonyPatch(typeof(GameNetworkManager), "ConnectionApproval"), HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> T12(IEnumerable<CodeInstruction> c) { return Swap(c, "Count", OpCodes.Blt, OpCodes.Blt_S); }

        private static int Known(int body) { return Mathf.Min(body, Vanilla - 1); }

        // The game only has tags for the bodies of four dead players.
        [HarmonyPatch(typeof(DeadBodyInfo), "Start"), HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> T13(IEnumerable<CodeInstruction> c)
        {
            bool tag = false;
            foreach (CodeInstruction i in c)
            {
                if (i.opcode == OpCodes.Ldstr) tag = (string)i.operand == "PlayerRagdoll{0}";
                if (tag && i.opcode == OpCodes.Box) { tag = false; yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(BigLobby), "Known")); }
                yield return i;
            }
        }

        /// <summary>
        /// When several people join in the same moment, the game can miss somebody who got in shortly before: he
        /// would stay invisible and nameless. Clients compare with the host's list.
        /// </summary>
        internal static void Repair(IEnumerable<int> here)
        {
            StartOfRound s = StartOfRound.Instance;
            PlayerControllerB me = GameNetworkManager.Instance.localPlayerController;
            if (s.IsServer || me == null) return;
            bool missed = false;
            foreach (int id in here)
            {
                PlayerControllerB p = id < s.allPlayerScripts.Length ? s.allPlayerScripts[id] : null;
                if (p == null || p == me || !s.ClientPlayerList.ContainsValue(id)) continue;
                ulong owner = s.ClientPlayerList.First(delegate(KeyValuePair<ulong, int> c) { return c.Value == id; }).Key;
                if (p.OwnerClientId != owner) AccessTools.PropertySetter(typeof(NetworkObject), "OwnerClientId").Invoke(p.NetworkObject, new object[] { owner });
                if (PlayerColours.Here(p)) continue;
                p.isPlayerControlled = true;
                p.actualClientId = owner;
                missed = true;
                Plugin.Log.LogInfo("Big lobby: " + p.playerUsername + " was missing.");
                if (GameNetworkManager.Instance.disableSteam) me.quickMenuManager.AddUserToPlayerList(0, p.playerUsername, id);
            }
            // Makes the host send the names of all players again.
            if (missed && !GameNetworkManager.Instance.disableSteam) me.SendNewPlayerValuesServerRpc(me.playerSteamId);
        }

        /// <summary>Size of the Steam lobby. Called by hand, the real code is in a generated class.</summary>
        internal static void PatchLobby(Harmony h)
        {
            MethodInfo start = AccessTools.Method(typeof(GameNetworkManager), "StartHost");
            Type made = typeof(GameNetworkManager).GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public).FirstOrDefault(delegate(Type t) { return t.Name.StartsWith("<StartHost>"); });
            MethodInfo next = made == null ? start : AccessTools.Method(made, "MoveNext");
            h.Patch(next, null, null, new HarmonyMethod(AccessTools.Method(typeof(BigLobby), "LobbySize")));
        }

        private static IEnumerable<CodeInstruction> LobbySize(IEnumerable<CodeInstruction> c)
        {
            List<CodeInstruction> all = c.ToList();
            for (int i = 0; i + 1 < all.Count; i++)
            {
                MethodInfo m = all[i + 1].operand as MethodInfo;
                if (all[i].opcode != OpCodes.Ldc_I4_4 || m == null || m.Name != "CreateLobbyAsync") continue;
                all[i].opcode = OpCodes.Call;
                all[i].operand = AccessTools.Method(typeof(BigLobby), "Limit");
            }
            return all;
        }

        [HarmonyPatch(typeof(ShipTeleporter), "Awake"), HarmonyPostfix]
        private static void Beams(ShipTeleporter __instance)
        {
            __instance.playersBeingTeleported = Longer(__instance.playersBeingTeleported, Bodies, delegate { return -1; });
        }

        // ---------------------------------------------------------------- pause menu: volume and kick

        [HarmonyPatch(typeof(QuickMenuManager), "AddUserToPlayerList"), HarmonyPrefix]
        private static bool MenuRow(QuickMenuManager __instance, int __2)
        {
            Rows(__instance);
            return __2 >= 0 && __2 < __instance.playerListSlots.Length;
        }

        [HarmonyPatch(typeof(QuickMenuManager), "RemoveUserFromPlayerList"), HarmonyPrefix]
        private static bool MenuRowGone(QuickMenuManager __instance, int __0) { return __0 >= 0 && __0 < __instance.playerListSlots.Length; }

        [HarmonyPatch(typeof(QuickMenuManager), "AddUserToPlayerList"), HarmonyPostfix]
        private static void MenuAdded(QuickMenuManager __instance) { Arrange(__instance); }

        [HarmonyPatch(typeof(QuickMenuManager), "RemoveUserFromPlayerList"), HarmonyPostfix]
        private static void MenuRemoved(QuickMenuManager __instance) { Arrange(__instance); }

        // The game stops at the fourth player.
        [HarmonyPatch(typeof(QuickMenuManager), "ConfirmKickUserFromServer"), HarmonyPrefix]
        private static bool Kick(QuickMenuManager __instance)
        {
            if (__instance.playerObjToKick < Vanilla || __instance.playerObjToKick >= Bodies) return true;
            StartOfRound.Instance.KickPlayer(__instance.playerObjToKick);
            __instance.ConfirmKickUserPanel.SetActive(false);
            return false;
        }

        private static T Same<T>(T part, Transform from, Transform to) where T : Component
        {
            if (part == null) return null;
            Transform t = Same(part.transform, from, to);
            return t == null ? null : t.GetComponent<T>();
        }

        private static Transform Same(Transform part, Transform from, Transform to)
        {
            Stack<int> path = new Stack<int>();
            for (Transform t = part; t != from; t = t.parent)
            {
                if (t == null) return null;
                path.Push(t.GetSiblingIndex());
            }
            while (path.Count > 0) to = to.GetChild(path.Pop());
            return to;
        }

        private static GameObject SameObject(GameObject part, Transform from, Transform to)
        {
            Transform t = part == null ? null : Same(part.transform, from, to);
            return t == null ? null : t.gameObject;
        }

        private static void Rows(QuickMenuManager q)
        {
            PlayerListSlot[] rows = q.playerListSlots;
            if (rows == null || rows.Length >= Bodies || rows.Length < Vanilla) return;
            PlayerListSlot like = rows[Vanilla - 1];
            Transform from = like.slotContainer.transform;
            q.playerListSlots = Longer(rows, Bodies, delegate(int i)
            {
                Transform to = UnityEngine.Object.Instantiate(like.slotContainer, from.parent).transform;
                to.name = "PlayerListSlot (" + i + ")";
                to.gameObject.SetActive(false);
                PlayerListSlot r = new PlayerListSlot
                {
                    slotContainer = to.gameObject,
                    volumeSliderContainer = SameObject(like.volumeSliderContainer, from, to),
                    KickUserButton = SameObject(like.KickUserButton, from, to),
                    usernameHeader = Same(like.usernameHeader, from, to),
                    volumeSlider = Same(like.volumeSlider, from, to)
                };
                // The copied buttons still mean the fourth player.
                Transform icon = to.Find("ProfileIcon");
                Click(r.KickUserButton, delegate { q.KickUserFromServer(i); });
                Click(icon == null ? null : icon.gameObject, delegate { q.OpenUserSteamProfile(i); });
                return r;
            });
        }

        private static void Click(GameObject g, UnityEngine.Events.UnityAction what)
        {
            Button b = g == null ? null : g.GetComponentInChildren<Button>(true);
            if (b == null) return;
            b.onClick = new Button.ButtonClickedEvent();
            b.onClick.AddListener(what);
        }

        /// <summary>
        /// Up to four players as in the game; more get smaller, and from nine on there are two columns.
        /// </summary>
        private static Vector2 Spot(int place, int count, out float scale, out int row)
        {
            scale = Mathf.Max(0.5f, (float)Vanilla / Mathf.Max(Vanilla, count));
            int per = Mathf.CeilToInt(Vanilla / scale);
            row = place % per;
            return new Vector2(place / per, 0f);
        }

        private static void Arrange(QuickMenuManager q)
        {
            if (q.playerListSlots == null || q.playerListSlots.Length <= Vanilla) return;
            List<PlayerListSlot> on = q.playerListSlots.Where(delegate(PlayerListSlot s) { return s != null && s.isConnected && s.slotContainer != null; }).ToList();
            for (int i = 0; i < on.Count; i++)
            {
                float k;
                int row;
                float column = Spot(i, on.Count, out k, out row).x;
                RectTransform r = on[i].slotContainer.GetComponent<RectTransform>();
                r.localScale = Vector3.one * k;
                if (on.Count <= Vanilla) k = 1f;
                // A row is 64 high, its contents reach from 103 left to 64 above its middle.
                r.anchoredPosition = new Vector2(-113f + 103f * k + column * 122f, 103f - 64f * k * (row + 1));
            }
        }

        // ---------------------------------------------------------------- performance report

        [HarmonyPatch(typeof(HUDManager), "FillEndGameStats"), HarmonyPrefix]
        private static void ReportRows(HUDManager __instance)
        {
            EndOfGameStatUIElements e = __instance.statsUIElements;
            int n = Bodies;
            if (e.playerNamesText.Length >= n || e.playerNamesText.Length < Vanilla) return;
            Transform from = e.playerNamesText[Vanilla - 1].transform.parent;
            Transform[] rows = new Transform[n];
            for (int i = Vanilla; i < n; i++)
            {
                rows[i] = UnityEngine.Object.Instantiate(from.gameObject, from.parent).transform;
                rows[i].SetSiblingIndex(from.GetSiblingIndex() + i - Vanilla + 1);
                rows[i].name = "PlayerSlot" + (i + 1);
            }
            TextMeshProUGUI name = e.playerNamesText[Vanilla - 1], notes = e.playerNotesText[Vanilla - 1];
            Image state = e.playerStates[Vanilla - 1];
            e.playerNamesText = Longer(e.playerNamesText, n, delegate(int i) { return Same(name, from, rows[i]); });
            e.playerNotesText = Longer(e.playerNotesText, n, delegate(int i) { return Same(notes, from, rows[i]); });
            e.playerStates = Longer(e.playerStates, n, delegate(int i) { return Same(state, from, rows[i]); });
        }

        private static readonly Dictionary<RectTransform, Vector3> places = new Dictionary<RectTransform, Vector3>(); // x, y, width as made

        // The report has four drawn boxes: up to four players as in the game, then two, then four in each.
        [HarmonyPatch(typeof(HUDManager), "FillEndGameStats"), HarmonyPostfix]
        private static void ReportLayout(HUDManager __instance)
        {
            EndOfGameStatUIElements e = __instance.statsUIElements;
            if (e.playerNamesText.Length <= Vanilla) return;
            List<int> on = Enumerable.Range(0, e.playerNamesText.Length).Where(delegate(int i) { return e.playerStates[i].enabled; }).ToList();
            int per = on.Count <= Vanilla ? 1 : on.Count <= 8 ? 2 : 4;
            float k = per == 1 ? 1f : per == 2 ? 0.62f : 0.42f;
            for (int i = 0; i < e.playerNamesText.Length; i++)
            {
                RectTransform row = e.playerNamesText[i].transform.parent.GetComponent<RectTransform>();
                int place = on.IndexOf(i);
                row.gameObject.SetActive(place >= 0 || per == 1 && i < Vanilla);
                if (place < 0 && !(per == 1 && i < Vanilla)) continue;
                // Rows of the game keep their own place as long as they are enough.
                int box = place < 0 ? i : place / per;
                float inside = per == 1 ? 0f : (per - 1) * 0.5f - place % per;
                float y = 92f - 53.3f * box + inside * 47f / per - row.anchoredPosition.y;
                Put(e.playerNamesText[i].rectTransform, k, y, per, false);
                Put(e.playerStates[i].rectTransform, k, y, per, true);
                Put(e.playerNotesText[i].rectTransform, k, y, per, false);
                if (per == 4) e.playerNotesText[i].text = e.playerNotesText[i].text.Replace("Notes: \n", "").Split(new[] { '\n' })[0];
            }
        }

        private static void Put(RectTransform r, float scale, float y, int per, bool middle)
        {
            Vector3 own;
            if (!places.TryGetValue(r, out own)) places[r] = own = new Vector3(r.anchoredPosition.x, r.anchoredPosition.y, r.sizeDelta.x);
            r.localScale = Vector3.one * scale;
            // Texts keep their left edge and use the whole width of the box.
            if (!middle) r.sizeDelta = new Vector2(own.z / scale, r.sizeDelta.y);
            r.anchoredPosition = new Vector2(own.x, per == 1 ? own.y : y);
        }
    }
}
