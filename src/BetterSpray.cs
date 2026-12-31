using System.Collections.Generic;
using System.Globalization;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace VanillaPlus
{
    internal static class BetterSpray
    {
        // Same order as SprayPaintItem.sprayCanMats.
        // The first four are the game's own.
        internal static readonly string[] Colours =
        {
            "Green", "Purple", "Red", "Yellow", "Orange", "Pink", "Blue", "Light blue", "Turquoise", "Lime",
            "Dark red", "Dark green", "Brown", "White", "Grey", "Black"
        };
        internal static readonly Color[] Paint =
        {
            Hex(0x3EFF39), Hex(0xA155FF), Hex(0xFF3B39), Hex(0xFFEF55), Hex(0xFF7A14), Hex(0xFF5FC0), Hex(0x2450FF), Hex(0x62C8FF), Hex(0x18DDBB), Hex(0xB4FF2E),
            Hex(0x7E0F12), Hex(0x0F5A26), Hex(0x6E4120), Hex(0xFFFFFF), Hex(0x828282), Hex(0x060606)
        };
        /// <summary>Order on the wheel and of the next/previous keys.</summary>
        internal static readonly int[] Ring = { 2, 4, 3, 9, 0, 11, 8, 7, 6, 1, 5, 10, 12, 15, 14, 13 };
        private const int Vanilla = 4;
        private static Material[] decals, particles;

        private static Color Hex(int rgb) { return new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255); }

        /// <summary>The game's colours are one white texture with a tint, so more of them are copies with another tint.</summary>
        private static void Extend(SprayPaintItem s)
        {
            if (s.isWeedKillerSprayBottle || s.sprayCanMats == null || s.sprayCanMats.Length != Vanilla || s.particleMats == null || s.particleMats.Length != Vanilla) return;
            if (decals == null || decals[0] == null || decals[Vanilla] == null)
            {
                decals = Tinted(s.sprayCanMats, 1f);
                particles = Tinted(s.particleMats, 0.9f);
            }
            s.sprayCanMats = decals;
            s.particleMats = particles;
        }

        private static Material[] Tinted(Material[] own, float strength)
        {
            Material[] all = new Material[Colours.Length];
            for (int i = 0; i < all.Length; i++)
            {
                if (i < Vanilla) { all[i] = own[i]; continue; }
                Material m = new Material(own[0]) { name = "VPS_Spray" + Colours[i], hideFlags = HideFlags.HideAndDontSave };
                Color c = Paint[i] * strength;
                c.a = 1f;
                m.SetColor("_BaseColor", c);
                if (m.HasProperty("_Color")) m.SetColor("_Color", c);
                all[i] = m;
            }
            return all;
        }

        /// <summary>The can in the player's hand, null if there is none to change.</summary>
        internal static SprayPaintItem Held(PlayerControllerB p)
        {
            SprayPaintItem s = Plugin.Spray && Net.Active ? p.currentlyHeldObjectServer as SprayPaintItem : null;
            return s == null || s.isWeedKillerSprayBottle ? null : s;
        }

        internal static void Choose(SprayPaintItem s, int i)
        {
            if (s.isSpraying || i < 0 || i >= s.sprayCanMats.Length) return;
            SetColour(s, i);
            ShareState(s);
        }

        internal static void Resize(SprayPaintItem s, float by)
        {
            sizes[s] = Mathf.Clamp(Size(s) + by, MinSize, MaxSize);
            ShareState(s);
        }

        private const float MinSize = 0.4f, MaxSize = 3f;
        private static readonly Dictionary<SprayPaintItem, float> sizes = new Dictionary<SprayPaintItem, float>();
        private static float nextErase;

        internal static void Reset() { sizes.Clear(); }

        internal static float Size(SprayPaintItem s)
        {
            float f;
            return sizes.TryGetValue(s, out f) ? f : 1f;
        }

        [HarmonyPatch(typeof(SprayPaintItem), "Start"), HarmonyPostfix]
        private static void Started(SprayPaintItem __instance)
        {
            if (!__instance.isWeedKillerSprayBottle) __instance.maxSprayPaintDecals = Cfg.SprayMaxDecals.Value;
            Extend(__instance); // after the game chose one of its four at random, the same for everybody
        }

        // Vanilla drains in LateUpdate; give back part of what was drained this frame.
        [HarmonyPatch(typeof(SprayPaintItem), "LateUpdate"), HarmonyPrefix]
        private static void BeforeDrain(SprayPaintItem __instance, out Vector2 __state)
        {
            __state = new Vector2(__instance.sprayCanTank, __instance.sprayCanShakeMeter);
        }

        [HarmonyPatch(typeof(SprayPaintItem), "LateUpdate"), HarmonyPostfix]
        private static void AfterDrain(SprayPaintItem __instance, Vector2 __state)
        {
            if (!Net.Active || __instance.isWeedKillerSprayBottle) return;
            SprayAim.Follow(__instance);
            __instance.sprayCanTank = Drain(__state.x, __instance.sprayCanTank, Cfg.SprayTank.Value);
            __instance.sprayCanShakeMeter = NoShake ? 1f : Drain(__state.y, __instance.sprayCanShakeMeter, Cfg.SprayShake.Value);
        }

        private static float Drain(float before, float after, float mult)
        {
            if (after >= before) return after;
            return mult <= 0f ? before : before - (before - after) / mult;
        }

        [HarmonyPatch(typeof(SprayPaintItem), "AddSprayPaintLocal"), HarmonyPostfix]
        private static void Resize(SprayPaintItem __instance, bool __result)
        {
            if (!__result || __instance.delayedSprayPaintDecal == null) return;
            Vector3 b = __instance.sprayPaintPrefab.GetComponent<DecalProjector>().size;
            float s = Size(__instance);
            // Decals are pooled, so the size has to be written every time.
            __instance.delayedSprayPaintDecal.size = new Vector3(b.x * s, b.y * s, b.z);
        }

        /// <summary>All sounds share one source, so its volume is set right before each of them.</summary>
        private static void Volume(SprayPaintItem s, float factor)
        {
            if (s.isWeedKillerSprayBottle) return;
            SprayPaintItem prefab = s.itemProperties.spawnPrefab == null ? null : s.itemProperties.spawnPrefab.GetComponent<SprayPaintItem>();
            s.sprayAudio.volume = (prefab == null ? 1f : prefab.sprayAudio.volume) * factor;
        }

        [HarmonyPatch(typeof(SprayPaintItem), "StartSpraying"), HarmonyPrefix]
        private static void QuietStart(SprayPaintItem __instance)
        {
            Volume(__instance, Cfg.SprayVolume.Value);
            Cloud(__instance);
        }

        /// <summary>The mist at the nozzle: fewer and smaller drops. The paint on the wall stays the same.</summary>
        private static void Cloud(SprayPaintItem s)
        {
            SprayPaintItem prefab = s.itemProperties.spawnPrefab == null ? null : s.itemProperties.spawnPrefab.GetComponent<SprayPaintItem>();
            if (s.isWeedKillerSprayBottle || prefab == null || prefab.sprayParticle == null) return;
            float f = Cfg.SprayCloud.Value;
            ParticleSystem.EmissionModule e = s.sprayParticle.emission;
            ParticleSystem.MainModule m = s.sprayParticle.main;
            e.rateOverTimeMultiplier = prefab.sprayParticle.emission.rateOverTimeMultiplier * Mathf.Sqrt(f); // rather finer than thinner, it would look lumpy
            m.startSizeMultiplier = prefab.sprayParticle.main.startSizeMultiplier * Mathf.Lerp(0.25f, 1f, f);
        }

        [HarmonyPatch(typeof(SprayPaintItem), "StopSpraying"), HarmonyPrefix]
        private static void QuietStop(SprayPaintItem __instance) { Volume(__instance, Cfg.SprayVolume.Value); }

        [HarmonyPatch(typeof(SprayPaintItem), "PlayCanEmptyEffect"), HarmonyPrefix]
        private static void QuietEmpty(SprayPaintItem __instance) { Volume(__instance, Cfg.SprayVolume.Value); }

        private static bool NoShake { get { return Net.Active && (Cfg.SprayNoShake.Value || Cfg.SprayShake.Value <= 0f); } }

        // The vanilla shake with an adjustable volume. Monsters hear it exactly as in vanilla.
        [HarmonyPatch(typeof(SprayPaintItem), "ItemInteractLeftRight"), HarmonyPrefix]
        private static bool Shake(SprayPaintItem __instance, bool __0)
        {
            SprayPaintItem s = __instance;
            if (__0 || s.isWeedKillerSprayBottle || s.isSpraying || s.playerHeldBy == null) return true;
            if (NoShake) return false;

            float volume = Cfg.SprayShakeVolume.Value;
            bool empty = s.sprayCanTank <= 0f;
            AudioClip clip = empty ? s.sprayCanShakeEmptySFX : s.sprayCanShakeSFX[Random.Range(0, s.sprayCanShakeSFX.Length)];
            if (!empty)
            {
                s.sprayAudio.pitch = Random.Range(0.94f, 1.06f);
                RoundManager.Instance.PlayAudibleNoise(s.transform.position, 4f, 0.5f, 0, true, 0);
            }
            if (volume > 0f)
            {
                Volume(s, 1f);
                s.sprayAudio.PlayOneShot(clip, volume);
                WalkieTalkie.TransmitOneShotAudio(s.sprayAudio, clip, volume);
            }
            s.playerHeldBy.playerBodyAnimator.SetTrigger("shakeItem");
            s.sprayCanShakeMeter = Mathf.Min(s.sprayCanShakeMeter + 0.15f, 1f);
            return false;
        }

        // Q shakes in vanilla, E is unused: use it to switch the colour.
        [HarmonyPatch(typeof(SprayPaintItem), "ItemInteractLeftRight"), HarmonyPostfix]
        private static void NextColour(SprayPaintItem __instance, bool __0)
        {
            SprayPaintItem s = __instance;
            if (!__0 || !Net.Active || !s.IsOwner || s.isWeedKillerSprayBottle || s.isSpraying || s.playerHeldBy == null) return;
            Step(s, 1);
        }

        private static void Step(SprayPaintItem s, int by)
        {
            int n = s.sprayCanMats.Length, at = System.Array.IndexOf(Ring, s.sprayCanMatsIndex);
            if (n != Ring.Length || at < 0) SetColour(s, ((s.sprayCanMatsIndex + by) % n + n) % n);
            else SetColour(s, Ring[((at + by) % n + n) % n]);
            ShareState(s);
        }

        /// <summary>Dark colours are lighter as text.</summary>
        internal static Color Readable(Color c)
        {
            return c.maxColorComponent < 0.6f ? Color.Lerp(c, Color.white, 0.45f) : c;
        }

        /// <summary>The line below the control tips, null = none.</summary>
        internal static string Tips(PlayerControllerB p)
        {
            SprayPaintItem s = p.currentlyHeldObjectServer as SprayPaintItem;
            if (!Plugin.Spray || !Net.Active || s == null || s.isWeedKillerSprayBottle) return null;
            int i = s.sprayCanMatsIndex;
            string name = i >= 0 && i < Colours.Length ? "<color=#" + ColorUtility.ToHtmlStringRGB(Readable(Paint[i])) + ">" + Colours[i].ToUpperInvariant() + "</color>" : (i + 1).ToString();
            string back = KeybindMenu.KeyName(Cfg.SprayPrevious.Value), next = KeybindMenu.KeyName(Cfg.SprayNext.Value);
            return "Colour : " + name + (back.Length + next.Length > 0 ? " [" + back + "/" + next + "]" : "")
                + (Cfg.SprayWheel.Value == UnityEngine.InputSystem.Key.None ? "" : "\nColour wheel : [" + KeybindMenu.KeyName(Cfg.SprayWheel.Value) + "]")
                + (Cfg.SprayErase.Value == UnityEngine.InputSystem.Key.None ? "" : "\nErase : [" + KeybindMenu.KeyName(Cfg.SprayErase.Value) + "]");
        }

        [HarmonyPatch(typeof(SprayPaintItem), "EquipItem"), HarmonyPostfix]
        private static void Equipped(SprayPaintItem __instance)
        {
            if (!Net.Active || !__instance.IsOwner || __instance.isWeedKillerSprayBottle) return;
            PlayerColours.OwnCan(__instance);
            ShareState(__instance); // brings players who joined later up to date
            string[] tips =
            {
                "Spray : [LMB]", NoShake ? "Colour : [E]" : "Shake/Colour : [Q/E]",
                "Size : [" + KeybindMenu.KeyName(Cfg.SprayBigger.Value) + "/" + KeybindMenu.KeyName(Cfg.SpraySmaller.Value)
                    + "]"
            };
            HUDManager.Instance.ChangeControlTipMultiple(tips, true, __instance.itemProperties);
        }

        private static void SetColour(SprayPaintItem s, int i)
        {
            Extend(s);
            if (i >= s.sprayCanMats.Length) return;
            s.sprayCanMatsIndex = i;
            s.sprayParticle.GetComponent<ParticleSystemRenderer>().material = s.particleMats[i];
            s.sprayCanNeedsShakingParticle.GetComponent<ParticleSystemRenderer>().material = s.particleMats[i];
        }

        private static void ShareState(SprayPaintItem s)
        {
            Net.Share("S" + s.NetworkObjectId.ToString(CultureInfo.InvariantCulture) + "|"
                + s.sprayCanMatsIndex.ToString(CultureInfo.InvariantCulture) + "|" + Net.Str(Size(s)));
        }

        internal static bool ReceiveState(string[] p, ulong sender, bool verify)
        {
            NetworkObject o;
            if (!Plugin.Spray || !NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(ulong.Parse(p[0], CultureInfo.InvariantCulture), out o)) return false;
            SprayPaintItem s = o.GetComponentInChildren<SprayPaintItem>();
            if (s == null || (verify && s.OwnerClientId != sender)) return false;
            int colour = int.Parse(p[1], CultureInfo.InvariantCulture);
            Extend(s);
            if (colour < 0 || colour >= s.sprayCanMats.Length) return false;
            SetColour(s, colour);
            sizes[s] = Mathf.Clamp(Net.Float(p[2]), MinSize, MaxSize);
            return true;
        }

        internal static void Tick(PlayerControllerB p)
        {
            if (!Plugin.Spray || !Net.Active) return;
            SprayPaintItem s = p.currentlyHeldObjectServer as SprayPaintItem;
            if (s == null || s.isWeedKillerSprayBottle) return;

            for (int i = 0; i < Colours.Length && i < s.sprayCanMats.Length; i++)
            {
                if (!SlotHotkeys.Pressed(Cfg.SprayColour[i].Value) || s.isSpraying) continue;
                SetColour(s, i);
                ShareState(s);
            }

            if (!s.isSpraying)
            {
                if (SlotHotkeys.Pressed(Cfg.SprayNext.Value)) Step(s, 1);
                else if (SlotHotkeys.Pressed(Cfg.SprayPrevious.Value)) Step(s, -1);
            }

            float change = SlotHotkeys.Pressed(Cfg.SprayBigger.Value) ? 0.2f : SlotHotkeys.Pressed(Cfg.SpraySmaller.Value) ? -0.2f : 0f;
            if (change != 0f)
            {
                sizes[s] = Mathf.Clamp(Size(s) + change, MinSize, MaxSize);
                ShareState(s);
                Hud.Flash("Spray size: " + Mathf.RoundToInt(sizes[s] * 100f) + "%", 1.5f);
            }

            if (!SlotHotkeys.Down(Cfg.SprayErase.Value) || Time.time < nextErase) return;
            nextErase = Time.time + 0.1f;
            Transform cam = p.gameplayCamera.transform;
            RaycastHit hit;
            if (!Physics.Raycast(cam.position + cam.forward * 0.5f, cam.forward, out hit, 7f, s.sprayPaintMask, QueryTriggerInteraction.Collide)) return;
            float radius = 0.4f * Mathf.Max(1f, Size(s));
            if (Erase(hit.point, radius)) Net.Share("E" + Net.Str(hit.point) + "|" + Net.Str(radius));
        }

        internal static bool ReceiveErase(string[] p)
        {
            if (!Plugin.Spray) return false;
            Erase(Net.Vec(p, 0), Mathf.Min(Net.Float(p[3]), 0.4f * MaxSize));
            return true;
        }

        private static bool Erase(Vector3 point, float radius)
        {
            bool any = false;
            foreach (GameObject d in SprayPaintItem.sprayPaintDecals)
            {
                if (d == null || !d.activeSelf || (d.transform.position - point).sqrMagnitude > radius * radius) continue;
                d.SetActive(false); // the vanilla pool turns it on again when reused
                any = true;
            }
            return any;
        }
    }
}
