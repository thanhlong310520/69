using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Đồ trang trí Noel low-poly sinh bằng code + tự rải lên map.
/// Menu: Raccoon/Christmas Decor.
/// AutoRun (file AutoRun.task): ChristmasDecorTool.RunAll | ChristmasDecorTool.GenerateModels | ChristmasDecorTool.ClearFromMap
/// </summary>
public class ChristmasDecorTool : EditorWindow
{
    const string Root = "Assets/1_MyAssets/Models/Christmas";
    const string MeshDir = Root + "/Meshes";
    const string MatDir = Root + "/Materials";
    const string PrefabDir = Root + "/Prefabs";
    const string ScenePath = "Assets/1_MyAssets/Scenes/Movement.unity";
    const string MapName = "Map RC 69 ver 3";
    const string DecorRootName = "ChristmasDecor";
    const int GroundLayer = 6;

    // ---- cấu hình rải ----
    static float roadHalfWidth = 7f;     // nửa bề rộng đường chính (x quanh 0) – để trống
    static float eggKeepOut = 3.5f;      // khoảng cách tối thiểu tới vị trí trứng
    static int fillTrees = 40;           // số cây thông rải thêm ngẫu nhiên
    static int snowPatches = 45;         // số mảng tuyết
    static int seed = 2026;

    [MenuItem("Raccoon/Christmas Decor", priority = 50)]
    static void Open() => GetWindow<ChristmasDecorTool>(false, "Christmas Decor").Show();

    void OnGUI()
    {
        EditorGUILayout.HelpBox("1) Tạo model: sinh mesh/material/prefab vào " + Root +
                                "\n2) Gắn vào map: rải lên scene Movement (raycast mặt đất, tránh trứng/boss/shop).\n" +
                                "Scene được lưu sau khi gắn. Có thể Undo/xoá bằng nút Xoá.", MessageType.Info);
        roadHalfWidth = EditorGUILayout.FloatField("Nửa bề rộng đường", roadHalfWidth);
        eggKeepOut = EditorGUILayout.FloatField("Cách vị trí trứng", eggKeepOut);
        fillTrees = EditorGUILayout.IntField("Cây thông rải thêm", fillTrees);
        snowPatches = EditorGUILayout.IntField("Mảng tuyết", snowPatches);
        seed = EditorGUILayout.IntField("Seed ngẫu nhiên", seed);
        GUILayout.Space(8);
        if (GUILayout.Button("1. Tạo model (prefab)", GUILayout.Height(30))) Debug.Log(GenerateModels());
        if (GUILayout.Button("2. Gắn vào map", GUILayout.Height(30))) Debug.Log(PlaceInMap());
        if (GUILayout.Button("Xoá đồ trang trí khỏi map")) Debug.Log(ClearFromMap());
        if (GUILayout.Button("Mở thư mục prefab"))
        {
            var f = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(PrefabDir);
            if (f) { Selection.activeObject = f; EditorGUIUtility.PingObject(f); }
        }
    }

    public static string RunAll() => GenerateModels() + "\n" + PlaceInMap();

    // =====================================================================
    // MESH BUILDER (flat-shaded, mỗi màu = 1 submesh)
    // =====================================================================
    class MB
    {
        public readonly List<Vector3> V = new List<Vector3>();
        public readonly List<Vector3> N = new List<Vector3>();
        public readonly List<List<int>> T = new List<List<int>>();
        public readonly List<string> Mats = new List<string>();

        int Slot(string mat)
        {
            int i = Mats.IndexOf(mat);
            if (i >= 0) return i;
            Mats.Add(mat);
            T.Add(new List<int>());
            return Mats.Count - 1;
        }

        public void Tri(Matrix4x4 m, Vector3 a, Vector3 b, Vector3 c, Vector3 outward, string mat)
        {
            a = m.MultiplyPoint3x4(a); b = m.MultiplyPoint3x4(b); c = m.MultiplyPoint3x4(c);
            var o = m.MultiplyVector(outward);
            var n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) return;
            if (Vector3.Dot(n, o) < 0) { var t = b; b = c; c = t; n = -n; }
            n.Normalize();
            var list = T[Slot(mat)];
            int i = V.Count;
            V.Add(a); V.Add(b); V.Add(c);
            N.Add(n); N.Add(n); N.Add(n);
            list.Add(i); list.Add(i + 1); list.Add(i + 2);
        }

        public void Quad(Matrix4x4 m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, string mat)
        {
            Tri(m, a, b, c, outward, mat);
            Tri(m, a, c, d, outward, mat);
        }

        // Trụ/nón: đáy tại y=0, đỉnh tại y=h
        public void Cylinder(Matrix4x4 m, float r0, float r1, float h, int seg, string mat, bool caps = true)
        {
            for (int i = 0; i < seg; i++)
            {
                float a0 = i * Mathf.PI * 2 / seg, a1 = (i + 1) * Mathf.PI * 2 / seg, am = (a0 + a1) * 0.5f;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                Vector3 outw = new Vector3(Mathf.Cos(am), 0, Mathf.Sin(am));
                Vector3 b0 = d0 * r0, b1 = d1 * r0, t0 = d0 * r1 + Vector3.up * h, t1 = d1 * r1 + Vector3.up * h;
                if (r1 <= 0) Tri(m, b0, b1, Vector3.up * h, outw, mat);
                else if (r0 <= 0) Tri(m, Vector3.zero, t1, t0, outw, mat);
                else Quad(m, b0, b1, t1, t0, outw, mat);
                if (caps && r0 > 0) Tri(m, Vector3.zero, b0, b1, Vector3.down, mat);
                if (caps && r1 > 0) Tri(m, Vector3.up * h, t0, t1, Vector3.up, mat);
            }
        }

