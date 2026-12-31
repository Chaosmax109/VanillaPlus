using System;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.UI;

namespace VanillaPlus
{
    /// <summary>A model with the pose the player has right now; feet at 0, one unit high.</summary>
    internal class FigureMesh
    {
        internal Vector3[] Pos, Normal;
        internal Vector2[] Uv;
        internal int[] Tri;
        internal Vector3 Middle;

        /// <summary>Unity cannot bake these models, they only exist on the graphics card. So the bones are applied here.</summary>
        internal static FigureMesh FromSkin(SkinnedMeshRenderer skin, Matrix4x4 world)
        {
            Mesh src = skin.sharedMesh, m = src.isReadable ? src : ItemIcons.Copy(src);
            Vector3[] v = m.vertices, n = m.normals;
            BoneWeight[] w = m.boneWeights;
            Matrix4x4[] bind = src.bindposes;
            Transform[] bones = skin.bones;
            if (w.Length == v.Length && bind.Length == bones.Length && bones.Length > 0)
            {
                Matrix4x4[] b = new Matrix4x4[bones.Length];
                for (int i = 0; i < b.Length; i++) b[i] = bones[i] == null ? Matrix4x4.zero : world * bones[i].localToWorldMatrix * bind[i];
                for (int i = 0; i < v.Length; i++)
                {
                    BoneWeight x = w[i];
                    Vector3 p = b[x.boneIndex0].MultiplyPoint3x4(v[i]) * x.weight0, q = b[x.boneIndex0].MultiplyVector(n[i]) * x.weight0;
                    if (x.weight1 > 0f) { p += b[x.boneIndex1].MultiplyPoint3x4(v[i]) * x.weight1; q += b[x.boneIndex1].MultiplyVector(n[i]) * x.weight1; }
                    if (x.weight2 > 0f) { p += b[x.boneIndex2].MultiplyPoint3x4(v[i]) * x.weight2; q += b[x.boneIndex2].MultiplyVector(n[i]) * x.weight2; }
                    if (x.weight3 > 0f) { p += b[x.boneIndex3].MultiplyPoint3x4(v[i]) * x.weight3; q += b[x.boneIndex3].MultiplyVector(n[i]) * x.weight3; }
                    v[i] = p;
                    n[i] = q.normalized;
                }
            }
            else Apply(v, n, world * skin.transform.localToWorldMatrix);
            return Finish(m, src, v, n);
        }

        internal static FigureMesh FromMesh(Mesh src, Matrix4x4 to)
        {
            Mesh m = src.isReadable ? src : ItemIcons.Copy(src);
            Vector3[] v = m.vertices, n = m.normals;
            Apply(v, n, to);
            return Finish(m, src, v, n);
        }

        private static void Apply(Vector3[] v, Vector3[] n, Matrix4x4 to)
        {
            for (int i = 0; i < v.Length; i++) v[i] = to.MultiplyPoint3x4(v[i]);
            for (int i = 0; i < n.Length; i++) n[i] = to.MultiplyVector(n[i]).normalized;
        }

        private static FigureMesh Finish(Mesh m, Mesh src, Vector3[] v, Vector3[] n)
        {
            FigureMesh f = new FigureMesh { Pos = v, Normal = n, Uv = m.uv, Tri = m.triangles };
            foreach (Vector3 p in v) f.Middle += p / v.Length;
            if (m != src) UnityEngine.Object.Destroy(m);
            return f;
        }

        internal void Move(Vector3 by, float scale)
        {
            for (int i = 0; i < Pos.Length; i++) Pos[i] = (Pos[i] + by) * scale;
            Middle = (Middle + by) * scale;
        }
    }

    /// <summary>
    /// Draws a model straight into the menu: turned and lit here, sorted from back to front, because the
    /// interface has no depth. Needs no camera, light or place in the world.
    /// </summary>
    internal class SuitFigure : MaskableGraphic
    {
        private static readonly Vector3 light = new Vector3(-0.45f, 0.6f, -0.65f).normalized;
        internal FigureMesh Mesh;
        internal Texture Look;
        internal Color Tint = Color.white;
        internal Vector2 TexScale = Vector2.one, TexOffset;
        internal float Yaw = 160f;

