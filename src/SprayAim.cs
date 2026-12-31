using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace VanillaPlus
{
    /// <summary>A faint spot of the chosen colour where the paint would land. Only the holder sees it.</summary>
    internal static class SprayAim
    {
        private static DecalProjector spot;
        private static int shown;

        /// <summary>Called late in the frame, when the camera has moved. Same ray and place as the game's own paint.</summary>
        internal static void Follow(SprayPaintItem s)
        {
            PlayerControllerB p = GameNetworkManager.Instance == null ? null : GameNetworkManager.Instance.localPlayerController;
            if (p == null || !Cfg.SprayAimSpot.Value || p.currentlyHeldObjectServer != s || s.playerHeldBy != p || s.isPocketed || s.isSpraying || p.isPlayerDead) return;
            Transform cam = p.gameplayCamera.transform;
            Vector3 from = cam.position + cam.forward;
            RaycastHit hit;
            if (!Physics.Raycast(from, cam.forward, out hit, 7f, s.sprayPaintMask, QueryTriggerInteraction.Collide)) return;
            foreach (Collider c in p.bodyPartSpraypaintColliders) if (c == hit.collider) return;

            if (spot == null)
            {
                GameObject g = Object.Instantiate(s.sprayPaintPrefab);
                g.name = "VPS_SprayAim";
                spot = g.GetComponent<DecalProjector>();
            }
            int i = s.sprayCanMatsIndex;
            Material m = s.sprayCanMats[i];
            if (spot.material != m) spot.material = m;
            Vector3 b = s.sprayPaintPrefab.GetComponent<DecalProjector>().size;
            float size = BetterSpray.Size(s);
            Vector3 want = new Vector3(b.x * size, b.y * size, b.z);
            if (spot.size != want) spot.size = want;
            // Dark colours would hardly show otherwise.
            float fade = i < BetterSpray.Paint.Length && BetterSpray.Paint[i].maxColorComponent < 0.6f ? 1f : 0.5f;
            if (spot.fadeFactor != fade) spot.fadeFactor = fade;
            spot.transform.position = from + cam.forward * (hit.distance - 0.1f);
            spot.transform.forward = cam.forward;
            if (!spot.enabled) spot.enabled = true; // the game keeps new paint hidden for two frames
            if (!spot.gameObject.activeSelf) spot.gameObject.SetActive(true);
            shown = Time.frameCount;
        }

        internal static void Tick()
        {
            if (spot != null && spot.gameObject.activeSelf && Time.frameCount - shown > 1) spot.gameObject.SetActive(false);
        }
    }
}