        public void Sphere(Matrix4x4 m, float r, int lat, int lon, string mat)
        {
            Vector3 P(int i, int j)
            {
                float th = Mathf.PI * i / lat, ph = Mathf.PI * 2 * j / lon;
                return new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph)) * r;
            }
            for (int i = 0; i < lat; i++)
                for (int j = 0; j < lon; j++)
                {
                    Vector3 a = P(i, j), b = P(i, j + 1), c = P(i + 1, j + 1), d = P(i + 1, j);
                    Quad(m, a, b, c, d, (a + b + c + d) * 0.25f, mat);
                }
        }

        public void Box(Matrix4x4 m, Vector3 size, string mat)
        {
            Vector3 h = size * 0.5f;
            Vector3 C(int x, int y, int z) => new Vector3(x * h.x, y * h.y, z * h.z);
            Quad(m, C(-1, -1, 1), C(1, -1, 1), C(1, 1, 1), C(-1, 1, 1), Vector3.forward, mat);
            Quad(m, C(-1, -1, -1), C(1, -1, -1), C(1, 1, -1), C(-1, 1, -1), Vector3.back, mat);
            Quad(m, C(1, -1, -1), C(1, -1, 1), C(1, 1, 1), C(1, 1, -1), Vector3.right, mat);
            Quad(m, C(-1, -1, -1), C(-1, -1, 1), C(-1, 1, 1), C(-1, 1, -1), Vector3.left, mat);
            Quad(m, C(-1, 1, -1), C(1, 1, -1), C(1, 1, 1), C(-1, 1, 1), Vector3.up, mat);
            Quad(m, C(-1, -1, -1), C(1, -1, -1), C(1, -1, 1), C(-1, -1, 1), Vector3.down, mat);
        }

        // Vòng xuyến nằm trong mặt phẳng XZ
        public void Torus(Matrix4x4 m, float R, float r, int segU, int segV, string mat)
        {
            Vector3 P(int i, int j)
            {
                float u = Mathf.PI * 2 * i / segU, v = Mathf.PI * 2 * j / segV;
                return new Vector3((R + r * Mathf.Cos(v)) * Mathf.Cos(u), r * Mathf.Sin(v), (R + r * Mathf.Cos(v)) * Mathf.Sin(u));
            }
            for (int i = 0; i < segU; i++)
                for (int j = 0; j < segV; j++)
                {
                    float um = Mathf.PI * 2 * (i + 0.5f) / segU;
                    Vector3 ring = new Vector3(Mathf.Cos(um), 0, Mathf.Sin(um)) * R;
                    Vector3 a = P(i, j), b = P(i + 1, j), c = P(i + 1, j + 1), d = P(i, j + 1);
                    Quad(m, a, b, c, d, (a + b + c + d) * 0.25f - ring, mat);
                }
        }

        // Ống chạy theo đường cong; matOf(i) = màu đoạn i
        public void Tube(Matrix4x4 m, IList<Vector3> pts, float r, int seg, Func<int, string> matOf, bool caps = true)
        {
            int n = pts.Count;
            var rings = new Vector3[n][];
            Vector3 prevNormal = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                Vector3 t = (pts[Mathf.Min(i + 1, n - 1)] - pts[Mathf.Max(i - 1, 0)]).normalized;
                Vector3 nor;
                if (i == 0)
                {
                    nor = Vector3.Cross(t, Mathf.Abs(t.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                }
                else
                {
                    nor = (prevNormal - Vector3.Dot(prevNormal, t) * t).normalized;
                }
                prevNormal = nor;
                Vector3 bin = Vector3.Cross(t, nor);
                rings[i] = new Vector3[seg];
                for (int k = 0; k < seg; k++)
                {
                    float a = Mathf.PI * 2 * k / seg;
                    rings[i][k] = pts[i] + (nor * Mathf.Cos(a) + bin * Mathf.Sin(a)) * r;
                }
            }
            for (int i = 0; i < n - 1; i++)
            {
                string mat = matOf(i);
                Vector3 mid = (pts[i] + pts[i + 1]) * 0.5f;
                for (int k = 0; k < seg; k++)
                {
                    int k1 = (k + 1) % seg;
                    Vector3 a = rings[i][k], b = rings[i][k1], c = rings[i + 1][k1], d = rings[i + 1][k];
                    Quad(m, a, b, c, d, (a + b + c + d) * 0.25f - mid, mat);
                }
            }
            if (!caps) return;
            Vector3 t0 = (pts[0] - pts[1]).normalized, tn = (pts[n - 1] - pts[n - 2]).normalized;
            for (int k = 0; k < seg; k++)
            {
                int k1 = (k + 1) % seg;
                Tri(m, pts[0], rings[0][k], rings[0][k1], t0, matOf(0));
                Tri(m, pts[n - 1], rings[n - 1][k], rings[n - 1][k1], tn, matOf(n - 2));
            }
        }

        // Ngôi sao 5 cánh phồng, nằm trong mặt XY
        public void Star(Matrix4x4 m, float R, float rIn, float thick, string mat)
        {
            var p = new Vector3[10];
            for (int i = 0; i < 10; i++)
            {
                float a = Mathf.PI / 2 + i * Mathf.PI / 5;
                float rr = i % 2 == 0 ? R : rIn;
                p[i] = new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, 0);
            }
            Vector3 f = new Vector3(0, 0, -thick), bk = new Vector3(0, 0, thick);
            for (int i = 0; i < 10; i++)
            {
                int j = (i + 1) % 10;
                Tri(m, f, p[i], p[j], Vector3.back, mat);
                Tri(m, bk, p[i], p[j], Vector3.forward, mat);
            }
        }

        // Mảng phẳng méo (tuyết)
        public void Blob(Matrix4x4 m, float rMin, float rMax, float h, int seg, System.Random rnd, string mat)
        {
            var p = new Vector3[seg];
            for (int i = 0; i < seg; i++)
            {
                float a = Mathf.PI * 2 * i / seg;
                float rr = Mathf.Lerp(rMin, rMax, (float)rnd.NextDouble());
                p[i] = new Vector3(Mathf.Cos(a) * rr, 0, Mathf.Sin(a) * rr);
            }
            Vector3 top = Vector3.up * h;
            for (int i = 0; i < seg; i++)
            {
                int j = (i + 1) % seg;
                Vector3 a = p[i] * 0.85f + top, b = p[j] * 0.85f + top;
                Tri(m, top, a, b, Vector3.up, mat);
                Quad(m, p[i], p[j], b, a, (p[i] + p[j]).normalized + Vector3.up * 0.5f, mat);
            }
        }
    }

    static Matrix4x4 M(Vector3 pos, Vector3 euler = default, Vector3? scale = null)
        => Matrix4x4.TRS(pos, Quaternion.Euler(euler), scale ?? Vector3.one);
    static Matrix4x4 M(float x, float y, float z) => Matrix4x4.Translate(new Vector3(x, y, z));

    static readonly string[] BulbMats = { "BulbRed", "BulbYellow", "BulbGreen", "BulbBlue" };
    static readonly string[] BaubleMats = { "Red", "Gold", "Blue", "Silver" };

    // =====================================================================
    // MODELS (đơn vị mét, mặt trước hướng +Z)
    // =====================================================================
    static void Gift(MB b, Matrix4x4 m, Vector3 s, string box, string rib)
    {
        b.Box(m * M(0, s.y / 2, 0), s, box);
        float w = Mathf.Min(s.x, s.z) * 0.16f;
        b.Box(m * M(0, s.y / 2, 0), new Vector3(s.x + 0.02f, s.y + 0.02f, w), rib);
        b.Box(m * M(0, s.y / 2, 0), new Vector3(w, s.y + 0.02f, s.z + 0.02f), rib);
        float k = Mathf.Min(s.x, s.z);
        b.Sphere(m * M(new Vector3(-k * 0.13f, s.y + k * 0.05f, 0), new Vector3(0, 0, 25), new Vector3(k * 0.32f, k * 0.16f, k * 0.16f)), 0.5f, 4, 6, rib);
        b.Sphere(m * M(new Vector3(k * 0.13f, s.y + k * 0.05f, 0), new Vector3(0, 0, -25), new Vector3(k * 0.32f, k * 0.16f, k * 0.16f)), 0.5f, 4, 6, rib);
        b.Sphere(m * M(new Vector3(0, s.y + k * 0.04f, 0), default, Vector3.one * k * 0.12f), 0.5f, 3, 6, rib);
    }

    static MB BigTree()
    {
        var b = new MB();
        b.Cylinder(Matrix4x4.identity, 0.4f, 0.32f, 1.1f, 8, "Brown");
        b.Cylinder(Matrix4x4.identity, 1.7f, 1.7f, 0.06f, 14, "Red");
        float[] baseY = { 0.8f, 2.1f, 3.3f, 4.4f }, R = { 2.7f, 2.2f, 1.7f, 1.2f }, H = { 2.3f, 2.1f, 1.9f, 1.9f };
        for (int i = 0; i < 4; i++) b.Cylinder(M(0, baseY[i], 0), R[i], 0, H[i], 10, "Green");
        float top = baseY[3] + H[3];
        b.Star(M(0, top + 0.4f, 0), 0.65f, 0.28f, 0.18f, "StarGlow");

        float RadiusAt(float y)
        {
            float best = 0;
            for (int i = 0; i < 4; i++)
                if (y >= baseY[i] && y <= baseY[i] + H[i]) best = Mathf.Max(best, R[i] * (1 - (y - baseY[i]) / H[i]));
            return best;
        }
        int bi = 0;
        for (int i = 0; i < 4; i++)
        {
            int count = 8 - i;
            float y = baseY[i] + 0.35f, rr = RadiusAt(y) + 0.06f;
            for (int k = 0; k < count; k++)
            {
                float a = (k + i * 0.5f) / count * Mathf.PI * 2;
                b.Sphere(M(new Vector3(Mathf.Cos(a) * rr, y - 0.12f, Mathf.Sin(a) * rr)), 0.2f, 4, 6, BaubleMats[bi++ % 4]);
            }
        }
        for (int k = 0; k < 40; k++)
        {
            float t = k / 39f, y = 1.3f + t * 4.6f, a = t * Mathf.PI * 2 * 3.3f;
            float rr = RadiusAt(y) + 0.05f;
            b.Sphere(M(new Vector3(Mathf.Cos(a) * rr, y, Mathf.Sin(a) * rr)), 0.1f, 3, 5, BulbMats[k % 4]);
        }
        Gift(b, M(new Vector3(1.2f, 0.06f, 1.1f), new Vector3(0, 20, 0)), new Vector3(0.7f, 0.6f, 0.7f), "Red", "Gold");
        Gift(b, M(new Vector3(-1.3f, 0.06f, 0.9f), new Vector3(0, -15, 0)), new Vector3(0.6f, 0.75f, 0.6f), "Blue", "Silver");
        Gift(b, M(new Vector3(0.1f, 0.06f, 1.5f), new Vector3(0, 40, 0)), new Vector3(0.5f, 0.45f, 0.5f), "Green", "Red");
        Gift(b, M(new Vector3(-0.6f, 0.06f, -1.4f), new Vector3(0, 10, 0)), new Vector3(0.65f, 0.5f, 0.65f), "Purple", "Gold");
        return b;
    }

    static MB SnowyPine()
    {
        var b = new MB();
        b.Cylinder(Matrix4x4.identity, 0.26f, 0.2f, 0.7f, 6, "Brown");
        b.Blob(Matrix4x4.identity, 1.0f, 1.4f, 0.08f, 10, new System.Random(7), "Snow");
        float[] baseY = { 0.5f, 1.5f, 2.4f }, R = { 1.6f, 1.25f, 0.9f }, H = { 1.8f, 1.6f, 1.5f };
        for (int i = 0; i < 3; i++)
        {
            b.Cylinder(M(new Vector3(0, baseY[i], 0), new Vector3(0, i * 20, 0)), R[i], 0, H[i], 8, "DarkGreen");
            float capBase = baseY[i] + H[i] * 0.52f;
            b.Cylinder(M(new Vector3(0, capBase + 0.04f, 0), new Vector3(0, i * 20, 0)), R[i] * 0.48f * 1.08f, 0, H[i] * 0.48f + 0.02f, 8, "Snow");
        }
        return b;
    }

    static MB Snowman()
    {
        var b = new MB();
        b.Blob(Matrix4x4.identity, 0.85f, 1.1f, 0.1f, 10, new System.Random(3), "Snow");
        b.Sphere(M(0, 0.62f, 0), 0.7f, 7, 10, "Snow");
        b.Sphere(M(0, 1.55f, 0), 0.5f, 6, 9, "Snow");
        b.Sphere(M(0, 2.2f, 0), 0.36f, 6, 8, "Snow");
        // mắt, mũi, miệng
        b.Sphere(M(-0.12f, 2.29f, 0.31f), 0.05f, 3, 5, "Black");
        b.Sphere(M(0.12f, 2.29f, 0.31f), 0.05f, 3, 5, "Black");
        b.Cylinder(M(new Vector3(0, 2.2f, 0.3f), new Vector3(90, 0, 0)), 0.065f, 0, 0.38f, 6, "Orange");
        for (int i = 0; i < 5; i++)
        {
            float a = Mathf.Lerp(-0.5f, 0.5f, i / 4f);
            b.Sphere(M(Mathf.Sin(a) * 0.16f, 2.08f - Mathf.Cos(a) * 0.03f + 0.03f, 0.31f), 0.03f, 3, 4, "Black");
        }
        // nút áo
        for (int i = 0; i < 3; i++) b.Sphere(M(0, 1.38f + i * 0.17f, 0.47f - Mathf.Abs(i - 1) * 0.03f), 0.055f, 3, 5, "Black");
        // khăn
        b.Torus(M(0, 1.93f, 0), 0.33f, 0.08f, 12, 5, "Red");
        b.Box(M(new Vector3(0.2f, 1.72f, 0.3f), new Vector3(10, 0, -12)), new Vector3(0.14f, 0.38f, 0.06f), "Red");
        // mũ
        b.Cylinder(M(0, 2.47f, 0), 0.42f, 0.42f, 0.05f, 10, "Black");
        b.Cylinder(M(0, 2.5f, 0), 0.27f, 0.27f, 0.45f, 10, "Black");
        b.Cylinder(M(0, 2.54f, 0), 0.28f, 0.28f, 0.09f, 10, "Red");
        // tay
        b.Cylinder(M(new Vector3(0.42f, 1.6f, 0), new Vector3(0, 0, -60)), 0.04f, 0.03f, 0.85f, 5, "Brown");
        b.Cylinder(M(new Vector3(-0.42f, 1.6f, 0), new Vector3(0, 0, 60)), 0.04f, 0.03f, 0.85f, 5, "Brown");
        b.Cylinder(M(new Vector3(0.88f, 1.88f, 0), new Vector3(0, 0, -15)), 0.025f, 0.02f, 0.25f, 4, "Brown");
        b.Cylinder(M(new Vector3(-0.88f, 1.88f, 0), new Vector3(0, 0, 15)), 0.025f, 0.02f, 0.25f, 4, "Brown");
        return b;
    }

    static MB GiftBox(string box, string rib, float size)
    {
        var b = new MB();
        Gift(b, Matrix4x4.identity, new Vector3(size, size * 0.85f, size), box, rib);
        return b;
    }

    static MB GiftPile()
    {
        var b = new MB();
        Gift(b, M(new Vector3(0, 0, 0), new Vector3(0, 10, 0)), new Vector3(0.9f, 0.75f, 0.9f), "Red", "Gold");
        Gift(b, M(new Vector3(0.95f, 0, 0.2f), new Vector3(0, -20, 0)), new Vector3(0.7f, 0.55f, 0.7f), "Green", "Red");
        Gift(b, M(new Vector3(-0.85f, 0, 0.35f), new Vector3(0, 30, 0)), new Vector3(0.65f, 0.8f, 0.65f), "Blue", "Silver");
        Gift(b, M(new Vector3(0.3f, 0, 0.95f), new Vector3(0, 45, 0)), new Vector3(0.5f, 0.45f, 0.5f), "Purple", "Gold");
        Gift(b, M(new Vector3(0.05f, 0.75f, -0.05f), new Vector3(0, 35, 0)), new Vector3(0.5f, 0.42f, 0.5f), "Gold", "Red");
        Gift(b, M(new Vector3(-0.5f, 0, -0.8f), new Vector3(0, -40, 0)), new Vector3(0.55f, 0.5f, 0.55f), "Silver", "Blue");
        return b;
    }

    static MB CandyCane()
    {
        var b = new MB();
        var pts = new List<Vector3>();
        for (int i = 0; i <= 12; i++) pts.Add(new Vector3(0, i * 0.15f, 0));
        for (int a = 165; a >= 0; a -= 15)
        {
            float r = a * Mathf.Deg2Rad;
            pts.Add(new Vector3(0.4f + Mathf.Cos(r) * 0.4f, 1.8f + Mathf.Sin(r) * 0.4f, 0));
        }
        pts.Add(new Vector3(0.8f, 1.62f, 0));
        b.Tube(M(Vector3.zero, default, Vector3.one * 1.3f), pts, 0.1f, 8, i => i % 2 == 0 ? "Red" : "White");
        b.Sphere(M(Vector3.zero, default, new Vector3(0.55f, 0.14f, 0.55f)), 1f, 4, 8, "Snow");
        // nơ xanh
        b.Sphere(M(new Vector3(-0.13f, 1.95f, 0.1f), new Vector3(0, 0, 25), new Vector3(0.22f, 0.11f, 0.08f)), 1f, 3, 6, "Green");
        b.Sphere(M(new Vector3(0.13f, 1.95f, 0.1f), new Vector3(0, 0, -25), new Vector3(0.22f, 0.11f, 0.08f)), 1f, 3, 6, "Green");
        return b;
    }

    static MB LampPost()
    {
        var b = new MB();
        b.Cylinder(Matrix4x4.identity, 0.3f, 0.24f, 0.4f, 8, "Iron");
        b.Cylinder(M(0, 0.4f, 0), 0.09f, 0.09f, 3.35f, 8, "Iron");
        // sọc kẹo quấn cột
        var sp = new List<Vector3>();
        for (int i = 0; i <= 80; i++)
        {
            float t = i / 80f, a = t * Mathf.PI * 2 * 6;
            sp.Add(new Vector3(Mathf.Cos(a) * 0.1f, 0.5f + t * 3.1f, Mathf.Sin(a) * 0.1f));
        }
        b.Tube(Matrix4x4.identity, sp, 0.028f, 5, i => "Red");
        // đèn lồng
        b.Box(M(0, 3.77f, 0), new Vector3(0.56f, 0.08f, 0.56f), "Iron");
        b.Box(M(0, 4.06f, 0), new Vector3(0.4f, 0.5f, 0.4f), "LampGlow");
        for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
                b.Box(M(x * 0.22f, 4.06f, z * 0.22f), new Vector3(0.05f, 0.52f, 0.05f), "Iron");
        b.Cylinder(M(new Vector3(0, 4.31f, 0), new Vector3(0, 45, 0)), 0.45f, 0, 0.35f, 4, "Iron");
        b.Cylinder(M(new Vector3(0, 4.43f, 0), new Vector3(0, 45, 0)), 0.31f, 0, 0.25f, 4, "Snow");
        b.Sphere(M(0, 4.72f, 0), 0.06f, 3, 5, "Gold");
        // vòng nguyệt quế
        b.Torus(M(new Vector3(0, 2.7f, 0.12f), new Vector3(90, 0, 0)), 0.32f, 0.09f, 12, 5, "DarkGreen");
        for (int i = 0; i < 7; i++)
        {
            float a = i * Mathf.PI * 2 / 7 + 0.3f;
            b.Sphere(M(Mathf.Cos(a) * 0.32f, 2.7f + Mathf.Sin(a) * 0.32f, 0.2f), 0.05f, 3, 5, "Red");
        }
        b.Sphere(M(new Vector3(-0.1f, 2.36f, 0.22f), new Vector3(0, 0, 25), new Vector3(0.18f, 0.09f, 0.07f)), 1f, 3, 6, "Red");
        b.Sphere(M(new Vector3(0.1f, 2.36f, 0.22f), new Vector3(0, 0, -25), new Vector3(0.18f, 0.09f, 0.07f)), 1f, 3, 6, "Red");
        return b;
    }

    static MB Sleigh()
    {
        var b = new MB();
        foreach (float sx in new[] { -0.65f, 0.65f })
        {
            var pts = new List<Vector3> { new Vector3(sx, 0.22f, -1.5f), new Vector3(sx, 0.08f, -1.3f) };
            for (int i = 0; i <= 5; i++) pts.Add(new Vector3(sx, 0.08f, Mathf.Lerp(-1.1f, 1.1f, i / 5f)));
            for (int a = -70; a <= 90; a += 20)
            {
                float r = a * Mathf.Deg2Rad;
                pts.Add(new Vector3(sx, 0.45f + Mathf.Sin(r) * 0.37f, 1.1f + Mathf.Cos(r) * 0.37f));
            }
            pts.Add(new Vector3(sx, 0.78f, 0.9f));
            b.Tube(Matrix4x4.identity, pts, 0.05f, 6, i => "Gold");
            b.Cylinder(M(sx, 0.08f, -0.9f), 0.04f, 0.04f, 0.32f, 5, "Gold");
            b.Cylinder(M(sx, 0.08f, 0.7f), 0.04f, 0.04f, 0.32f, 5, "Gold");
        }
        b.Box(M(0, 0.6f, -0.1f), new Vector3(1.5f, 0.5f, 2.2f), "Red");
        b.Box(M(new Vector3(0, 0.9f, 1.0f), new Vector3(-25, 0, 0)), new Vector3(1.5f, 0.6f, 0.15f), "Red");
        b.Box(M(0.74f, 0.98f, -0.2f), new Vector3(0.08f, 0.3f, 2.0f), "Red");
        b.Box(M(-0.74f, 0.98f, -0.2f), new Vector3(0.08f, 0.3f, 2.0f), "Red");
        b.Box(M(0, 1.25f, -1.1f), new Vector3(1.5f, 0.9f, 0.2f), "Red");
        b.Box(M(0, 1.72f, -1.1f), new Vector3(1.56f, 0.08f, 0.26f), "Gold");
        b.Box(M(0.76f, 1.15f, -0.2f), new Vector3(0.06f, 0.06f, 2.05f), "Gold");
        b.Box(M(-0.76f, 1.15f, -0.2f), new Vector3(0.06f, 0.06f, 2.05f), "Gold");
        b.Box(M(0, 0.92f, -0.72f), new Vector3(1.3f, 0.14f, 0.6f), "DarkGreen");
        Gift(b, M(new Vector3(0.3f, 0.85f, 0.15f), new Vector3(0, 15, 0)), new Vector3(0.5f, 0.45f, 0.5f), "Green", "Red");
        Gift(b, M(new Vector3(-0.32f, 0.85f, 0.25f), new Vector3(0, -20, 0)), new Vector3(0.55f, 0.6f, 0.55f), "Blue", "Gold");
        Gift(b, M(new Vector3(0, 0.85f, 0.65f), new Vector3(0, 40, 0)), new Vector3(0.4f, 0.35f, 0.4f), "Purple", "Silver");
        return b;
    }

    static MB LightArch()
    {
        var b = new MB();
        var pts = new List<Vector3>();
        for (int d = 180; d >= 0; d -= 6)
        {
            float r = d * Mathf.Deg2Rad;
            pts.Add(new Vector3(Mathf.Cos(r) * 5f, Mathf.Sin(r) * 6f, 0));
        }
        b.Tube(Matrix4x4.identity, pts, 0.2f, 8, i => i % 2 == 0 ? "Red" : "White");
        for (int i = 1; i < pts.Count - 1; i += 2)
        {
            Vector3 p = pts[i];
            b.Sphere(M(p.x, p.y, -0.22f), 0.15f, 3, 6, BulbMats[(i / 2) % 4]);
            b.Sphere(M(p.x, p.y, 0.22f), 0.15f, 3, 6, BulbMats[(i / 2 + 2) % 4]);
        }
        b.Star(M(0, 6.65f, 0), 0.75f, 0.32f, 0.2f, "StarGlow");
        foreach (float x in new[] { -5f, 5f })
        {
            b.Cylinder(M(x, 0, 0), 0.5f, 0.45f, 0.45f, 8, "Green");
            b.Cylinder(M(x, 0.45f, 0), 0.47f, 0.2f, 0.18f, 8, "Snow");
        }
        return b;
    }

    static MB SnowPatch(int variant)
    {
        var b = new MB();
        b.Blob(Matrix4x4.identity, 1.3f, 2.1f, 0.05f, 12, new System.Random(100 + variant), "Snow");
        return b;
    }

    // =====================================================================
    // MATERIALS
    // =====================================================================
    struct MatDef { public Color c; public float emit, smooth, metal; }
    static MatDef D(float r, float g, float b, float smooth = 0.2f, float emit = 0, float metal = 0)
        => new MatDef { c = new Color(r, g, b), smooth = smooth, emit = emit, metal = metal };

    static readonly Dictionary<string, MatDef> Palette = new Dictionary<string, MatDef>
    {
        { "Green", D(0.16f, 0.52f, 0.24f, 0.15f) },
        { "DarkGreen", D(0.09f, 0.33f, 0.17f, 0.1f) },
        { "Brown", D(0.42f, 0.26f, 0.14f, 0.1f) },
        { "Snow", D(0.94f, 0.97f, 1f, 0.35f) },
        { "White", D(1f, 1f, 1f, 0.5f) },
        { "Red", D(0.85f, 0.1f, 0.13f, 0.5f) },
        { "Gold", D(1f, 0.76f, 0.2f, 0.65f, 0, 0.5f) },
        { "Silver", D(0.85f, 0.88f, 0.92f, 0.7f, 0, 0.5f) },
        { "Blue", D(0.15f, 0.38f, 0.9f, 0.5f) },
        { "Purple", D(0.55f, 0.22f, 0.75f, 0.5f) },
        { "Black", D(0.05f, 0.05f, 0.06f, 0.3f) },
        { "Orange", D(1f, 0.5f, 0.1f, 0.3f) },
        { "Iron", D(0.14f, 0.16f, 0.2f, 0.4f, 0, 0.3f) },
        { "StarGlow", D(1f, 0.86f, 0.3f, 0.6f, 1.6f) },
        { "LampGlow", D(1f, 0.85f, 0.55f, 0.3f, 1.3f) },
        { "BulbRed", D(1f, 0.2f, 0.2f, 0.5f, 1.5f) },
        { "BulbYellow", D(1f, 0.85f, 0.25f, 0.5f, 1.5f) },
        { "BulbGreen", D(0.25f, 1f, 0.35f, 0.5f, 1.5f) },
        { "BulbBlue", D(0.3f, 0.5f, 1f, 0.5f, 1.5f) },
    };

    static T SaveAsset<T>(T obj, string path) where T : UnityEngine.Object
    {
        var existing = AssetDatabase.LoadAssetAtPath<T>(path);
        if (existing != null)
        {
            EditorUtility.CopySerialized(obj, existing);
            EditorUtility.SetDirty(existing);
            UnityEngine.Object.DestroyImmediate(obj);
            return existing;
        }
        AssetDatabase.CreateAsset(obj, path);
        return obj;
    }

    static Material GetMat(string name, Dictionary<string, Material> cache)
    {
        if (cache.TryGetValue(name, out var m)) return m;
        var d = Palette[name];
        var mat = new Material(Shader.Find("Standard")) { name = "Xmas_" + name };
        mat.SetColor("_Color", d.c);
        mat.SetFloat("_Glossiness", d.smooth);
        mat.SetFloat("_Metallic", d.metal);
        if (d.emit > 0)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", d.c * d.emit);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        mat.enableInstancing = true;
        m = SaveAsset(mat, $"{MatDir}/Xmas_{name}.mat");
        cache[name] = m;
        return m;
    }

    static readonly (string name, Func<MB> build)[] Models =
    {
        ("Xmas_BigTree", BigTree),
        ("Xmas_SnowyPine", SnowyPine),
        ("Xmas_Snowman", Snowman),
        ("Xmas_GiftRed", () => GiftBox("Red", "Gold", 0.8f)),
        ("Xmas_GiftGreen", () => GiftBox("Green", "Red", 0.7f)),
        ("Xmas_GiftBlue", () => GiftBox("Blue", "Silver", 0.75f)),
        ("Xmas_GiftPurple", () => GiftBox("Purple", "Gold", 0.65f)),
        ("Xmas_GiftPile", GiftPile),
        ("Xmas_CandyCane", CandyCane),
        ("Xmas_LampPost", LampPost),
        ("Xmas_Sleigh", Sleigh),
        ("Xmas_LightArch", LightArch),
        ("Xmas_SnowPatchA", () => SnowPatch(0)),
        ("Xmas_SnowPatchB", () => SnowPatch(1)),
    };

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    public static string GenerateModels()
    {
        EnsureFolder(MeshDir); EnsureFolder(MatDir); EnsureFolder(PrefabDir);
        var sb = new StringBuilder("== Tạo model Noel ==\n");
        var cache = new Dictionary<string, Material>();
        foreach (var (name, build) in Models)
        {
            var b = build();
            var mesh = new Mesh { name = name };
            if (b.V.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(b.V);
            mesh.SetNormals(b.N);
            mesh.subMeshCount = b.T.Count;
            for (int i = 0; i < b.T.Count; i++) mesh.SetTriangles(b.T[i], i);
            mesh.RecalculateBounds();
            mesh = SaveAsset(mesh, $"{MeshDir}/{name}.asset");

            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = b.Mats.Select(n => GetMat(n, cache)).ToArray();
            mr.shadowCastingMode = name.Contains("SnowPatch") ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabDir}/{name}.prefab");
            UnityEngine.Object.DestroyImmediate(go);
            sb.AppendLine($"  {name}: {b.V.Count / 3} tris, {b.Mats.Count} mats");
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return sb.ToString();
    }

    static GameObject LoadPrefab(string name) => AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/{name}.prefab");

    // =====================================================================
    // RẢI LÊN MAP
    // =====================================================================
    struct Avoid { public Vector3 p; public float r; public Avoid(Vector3 p, float r) { this.p = p; this.r = r; } }

    static Scene OpenMovementScene(out bool openedAdditive)
    {
        openedAdditive = false;
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            var s = SceneManager.GetSceneAt(i);
            if (s.path == ScenePath && s.isLoaded) return s;
        }
        openedAdditive = true; // mở thêm để không đụng scene đang mở (có thể chưa lưu)
        return EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
    }

    static GameObject FindRoot(Scene s, string name) => s.GetRootGameObjects().FirstOrDefault(g => g.name == name);

    public static string ClearFromMap()
    {
        var scene = OpenMovementScene(out bool additive);
        var old = FindRoot(scene, DecorRootName);
        string msg = "Không có " + DecorRootName;
        if (old)
        {
            Undo.DestroyObjectImmediate(old);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            msg = "Đã xoá " + DecorRootName + " khỏi " + scene.name;
        }
        if (additive) EditorSceneManager.CloseScene(scene, true);
        return msg;
    }

    public static string PlaceInMap()
    {
        if (LoadPrefab("Xmas_BigTree") == null) GenerateModels();
        var sb = new StringBuilder("== Gắn đồ Noel vào map ==\n");
        var scene = OpenMovementScene(out bool additive);
        var map = FindRoot(scene, MapName);
        if (!map)
        {
            if (additive) EditorSceneManager.CloseScene(scene, true);
            return "!! Không tìm thấy '" + MapName + "' trong " + ScenePath;
        }

        var old = FindRoot(scene, DecorRootName);
        if (old) UnityEngine.Object.DestroyImmediate(old);

        // collider tạm cho các mesh của map chưa có collider (để phát hiện nhà/cây/vật cản)
        var temps = new List<MeshCollider>();
        var mapCols = new HashSet<Collider>();
        Bounds mapBounds = new Bounds(map.transform.position, Vector3.zero);
        foreach (var mf in map.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            var r = mf.GetComponent<Renderer>();
            if (r) mapBounds.Encapsulate(r.bounds);
            if (mf.GetComponent<Collider>() == null)
            {
                var mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                temps.Add(mc);
            }
        }
        foreach (var c in map.GetComponentsInChildren<Collider>()) mapCols.Add(c);
        Physics.SyncTransforms();

        var root = new GameObject(DecorRootName);
        SceneManager.MoveGameObjectToScene(root, scene);
        root.AddComponent<SeasonalDecor>();
        var counts = new Dictionary<string, int>();

        try
        {
            var rnd = new System.Random(seed);
            float Rand(float a, float b) => Mathf.Lerp(a, b, (float)rnd.NextDouble());

            // --- điểm cần tránh ---
            var avoids = new List<Avoid>();
            var eggPts = new List<Vector3>();
            var zones = new List<(float z, float side, Vector3 boss)>();
            var spawner = FindRoot(scene, "Spawner");
            if (spawner)
            {
                foreach (Transform zone in spawner.transform)
                {
                    var pts = zone.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("pos")).Select(t => t.position).ToList();
                    var boss = zone.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "StayBoss");
                    eggPts.AddRange(pts);
                    foreach (var p in pts) avoids.Add(new Avoid(p, eggKeepOut));
                    if (boss) avoids.Add(new Avoid(boss.position, 6f));
                    if (pts.Count > 0)
                        zones.Add((zone.position.z, Mathf.Sign(pts.Average(p => p.x)), boss ? boss.position : pts[0]));
                }
            }
            zones.Sort((a, b) => a.z.CompareTo(b.z));
            foreach (var n in new[] { "SellShop", "UpgrateShop", "Treamill" })
            {
                var g = FindRoot(scene, n);
                if (g) avoids.Add(new Avoid(g.transform.position, 6f));
            }
            var player = FindRoot(scene, "PlayerController");
            Vector3 start = player ? player.transform.position : Vector3.zero;
            avoids.Add(new Avoid(start, 4f));

            // --- mặt đất ---
            float rayTop = mapBounds.max.y + 10f;
            float groundY = 0;
            var gys = new List<float>();
            foreach (var p in eggPts)
                if (Physics.Raycast(new Vector3(p.x, rayTop, p.z), Vector3.down, out var h, 500f, ~0, QueryTriggerInteraction.Ignore)) gys.Add(h.point.y);
            if (gys.Count > 0) { gys.Sort(); groundY = gys[gys.Count / 2]; }
            sb.AppendLine($"  Mặt đất y≈{groundY:0.00}, {zones.Count} khu trứng, map bounds {mapBounds.min:0} → {mapBounds.max:0}");

            bool Ground(float x, float z, out float y)
            {
                y = 0;
                if (!Physics.Raycast(new Vector3(x, rayTop, z), Vector3.down, out var hit, 500f, ~0, QueryTriggerInteraction.Ignore)) return false;
                y = hit.point.y;
                return mapCols.Contains(hit.collider) && hit.normal.y > 0.85f && Mathf.Abs(y - groundY) < 1.2f;
            }

            var placed = new List<Avoid>();
            bool Valid(Vector3 p, float clear, bool allowRoad, out float y, bool checkPlaced = true)
            {
                y = 0;
                if (!allowRoad && Mathf.Abs(p.x) < roadHalfWidth + clear) return false;
                foreach (var a in avoids) if (Sq(a.p, p) < (a.r + clear) * (a.r + clear)) return false;
                if (checkPlaced) foreach (var a in placed) if (Sq(a.p, p) < (a.r + clear) * (a.r + clear)) return false;
                if (!Ground(p.x, p.z, out y)) return false;
                for (int k = 0; k < 8; k++)
                {
                    float a = k * Mathf.PI / 4;
                    if (!Ground(p.x + Mathf.Cos(a) * clear, p.z + Mathf.Sin(a) * clear, out float yy) || Mathf.Abs(yy - y) > 0.3f) return false;
                }
                return true;
            }

            bool FindSpot(Vector3 target, float search, float clear, bool allowRoad, out Vector3 spot, bool checkPlaced = true)
            {
                const int N = 150;
                for (int k = 0; k < N; k++)
                {
                    float r = search * Mathf.Sqrt(k / (float)N), a = k * 2.39996f;
                    var p = new Vector3(target.x + Mathf.Cos(a) * r, 0, target.z + Mathf.Sin(a) * r);
                    if (Valid(p, clear, allowRoad, out float y, checkPlaced)) { spot = new Vector3(p.x, y, p.z); return true; }
                }
                spot = default;
                return false;
            }

            Transform Group(string n)
            {
                var t = root.transform.Find(n);
                if (t) return t;
                t = new GameObject(n).transform;
                t.SetParent(root.transform, false);
                return t;
            }

            float FaceRoad(Vector3 p) => (p.x > 0 ? -90f : 90f) + Rand(-25f, 25f);

            GameObject Spawn(string prefab, string group, Vector3 pos, float rotY, float scale, float footprint)
            {
                var src = LoadPrefab(prefab);
                if (!src) return null;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(src, scene);
                go.transform.SetParent(Group(group), true);
                go.transform.position = pos;
                go.transform.rotation = Quaternion.Euler(0, rotY, 0);
                go.transform.localScale = Vector3.one * scale;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                if (footprint > 0) placed.Add(new Avoid(pos, footprint * scale));
                counts[prefab] = counts.TryGetValue(prefab, out int c) ? c + 1 : 1;
                return go;
            }

            bool Try(string prefab, string group, Vector3 target, float search, float clear, bool allowRoad, float? rotY = null, float scale = 1f)
            {
                if (!FindSpot(target, search, clear * scale, allowRoad, out var spot)) return false;
                Spawn(prefab, group, spot, rotY ?? FaceRoad(spot), scale, clear);
                return true;
            }

            float zMin = zones.Count > 0 ? zones[0].z : 0, zMax = zones.Count > 0 ? zones[zones.Count - 1].z : 200;

            // 1) Quảng trường khởi đầu
            var plazaTargets = new[] { new Vector3(0, 0, start.z - 14), new Vector3(-10, 0, start.z - 12), new Vector3(10, 0, start.z - 12), new Vector3(0, 0, start.z + 10) };
            Vector3 treePos = start;
            bool tree = false;
            foreach (var t in plazaTargets)
            {
                if (FindSpot(t, 8f, 2.9f, true, out var spot))
                {
                    Spawn("Xmas_BigTree", "Plaza", spot, Rand(0, 360), 1f, 2.9f);
                    treePos = spot; tree = true; break;
                }
            }
            if (!tree) sb.AppendLine("  (!) Không tìm được chỗ trống cho cây thông lớn ở khu khởi đầu");
            Try("Xmas_Sleigh", "Plaza", treePos + new Vector3(6, 0, 1), 6f, 2f, true, Rand(150, 210));
            Try("Xmas_GiftPile", "Plaza", treePos + new Vector3(-5, 0, 2), 5f, 1.3f, true, Rand(0, 360));
            Try("Xmas_Snowman", "Plaza", treePos + new Vector3(-4, 0, -3), 6f, 1.1f, true, Rand(150, 210));
            Try("Xmas_Snowman", "Plaza", treePos + new Vector3(4, 0, -4), 6f, 1.1f, true, Rand(150, 210));
            Try("Xmas_GiftRed", "Plaza", treePos + new Vector3(3, 0, 3.5f), 4f, 0.5f, true, Rand(0, 360));
            Try("Xmas_GiftBlue", "Plaza", treePos + new Vector3(-3, 0, 4), 4f, 0.5f, true, Rand(0, 360));

            // 2) Cổng đèn bắc ngang đường
            var archZs = new List<float> { zMin - 9f };
            for (int i = 1; i + 1 < zones.Count; i += 2) archZs.Add((zones[i].z + zones[i + 1].z) * 0.5f);
            foreach (float z0 in archZs)
            {
                for (int k = 0; k < 7; k++)
                {
                    float z = z0 + (k % 2 == 0 ? 1 : -1) * (k + 1) / 2 * 2f;
                    var c = new Vector3(0, 0, z);
                    if (!Valid(c + Vector3.left * 5, 0.5f, true, out float y1)) continue;
                    if (!Valid(c + Vector3.right * 5, 0.5f, true, out float y2)) continue;
                    if (!Ground(0, z, out _)) continue;
                    Spawn("Xmas_LightArch", "Arches", new Vector3(0, Mathf.Min(y1, y2), z), 0, 1f, 0);
                    placed.Add(new Avoid(c + Vector3.left * 5, 0.6f));
                    placed.Add(new Avoid(c + Vector3.right * 5, 0.6f));
                    break;
                }
            }

            // 3) Đèn đường hai bên
            for (float z = zMin - 15; z <= zMax + 20; z += 24)
                foreach (float s in new[] { -1f, 1f })
                    Try("Xmas_LampPost", "LampPosts", new Vector3(s * (roadHalfWidth + 1.2f), 0, z), 3f, 0.6f, false);

            // 4) Từng khu trứng
            string[] gifts = { "Xmas_GiftRed", "Xmas_GiftGreen", "Xmas_GiftBlue", "Xmas_GiftPurple" };
            int zi = 0;
            foreach (var (z0, s, boss) in zones)
            {
                string g = "Zone_" + (zi + 1);
                Try("Xmas_CandyCane", g, new Vector3(s * (roadHalfWidth + 2.5f), 0, z0 - 8), 3f, 0.6f, false);
                Try("Xmas_CandyCane", g, new Vector3(s * (roadHalfWidth + 2.5f), 0, z0 + 8), 3f, 0.6f, false);
                Try("Xmas_Snowman", g, new Vector3(s * (roadHalfWidth + 4f), 0, z0 - 13), 5f, 1.1f, false);
                Try("Xmas_GiftPile", g, boss + new Vector3(s * 2.5f, 0, 7.5f), 5f, 1.3f, false, Rand(0, 360));
                Try(gifts[zi % 4], g, boss + new Vector3(s * 1f, 0, -7.5f), 4f, 0.5f, false, Rand(0, 360));
                foreach (float d in new[] { -9f, 0f, 9f })
                    Try("Xmas_SnowyPine", g, new Vector3(s * 34f, 0, z0 + d), 5f, 1.7f, false, Rand(0, 360), Rand(0.9f, 1.3f));
                // phía đối diện đường
                Try("Xmas_SnowyPine", g, new Vector3(-s * 20f, 0, z0 - 8), 5f, 1.7f, false, Rand(0, 360), Rand(0.9f, 1.3f));
                Try("Xmas_SnowyPine", g, new Vector3(-s * 22f, 0, z0 + 8), 5f, 1.7f, false, Rand(0, 360), Rand(0.9f, 1.3f));
                Try(zi % 2 == 0 ? "Xmas_Snowman" : "Xmas_GiftPile", g, new Vector3(-s * 15f, 0, z0), 5f, 1.2f, false);
                zi++;
            }

            // 5) Cây thông rải thêm
            int added = 0;
            for (int k = 0; k < fillTrees * 15 && added < fillTrees; k++)
            {
                var p = new Vector3(Rand(mapBounds.min.x, mapBounds.max.x), 0, Rand(mapBounds.min.z, mapBounds.max.z));
                float sc = Rand(0.8f, 1.35f);
                if (Valid(p, 1.7f * sc, false, out float y)) { Spawn("Xmas_SnowyPine", "Pines", new Vector3(p.x, y, p.z), Rand(0, 360), sc, 1.7f); added++; }
            }

            // 6) Mảng tuyết (phẳng, được nằm trên đường, không chặn gì)
            added = 0;
            for (int k = 0; k < snowPatches * 15 && added < snowPatches; k++)
            {
                var p = new Vector3(Rand(mapBounds.min.x, mapBounds.max.x), 0, Rand(mapBounds.min.z, mapBounds.max.z));
                if (eggPts.Any(e => Sq(e, p) < 2.5f * 2.5f)) continue;
                if (!Ground(p.x, p.z, out float y)) continue;
                bool flat = true;
                for (int a = 0; a < 6 && flat; a++)
                    flat = Ground(p.x + Mathf.Cos(a) * 2f, p.z + Mathf.Sin(a) * 2f, out float yy) && Mathf.Abs(yy - y) < 0.15f;
                if (!flat) continue;
                Spawn(added % 2 == 0 ? "Xmas_SnowPatchA" : "Xmas_SnowPatchB", "SnowPatches", new Vector3(p.x, y + 0.01f, p.z), Rand(0, 360), Rand(0.7f, 1.4f), 0);
                added++;
            }
        }
        finally
        {
            foreach (var c in temps) if (c) UnityEngine.Object.DestroyImmediate(c);
            Physics.SyncTransforms();
        }

        foreach (var kv in counts.OrderBy(k => k.Key)) sb.AppendLine($"  {kv.Key}: {kv.Value}");
        sb.AppendLine($"  Tổng: {counts.Values.Sum()} object dưới '{DecorRootName}'");

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        sb.AppendLine("  Đã lưu " + ScenePath);
        if (additive) EditorSceneManager.CloseScene(scene, true);
        else Selection.activeGameObject = root;
        return sb.ToString();
    }

    static float Sq(Vector3 a, Vector3 b) { float dx = a.x - b.x, dz = a.z - b.z; return dx * dx + dz * dz; }
}
