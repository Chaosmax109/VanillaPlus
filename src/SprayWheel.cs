using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace VanillaPlus
{
    /// <summary>All spray colours in a ring while a key is held. The player can keep walking, only looking around stops.</summary>
    internal static class SprayWheel
    {
        private const float Inner = 135f, Outer = 250f, Dead = 30f, Reach = 110f;
        private static GameObject root;
        private static RectTransform pointer;
        private static TextMeshProUGUI title, size;
        private static readonly List<RingPiece> pieces = new List<RingPiece>(), edges = new List<RingPiece>();
        private static SprayPaintItem can;
        private static Vector2 aim;
        private static int chosen = -1; // place on the ring

        internal static bool Open { get { return can != null; } }

        internal static void Build(Transform canvas, TextMeshProUGUI style)
        {
            can = null;
            pieces.Clear();
            edges.Clear();
            root = new GameObject("VPS_SprayWheel", typeof(RectTransform));
            root.transform.SetParent(canvas, false);
            Piece(0f, 360f, 0f, Outer + 14f, new Color(0f, 0f, 0f, 0.62f));
            int n = BetterSpray.Ring.Length;
            float each = 360f / n;
            for (int i = 0; i < n; i++)
            {
                float middle = i * each;
                edges.Add(Piece(middle - each / 2f + 0.6f, middle + each / 2f - 0.6f, Inner - 2f, Outer + 2f, Color.white));
                pieces.Add(Piece(middle - each / 2f + 1.2f, middle + each / 2f - 1.2f, Inner, Outer, BetterSpray.Paint[BetterSpray.Ring[i]]));
            }
            RingPiece dot = Piece(0f, 360f, 0f, 7f, Color.white);
            pointer = dot.rectTransform;
            title = Label(style, 34f, 14f);
            size = Label(style, 22f, -26f);
            size.color = new Color(0.8f, 0.8f, 0.8f);
            root.SetActive(false);
        }

        private static RingPiece Piece(float from, float to, float inner, float outer, Color c)
        {
            GameObject g = new GameObject("Piece", typeof(RectTransform));
            g.transform.SetParent(root.transform, false);
            RingPiece p = g.AddComponent<RingPiece>();
            p.raycastTarget = false;
            p.From = from;
            p.To = to;
            p.Inner = inner;
            p.Outer = outer;
            p.color = c;
            return p;
        }

        private static TextMeshProUGUI Label(TextMeshProUGUI style, float height, float y)
        {
            TextMeshProUGUI t = Hud.NewText("Wheel", root.transform, style, height);
            t.alignment = TextAlignmentOptions.Center;
            t.rectTransform.sizeDelta = new Vector2(Inner * 2f - 20f, height * 1.4f);
            t.rectTransform.anchoredPosition = new Vector2(0f, y);
            return t;
        }

        internal static void Tick(PlayerControllerB p, bool keys)
        {
            if (root == null) return;
            if (can == null)
            {
                if (root.activeSelf) Close(p); // the can vanished
                if (!keys || p.inVehicleAnimation || !SlotHotkeys.Pressed(Cfg.SprayWheel.Value)) return;
                SprayPaintItem s = BetterSpray.Held(p);
                if (s == null || s.isSpraying || s.sprayCanMats.Length != BetterSpray.Ring.Length) return;
                can = s;
                aim = Vector2.zero;
                chosen = System.Array.IndexOf(BetterSpray.Ring, s.sprayCanMatsIndex);
                p.disableLookInput = true;
                root.SetActive(true);
                Draw();
                return;
            }

            if (!keys || BetterSpray.Held(p) != can) { Close(p); return; } // a menu, dropped, dead
            Mouse m = Mouse.current;
            if (m != null)
            {
                aim = Vector2.ClampMagnitude(aim + m.delta.ReadValue() * 0.5f, Reach);
                float wheel = m.scroll.ReadValue().y;
                if (wheel != 0f) BetterSpray.Resize(can, Mathf.Sign(wheel) * 0.2f);
            }
            if (aim.magnitude > Dead)
            {
                float each = 360f / BetterSpray.Ring.Length;
                chosen = Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(aim.x, aim.y) * Mathf.Rad2Deg, 360f) / each) % BetterSpray.Ring.Length;
            }
            Draw();
            if (SlotHotkeys.Down(Cfg.SprayWheel.Value) && (m == null || !m.leftButton.wasPressedThisFrame)) return;
            if (chosen >= 0 && BetterSpray.Ring[chosen] != can.sprayCanMatsIndex) BetterSpray.Choose(can, BetterSpray.Ring[chosen]);
            Close(p);
        }

        private static void Close(PlayerControllerB p)
        {
            can = null;
            root.SetActive(false);
            p.disableLookInput = false;
        }

        private static void Draw()
        {
            for (int i = 0; i < pieces.Count; i++)
            {
                bool on = i == chosen;
                pieces[i].Set(Inner, on ? Outer + 26f : Outer);
                edges[i].Set(Inner - (on ? 4f : 2f), on ? Outer + 30f : Outer + 2f);
                edges[i].color = on ? Color.white : new Color(0.45f, 0.45f, 0.45f, 0.9f);
            }
            pointer.anchoredPosition = aim;
            int colour = chosen >= 0 ? BetterSpray.Ring[chosen] : can.sprayCanMatsIndex;
            title.text = BetterSpray.Colours[colour].ToUpperInvariant();
            title.color = BetterSpray.Readable(BetterSpray.Paint[colour]);
            size.text = "Size " + Mathf.RoundToInt(BetterSpray.Size(can) * 100f) + "%";
        }

        // The mouse belongs to the wheel while it is open.
        [HarmonyPatch(typeof(PlayerControllerB), "ActivateItem_performed"), HarmonyPrefix]
        private static bool Click(PlayerControllerB __instance) { return !Mine(__instance); }

        [HarmonyPatch(typeof(PlayerControllerB), "ScrollMouse_performed"), HarmonyPrefix]
        private static bool Scroll(PlayerControllerB __instance) { return !Mine(__instance); }

        private static bool Mine(PlayerControllerB p)
        {
            return Open && GameNetworkManager.Instance != null && p == GameNetworkManager.Instance.localPlayerController;
        }
    }

    /// <summary>Part of a ring with soft edges. Angles in degrees, 0 = up, clockwise.</summary>
    internal class RingPiece : MaskableGraphic
    {
        internal float From, To, Inner, Outer;

        internal void Set(float inner, float outer)
        {
            if (inner == Inner && outer == Outer) return;
            Inner = inner;
            Outer = outer;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            int steps = Mathf.Max(2, Mathf.CeilToInt((To - From) / 3f));
            Color32 full = color, none = new Color(color.r, color.g, color.b, 0f);
            float[] radius = { Mathf.Max(0f, Inner - 1.2f), Inner, Outer, Outer + 1.2f };
            for (int i = 0; i <= steps; i++)
            {
                float a = Mathf.Lerp(From, To, i / (float)steps) * Mathf.Deg2Rad;
                Vector3 d = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f);
                for (int k = 0; k < 4; k++) vh.AddVert(d * radius[k], k == 0 && Inner > 0f || k == 3 ? none : full, Vector2.zero);
                if (i == 0) continue;
                int now = i * 4, last = now - 4;
                for (int k = 0; k < 3; k++)
                {
                    vh.AddTriangle(last + k, last + k + 1, now + k + 1);
                    vh.AddTriangle(last + k, now + k + 1, now + k);
                }
            }
        }
    }
}
