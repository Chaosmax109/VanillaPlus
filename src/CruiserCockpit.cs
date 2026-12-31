using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.UI;

namespace VanillaPlus
{
    /// <summary>A round speedometer in the Cruiser's dashboard console.</summary>
    internal class CruiserDial : MonoBehaviour
    {
        private const float Max = 160f, Size = 200f;
        private static Sprite disc;
        private RectTransform needle;
        private TextMeshProUGUI speed, info;
        private VehicleController car;

        internal static void Add(VehicleController v, Transform console)
        {
            HUDManager hud = HUDManager.Instance;
            if (hud == null || hud.weightCounter == null) return;
            GameObject g = new GameObject("VPS_Speedometer", typeof(RectTransform));
            g.transform.SetParent(console, false);
            g.transform.localPosition = new Vector3(CruiserConsole.DialX, 0f, -0.002f);
            g.transform.localScale = Vector3.one * CruiserConsole.DialR * 2f / Size;
            g.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            ((RectTransform)g.transform).sizeDelta = Vector2.one * Size;
            g.AddComponent<CruiserDial>().Build(v, hud.weightCounter);
        }

        private static Sprite Disc()
        {
            if (disc != null) return disc;
            const int n = 256;
            Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, true);
            Color[] c = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    c[y * n + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(n / 2f - 1f - new Vector2(x + 0.5f - n / 2f, y + 0.5f - n / 2f).magnitude));
            t.SetPixels(c);
            t.Apply(true);
            t.hideFlags = HideFlags.HideAndDontSave;
            disc = Sprite.Create(t, new Rect(0f, 0f, n, n), new Vector2(0.5f, 0.5f));
            disc.hideFlags = HideFlags.HideAndDontSave;
            return disc;
        }

        private Image Shape(string name, Vector2 size, Color color, bool round)
        {
            GameObject g = new GameObject(name, typeof(RectTransform));
            g.transform.SetParent(transform, false);
            Image i = g.AddComponent<Image>();
            if (round) i.sprite = Disc();
            i.color = color;
            i.raycastTarget = false;
            i.rectTransform.sizeDelta = size;
            return i;
        }

        private TextMeshProUGUI Label(string text, TextMeshProUGUI style, float size, Vector2 at, Color color)
        {
            TextMeshProUGUI t = Hud.NewText("Dial", transform, style, size);
            t.alignment = TextAlignmentOptions.Center;
            t.rectTransform.sizeDelta = new Vector2(120f, 30f);
            t.rectTransform.anchoredPosition = at;
            t.color = color;
            t.text = text;
            return t;
        }

        /// <summary>Where a speed is on the scale; 0 = up, counter-clockwise.</summary>
        private static float Angle(float kmh) { return 130f - 260f * Mathf.Clamp01(kmh / Max); }

        private static Vector2 On(float angle, float radius)
        {
            float a = (angle + 90f) * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
        }

        private void Build(VehicleController v, TextMeshProUGUI style)
        {
            car = v;
            Color white = new Color(0.9f, 0.88f, 0.8f), orange = new Color(1f, 0.45f, 0.1f);
            Shape("Face", Vector2.one * Size, new Color(0.03f, 0.03f, 0.035f), true);
            for (int k = 0; k <= Max; k += 10)
            {
                bool big = k % 40 == 0;
                float a = Angle(k);
                Image tick = Shape("Tick", new Vector2(big ? 6f : 4f, big ? 16f : 9f), k >= 120 ? orange : white, false);
                tick.rectTransform.anchoredPosition = On(a, big ? 85f : 88f);
                tick.rectTransform.localEulerAngles = new Vector3(0f, 0f, a);
                if (big && k > 0 && k < Max) Label(k.ToString(), style, 30f, On(a, 57f), k >= 120 ? orange : white);
            }
            speed = Label("0", style, 54f, new Vector2(0f, -38f), white);
            info = Label("", style, 27f, new Vector2(0f, -73f), white);
            Image n = Shape("Needle", new Vector2(6f, 80f), orange, false);
            needle = n.rectTransform;
            needle.pivot = new Vector2(0.5f, 0.12f);
            needle.anchoredPosition = Vector2.zero;
            Shape("Hub", Vector2.one * 18f, new Color(0.25f, 0.25f, 0.25f), true);
        }

        private static void Put(TextMeshProUGUI t, string s) { if (t.text != s) t.text = s; }

