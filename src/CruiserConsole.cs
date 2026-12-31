using System.Collections.Generic;
using UnityEngine;

namespace VanillaPlus
{
    /// <summary>
    /// A solid housing built into the top of the Cruiser's dashboard: speedometer behind the wheel, screen beside it.
    /// All positions are in the plane of its front, x as in the car, y = 0 at the middle of the speedometer.
    /// </summary>
    internal class CruiserConsole : MonoBehaviour
    {
        internal const float DialX = -0.858f, DialR = 0.082f;
        private const float Left = -0.985f, Right = -0.255f, Top = 0.068f, Bottom = -0.29f, Depth = 0.28f, Arch = 0.1f;
        internal static readonly Rect Screen = new Rect(-0.645f, -0.165f, 0.352f, 0.22f);
        private static Mesh body, trim;
        private static Material dark, edge;
        private VehicleController car;

        internal static void Add(VehicleController v)
        {
            GameObject g = new GameObject("VPS_Console");
            g.transform.SetParent(v.transform, false);
            g.transform.localPosition = new Vector3(0f, 0.365f, 2.27f);
            g.transform.localRotation = Quaternion.Euler(18f, 0f, 0f); // faces the driver's eyes
            g.AddComponent<CruiserConsole>().car = v;
            if (body == null) Make(v);
            Part(g.transform, body, dark);
            Part(g.transform, trim, edge);
            if (Cfg.CruiserSpeedo.Value) CruiserDial.Add(v, g.transform);
            CruiserScreen.Add(v, g.transform);
        }

        private static void Part(Transform parent, Mesh mesh, Material material)
        {
            GameObject g = new GameObject("Part");
            g.transform.SetParent(parent, false);
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            g.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        private void Update()
        {
            if (car != null && car.carDestroyed) Destroy(gameObject); // burnt out, the dashboard is gone too
        }

        private static Material Plain(Material like, float grey, float smooth)
        {
            Material m = new Material(like);
            foreach (string t in new[] { "_BaseColorMap", "_MainTex", "_NormalMap", "_MaskMap" })
                if (m.HasProperty(t)) m.SetTexture(t, null);
            m.SetColor("_BaseColor", new Color(grey, grey, grey));
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", smooth);
            m.hideFlags = HideFlags.HideAndDontSave;
            return m;
        }

        private static void Make(VehicleController v)
        {
            Material like = v.mainBodyMesh.sharedMaterials[0];
            dark = Plain(like, 0.045f, 0.25f);
            edge = Plain(like, 0.13f, 0.45f);

            // Outline: up the left side, over the speedometer, along the screen, down the right side.
            List<Vector2> o = new List<Vector2>();
            o.Add(new Vector2(Left, Bottom));
            float end = Mathf.Asin(Top / Arch) * Mathf.Rad2Deg;
            for (int i = 0; i <= 20; i++) o.Add(On(new Vector2(DialX, 0f), Arch, Mathf.Lerp(180f, end, i / 20f)));
            for (int i = 0; i <= 6; i++) o.Add(On(new Vector2(Right - 0.03f, Top - 0.03f), 0.03f, 90f - 15f * i));
            o.Add(new Vector2(Right, Bottom));
            Shape b = new Shape();
            Vector2 mid = new Vector2(-0.6f, -0.1f);
            for (int i = 0; i < o.Count; i++)
            {
                Vector2 p = o[i], q = o[(i + 1) % o.Count];
                b.Tri(At(mid, 0f), At(p, 0f), At(q, 0f), Vector3.back);
                b.Tri(At(mid, Depth), At(p, Depth), At(q, Depth), Vector3.forward);
                Vector2 n = new Vector2(p.y - q.y, q.x - p.x); // outwards, the outline runs clockwise
                b.Quad(At(p, 0f), At(q, 0f), At(q, Depth), At(p, Depth), n);
            }
            body = b.Finish();

            Shape t = new Shape();
            List<Vector2> ring = new List<Vector2>(), frame = new List<Vector2>();
            for (int i = 0; i < 40; i++) ring.Add(On(Vector2.zero, 1f, -9f * i));
            Rim(t, ring, new Vector2(DialX, 0f), DialR, 0.008f, 0.022f);
            Vector2 c = Screen.center, half = Screen.size / 2f;
            Vector2[] corner = { new Vector2(-1f, 1f), new Vector2(1f, 1f), new Vector2(1f, -1f), new Vector2(-1f, -1f) };
            for (int i = 0; i < 4; i++)
            {
                Vector2 a = corner[i], z = corner[(i + 1) % 4];
                Border(t, c + Vector2.Scale(a, half), c + Vector2.Scale(z, half),
                    c + Vector2.Scale(a, half + Vector2.one * 0.01f), c + Vector2.Scale(z, half + Vector2.one * 0.01f), c, 0.012f, 0.012f);
            }
            trim = t.Finish();
        }

        private static Vector2 On(Vector2 c, float r, float deg)
        {
            return c + new Vector2(Mathf.Cos(deg * Mathf.Deg2Rad), Mathf.Sin(deg * Mathf.Deg2Rad)) * r;
        }

        private static Vector3 At(Vector2 p, float z) { return new Vector3(p.x, p.y, z); }

        /// <summary>A round edge; deeper at the top, like the hood over real instruments.</summary>
        private static void Rim(Shape s, List<Vector2> unit, Vector2 c, float r, float width, float hood)
        {
            for (int i = 0; i < unit.Count; i++)
            {
                Vector2 a = unit[i], b = unit[(i + 1) % unit.Count];
                Border(s, c + a * r, c + b * r, c + a * (r + width), c + b * (r + width), c,
                    Mathf.Lerp(0.006f, hood, (a.y + 1f) / 2f), Mathf.Lerp(0.006f, hood, (b.y + 1f) / 2f));
            }
        }

        private static void Border(Shape s, Vector2 a, Vector2 b, Vector2 A, Vector2 B, Vector2 c, float ha, float hb)
        {
            Vector2 n = (a + b) / 2f - c;
            s.Quad(At(a, -ha), At(b, -hb), At(B, -hb), At(A, -ha), Vector3.back);
            s.Quad(At(a, 0f), At(b, 0f), At(b, -hb), At(a, -ha), -n);
            s.Quad(At(A, 0f), At(B, 0f), At(B, -hb), At(A, -ha), n);
        }

        private class Shape
        {
            private readonly List<Vector3> pos = new List<Vector3>();
            private readonly List<int> tri = new List<int>();

            internal void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing) { Tri(a, b, c, facing); Tri(a, c, d, facing); }

            internal void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 facing)
            {
                bool ok = Vector3.Dot(Vector3.Cross(b - a, c - a), facing) > 0f;
                int n = pos.Count;
                pos.Add(a); pos.Add(ok ? b : c); pos.Add(ok ? c : b);
                tri.Add(n); tri.Add(n + 1); tri.Add(n + 2);
            }

            internal Mesh Finish()
            {
                Mesh m = new Mesh { name = "VPS_Console", hideFlags = HideFlags.HideAndDontSave };
                m.SetVertices(pos);
                m.SetUVs(0, new Vector2[pos.Count]);
                m.SetTriangles(tri, 0);
                m.RecalculateNormals();
                m.RecalculateBounds();
                Vector4[] tangents = new Vector4[pos.Count];
                for (int i = 0; i < tangents.Length; i++) tangents[i] = new Vector4(1f, 0f, 0f, 1f);
                m.tangents = tangents;
                return m;
            }
        }
    }
}