        public override Texture mainTexture { get { return Look != null ? Look : Texture2D.whiteTexture; } }

        /// <summary>Whether this part is on the far side of the body.</summary>
        internal bool Behind { get { return Mesh != null && (Quaternion.Euler(0f, Yaw, 0f) * Mesh.Middle).z > 0f; } }

        internal void Turn(float yaw)
        {
            if (Mathf.Abs(yaw - Yaw) < 0.05f) return;
            Yaw = yaw;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (Mesh == null) return;
            Rect r = rectTransform.rect;
            float size = Mathf.Min(r.height, r.width * 1.7f) * 0.94f;
            Vector2 foot = new Vector2(r.center.x, r.center.y - size / 2f);
            Quaternion q = Quaternion.Euler(-6f, 0f, 0f) * Quaternion.Euler(0f, Yaw, 0f); // seen slightly from above
            int n = Mesh.Pos.Length;
            Vector3[] at = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                at[i] = q * Mesh.Pos[i];
                float shade = 0.55f + 0.55f * Mathf.Max(0f, i < Mesh.Normal.Length ? Vector3.Dot(q * Mesh.Normal[i], light) : 0.5f);
                Color c = Tint * color * shade;
                c.r = Mathf.Clamp01(c.r); c.g = Mathf.Clamp01(c.g); c.b = Mathf.Clamp01(c.b); c.a = color.a;
                Vector2 uv = i < Mesh.Uv.Length ? Vector2.Scale(Mesh.Uv[i], TexScale) + TexOffset : Vector2.zero;
                vh.AddVert(new Vector3(foot.x + at[i].x * size, foot.y + at[i].y * size, 0f), c, uv);
            }
            List<int> front = new List<int>();
            List<float> depth = new List<float>();
            for (int i = 0; i + 2 < Mesh.Tri.Length; i += 3)
            {
                Vector3 a = at[Mesh.Tri[i]], b = at[Mesh.Tri[i + 1]], c = at[Mesh.Tri[i + 2]];
                if ((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x) >= 0f) continue; // faces away
                front.Add(i);
                depth.Add(-(a.z + b.z + c.z));
            }
            int[] order = front.ToArray();
            Array.Sort(depth.ToArray(), order);
            foreach (int i in order) vh.AddTriangle(Mesh.Tri[i], Mesh.Tri[i + 1], Mesh.Tri[i + 2]);
        }
    }

    /// <summary>Everything needed to draw the player in any suit.</summary>
    internal static class SuitModels
    {
        private static FigureMesh body;
        private static readonly Dictionary<Material, Sprite> pictures = new Dictionary<Material, Sprite>();
        private const int PictureSize = 192;
        private static Matrix4x4 world;
        private static float scale;
        private static Vector3 shift;
        private static Transform head, hip;
        private static readonly Dictionary<GameObject, List<KeyValuePair<FigureMesh, Material>>> extras = new Dictionary<GameObject, List<KeyValuePair<FigureMesh, Material>>>();

        /// <summary>Takes the current pose of the player.</summary>
        internal static void Refresh(PlayerControllerB p)
        {
            extras.Clear();
            world = p.transform.worldToLocalMatrix;
            head = p.headCostumeContainer;
            hip = p.lowerTorsoCostumeContainer;
            body = FigureMesh.FromSkin(p.thisPlayerModel, world);
            Vector3 min = body.Pos[0], max = min;
            foreach (Vector3 v in body.Pos) { min = Vector3.Min(min, v); max = Vector3.Max(max, v); }
            shift = new Vector3(-(min.x + max.x) / 2f, -min.y, -(min.z + max.z) / 2f);
            scale = 0.9f / Mathf.Max(0.01f, max.y - min.y); // room for ears
            body.Move(shift, scale);
        }

        internal static List<SuitFigure> Draw(Transform parent, UnlockableItem suit, float yaw)
        {
            List<SuitFigure> all = new List<SuitFigure>();
            all.Add(One(parent, body, suit.suitMaterial, yaw));
            foreach (KeyValuePair<FigureMesh, Material> e in Extra(suit.headCostumeObject, head).Concat(Extra(suit.lowerTorsoCostumeObject, hip)))
            {
                SuitFigure f = One(parent, e.Key, e.Value, yaw);
                if (f.Behind) f.transform.SetAsFirstSibling();
                all.Add(f);
            }
            return all;
        }

        /// <summary>The finished picture for a tile, null as long as nobody drew it.</summary>
        internal static Sprite Picture(UnlockableItem suit)
        {
            Sprite s;
            return pictures.TryGetValue(suit.suitMaterial, out s) ? s : null;
        }

        /// <summary>Draws a small picture; takes a moment, so only one per frame.</summary>
        internal static Sprite MakePicture(UnlockableItem suit)
        {
            List<ItemIcons.Part> parts = new List<ItemIcons.Part> { Part(body, suit.suitMaterial) };
            foreach (KeyValuePair<FigureMesh, Material> e in Extra(suit.headCostumeObject, head).Concat(Extra(suit.lowerTorsoCostumeObject, hip)))
                if (e.Value != null) parts.Add(Part(e.Key, e.Value));
            Texture2D t = ItemIcons.Draw(parts, PictureSize, false);
            return pictures[suit.suitMaterial] = t == null ? null : Sprite.Create(t, new Rect(36f, 0f, PictureSize - 72f, PictureSize), new Vector2(0.5f, 0.5f));
        }

        private static ItemIcons.Part Part(FigureMesh m, Material look)
        {
            Quaternion q = Quaternion.Euler(-6f, 0f, 0f) * Quaternion.Euler(0f, 160f, 0f);
            return ItemIcons.Look(look, new ItemIcons.Part { Pos = m.Pos.Select(delegate(Vector3 v) { return q * v; }).ToArray(), Uv = m.Uv, Tri = m.Tri }, 512);
        }

        private static SuitFigure One(Transform parent, FigureMesh mesh, Material m, float yaw)
        {
            GameObject g = new GameObject("Figure", typeof(RectTransform));
            g.transform.SetParent(parent, false);
            RectTransform r = g.GetComponent<RectTransform>();
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
            SuitFigure f = g.AddComponent<SuitFigure>();
            f.raycastTarget = false;
            f.Mesh = mesh;
            f.Yaw = yaw;
            if (m == null) return f;
            f.Tint = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
            foreach (string n in new[] { "_BaseColorMap", "_BaseMap", "_MainTex" })
            {
                Texture t = m.HasProperty(n) ? m.GetTexture(n) : null;
                if (t == null || t.dimension != UnityEngine.Rendering.TextureDimension.Tex2D) continue;
                f.Look = t;
                f.TexScale = m.GetTextureScale(n);
                f.TexOffset = m.GetTextureOffset(n);
                break;
            }
            return f;
        }

        /// <summary>Ears, antennas and tails that belong to some suits.</summary>
        private static List<KeyValuePair<FigureMesh, Material>> Extra(GameObject prefab, Transform at)
        {
            List<KeyValuePair<FigureMesh, Material>> parts;
            if (prefab == null || at == null) return new List<KeyValuePair<FigureMesh, Material>>();
            if (extras.TryGetValue(prefab, out parts)) return parts;
            extras[prefab] = parts = new List<KeyValuePair<FigureMesh, Material>>();
            Matrix4x4 root = world * at.localToWorldMatrix * Matrix4x4.Scale(prefab.transform.localScale) * prefab.transform.worldToLocalMatrix;
            foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>())
            {
                SkinnedMeshRenderer skin = r as SkinnedMeshRenderer;
                MeshFilter filter = r.GetComponent<MeshFilter>();
                Mesh mesh = skin != null ? skin.sharedMesh : filter != null ? filter.sharedMesh : null;
                if (mesh == null || mesh.vertexCount == 0 || !r.enabled) continue;
                FigureMesh f = FigureMesh.FromMesh(mesh, root * r.transform.localToWorldMatrix);
                f.Move(shift, scale);
                parts.Add(new KeyValuePair<FigureMesh, Material>(f, r.sharedMaterial));
            }
            return parts;
        }
    }
}
