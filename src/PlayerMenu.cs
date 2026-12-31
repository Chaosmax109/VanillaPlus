using System;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace VanillaPlus
{
    /// <summary>The player list: who is here in which colour, and the 16 colours to choose from.</summary>
    internal static partial class ConfigMenu
    {
        private static GameObject players;
        private static RectTransform playerRows, playerColours;
        private static TextMeshProUGUI playerCount, playerHint;
        private static Button noColour;
        private static string playersShown;

        internal static bool PlayersOpen { get { return players != null && players.activeSelf; } }

        internal static void OpenPlayers(PlayerControllerB p)
        {
            try
            {
                font = p.cursorTip.font;
                if (players == null) BuildPlayers();
                p.inSpecialMenu = true; // stops looking around, using items and interacting; Esc closes it
                p.cursorIcon.enabled = false;
                p.cursorTip.text = "";
                Cursor.lockState = CursorLockMode.None;
                Cursor.SetCursor(HUDManager.Instance.defaultCursorTex, Vector2.zero, CursorMode.Auto);
                Cursor.visible = true;
                players.SetActive(true);
                playersShown = null;
                ShowPlayers();
                Sound(false);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Player list: " + e);
                ClosePlayers();
            }
        }

        internal static void ClosePlayers()
        {
            if (players != null) players.SetActive(false);
            PlayerControllerB p = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            if (p != null && p.inSpecialMenu) p.SetInSpecialMenu(false, default(SpecialHUDMenu));
        }

        private static void BuildPlayers()
        {
            players = new GameObject("VanillaPlusPlayers");
            Canvas c = players.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 400;
            CanvasScaler s = players.AddComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            s.referenceResolution = new Vector2(1920f, 1080f);
            s.matchWidthOrHeight = 1f;
            players.AddComponent<GraphicRaycaster>();
            players.AddComponent<PlayersRunner>();

            RectTransform w = Round(players.transform, "Window", new Color(Dark.r, Dark.g, Dark.b, 1f));
            Place(w, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-460f, -390f), new Vector2(460f, 390f));
            Place(Text(w, "Players", 32f, Orange).rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(24f, -60f), new Vector2(-600f, -14f));
            playerCount = Text(w, "", 20f, Grey);
            Place(playerCount.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(200f, -60f), new Vector2(-210f, -14f));
            Place(Btn(w, "Close", ClosePlayers).GetComponent<RectTransform>(), Vector2.one, Vector2.one, new Vector2(-190f, -62f), new Vector2(-20f, -14f));

            playerRows = Grid(w, 2, new Vector2(436f, 50f));
            Place(playerRows, new Vector2(0f, 1f), Vector2.one, new Vector2(20f, -546f), new Vector2(-20f, -80f));
            Place(Text(w, "YOUR COLOUR", 18f, Grey).rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(24f, 196f), new Vector2(-600f, 226f));
            noColour = Btn(w, "No colour", delegate { PlayerColours.Choose(-1); });
            Place(noColour.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero, new Vector2(180f, 194f), new Vector2(330f, 228f));
            noColour.GetComponentInChildren<TextMeshProUGUI>().fontSize = 17f;
            playerHint = Text(w, "", 18f, Orange);
            playerHint.alignment = TextAlignmentOptions.MidlineRight;
            Place(playerHint.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(345f, 196f), new Vector2(-24f, 226f));
            playerColours = Grid(w, 8, new Vector2(103f, 80f));
            Place(playerColours, Vector2.zero, new Vector2(1f, 0f), new Vector2(20f, 20f), new Vector2(-20f, 190f));
        }

        private static RectTransform Grid(Transform parent, int columns, Vector2 cell)
        {
            GameObject g = new GameObject("Grid", typeof(RectTransform));
            g.transform.SetParent(parent, false);
            GridLayoutGroup l = g.AddComponent<GridLayoutGroup>();
            l.cellSize = cell;
            l.spacing = new Vector2(8f, 8f);
            l.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            l.constraintCount = columns;
            return g.GetComponent<RectTransform>();
        }

        private static void ShowPlayers()
        {
            List<PlayerControllerB> crew = StartOfRound.Instance.allPlayerScripts.Where(PlayerColours.Here).ToList();
            string now = PlayerColours.Version + string.Join("|", crew.Select(delegate(PlayerControllerB p) { return p.playerClientId + p.playerUsername; }).ToArray());
            if (now == playersShown) return;
            playersShown = now;
            PlayerControllerB me = GameNetworkManager.Instance.localPlayerController;
            playerCount.text = crew.Count + " of " + BigLobby.Bodies;
            playerHint.text = "";

            Clear(playerRows);
            foreach (PlayerControllerB p in crew)
            {
                RectTransform row = Round(playerRows, "Player", p == me ? new Color(0.62f, 0.28f, 0.06f) : RowColour);
                int c = PlayerColours.Of(p);
                RectTransform dot = Round(row, "Colour", c < 0 ? Field : BetterSpray.Paint[c]);
                Place(dot, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(10f, -15f), new Vector2(40f, 15f));
                TextMeshProUGUI t = Text(row, p.playerUsername, 22f, Color.white);
                t.enableWordWrapping = false;
                t.overflowMode = TextOverflowModes.Ellipsis;
                Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(52f, 0f), new Vector2(-104f, 0f));
                string note = p == me ? "you" : p.playerClientId == 0 ? "host" : "";
                if (p == me && p.playerClientId == 0) note = "you, host";
                TextMeshProUGUI r = Text(row, note, 17f, p == me ? Color.white : Grey);
                r.alignment = TextAlignmentOptions.MidlineRight;
                Place(r.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 0f), new Vector2(-14f, 0f));
            }

            bool none = PlayerColours.Of(me) < 0;
            noColour.GetComponent<Image>().color = none ? Color.white : Field;
            noColour.GetComponentInChildren<TextMeshProUGUI>().color = none ? Color.black : Color.white;

            Clear(playerColours);
            foreach (int one in BetterSpray.Ring)
            {
                int colour = one;
                PlayerControllerB owner = PlayerColours.Owner(colour);
                Button b = Btn(playerColours, owner == null ? BetterSpray.Colours[colour] : owner == me ? "you" : owner.playerUsername, delegate
                {
                    PlayerControllerB o = PlayerColours.Owner(colour);
                    if (o == me) PlayerColours.Choose(-1); // a second click takes it off
                    else if (o != null) playerHint.text = BetterSpray.Colours[colour] + " is already taken by " + o.playerUsername + ".";
                    else PlayerColours.Choose(colour);
                });
                b.GetComponent<Image>().color = owner == me ? Color.white : Field;
                RectTransform fill = Round(b.transform, "Colour", owner != null && owner != me ? BetterSpray.Paint[colour] * new Color(1f, 1f, 1f, 0.35f) : BetterSpray.Paint[colour]);
                fill.GetComponent<Image>().raycastTarget = false;
                Place(fill, Vector2.zero, Vector2.one, new Vector2(5f, 28f), new Vector2(-5f, -5f));
                TextMeshProUGUI t = b.GetComponentInChildren<TextMeshProUGUI>();
                t.fontSize = 15f;
                t.color = owner == me ? Color.black : owner != null ? Grey : Color.white;
                t.overflowMode = TextOverflowModes.Ellipsis;
                Place(t.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(4f, 3f), new Vector2(-4f, 27f));
            }
        }

        private class PlayersRunner : MonoBehaviour
        {
            private int opened;

            private void OnEnable() { opened = Time.frameCount; }

            private void Update()
            {
                PlayerControllerB p = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
                // Esc and dying already ended the menu state.
                if (p == null || !p.inSpecialMenu || p.isPlayerDead) { players.SetActive(false); return; }
                bool key = Time.frameCount > opened + 1 && (p.playerActions.Movement.Interact.WasPressedThisFrame() || SlotHotkeys.Pressed(Cfg.PlayerListKey.Value));
                if (key) { Sound(true); ClosePlayers(); return; }
                ShowPlayers();
            }
        }
    }
}
