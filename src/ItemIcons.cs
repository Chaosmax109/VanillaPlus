using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace VanillaPlus
{
    /// <summary>
    /// Draws small pictures of items from their 3D models. Most scrap only has one shared symbol.
    /// Done on the CPU, because the main menu has no scene, light or camera made for this.
    /// </summary>
    internal static class ItemIcons
    {
        private const int ItemSize = 96;
        private static readonly Dictionary<Item, Sprite> made = new Dictionary<Item, Sprite>();
        private static readonly Queue<KeyValuePair<Item, GameObject>> queue = new Queue<KeyValuePair<Item, GameObject>>();
        private static readonly Dictionary<Texture, Color32[]> textures = new Dictionary<Texture, Color32[]>();
        private const int TexSize = 128;
        private static readonly Dictionary<Item, Sprite> original = new Dictionary<Item, Sprite>();
        private static Worker worker;

        /// <summary>Works through the queue, one item per frame, also while the ship is loading.</summary>
        private class Worker : MonoBehaviour
        {
            private void Update()
            {
                Tick();
                if (queue.Count == 0) enabled = false;
            }
        }

        private static Sprite Vanilla(Item i)
        {
            Sprite s;
            return original.TryGetValue(i, out s) ? s : i.itemIcon;
        }

        /// <summary>The game reads itemIcon wherever it shows an item: hotbar, extra slots and belt bag.</summary>
        internal static void Apply(Item i)
        {
            Sprite s;
            if (i == null || !made.TryGetValue(i, out s) || s == null) return;
            if (!original.ContainsKey(i)) original[i] = i.itemIcon;
            i.itemIcon = Cfg.HotbarPictures.Value ? s : original[i];

            // Already collected before its picture was ready.
            GameNetworkManager net = GameNetworkManager.Instance;
            HUDManager hud = HUDManager.Instance;
            if (net == null || net.localPlayerController == null || hud == null || hud.itemSlotIcons == null) return;
            GrabbableObject[] slots = net.localPlayerController.ItemSlots;
            for (int k = 0; k < slots.Length && k < hud.itemSlotIcons.Length; k++)
                if (slots[k] != null && slots[k].itemProperties == i && hud.itemSlotIcons[k] != null) hud.itemSlotIcons[k].sprite = i.itemIcon;
        }

        internal static void ApplyAll()
        {
            foreach (Item i in made.Keys.ToList()) Apply(i);
        }

        internal class Part
        {
            internal Vector3[] Pos;
            internal Vector2[] Uv;
            internal int[] Tri;
            internal Color Tint;
            internal Color32[] Tex;
            internal int TexSize;
            internal Vector2 Scale, Offset;
            internal bool Clip, Glass;
        }

        /// <summary>The best picture there is right now; generated ones appear later.</summary>
        internal static Sprite Get(Item i)
        {
            Sprite s;
            return made.TryGetValue(i, out s) && s != null ? s : i.itemIcon;
        }

        /// <summary>Queues all items without a picture of their own.</summary>
        internal static void Request(Dictionary<Item, GameObject> prefabs)
        {
            Dictionary<Sprite, int> uses = prefabs.Keys.Where(delegate(Item i) { return i != null && Vanilla(i) != null; })
                .GroupBy(delegate(Item i) { return Vanilla(i); }).ToDictionary(g => g.Key, g => g.Count());
            foreach (KeyValuePair<Item, GameObject> p in prefabs)
            {
                if (p.Key == null || p.Value == null || made.ContainsKey(p.Key)) continue;
                Sprite own = Vanilla(p.Key);
                if (own != null && uses[own] < 3) continue;
                made[p.Key] = null;
                queue.Enqueue(p);
            }
            if (queue.Count == 0) return;
            if (worker == null)
            {
                GameObject g = new GameObject("VPS_ItemIcons") { hideFlags = HideFlags.HideAndDontSave };
                UnityEngine.Object.DontDestroyOnLoad(g);
                worker = g.AddComponent<Worker>();
            }
            worker.enabled = true;
        }

        /// <summary>One item per frame, so the menu stays smooth.</summary>
        private static void Tick()
        {
            if (queue.Count == 0) return;
            KeyValuePair<Item, GameObject> p = queue.Dequeue();
            try { made[p.Key] = Make(p.Key, p.Value); Apply(p.Key); }
            catch (Exception e) { Plugin.Log.LogWarning("Item picture: " + p.Key.itemName + ": " + e.Message); }
            if (queue.Count == 0) textures.Clear();
        }

        internal static Sprite Make(Item item, GameObject prefab)
        {
            List<Part> parts = Collect(item, prefab);
            if (parts.Count == 0) return null;
            Quaternion view = BestView(parts);
            foreach (Part p in parts)
                for (int i = 0; i < p.Pos.Length; i++) p.Pos[i] = view * p.Pos[i];
            Texture2D t = Draw(parts, ItemSize, true);
            return t == null ? null : Sprite.Create(t, new Rect(0f, 0f, ItemSize, ItemSize), new Vector2(0.5f, 0.5f));
        }

        // ---------------------------------------------------------------- model

        private static List<Part> Collect(Item item, GameObject prefab)
        {
            List<Part> parts = new List<Part>();
            HashSet<Renderer> lower = new HashSet<Renderer>();
            foreach (LODGroup g in prefab.GetComponentsInChildren<LODGroup>(true))
                foreach (LOD l in g.GetLODs().Skip(1))
                    foreach (Renderer r in l.renderers) if (r != null) lower.Add(r);

            Quaternion rest = Quaternion.Euler(item.restingRotation);
            foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                SkinnedMeshRenderer skin = r as SkinnedMeshRenderer;
                MeshFilter f = r.GetComponent<MeshFilter>();
                if (!r.enabled || lower.Contains(r) || (skin == null && !(r is MeshRenderer)) || !Visible(r.transform, prefab.transform)) continue;
                if (r.gameObject.layer == 14 || r.gameObject.layer == 22) continue; // radar icons and scan nodes
                Mesh mesh = skin != null ? skin.sharedMesh : f == null ? null : f.sharedMesh;
                if (mesh == null || mesh.vertexCount == 0) continue;

                bool copied = !mesh.isReadable;
                Mesh m = copied ? Copy(mesh) : mesh;
                Vector3[] v = m.vertices;
                Vector2[] uv = m.uv;
                // Only the scale and turn below the root count, the root itself is placed by the game.
                Matrix4x4 to = Matrix4x4.TRS(Vector3.zero, rest, prefab.transform.localScale) * prefab.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                for (int i = 0; i < v.Length; i++) v[i] = to.MultiplyPoint3x4(v[i]);
                Material[] mats = r.sharedMaterials;
                for (int s = 0; s < m.subMeshCount && mats.Length > 0; s++)
                {
                    Material mat = mats[Mathf.Min(s, mats.Length - 1)];
                    if (mat == null || m.GetTopology(s) != MeshTopology.Triangles) continue;
                    parts.Add(Look(mat, new Part { Pos = s == 0 ? v : (Vector3[])v.Clone(), Uv = uv, Tri = m.GetTriangles(s) }));
                }
                if (copied) UnityEngine.Object.Destroy(m);
            }
            return parts;
        }

        private static bool Visible(Transform t, Transform root)
        {
            for (; t != null && t != root; t = t.parent) if (!t.gameObject.activeSelf) return false;
            return true;
        }

        internal static Part Look(Material m, Part p) { return Look(m, p, TexSize); }

        internal static Part Look(Material m, Part p, int detail)
        {
            p.Tint = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
            p.Scale = Vector2.one;
            foreach (string n in new[] { "_BaseColorMap", "_BaseMap", "_MainTex" })
            {
                Texture t = m.HasProperty(n) ? m.GetTexture(n) : null;
                if (t == null || t.dimension != UnityEngine.Rendering.TextureDimension.Tex2D) continue;
                p.Tex = Read(t, detail);
                p.TexSize = detail;
                p.Scale = m.GetTextureScale(n);
                p.Offset = m.GetTextureOffset(n);
                break;
            }
            p.Clip = m.HasProperty("_AlphaCutoffEnable") && m.GetFloat("_AlphaCutoffEnable") > 0.5f;
            p.Glass = m.HasProperty("_SurfaceType") && m.GetFloat("_SurfaceType") > 0.5f;
            return p;
        }

        private static Color32[] Read(Texture t, int detail)
        {
            Color32[] c;
            if (detail == TexSize && textures.TryGetValue(t, out c)) return c;
            RenderTexture rt = RenderTexture.GetTemporary(detail, detail, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture before = RenderTexture.active;
            Texture2D copy = new Texture2D(detail, detail, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(t, rt);
                RenderTexture.active = rt;
                copy.ReadPixels(new Rect(0f, 0f, detail, detail), 0, 0, false);
                c = copy.GetPixels32();
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.Destroy(copy);
            }
            if (detail == TexSize) textures[t] = c;
            return c;
        }

        /// <summary>Most game meshes only exist on the graphics card: fetch them from there.</summary>
        internal static Mesh Copy(Mesh src)
        {
            Mesh m = new Mesh();
            m.indexFormat = src.indexFormat;
            m.SetVertexBufferParams(src.vertexCount, src.GetVertexAttributes());
            for (int s = 0; s < src.vertexBufferCount; s++)
            {
                using (GraphicsBuffer b = src.GetVertexBuffer(s))
                {
                    byte[] d = new byte[b.stride * b.count];
                    b.GetData(d);
                    m.SetVertexBufferData(d, 0, 0, d.Length, s);
                }
            }
            using (GraphicsBuffer b = src.GetIndexBuffer())
            {
                byte[] d = new byte[b.stride * b.count];
                b.GetData(d);
                m.SetIndexBufferParams(b.count, src.indexFormat);
                m.SetIndexBufferData(d, 0, 0, d.Length);
            }
            m.subMeshCount = src.subMeshCount;
            for (int s = 0; s < src.subMeshCount; s++) m.SetSubMesh(s, src.GetSubMesh(s));
            return m;
        }

        // ---------------------------------------------------------------- picture

        private static void Limits(List<Part> parts, Quaternion q, out Vector3 min, out Vector3 max)
        {
            min = Vector3.one * float.MaxValue;
            max = -min;
            foreach (Part p in parts)
                foreach (int i in p.Tri)
                {
                    Vector3 v = q * p.Pos[i];
                    min = Vector3.Min(min, v);
                    max = Vector3.Max(max, v);
                }
        }

        /// <summary>The view from slightly above that shows the most surface.</summary>
        private static Quaternion BestView(List<Part> parts)
        {
            Vector3 min, max;
            Limits(parts, Quaternion.identity, out min, out max);
            Vector3 size = max - min;
            float pitch = size.y < 0.35f * Mathf.Max(size.x, size.z) ? 55f : 22f; // flat things from higher up
            Quaternion best = Quaternion.identity;
            float most = -1f;
            for (int yaw = 25; yaw < 360; yaw += 45)
            {
                Quaternion q = Quaternion.Inverse(Quaternion.Euler(pitch, yaw, 0f));
                Limits(parts, q, out min, out max);
                float side = Mathf.Max(max.x - min.x, max.y - min.y), area = 0f;
                foreach (Part p in parts)
                    for (int i = 0; i + 2 < p.Tri.Length; i += 3)
                    {
                        Vector3 a = q * p.Pos[p.Tri[i]], n = Vector3.Cross(q * p.Pos[p.Tri[i + 1]] - a, q * p.Pos[p.Tri[i + 2]] - a);
                        if (n.z < 0f) area -= n.z;
                    }
                area /= Mathf.Max(side * side, 1e-9f);
                if (area > most * 1.02f) { most = area; best = q; }
            }
            return best;
        }

        internal static Texture2D Draw(List<Part> parts, int Size, bool outline)
        {
            int Big = Size * 2;
            Vector3 min, max;
            Limits(parts, Quaternion.identity, out min, out max);
            float side = Mathf.Max(max.x - min.x, max.y - min.y);
            if (!(side > 1e-6f) || side > 1e6f) return null;
            float zoom = (Big - 16) / side;
            Vector2 shift = new Vector2(Big / 2f - (min.x + max.x) / 2f * zoom, Big / 2f - (min.y + max.y) / 2f * zoom);
            Vector3 light = new Vector3(-0.45f, 0.75f, -0.6f).normalized;
            Color[] px = new Color[Big * Big];
            float[] depth = new float[Big * Big];
            for (int i = 0; i < depth.Length; i++) depth[i] = float.MaxValue;

            foreach (Part p in parts.OrderBy(delegate(Part x) { return x.Glass; }))
                for (int i = 0; i + 2 < p.Tri.Length; i += 3)
                {
                    int ia = p.Tri[i], ib = p.Tri[i + 1], ic = p.Tri[i + 2];
                    Vector3 a = p.Pos[ia], b = p.Pos[ib], c = p.Pos[ic];
                    Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                    if (n.z > 0f) n = -n;
                    float shade = 0.5f + 0.65f * Mathf.Max(0f, Vector3.Dot(n, light));
                    float ax = a.x * zoom + shift.x, ay = a.y * zoom + shift.y, bx = b.x * zoom + shift.x, by = b.y * zoom + shift.y,
                        cx = c.x * zoom + shift.x, cy = c.y * zoom + shift.y;
                    float area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
                    if (Mathf.Abs(area) < 1e-6f) continue;
                    int x0 = Mathf.Max(0, (int)Mathf.Min(ax, Mathf.Min(bx, cx))), x1 = Mathf.Min(Big - 1, (int)Mathf.Max(ax, Mathf.Max(bx, cx)) + 1);
                    int y0 = Mathf.Max(0, (int)Mathf.Min(ay, Mathf.Min(by, cy))), y1 = Mathf.Min(Big - 1, (int)Mathf.Max(ay, Mathf.Max(by, cy)) + 1);
                    for (int y = y0; y <= y1; y++)
                        for (int x = x0; x <= x1; x++)
                        {
                            float fx = x + 0.5f, fy = y + 0.5f;
                            float wb = ((fx - ax) * (cy - ay) - (fy - ay) * (cx - ax)) / area;
                            float wc = ((bx - ax) * (fy - ay) - (by - ay) * (fx - ax)) / area;
                            float wa = 1f - wb - wc;
                            if (wa < -0.001f || wb < -0.001f || wc < -0.001f) continue;
                            int at = y * Big + x;
                            float z = wa * a.z + wb * b.z + wc * c.z;
                            if (z >= depth[at]) continue;
                            Color col = p.Tint;
                            if (p.Tex != null && p.Uv.Length > ia && p.Uv.Length > ib && p.Uv.Length > ic)
                            {
                                Vector2 uv = Vector2.Scale(wa * p.Uv[ia] + wb * p.Uv[ib] + wc * p.Uv[ic], p.Scale) + p.Offset;
                                int tx = Mathf.Clamp((int)(Mathf.Repeat(uv.x, 1f) * p.TexSize), 0, p.TexSize - 1), ty = Mathf.Clamp((int)(Mathf.Repeat(uv.y, 1f) * p.TexSize), 0, p.TexSize - 1);
                                col *= (Color)p.Tex[ty * p.TexSize + tx];
                            }
                            if (p.Clip && col.a < 0.4f) continue;
                            float alpha = p.Glass ? Mathf.Clamp(col.a, 0.3f, 1f) : 1f;
                            // Slightly lifted, the menu is dark.
                            col = new Color(Mathf.Clamp01(col.r * shade + 0.05f), Mathf.Clamp01(col.g * shade + 0.05f), Mathf.Clamp01(col.b * shade + 0.05f), 1f);
                            Color old = px[at];
                            Color mix = Color.Lerp(old.a > 0f ? old : col, col, alpha);
                            mix.a = old.a + (1f - old.a) * alpha;
                            px[at] = mix;
                            if (!p.Glass) depth[at] = z;
                        }
                }

            // A light outline keeps dark items visible on every tile colour.
            Color line = new Color(1f, 0.93f, 0.85f, 1f);
            Color[] framed = (Color[])px.Clone();
            for (int y = 0; y < Big && outline; y++)
                for (int x = 0; x < Big; x++)
                {
                    if (px[y * Big + x].a > 0f) continue;
                    bool near = false;
                    for (int dy = -3; dy <= 3 && !near; dy++)
                        for (int dx = -3; dx <= 3 && !near; dx++)
                        {
                            int nx = x + dx, ny = y + dy;
                            near = dx * dx + dy * dy <= 10 && nx >= 0 && ny >= 0 && nx < Big && ny < Big && px[ny * Big + nx].a > 0f;
                        }
                    if (near) framed[y * Big + x] = line;
                }

            Color[] small = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float r = 0f, g = 0f, b = 0f, a = 0f;
                    for (int k = 0; k < 4; k++)
                    {
                        Color c = framed[(y * 2 + k / 2) * Big + x * 2 + k % 2];
                        r += c.r * c.a; g += c.g * c.a; b += c.b * c.a; a += c.a;
                    }
                    small[y * Size + x] = a > 0f ? new Color(r / a, g / a, b / a, a / 4f) : new Color(1f, 0.93f, 0.85f, 0f);
                }
            Texture2D t = new Texture2D(Size, Size, TextureFormat.RGBA32, true);
            t.wrapMode = TextureWrapMode.Clamp;
            t.SetPixels(small);
            t.Apply(true);
            return t;
        }
    }
}