        private void Update()
        {
            if (car == null || needle == null) return;
            float kmh = BetterCruiser.SpeedOf(car) * 3.6f;
            needle.localEulerAngles = new Vector3(0f, 0f, Angle(kmh));
            Put(speed, Mathf.RoundToInt(kmh).ToString());
            float c = CruiserDrive.Cruise(car);
            Put(info, car.gear.ToString().Substring(0, 1) + (c > 0f ? " <color=#4DFF73>SET " + Mathf.RoundToInt(c * 3.6f) + "</color>" : ""));
        }
    }

    /// <summary>The screen in the console: the Cruiser from behind and above, on while the local player sits in it.</summary>
    internal class CruiserScreen : MonoBehaviour
    {
        private const int W = 480, H = 300;
        private static Camera cam;
        private static RenderTexture texture;
        private static float nextFrame, yaw;
        private VehicleController car;
        private GameObject picture;
        private TextMeshProUGUI caption;

        internal static void Add(VehicleController v, Transform console)
        {
            HUDManager hud = HUDManager.Instance;
            if (hud == null || hud.weightCounter == null) return;
            Rect at = CruiserConsole.Screen;
            GameObject g = new GameObject("VPS_Screen", typeof(RectTransform));
            g.transform.SetParent(console, false);
            g.transform.localPosition = new Vector3(at.center.x, at.center.y, -0.002f);
            g.transform.localScale = Vector3.one * at.width / W;
            g.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            ((RectTransform)g.transform).sizeDelta = new Vector2(W, H);
            g.AddComponent<CruiserScreen>().Build(v, hud.weightCounter);
        }

        private static RectTransform Fill(GameObject g, Transform parent, Vector2 size)
        {
            g.transform.SetParent(parent, false);
            RectTransform r = (RectTransform)g.transform;
            r.sizeDelta = size;
            return r;
        }

        private void Build(VehicleController v, TextMeshProUGUI style)
        {
            car = v;
            Image glass = new GameObject("Glass", typeof(RectTransform)).AddComponent<Image>();
            glass.color = new Color(0.012f, 0.014f, 0.016f);
            glass.raycastTarget = false;
            Fill(glass.gameObject, transform, new Vector2(W, H));
            if (texture == null) texture = new RenderTexture(W, H, 24) { hideFlags = HideFlags.HideAndDontSave };
            RawImage i = new GameObject("Picture", typeof(RectTransform)).AddComponent<RawImage>();
            i.texture = texture;
            i.color = new Color(0.7f, 0.7f, 0.7f);
            i.raycastTarget = false;
            picture = i.gameObject;
            Fill(picture, transform, new Vector2(W, H));
            Image bar = new GameObject("Bar", typeof(RectTransform)).AddComponent<Image>();
            bar.color = new Color(0f, 0f, 0f, 0.8f);
            bar.raycastTarget = false;
            Fill(bar.gameObject, picture.transform, new Vector2(W, 44f)).anchoredPosition = new Vector2(0f, 22f - H / 2f);
            caption = Hud.NewText("Info", bar.transform, style, 34f);
            caption.alignment = TextAlignmentOptions.Center;
            caption.rectTransform.sizeDelta = new Vector2(W, 44f);
            caption.rectTransform.anchoredPosition = Vector2.zero;
            picture.SetActive(false);
        }

        private void OnDisable() { Off(); }

        private void Off()
        {
            if (picture == null || !picture.activeSelf) return;
            picture.SetActive(false);
            if (cam != null) cam.enabled = false;
        }

        private void LateUpdate()
        {
            PlayerControllerB p = GameNetworkManager.Instance == null ? null : GameNetworkManager.Instance.localPlayerController;
            if (picture == null || !Cfg.CruiserMap.Value || p == null || p.isPlayerDead || BetterCruiser.Current(p) != car) { Off(); return; }
            if (!picture.activeSelf)
            {
                picture.SetActive(true);
                yaw = car.transform.eulerAngles.y;
            }
            if (cam == null) MakeCamera(p.gameplayCamera);
            Follow(car);
            // A second full camera costs FPS, so it draws less often than the game.
            cam.enabled = Time.unscaledTime >= nextFrame;
            if (cam.enabled) nextFrame = Time.unscaledTime + 1f / Mathf.Max(5f, Cfg.CruiserMapFps.Value);
            string s = "HP " + Mathf.Max(0, car.carHP) + "/" + car.baseCarHP + "   TURBO " + car.turboBoosts;
            if (caption.text != s) caption.text = s;
        }

        private static void MakeCamera(Camera like)
        {
            GameObject g = new GameObject("VPS_CruiserCamera");
            cam = g.AddComponent<Camera>();
            cam.CopyFrom(like); // same layers and look as the player's own view
            HDAdditionalCameraData from = like.GetComponent<HDAdditionalCameraData>(), to = g.AddComponent<HDAdditionalCameraData>();
            if (from != null) from.CopyTo(to);
            // The player's own view already corrects the colours of the screen; twice would wash them out.
            FieldInfo field = AccessTools.Field(typeof(HDAdditionalCameraData), "m_RenderingPathCustomFrameSettings"); // its property returns a ref, unknown to C# 5
            if (field != null)
            {
                to.customRenderingSettings = true;
                to.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.Postprocess] = true;
                FrameSettings f = (FrameSettings)field.GetValue(to);
                f.SetEnabled(FrameSettingsField.Postprocess, false);
                field.SetValue(to, f);
            }
            cam.targetTexture = texture;
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.3f;
            cam.enabled = false;
        }

        private static void Follow(VehicleController v)
        {
            yaw = Mathf.LerpAngle(yaw, v.transform.eulerAngles.y, 5f * Time.deltaTime);
            Vector3 middle = v.transform.position + Vector3.up * 1.5f;
            Vector3 away = Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, 6.5f, -9.5f);
            RaycastHit hit;
            // Stay in front of hills and walls (layers Room and Colliders).
            float far = Physics.SphereCast(middle + away * 0.35f, 0.3f, away, out hit, away.magnitude * 0.65f, 1 << 8 | 1 << 11, QueryTriggerInteraction.Ignore)
                ? 0.35f + hit.distance / away.magnitude : 1f;
            cam.transform.position = middle + away * far;
            cam.transform.rotation = Quaternion.LookRotation(middle + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 1.5f - cam.transform.position);
        }
    }
}
