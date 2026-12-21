using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Tạo hiệu ứng tuyết cho scene Movement:
///  - "SnowFall": ParticleSystem tuyết rơi bám theo camera.
///  - "SnowGround": 1 mesh tuyết mỏng phủ các khoảng sàn trống (bake bằng raycast, viền mờ dần sát nhà/vật cản).
/// Cả hai được đặt dưới ChristmasDecor nên tự bật/tắt theo mùa (SeasonalDecor).
/// Chạy lại tool sẽ thay thế bản cũ. Nếu chạy lại "Christmas Decor > Gắn vào map" (xoá ChristmasDecor) thì cần chạy lại tool này.
/// </summary>
public class SnowEffectTool : EditorWindow
{
    const string ScenePath = "Assets/1_MyAssets/Scenes/Movement.unity";
    const string MapName = "Map RC 69 ver 3";
    const string DecorRootName = "ChristmasDecor";
    const string MatDir = "Assets/1_MyAssets/Models/Christmas/Materials";
    const string MeshPath = "Assets/1_MyAssets/Models/Christmas/Meshes/Xmas_SnowGround.asset";
    const string FlakeMatPath = MatDir + "/Xmas_SnowFlake.mat";
    const string GroundMatPath = MatDir + "/Xmas_SnowGround.mat";

    // --- lớp tuyết sàn ---
    static float cellSize = 0.5f;        // độ mịn lưới (m)
    static float edgeMargin = 0.3f;      // chừa khoảng cách sát tường/vật cản
    static float edgeFade = 1.5f;        // độ dài viền mờ dần
    static float coverage = 0.8f;        // 0..1: tỉ lệ sàn được phủ (thấp = loang lổ hơn)
    static float patchScale = 0.07f;     // cỡ mảng loang (nhỏ = mảng to)
    static float roadHalfWidth = 7f;     // đường chính chạy dọc x≈0
    static float roadSnow = 0.45f;       // độ phủ trên đường (0 = sạch tuyết)
    static float lift = 0.02f;
    const int ChunkCells = 64;           // mỗi mảnh mesh = 64x64 ô (culling theo camera)           // nâng lên khỏi sàn tránh z-fighting
    static string excludeMaterials = "Bien"; // vật liệu sàn KHÔNG phủ tuyết (cách nhau dấu phẩy, khớp chính xác tên)

    // --- tuyết rơi ---
    static float areaSize = 40f;
    static float rate = 160f;
    static int maxParticles = 2500;

    [MenuItem("Raccoon/Christmas Snow", priority = 51)]
    static void Open() => GetWindow<SnowEffectTool>(false, "Christmas Snow").Show();

    void OnGUI()
    {
        EditorGUILayout.LabelField("Lớp tuyết trên sàn", EditorStyles.boldLabel);
        cellSize = EditorGUILayout.Slider("Độ mịn lưới (m)", cellSize, 0.25f, 2f);
        edgeMargin = EditorGUILayout.FloatField("Chừa sát vật cản", edgeMargin);
        edgeFade = EditorGUILayout.FloatField("Viền mờ dần", edgeFade);
        coverage = EditorGUILayout.Slider("Độ phủ", coverage, 0f, 1f);
        patchScale = EditorGUILayout.Slider("Cỡ mảng loang", patchScale, 0.01f, 0.3f);
        roadHalfWidth = EditorGUILayout.FloatField("Nửa bề rộng đường", roadHalfWidth);
        roadSnow = EditorGUILayout.Slider("Tuyết trên đường", roadSnow, 0f, 1f);
        excludeMaterials = EditorGUILayout.TextField("Bỏ qua vật liệu", excludeMaterials);
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Tuyết rơi", EditorStyles.boldLabel);
        areaSize = EditorGUILayout.FloatField("Vùng rơi (m)", areaSize);
        rate = EditorGUILayout.FloatField("Bông/giây", rate);
        maxParticles = EditorGUILayout.IntField("Tối đa", maxParticles);
        EditorGUILayout.Space();
        if (GUILayout.Button("Tạo / cập nhật tuyết", GUILayout.Height(30))) Debug.Log(Setup());
    }

