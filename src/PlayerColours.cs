using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace VanillaPlus
{
    /// <summary>
    /// Every player can choose one of the 16 spray colours, nobody the same as somebody else, or none. The host decides;
    /// names, dots on the monitor, footprints and freshly picked up spray cans use them.
    /// </summary>
    internal static class PlayerColours
    {
        private static readonly Dictionary<int, int> colours = new Dictionary<int, int>(); // body -> colour, -1 = none; everybody here is listed
        private static readonly Dictionary<int, float> since = new Dictionary<int, float>();
        private static readonly HashSet<SprayPaintItem> mine = new HashSet<SprayPaintItem>();
        private static readonly Dictionary<Renderer, Color> dots = new Dictionary<Renderer, Color>();
        private static float next;
        private static bool asked, tell;

        internal static int Version; // changes with every new list, for the open window

        internal static void Reset()
        {
            colours.Clear();
            since.Clear();
            mine.Clear();
            dots.Clear();
            asked = tell = false;
            Version++;
        }

        internal static bool Here(PlayerControllerB p) { return p != null && (p.isPlayerControlled || p.isPlayerDead); }

        /// <summary>-1 = none.</summary>
        internal static int Of(PlayerControllerB p)
        {
            int c;
            return p != null && colours.TryGetValue((int)p.playerClientId, out c) ? c : -1;
        }

        internal static PlayerControllerB Owner(int colour)
        {
            PlayerControllerB[] all = StartOfRound.Instance.allPlayerScripts;
            foreach (KeyValuePair<int, int> c in colours) if (c.Value == colour && c.Key < all.Length && Here(all[c.Key])) return all[c.Key];
            return null;
        }

        // ---------------------------------------------------------------- choosing

        internal static void Choose(int colour)
        {
            Cfg.PlayerColour.Value = colour; // remembered for the next lobby
            Ask();
        }

        private static void Ask()
        {
            PlayerControllerB me = GameNetworkManager.Instance.localPlayerController;
            asked = true;
            if (Net.IsHost) Wish((int)me.playerClientId, Cfg.PlayerColour.Value);
            else Net.Share("P" + me.playerClientId + "|" + Cfg.PlayerColour.Value);
        }

        internal static void Asked(string[] m, ulong sender)
        {
            int id = int.Parse(m[0]);
            PlayerControllerB[] all = StartOfRound.Instance.allPlayerScripts;
            if (id >= 0 && id < all.Length && all[id].OwnerClientId == sender) Wish(id, int.Parse(m[1]));
        }

        private static void Wish(int id, int colour)
        {
            if (colour >= BetterSpray.Colours.Length) return;
            // A colour somebody else has: keep what they had.
            if (colour < 0) colours[id] = -1;
            else if (Owner(colour) == null) colours[id] = colour;
            else if (!colours.ContainsKey(id)) colours[id] = -1;
            tell = true;
            next = 0f;
        }

        internal static void TellAgain() { tell = true; }

        internal static void Receive(string[] m)
        {
            colours.Clear();
            for (int i = 0; i + 1 < m.Length; i += 2) colours[int.Parse(m[i])] = int.Parse(m[i + 1]);
            Version++;
            OwnColourChanged();
            if (Plugin.Big) BigLobby.Repair(colours.Keys);
        }

        // ---------------------------------------------------------------- every second

        [HarmonyPatch(typeof(HUDManager), "Update"), HarmonyPostfix]
        private static void Tick()
        {
            if (!Net.Active || StartOfRound.Instance == null || GameNetworkManager.Instance == null || GameNetworkManager.Instance.localPlayerController == null) return;
            if (Time.time < next && next - Time.time < 2f) return;
            next = Time.time + 1f;
            if (!asked) Ask();
            if (Net.IsHost) HandOut();
            Paint();
        }

        private static void HandOut()
        {
            PlayerControllerB[] all = StartOfRound.Instance.allPlayerScripts;
            foreach (int id in colours.Keys.ToList())
                if (id >= all.Length || !Here(all[id])) { colours.Remove(id); since.Remove(id); tell = true; }
            for (int i = 0; i < all.Length; i++)
            {
                if (!Here(all[i]) || colours.ContainsKey(i)) continue;
                // Time to say which one they would like.
                float start;
                if (!since.TryGetValue(i, out start)) since[i] = start = Time.time;
                if (Time.time - start < 4f) continue;
                colours[i] = -1;
                tell = true;
            }
            if (!tell) return;
            tell = false;
            Version++;
            Net.Share("K" + string.Join("|", colours.Select(delegate(KeyValuePair<int, int> c) { return c.Key + "|" + c.Value; }).ToArray()));
            OwnColourChanged();
        }

        // ---------------------------------------------------------------- showing

        internal static Color Colour(PlayerControllerB p)
        {
            int c = Of(p);
            return c < 0 ? Color.white : BetterSpray.Readable(BetterSpray.Paint[c]);
        }

        private static void Paint()
        {
            foreach (PlayerControllerB p in StartOfRound.Instance.allPlayerScripts)
            {
                if (p == null) continue;
                bool on = Cfg.ColourNames.Value && Of(p) >= 0;
                if (p.usernameBillboardText != null) p.usernameBillboardText.color = on ? Colour(p) : Color.white;
                if (p.mapRadarDotAnimator == null) continue;
                foreach (MeshRenderer r in p.mapRadarDotAnimator.GetComponentsInChildren<MeshRenderer>(true))
                {
                    string name = r.sharedMaterial == null ? null : r.sharedMaterial.HasProperty("_UnlitColor") ? "_UnlitColor" : r.sharedMaterial.HasProperty("_BaseColor") ? "_BaseColor" : null;
                    if (name == null) continue;
                    Color own;
                    if (!dots.TryGetValue(r, out own)) dots[r] = own = r.sharedMaterial.GetColor(name);
                    Color want = on ? Colour(p) : own;
                    if (r.sharedMaterial.GetColor(name) != want) r.material.SetColor(name, want);
                }
            }
        }

        // ---------------------------------------------------------------- spray cans

        /// <summary>Once after picking a can up; a colour chosen later stays when it is put away and taken out again.</summary>
        internal static void OwnCan(SprayPaintItem s)
        {
            int c = Of(GameNetworkManager.Instance.localPlayerController);
            if (!Cfg.ColourSpray.Value || c < 0 || mine.Contains(s)) return;
            mine.Add(s);
            BetterSpray.Choose(s, c);
        }

        private static void OwnColourChanged()
        {
            PlayerControllerB me = GameNetworkManager.Instance == null ? null : GameNetworkManager.Instance.localPlayerController;
            SprayPaintItem s = me == null ? null : BetterSpray.Held(me);
            if (s == null) return;
            int c = Of(me);
            if (c == lastOwn) return;
            lastOwn = c;
            mine.Remove(s);
            OwnCan(s);
        }

        private static int lastOwn = -1;

        [HarmonyPatch(typeof(SprayPaintItem), "DiscardItem"), HarmonyPostfix]
        private static void Dropped(SprayPaintItem __instance) { mine.Remove(__instance); }

        // The mouse wheel scrolls the list, not the hotbar behind it.
        [HarmonyPatch(typeof(PlayerControllerB), "ScrollMouse_performed"), HarmonyPrefix]
        private static bool Scroll() { return !ConfigMenu.PlayersOpen; }
    }
}
