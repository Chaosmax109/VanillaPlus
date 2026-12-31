using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace VanillaPlus
{
    /// <summary>
    /// Players who chose a colour leave footprints in it, so everybody can tell who went where. Each game places them
    /// itself from where it sees the players: the animation's own footsteps stop for players out of sight.
    /// </summary>
    internal static class Footprints
    {
        private class Trail
        {
            internal readonly List<DecalProjector> Prints = new List<DecalProjector>();
            internal int Next;
            internal Vector3 Last;
            internal bool Known, Left;
        }

        private const float Step = 0.95f;
        private static readonly Dictionary<PlayerControllerB, Trail> trails = new Dictionary<PlayerControllerB, Trail>();
        private static Material[] paints;
        private static Texture2D shape;
        private static GameObject root;

        internal static void Reset()
        {
            trails.Clear();
            if (root != null) Object.Destroy(root);
            root = null;
        }

        internal static void Tick()
        {
            StartOfRound round = StartOfRound.Instance;
            if (!Net.Active || round == null) return;
            if (round.inShipPhase || !Cfg.Footprints.Value)
            {
                if (root != null) Reset(); // a new day starts clean
                return;
            }
            foreach (PlayerControllerB p in round.allPlayerScripts)
            {
                if (p == null) continue;
                int colour = PlayerColours.Of(p);
                Trail t;
                if (!trails.TryGetValue(p, out t))
                {
                    if (colour < 0) continue;
                    trails[p] = t = new Trail();
                }
                Vector3 at = p.transform.position;
                // On the ship they would only pile up, and on ladders and in the Cruiser nobody walks.
                if (colour < 0 || !p.isPlayerControlled || p.isPlayerDead || p.isInElevator || p.isInHangarShipRoom || p.isClimbingLadder || p.inVehicleAnimation || p.physicsParent != null)
                {
                    t.Known = false;
                    continue;
                }
                if (!t.Known) { t.Known = true; t.Last = at; continue; }
                Vector3 way = at - t.Last;
                float far = way.sqrMagnitude;
                if (far < Step * Step) continue;
                t.Last = at;
                if (far > 16f) continue; // teleported or through a door
                Place(t, at, way, colour);
            }
        }

        private static void Place(Trail t, Vector3 at, Vector3 way, int colour)
        {
            RaycastHit hit;
            if (!Physics.Raycast(at + Vector3.up * 0.5f, Vector3.down, out hit, 0.9f, StartOfRound.Instance.walkableSurfacesMask, QueryTriggerInteraction.Ignore)) return; // in the air
            // Things that drive away would leave the print hanging in the air.
            if (hit.collider.GetComponentInParent<VehicleController>() != null || hit.collider.GetComponentInParent<MineshaftElevatorController>() != null) return;
            Vector3 ahead = Vector3.ProjectOnPlane(way, hit.normal);
            if (ahead.sqrMagnitude < 0.01f) return;
            Material m = Paint(colour);
            if (m == null) return;

            t.Left = !t.Left;
            ahead.Normalize();
            Vector3 side = Vector3.Cross(hit.normal, ahead) * (t.Left ? -0.13f : 0.13f);
            DecalProjector d = Take(t);
            if (d.material != m) d.material = m;
            // The picture is a right shoe.
            d.uvScale = new Vector2(t.Left ? -1f : 1f, 1f);
            d.uvBias = new Vector2(t.Left ? 1f : 0f, 0f);
            d.transform.position = hit.point + side + hit.normal * 0.05f;
            d.transform.rotation = Quaternion.LookRotation(-hit.normal, ahead);
            d.fadeFactor = 0.85f;
            d.gameObject.SetActive(true);

            // The oldest ones fade out before they are used again.
            int most = Cfg.FootprintCount.Value, soon = Mathf.Min(20, most / 5);
            if (t.Prints.Count < most) return;
            for (int i = 0; i < soon; i++)
                t.Prints[(t.Next + i) % t.Prints.Count].fadeFactor = 0.85f * (i + 1) / (soon + 1);
        }

        private static DecalProjector Take(Trail t)
        {
            int most = Cfg.FootprintCount.Value;
            while (t.Prints.Count > most) { Object.Destroy(t.Prints[t.Prints.Count - 1].gameObject); t.Prints.RemoveAt(t.Prints.Count - 1); }
            if (t.Next >= most) t.Next = 0;
            if (t.Prints.Count < most)
            {
                if (root == null) root = new GameObject("VPS_Footprints");
                GameObject g = new GameObject("Footprint");
                g.SetActive(false);
                g.transform.SetParent(root.transform, false);
                DecalProjector d = g.AddComponent<DecalProjector>();
                d.size = new Vector3(0.17f, 0.4f, 0.3f);
                d.pivot = Vector3.zero;
                d.drawDistance = 60f;
                d.fadeScale = 0.8f;
                d.startAngleFade = 60f;
                d.endAngleFade = 85f; // not on walls beside the foot
                t.Prints.Add(d);
                t.Next = t.Prints.Count % most;
                return d;
            }
            DecalProjector old = t.Prints[t.Next];
            t.Next = (t.Next + 1) % t.Prints.Count;
            return old;
        }

        /// <summary>The game's spray paint with the shape of a shoe.</summary>
        private static Material Paint(int colour)
        {
            if (paints == null || paints[0] == null)
            {
                SprayPaintItem can = StartOfRound.Instance.allItemsList.itemsList
                    .Where(delegate(Item i) { return i != null && i.spawnPrefab != null; })
                    .Select(delegate(Item i) { return i.spawnPrefab.GetComponent<SprayPaintItem>(); })
                    .FirstOrDefault(delegate(SprayPaintItem s) { return s != null && !s.isWeedKillerSprayBottle && s.sprayCanMats != null && s.sprayCanMats.Length > 0; });
                if (can == null) return null;
                if (shape == null) shape = Shoe();
                paints = new Material[BetterSpray.Paint.Length];
                for (int i = 0; i < paints.Length; i++)
                {
                    Material m = new Material(can.sprayCanMats[0]) { name = "VPS_Footprint" + BetterSpray.Colours[i], hideFlags = HideFlags.HideAndDontSave };
                    Color c = BetterSpray.Paint[i];
                    c.a = 1f;
                    m.SetColor("_BaseColor", c);
                    if (m.HasProperty("_Color")) m.SetColor("_Color", c);
                    m.SetTexture("_BaseColorMap", shape);
                    paints[i] = m;
                }
            }
            return paints[colour];
        }

        /// <summary>White sole and heel of a right boot, toes up, on nothing.</summary>
        private static Texture2D Shoe()
        {
            const int w = 64, h = 144;
            Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "VPS_Shoe", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            Color[] all = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float sole = Oval(x, y, 31f, 94f, 25f, 45f), heel = Oval(x, y, 34f, 23f, 18f, 19f);
                    float a = Mathf.Clamp01(Mathf.Max(sole, heel));
                    if (y % 14 < 3) a *= 0.25f; // tread
                    all[y * w + x] = new Color(1f, 1f, 1f, a);
                }
            t.SetPixels(all);
            t.Apply(true);
            return t;
        }

        private static float Oval(float x, float y, float cx, float cy, float rx, float ry)
        {
            float dx = (x - cx) / rx, dy = (y - cy) / ry;
            return (1f - Mathf.Sqrt(dx * dx + dy * dy)) * Mathf.Min(rx, ry) * 0.6f;
        }
    }
}