    // =====================================================================
    public static string Setup()
    {
        var sb = new StringBuilder("== Tạo hiệu ứng tuyết ==\n");
        var flakeMat = GetOrCreateMat(FlakeMatPath, "Raccoon/SnowFlake");
        var groundMat = GetOrCreateMat(GroundMatPath, "Raccoon/SnowGround");
        if (!flakeMat || !groundMat) return "!! Không tìm thấy shader Raccoon/SnowFlake hoặc Raccoon/SnowGround (chờ Unity compile shader rồi chạy lại)";

        var scene = OpenMovementScene(out bool additive);
        var map = scene.GetRootGameObjects().FirstOrDefault(g => g.name == MapName);
        if (!map)
        {
            if (additive) EditorSceneManager.CloseScene(scene, true);
            return "!! Không tìm thấy '" + MapName + "' trong " + ScenePath;
        }

        var root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == DecorRootName);
        if (!root)
        {
            root = new GameObject(DecorRootName);
            SceneManager.MoveGameObjectToScene(root, scene);
            root.AddComponent<SeasonalDecor>();
            sb.AppendLine("  (tạo mới " + DecorRootName + ")");
        }
        foreach (var n in new[] { "SnowFall", "SnowGround" })
        {
            var old = root.transform.Find(n);
            if (old) Object.DestroyImmediate(old.gameObject);
        }

        float groundY;
        var meshes = BakeGround(map, sb, out groundY);
        if (meshes != null && meshes.Count > 0)
        {
            var parent = new GameObject("SnowGround");
            parent.transform.SetParent(root.transform, false);
            parent.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); // mesh bake theo toạ độ thế giới
            foreach (var mesh in meshes)
            {
                var go = new GameObject(mesh.name);
                go.transform.SetParent(parent.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = groundMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            }
        }

        CreateSnowFall(root.transform, flakeMat, groundY);
        sb.AppendLine($"  SnowFall: vùng {areaSize}m, {rate} bông/s, tối đa {maxParticles}");

        EditorSceneManager.MarkSceneDirty(scene);
        if (additive)
        {
            EditorSceneManager.SaveScene(scene);
            EditorSceneManager.CloseScene(scene, true);
            sb.AppendLine("  Đã lưu " + ScenePath);
        }
        else
        {
            Selection.activeGameObject = root;
            sb.AppendLine("  Scene đang mở: đã đánh dấu thay đổi, nhớ Ctrl+S để lưu");
        }
        AssetDatabase.SaveAssets();
        return sb.ToString();
    }

    // =====================================================================
    // TUYẾT RƠI
    // =====================================================================
    static void CreateSnowFall(Transform root, Material mat, float groundY)
    {
        var go = new GameObject("SnowFall");
        go.transform.SetParent(root, false);
        go.transform.position = new Vector3(0, groundY + 14f, 0);

        var plane = new GameObject("GroundPlane").transform;
        plane.SetParent(go.transform, false);
        plane.position = new Vector3(0, groundY, 0);

        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.duration = 10f;
        main.loop = true;
        main.prewarm = true;
        main.playOnAwake = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(10f, 14f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.2f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 1f, 1f, 0.95f), new Color(0.88f, 0.94f, 1f, 0.65f));
        main.gravityModifier = 0f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.maxParticles = maxParticles;

        var em = ps.emission;
        em.enabled = true;
        em.rateOverTime = rate;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(areaSize, 1f, areaSize);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-0.15f, 0.45f); // gió nhẹ
        vel.y = new ParticleSystem.MinMaxCurve(-2.1f, -1.3f);
        vel.z = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.45f;
        noise.frequency = 0.3f;
        noise.scrollSpeed = 0.15f;
        noise.damping = true;
        noise.octaveCount = 1;
        noise.quality = ParticleSystemNoiseQuality.Low;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.06f), new GradientAlphaKey(1f, 0.9f), new GradientAlphaKey(0f, 1f) });
        col.color = g;

        var coll = ps.collision;
        coll.enabled = true;
        coll.type = ParticleSystemCollisionType.Planes;
        coll.SetPlane(0, plane);
        coll.lifetimeLoss = 1f; // chạm sàn là biến mất
        coll.bounce = 0f;
        coll.radiusScale = 0.1f;

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        r.sortMode = ParticleSystemSortMode.None;
        r.maxParticleSize = 0.08f;

        var sf = go.AddComponent<SnowFall>();
        sf.groundY = groundY;
        sf.groundPlane = plane;
    }

    // =====================================================================
    // LỚP TUYẾT SÀN
    // =====================================================================
    static List<Mesh> BakeGround(GameObject map, StringBuilder sb, out float groundY)
    {
        groundY = 0;
        // collider tạm cho mesh của map chưa có collider (để phát hiện nhà/cây/vật cản)
        var temps = new List<MeshCollider>();
        var mapCols = new HashSet<Collider>();
        var bounds = new Bounds(map.transform.position, Vector3.zero);
        foreach (var mf in map.GetComponentsInChildren<MeshFilter>())
        {
            if (!mf.sharedMesh) continue;
            var rd = mf.GetComponent<Renderer>();
            if (rd) bounds.Encapsulate(rd.bounds);
            if (!mf.GetComponent<Collider>())
            {
                var mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                temps.Add(mc);
            }
        }
        foreach (var c in map.GetComponentsInChildren<Collider>()) mapCols.Add(c);
        Physics.SyncTransforms();

        var exclude = new HashSet<string>(excludeMaterials.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0));
        var subCache = new Dictionary<Mesh, int[]>(); // tam giác -> submesh
        // bỏ qua Ignore Raycast, UI, Player, Item
        int playerLayer = LayerMask.NameToLayer("Player"), itemLayer = LayerMask.NameToLayer("Item");
        int mask = ~((1 << 2) | (1 << 5));
        if (playerLayer >= 0) mask &= ~(1 << playerLayer);
        if (itemLayer >= 0) mask &= ~(1 << itemLayer);

        try
        {
            float top = bounds.max.y + 10f;
            int nx = Mathf.CeilToInt(bounds.size.x / cellSize), nz = Mathf.CeilToInt(bounds.size.z / cellSize);
            if ((long)nx * nz > 4_000_000) { sb.AppendLine("!! Lưới quá lớn, tăng 'Độ mịn lưới'"); return null; }
            float x0 = bounds.min.x, z0 = bounds.min.z;

            var hitY = new float[nx * nz];
            var hitOk = new bool[nx * nz];
            var ys = new List<float>();
            for (int j = 0; j < nz; j++)
                for (int i = 0; i < nx; i++)
                {
                    var o = new Vector3(x0 + (i + 0.5f) * cellSize, top, z0 + (j + 0.5f) * cellSize);
                    if (!Physics.Raycast(o, Vector3.down, out var h, top - bounds.min.y + 20f, mask, QueryTriggerInteraction.Ignore)) continue;
                    if (!mapCols.Contains(h.collider) || h.normal.y < 0.85f) continue;
                    if (exclude.Count > 0 && exclude.Contains(MaterialAt(h, subCache))) continue;
                    hitOk[j * nx + i] = true;
                    hitY[j * nx + i] = h.point.y;
                    ys.Add(h.point.y);
                }
            if (ys.Count == 0) { sb.AppendLine("!! Không raycast trúng sàn nào"); return null; }

            // mặt sàn chính = giá trị y phổ biến nhất (làm tròn 0.1)
            groundY = ys.GroupBy(y => Mathf.Round(y * 10f)).OrderByDescending(gr => gr.Count()).First().Key / 10f;
            var ok = new bool[nx * nz];
            int okCount = 0;
            for (int k = 0; k < ok.Length; k++)
                if (hitOk[k] && Mathf.Abs(hitY[k] - groundY) < 1.2f) { ok[k] = true; okCount++; }

            // --- đỉnh lưới: "trong" nếu cả 4 ô quanh nó là sàn trống và phẳng ---
            int cx = nx + 1, cz = nz + 1;
            var inside = new bool[cx * cz];
            var cy = new float[cx * cz];
            for (int j = 1; j < nz; j++)
                for (int i = 1; i < nx; i++)
                {
                    int a = (j - 1) * nx + (i - 1), b = a + 1, c = j * nx + (i - 1), d = c + 1;
                    if (!(ok[a] && ok[b] && ok[c] && ok[d])) continue;
                    float mn = Mathf.Min(Mathf.Min(hitY[a], hitY[b]), Mathf.Min(hitY[c], hitY[d]));
                    float mxv = Mathf.Max(Mathf.Max(hitY[a], hitY[b]), Mathf.Max(hitY[c], hitY[d]));
                    if (mxv - mn > 0.15f) continue;
                    inside[j * cx + i] = true;
                    cy[j * cx + i] = (hitY[a] + hitY[b] + hitY[c] + hitY[d]) * 0.25f;
                }

            // --- khoảng cách tới mép (chamfer 2 lượt) ---
            const float INF = 1e9f, D1 = 1f, D2 = 1.41421f;
            var dist = new float[cx * cz];
            for (int k = 0; k < dist.Length; k++) dist[k] = inside[k] ? INF : 0f;
            for (int j = 0; j < cz; j++)
                for (int i = 0; i < cx; i++)
                {
                    int k = j * cx + i; if (dist[k] == 0) continue;
                    float v = dist[k];
                    if (i > 0) v = Mathf.Min(v, dist[k - 1] + D1);
                    if (j > 0) v = Mathf.Min(v, dist[k - cx] + D1);
                    if (i > 0 && j > 0) v = Mathf.Min(v, dist[k - cx - 1] + D2);
                    if (i < cx - 1 && j > 0) v = Mathf.Min(v, dist[k - cx + 1] + D2);
                    dist[k] = v;
                }
            for (int j = cz - 1; j >= 0; j--)
                for (int i = cx - 1; i >= 0; i--)
                {
                    int k = j * cx + i; if (dist[k] == 0) continue;
                    float v = dist[k];
                    if (i < cx - 1) v = Mathf.Min(v, dist[k + 1] + D1);
                    if (j < cz - 1) v = Mathf.Min(v, dist[k + cx] + D1);
                    if (i < cx - 1 && j < cz - 1) v = Mathf.Min(v, dist[k + cx + 1] + D2);
                    if (i > 0 && j < cz - 1) v = Mathf.Min(v, dist[k + cx - 1] + D2);
                    dist[k] = v;
                }

            // --- alpha mỗi đỉnh ---
            var alpha = new float[cx * cz];
            float thr = 1f - coverage;
            for (int j = 0; j < cz; j++)
                for (int i = 0; i < cx; i++)
                {
                    int k = j * cx + i;
                    if (!inside[k]) continue;
                    float x = x0 + i * cellSize, z = z0 + j * cellSize;
                    float edge = Smooth(edgeMargin, edgeMargin + edgeFade, dist[k] * cellSize);
                    float n = Mathf.PerlinNoise(x * patchScale + 31.7f, z * patchScale + 11.3f) * 0.7f
                            + Mathf.PerlinNoise(x * patchScale * 3.3f + 5.1f, z * patchScale * 3.3f + 77.9f) * 0.3f;
                    float patch = coverage >= 0.999f ? 1f : Smooth(thr - 0.12f, thr + 0.12f, n);
                    float road = Mathf.Lerp(roadSnow, 1f, Smooth(roadHalfWidth - 1.5f, roadHalfWidth + 1.5f, Mathf.Abs(x)));
                    alpha[k] = edge * patch * road;
                }

            // --- dựng mesh: chia ô (culling theo camera) + gộp các ô liền nhau cùng độ phủ trên 1 hàng ---
            var abyte = new byte[cx * cz];
            for (int k = 0; k < abyte.Length; k++) abyte[k] = (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha[k]) * 255f);
            bool CellOn(int i, int j)
            {
                int a = j * cx + i, b = a + 1, c = a + cx, d = c + 1;
                return inside[a] && inside[b] && inside[c] && inside[d] && (abyte[a] | abyte[b] | abyte[c] | abyte[d]) > 2;
            }
            bool Uniform(int i, int j)
            {
                int a = j * cx + i, b = a + 1, c = a + cx, d = c + 1;
                return abyte[a] == abyte[b] && abyte[a] == abyte[c] && abyte[a] == abyte[d]
                    && Mathf.Abs(cy[a] - cy[d]) < 0.005f && Mathf.Abs(cy[b] - cy[c]) < 0.005f && Mathf.Abs(cy[a] - cy[b]) < 0.005f;
            }

            var meshes = new List<Mesh>();
            int totalV = 0, totalT = 0;
            for (int bj = 0; bj < nz; bj += ChunkCells)
                for (int bi = 0; bi < nx; bi += ChunkCells)
                {
                    var verts = new List<Vector3>();
                    var cols = new List<Color32>();
                    var tris = new List<int>();
                    var vmap = new Dictionary<int, int>();
                    int V(int i, int j)
                    {
                        int k = j * cx + i;
                        if (!vmap.TryGetValue(k, out int vi))
                        {
                            vmap[k] = vi = verts.Count;
                            verts.Add(new Vector3(x0 + i * cellSize, cy[k] + lift, z0 + j * cellSize));
                            cols.Add(new Color32(255, 255, 255, abyte[k]));
                        }
                        return vi;
                    }
                    void Quad(int i0, int j0, int i1, int j1)
                    {
                        int va = V(i0, j0), vb = V(i1, j0), vc = V(i0, j1), vd = V(i1, j1);
                        tris.Add(va); tris.Add(vc); tris.Add(vb);
                        tris.Add(vb); tris.Add(vc); tris.Add(vd);
                    }
                    int iEnd = Mathf.Min(bi + ChunkCells, nx), jEnd = Mathf.Min(bj + ChunkCells, nz);
                    for (int j = bj; j < jEnd; j++)
                        for (int i = bi; i < iEnd; i++)
                        {
                            if (!CellOn(i, j)) continue;
                            if (!Uniform(i, j)) { Quad(i, j, i + 1, j + 1); continue; }
                            int k0 = j * cx + i, run = i + 1;
                            while (run < iEnd && CellOn(run, j) && Uniform(run, j)
                                   && abyte[j * cx + run] == abyte[k0] && Mathf.Abs(cy[j * cx + run] - cy[k0]) < 0.005f) run++;
                            Quad(i, j, run, j + 1);
                            i = run - 1;
                        }
                    if (tris.Count == 0) continue;

                    var m = new Mesh { name = $"Xmas_SnowGround_{bi / ChunkCells}_{bj / ChunkCells}" };
                    if (verts.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                    m.SetVertices(verts);
                    m.SetColors(cols);
                    m.SetTriangles(tris, 0);
                    m.RecalculateBounds();
                    meshes.Add(m);
                    totalV += verts.Count; totalT += tris.Count / 3;
                }
            SaveMeshes(meshes, MeshPath);

            sb.AppendLine($"  Sàn y≈{groundY:0.00}, lưới {nx}x{nz} ({cellSize}m), {okCount} ô sàn trống");
            sb.AppendLine($"  SnowGround: {meshes.Count} mảnh, {totalV} đỉnh, {totalT} tam giác → {MeshPath}");
            return meshes;
        }
        finally
        {
            foreach (var c in temps) if (c) Object.DestroyImmediate(c);
            Physics.SyncTransforms();
        }
    }

    static string MaterialAt(RaycastHit h, Dictionary<Mesh, int[]> cache)
    {
        var mc = h.collider as MeshCollider;
        var rd = h.collider.GetComponent<Renderer>();
        if (!mc || !mc.sharedMesh || !rd || h.triangleIndex < 0) return rd && rd.sharedMaterial ? rd.sharedMaterial.name : "";
        var mesh = mc.sharedMesh;
        if (!cache.TryGetValue(mesh, out var map))
        {
            var list = new List<int>();
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var d = mesh.GetSubMesh(s);
                if (d.topology != MeshTopology.Triangles) continue;
                for (int t = 0; t < d.indexCount / 3; t++) list.Add(s);
            }
            cache[mesh] = map = list.ToArray();
        }
        if (h.triangleIndex >= map.Length) return "";
        var mats = rd.sharedMaterials;
        int si = map[h.triangleIndex];
        return si < mats.Length && mats[si] ? mats[si].name : "";
    }

    // =====================================================================
    static float Smooth(float a, float b, float x)
    {
        float t = Mathf.Clamp01((x - a) / Mathf.Max(1e-5f, b - a));
        return t * t * (3f - 2f * t);
    }

    static void SaveMeshes(List<Mesh> meshes, string path)
    {
        if (AssetDatabase.LoadMainAssetAtPath(path) != null) AssetDatabase.DeleteAsset(path);
        if (meshes.Count == 0) return;
        AssetDatabase.CreateAsset(meshes[0], path);
        for (int i = 1; i < meshes.Count; i++) AssetDatabase.AddObjectToAsset(meshes[i], meshes[0]);
        AssetDatabase.SaveAssets();
    }

    static Material GetOrCreateMat(string path, string shaderName)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat) return mat; // giữ chỉnh sửa của bạn
        var sh = Shader.Find(shaderName);
        if (!sh) return null;
        mat = new Material(sh) { name = System.IO.Path.GetFileNameWithoutExtension(path) };
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    static Scene OpenMovementScene(out bool openedAdditive)
    {
        openedAdditive = false;
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            var s = SceneManager.GetSceneAt(i);
            if (s.path == ScenePath && s.isLoaded) return s;
        }
        openedAdditive = true;
        return EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
    }
}
