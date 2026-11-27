using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Thay map FBX cũ (Map_RC69_Final) bằng map mới (Map RC 69 ver 3) trong scene đang mở.
/// - Remap material của FBX mới về MatMap giống FBX cũ.
/// - Giữ layer, active, material override, component gắn thêm (MeshCollider...) theo đường dẫn node.
/// - Chuyển NGUYÊN các object gắn thêm vào map (SaveZone, Slot, StartPos, Base_San (1)...) sang map mới, không tạo mới.
/// - Nối lại mọi tham chiếu từ scene vào bên trong map (ChangeEnvironment...).
/// - Đổi mesh của MeshFilter/MeshCollider đang trỏ vào FBX cũ sang FBX mới.
/// - Vùng mới (Vung_9*): layer Ground + MeshCollider + thêm slot vào ChangeEnvironment (material tạm = material hiện tại).
/// Tất cả nằm trong 1 bước Undo. Scene KHÔNG tự lưu, kiểm tra xong hãy Ctrl+S.
/// </summary>
public static class MapReplacer
{
    const string OldMapPath = "Assets/1_MyAssets/Models/1NewAsset/Map_RC69_Final.fbx";
    const string NewMapPath = "Assets/1_MyAssets/Models/1NewAsset/Map RC 69 ver 3.fbx";
    const string NewZonePrefix = "Vung_9";
    const int GroundLayer = 6;

    static readonly HashSet<string> SkipProps = new HashSet<string>
    {
        "m_GameObject", "m_PrefabInstance", "m_PrefabAsset", "m_CorrespondingSourceObject", "m_Father", "m_Children"
    };

    class NodeInfo
    {
        public int layer;
        public bool active;
        public string tag;
        public Material[] materialOverride;
    }

    class AddedObj
    {
        public Transform t;
        public string parentPath;
        public Vector3 pos; public Quaternion rot; public Vector3 scale;
    }

    class RefInfo
    {
        public Component owner;
        public string propertyPath;
        public string targetPath;
        public Type targetType;
        public bool isGameObject;
        public int componentIndex;
    }

    // ------------------------------------------------------------------ MENU

    [MenuItem("Tools/Map/Replace Map_RC69_Final -> Map RC 69 ver 3")]
    static void ReplaceMenu()
    {
        if (!EditorUtility.DisplayDialog("Replace Map",
                "Thay Map_RC69_Final bằng Map RC 69 ver 3 trong scene đang mở?\n\nCó thể Undo (Ctrl+Z). Scene sẽ không tự lưu.",
                "Thay", "Huỷ"))
            return;
        try { Replace(true); }
        catch (Exception e) { Debug.LogException(e); EditorUtility.DisplayDialog("Replace Map", "Lỗi: " + e.Message + "\nXem Console.", "OK"); }
    }

    [MenuItem("Tools/Map/Validate Map")]
    static void ValidateMenu() => Validate(true);

    // ------------------------------------------------------------------ REPLACE

    public static string Replace(bool interactive)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(NewMapPath) == null) throw new Exception("Không tìm thấy " + NewMapPath);

        var oldRoots = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(t => PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject)
                        && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject) == OldMapPath)
            .ToList();
        if (oldRoots.Count != 1) throw new Exception($"Cần đúng 1 instance của {OldMapPath} trong scene, đang có {oldRoots.Count}.");
        var oldRoot = oldRoots[0];
        var scene = oldRoot.gameObject.scene;
        var log = new StringBuilder("[MapReplacer]\n");

        // 1. Remap material FBX mới về MatMap (theo bảng remap của FBX cũ)
        RemapMaterials(log);
        var newAsset = AssetDatabase.LoadAssetAtPath<GameObject>(NewMapPath); // load sau khi reimport

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Replace Map");
        int undoGroup = Undo.GetCurrentGroup();

        // 2. Ghi lại thông tin map cũ
        var oldPathOf = new Dictionary<Transform, string>();
        var added = new List<AddedObj>();
        Collect(oldRoot, "", OldMapPath, oldPathOf, added);

        var nodeInfos = new Dictionary<string, NodeInfo>();
        foreach (var kv in oldPathOf)
        {
            var go = kv.Key.gameObject;
            var info = new NodeInfo { layer = go.layer, active = go.activeSelf, tag = go.tag };
            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                var src = PrefabUtility.GetCorrespondingObjectFromSource(r);
                if (src == null || !src.sharedMaterials.SequenceEqual(r.sharedMaterials))
                    info.materialOverride = r.sharedMaterials;
            }
            nodeInfos[kv.Value] = info;
        }

        var addedComps = PrefabUtility.GetAddedComponents(oldRoot.gameObject)
            .Select(a => a.instanceComponent)
            .Where(c => c != null && oldPathOf.ContainsKey(c.transform))
            .ToList();

        var refs = CollectRefs(scene, oldPathOf);
        log.AppendLine($"Map cũ: {oldPathOf.Count} node, {added.Count} object gắn thêm, {addedComps.Count} component gắn thêm, {refs.Count} tham chiếu từ scene.");

        // 3. Tạo map mới cùng vị trí
        var newGo = (GameObject)PrefabUtility.InstantiatePrefab(newAsset, scene);
        Undo.RegisterCreatedObjectUndo(newGo, "Replace Map");
        var newRoot = newGo.transform;
        newRoot.SetParent(oldRoot.parent, false);
        newRoot.SetSiblingIndex(oldRoot.GetSiblingIndex() + 1);
        newRoot.localPosition = oldRoot.localPosition;
        newRoot.localRotation = oldRoot.localRotation;
        newRoot.localScale = oldRoot.localScale;

        var newByPath = new Dictionary<string, Transform>();
        var dummy = new List<AddedObj>();
        var newPathOf = new Dictionary<Transform, string>();
        Collect(newRoot, "", NewMapPath, newPathOf, dummy);
        foreach (var kv in newPathOf) newByPath[kv.Value] = kv.Key;

        // 4. Áp lại layer / active / tag / material override
        int applied = 0;
        foreach (var kv in nodeInfos)
        {
            if (!newByPath.TryGetValue(kv.Key, out var nt)) { if (kv.Key != "") log.AppendLine("  ! Map mới không có node: " + kv.Key); continue; }
            var go = nt.gameObject;
            Undo.RecordObject(go, "Replace Map");
            go.layer = kv.Value.layer;
            go.SetActive(kv.Value.active);
            try { go.tag = kv.Value.tag; } catch { }
            if (kv.Value.materialOverride != null)
            {
                var r = go.GetComponent<Renderer>();
                if (r != null && SubMeshCount(r) == kv.Value.materialOverride.Length)
                {
                    Undo.RecordObject(r, "Replace Map");
                    r.sharedMaterials = kv.Value.materialOverride;
                }
                else log.AppendLine($"  ! Bỏ qua material override ở {kv.Key} (số submesh khác)");
            }
            applied++;
        }
        log.AppendLine($"Áp thuộc tính cho {applied} node.");

        // 5. Copy component gắn thêm (MeshCollider...)
        foreach (var c in addedComps)
        {
            var path = oldPathOf[c.transform];
            if (!newByPath.TryGetValue(path, out var nt)) { log.AppendLine($"  ! Không copy được {c.GetType().Name} ở {path}"); continue; }
            var nc = nt.GetComponent(c.GetType());
            if (nc == null) nc = Undo.AddComponent(nt.gameObject, c.GetType());
            else Undo.RecordObject(nc, "Replace Map");
            EditorUtility.CopySerialized(c, nc);
            if (nc is MeshCollider mc)
            {
                var mf = nt.GetComponent<MeshFilter>();
                if (mf != null) mc.sharedMesh = mf.sharedMesh;
            }
        }
        log.AppendLine($"Copy {addedComps.Count} component gắn thêm.");

        // 6. Chuyển nguyên object gắn thêm sang map mới
        foreach (var a in added)
        {
            if (!newByPath.TryGetValue(a.parentPath, out var np))
            {
                log.AppendLine($"  ! Không thấy node cha '{a.parentPath}' cho {a.t.name}, gắn vào root map mới.");
                np = newRoot;
            }
            Undo.SetTransformParent(a.t, np, "Replace Map");
            Undo.RecordObject(a.t, "Replace Map");
            a.t.localPosition = a.pos; a.t.localRotation = a.rot; a.t.localScale = a.scale;
            log.AppendLine($"  -> {a.t.name}  =>  {(a.parentPath == "" ? "<root>" : a.parentPath)}");
        }

        // 7. Nối lại tham chiếu
        int rebound = 0;
        foreach (var grp in refs.GroupBy(r => r.owner))
        {
            if (grp.Key == null) continue;
            var so = new SerializedObject(grp.Key);
            foreach (var r in grp)
            {
                var prop = so.FindProperty(r.propertyPath);
                if (prop == null) continue;
                UnityEngine.Object target = null;
                if (newByPath.TryGetValue(r.targetPath, out var nt))
                {
                    if (r.isGameObject) target = nt.gameObject;
                    else
                    {
                        var comps = nt.GetComponents(r.targetType);
                        if (comps.Length > r.componentIndex) target = comps[r.componentIndex];
                    }
                }
                if (target == null) { log.AppendLine($"  ! Không nối được {grp.Key.name}.{r.propertyPath} -> {r.targetPath}"); continue; }
                prop.objectReferenceValue = target;
                rebound++;
            }
            so.ApplyModifiedProperties();
        }
        log.AppendLine($"Nối lại {rebound}/{refs.Count} tham chiếu.");

        // 8. Vùng mới Vung_9*: layer Ground + MeshCollider + slot ChangeEnvironment
        var newZoneRenderers = new List<Renderer>();
        foreach (var kv in newPathOf)
        {
            if (oldPathOf.ContainsValue(kv.Value)) continue;
            if (!kv.Key.name.StartsWith(NewZonePrefix)) continue;
            var mf = kv.Key.GetComponent<MeshFilter>();
            if (mf == null) continue;
            Undo.RecordObject(kv.Key.gameObject, "Replace Map");
            kv.Key.gameObject.layer = GroundLayer;
            var mc = kv.Key.GetComponent<MeshCollider>();
            if (mc == null) mc = Undo.AddComponent<MeshCollider>(kv.Key.gameObject);
            else Undo.RecordObject(mc, "Replace Map");
            mc.sharedMesh = mf.sharedMesh;
            mc.convex = false;
            var r = kv.Key.GetComponent<Renderer>();
            if (r != null) newZoneRenderers.Add(r);
        }
        log.AppendLine($"Vùng mới: {newZoneRenderers.Count} renderer {NewZonePrefix}* -> layer Ground + MeshCollider.");
        AddZoneSlots(newZoneRenderers, log);

        // 9. Xoá map cũ
        Undo.DestroyObjectImmediate(oldRoot.gameObject);

        // 10. Mesh trong scene còn trỏ vào FBX cũ -> FBX mới (Base_San (1)...)
        RemapSceneMeshes(scene, log);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = newGo;

        log.AppendLine(interactive ? "XONG. Việc còn lại: Bake lại NavMesh (CONTROLER/NavmeshSurface), kiểm tra rồi Ctrl+S." : "XONG phần thay map.");
        Debug.Log(log.ToString());
        var validate = Validate(false);
        if (interactive) EditorUtility.DisplayDialog("Replace Map", "Đã thay map. Xem Console để biết chi tiết.\nNhớ Bake NavMesh và Ctrl+S.", "OK");
        return log.ToString() + "\n" + validate;
    }

    // ------------------------------------------------------------------ FIX SUBMESH

    static void FixMenu() => Debug.Log(FixSubmeshMismatch());

    /// <summary>
    /// Mesh mới có thêm submesh. Dùng slot Normal (material cũ) căn với material hiện tại của renderer
    /// để biết submesh cũ nằm ở đâu, rồi dựng lại mảng cho mọi môi trường:
    /// submesh cũ giữ material của môi trường đó, submesh mới dùng tạm material Normal.
    /// </summary>
    public static string FixSubmeshMismatch()
    {
        var sb = new StringBuilder("[MapReplacer] Fix submesh\n");
        var ce = UnityEngine.Object.FindObjectsByType<ChangeEnvironment>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
        if (ce == null) return sb.Append("!! Không thấy ChangeEnvironment").ToString();
        var so = new SerializedObject(ce);
        var datas = so.FindProperty("datas");

        int normalIdx = -1;
        for (int i = 0; i < datas.arraySize; i++)
            if (datas.GetArrayElementAtIndex(i).FindPropertyRelative("type").enumValueIndex == 0) { normalIdx = i; break; }
        if (normalIdx < 0) return sb.Append("!! Không có môi trường Normal").ToString();

        var normalList = datas.GetArrayElementAtIndex(normalIdx).FindPropertyRelative("listRenderAndMat");
        for (int j = 0; j < normalList.arraySize; j++)
        {
            var r = normalList.GetArrayElementAtIndex(j).FindPropertyRelative("render").objectReferenceValue as Renderer;
            if (r == null) continue;
            int sub = SubMeshCount(r);
            var oldNormal = ReadMats(normalList.GetArrayElementAtIndex(j).FindPropertyRelative("materials"));
            if (oldNormal.Length == sub) continue;

            var current = r.sharedMaterials; // material Normal của mesh mới (đã remap MatMap)
            if (current.Length != sub) { sb.AppendLine($"!! {r.name}: renderer có {current.Length} material / {sub} submesh, bỏ qua."); continue; }

            // map: vị trí cũ k -> vị trí mới
            var map = new int[oldNormal.Length];
            // Căn theo tên material (vị trí chưa dùng đầu tiên); không thấy thì giữ nguyên vị trí cũ
            // nếu ô đó trong mesh mới là material không có trong danh sách cũ (art đổi material tại chỗ).
            var used = new bool[current.Length];
            var oldSet = new HashSet<Material>(oldNormal);
            bool ok = true;
            for (int k = 0; k < oldNormal.Length && ok; k++)
            {
                int pos = Array.FindIndex(current, x => x == oldNormal[k]);
                while (pos >= 0 && used[pos]) pos = Array.FindIndex(current, pos + 1, x => x == oldNormal[k]);
                if (pos < 0 && k < current.Length && !used[k] && !oldSet.Contains(current[k])) pos = k;
                if (pos < 0) ok = false; else { map[k] = pos; used[pos] = true; }
            }
            if (!ok)
            {
                sb.AppendLine($"!! {r.name}: thứ tự material cũ không khớp mesh mới, cần art chỉnh tay.");
                sb.AppendLine("   cũ : " + string.Join(" | ", oldNormal.Select(m => m ? m.name : "null")));
                sb.AppendLine("   mới: " + string.Join(" | ", current.Select(m => m ? m.name : "null")));
                continue;
            }

            for (int i = 0; i < datas.arraySize; i++)
            {
                var list = datas.GetArrayElementAtIndex(i).FindPropertyRelative("listRenderAndMat");
                for (int s = 0; s < list.arraySize; s++)
                {
                    var el = list.GetArrayElementAtIndex(s);
                    if (el.FindPropertyRelative("render").objectReferenceValue != r) continue;
                    var matsProp = el.FindPropertyRelative("materials");
                    var envMats = ReadMats(matsProp);
                    if (envMats.Length != oldNormal.Length) { sb.AppendLine($"!! {r.name} env {i}: số material khác slot Normal, bỏ qua."); continue; }
                    var result = (Material[])current.Clone();
                    if (i != normalIdx) // Normal = đúng material của FBX mới
                        for (int k = 0; k < map.Length; k++) result[map[k]] = envMats[k];
                    matsProp.arraySize = result.Length;
                    for (int k = 0; k < result.Length; k++) matsProp.GetArrayElementAtIndex(k).objectReferenceValue = result[k];
                }
            }
            var newIdx = Enumerable.Range(0, sub).Except(map).Select(x => $"{x}:{(current[x] ? current[x].name : "null")}");
            sb.AppendLine($"{r.name}: {oldNormal.Length} -> {sub} material. Submesh mới (tạm material Normal): {string.Join(", ", newIdx)}");
        }
        so.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(ce.gameObject.scene);
        return sb.ToString();
    }

    // ------------------------------------------------------------------ RESTORE BY GEOMETRY

    // Object ngoài map cố ý giữ mesh của FBX cũ (bản copy sàn chỉ vẽ submesh 0 của mesh cũ)
    static readonly HashSet<string> KeepOldMesh = new HashSet<string> { "Base_San (1)" };

    static void RestoreMenu() => Debug.Log(RestoreMaterialsByGeometry());

    /// <summary>
    /// So hình học tam giác giữa mesh cũ và mới để biết submesh mới nằm ở submesh cũ nào,
    /// rồi dựng lại material cho mọi môi trường từ bộ material gốc trong ChangeEnvironment.prefab.
    /// Submesh hoàn toàn mới (không khớp hình học) giữ material của FBX.
    /// </summary>
    public static string RestoreMaterialsByGeometry()
    {
        var sb = new StringBuilder("[MapReplacer] Restore by geometry\n");
        var ce = UnityEngine.Object.FindObjectsByType<ChangeEnvironment>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
        if (ce == null) return sb.Append("!! Không thấy ChangeEnvironment").ToString();
        var prefabCe = PrefabUtility.GetCorrespondingObjectFromSource(ce);
        if (prefabCe == null) return sb.Append("!! ChangeEnvironment không phải prefab instance").ToString();

        var oldMeshes = AssetDatabase.LoadAllAssetsAtPath(OldMapPath).OfType<Mesh>()
            .GroupBy(m => m.name).ToDictionary(g => g.Key, g => g.First());
        var so = new SerializedObject(ce);
        var soP = new SerializedObject(prefabCe);
        var datas = so.FindProperty("datas");
        var datasP = soP.FindProperty("datas");
        var maps = new Dictionary<Mesh, int[]>();
        int normalIdx = -1;
        for (int i = 0; i < datas.arraySize; i++)
            if (datas.GetArrayElementAtIndex(i).FindPropertyRelative("type").enumValueIndex == 0) normalIdx = i;

        for (int i = 0; i < datas.arraySize && i < datasP.arraySize; i++)
        {
            var list = datas.GetArrayElementAtIndex(i).FindPropertyRelative("listRenderAndMat");
            var listP = datasP.GetArrayElementAtIndex(i).FindPropertyRelative("listRenderAndMat");
            for (int s = 0; s < list.arraySize && s < listP.arraySize; s++)
            {
                var el = list.GetArrayElementAtIndex(s);
                var r = el.FindPropertyRelative("render").objectReferenceValue as Renderer;
                var mf = r ? r.GetComponent<MeshFilter>() : null;
                var newMesh = mf ? mf.sharedMesh : null;
                if (newMesh == null || AssetDatabase.GetAssetPath(newMesh) != NewMapPath) continue;
                if (!oldMeshes.TryGetValue(newMesh.name, out var oldMesh)) continue;

                var oldMats = ReadMats(listP.GetArrayElementAtIndex(s).FindPropertyRelative("materials"));
                if (oldMats.Length != oldMesh.subMeshCount)
                { sb.AppendLine($"!! {r.name} env {i}: prefab có {oldMats.Length} material / mesh cũ {oldMesh.subMeshCount} submesh, bỏ qua."); continue; }

                if (!maps.TryGetValue(newMesh, out var map)) maps[newMesh] = map = GeoMap(oldMesh, newMesh, sb);

                var fbxMats = PrefabUtility.GetCorrespondingObjectFromSource(r) is Renderer src ? src.sharedMaterials : r.sharedMaterials;
                var result = new Material[newMesh.subMeshCount];
                for (int n = 0; n < result.Length; n++)
                    result[n] = map[n] >= 0 ? oldMats[map[n]] : (n < fbxMats.Length ? fbxMats[n] : null);

                var matsProp = el.FindPropertyRelative("materials");
                matsProp.arraySize = result.Length;
                for (int k = 0; k < result.Length; k++) matsProp.GetArrayElementAtIndex(k).objectReferenceValue = result[k];

                if (i == normalIdx) { Undo.RecordObject(r, "Restore"); r.sharedMaterials = result; }
            }
        }
        so.ApplyModifiedProperties();

        // Bản copy sàn: trả về mesh cũ để vẽ đúng vùng như trước
        foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!KeepOldMesh.Contains(mf.name) || mf.sharedMesh == null) continue;
            if (AssetDatabase.GetAssetPath(mf.sharedMesh) != NewMapPath) continue;
            if (!oldMeshes.TryGetValue(mf.sharedMesh.name, out var om)) continue;
            Undo.RecordObject(mf, "Restore"); mf.sharedMesh = om;
            var mc = mf.GetComponent<MeshCollider>();
            if (mc) { Undo.RecordObject(mc, "Restore"); mc.sharedMesh = om; }
            sb.AppendLine($"{mf.name}: trả về mesh cũ '{om.name}'.");
        }

        EditorSceneManager.MarkSceneDirty(ce.gameObject.scene);
        return sb.ToString();
    }

    static int[] GeoMap(Mesh oldM, Mesh newM, StringBuilder sb)
    {
        var res = new int[newM.subMeshCount];
        foreach (var scale in new[] { 1000f, 50f })
        {
            var ov = oldM.vertices;
            var dict = new Dictionary<Vector3Int, int>();
            for (int j = 0; j < oldM.subMeshCount; j++)
            {
                var t = oldM.GetTriangles(j);
                for (int k = 0; k < t.Length; k += 3) dict[Q((ov[t[k]] + ov[t[k + 1]] + ov[t[k + 2]]) / 3f, scale)] = j;
            }
            var nv = newM.vertices;
            bool allGood = true;
            var lines = new StringBuilder();
            for (int n = 0; n < newM.subMeshCount; n++)
            {
                var t = newM.GetTriangles(n);
                var votes = new int[oldM.subMeshCount];
                int matched = 0, total = t.Length / 3;
                for (int k = 0; k < t.Length; k += 3)
                    if (dict.TryGetValue(Q((nv[t[k]] + nv[t[k + 1]] + nv[t[k + 2]]) / 3f, scale), out var j)) { votes[j]++; matched++; }
                int best = Array.IndexOf(votes, votes.Max());
                res[n] = total > 0 && votes[best] * 2 >= total ? best : -1;
                if (res[n] < 0 && matched > 0) allGood = false;
                lines.AppendLine($"   {newM.name} submesh {n}: khớp {matched}/{total} tam giác -> {(res[n] >= 0 ? "submesh cũ " + best : "MỚI (giữ material FBX)")}");
            }
            if (allGood || scale == 50f) { sb.Append(lines); break; }
        }

        // Mesh bị dựng lại hoàn toàn (không tam giác nào trùng): căn theo vị trí nhìn từ trên xuống
        if (res.All(x => x < 0)) res = ContainMap(oldM, newM, sb);
        return res;
    }

    // Căn theo vị trí nhìn từ trên xuống: tâm tam giác mới nằm TRONG tam giác mặt trên nào của mesh cũ
    static int[] ContainMap(Mesh oldM, Mesh newM, StringBuilder sb)
    {
        sb.AppendLine($"   {newM.name}: lưới bị dựng lại, căn theo vị trí (XZ). Bounds cũ {oldM.bounds.center}/{oldM.bounds.size}, mới {newM.bounds.center}/{newM.bounds.size}");
        var ov = oldM.vertices;
        var tris = new List<(Vector2 a, Vector2 b, Vector2 c, float y, int sub)>();
        for (int j = 0; j < oldM.subMeshCount; j++)
        {
            var t = oldM.GetTriangles(j);
            for (int k = 0; k < t.Length; k += 3)
            {
                Vector3 A = ov[t[k]], B = ov[t[k + 1]], C = ov[t[k + 2]];
                if (Mathf.Abs(Vector3.Cross(B - A, C - A).normalized.y) < 0.5f) continue; // bỏ mặt đứng
                tris.Add((new Vector2(A.x, A.z), new Vector2(B.x, B.z), new Vector2(C.x, C.z), (A.y + B.y + C.y) / 3f, j));
            }
        }
        var nv = newM.vertices;
        var res = new int[newM.subMeshCount];
        for (int n = 0; n < newM.subMeshCount; n++)
        {
            var t = newM.GetTriangles(n);
            var votes = new int[oldM.subMeshCount];
            int flat = 0, hit = 0;
            for (int k = 0; k < t.Length; k += 3)
            {
                Vector3 A = nv[t[k]], B = nv[t[k + 1]], C = nv[t[k + 2]];
                if (Mathf.Abs(Vector3.Cross(B - A, C - A).normalized.y) < 0.5f) continue;
                flat++;
                var c = (A + B + C) / 3f;
                var p = new Vector2(c.x, c.z);
                float bestY = float.MinValue; int bj = -1;
                foreach (var tr in tris)
                    if (tr.y > bestY && InTri(p, tr.a, tr.b, tr.c)) { bestY = tr.y; bj = tr.sub; }
                if (bj >= 0) { votes[bj]++; hit++; }
            }
            int win = Array.IndexOf(votes, votes.Max());
            res[n] = hit > 0 && votes[win] * 2 >= hit ? win : -1;
            sb.AppendLine($"   {newM.name} submesh {n}: {hit}/{flat} mặt phẳng nằm trên sàn cũ -> {(res[n] >= 0 ? $"submesh cũ {win} ({votes[win]} phiếu)" : "vùng MỚI (giữ material FBX)")}");
        }
        return res;
    }

    static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
        float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
        float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
        bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
        return !(neg && pos);
    }

    static Vector3Int Q(Vector3 v, float s) => new Vector3Int(Mathf.RoundToInt(v.x * s), Mathf.RoundToInt(v.y * s), Mathf.RoundToInt(v.z * s));

    // ------------------------------------------------------------------ COMPARE FBX + GHI VÀO PREFAB

    const string CompareReport = "Logs/MapMaterialCompare.txt";

    /// <summary>
    /// So thứ tự material của từng mesh giữa FBX cũ và FBX mới (ghép theo TÊN material; không có tên thì
    /// giữ vị trí cũ nếu art chỉ đổi material tại chỗ). Dựng lại mảng material của mọi môi trường theo
    /// thứ tự mới và GHI VÀO ChangeEnvironment.prefab, rồi bỏ override material trong scene.
    /// Material mới hoàn toàn (Candy, Galaxy...) = material của FBX ở mọi môi trường (art thay sau).
    /// </summary>
    public static string CompareAndApplyToPrefab()
    {
        var sb = new StringBuilder("[MapReplacer] Compare FBX -> Prefab\n");
        var rep = new StringBuilder($"So sánh material: {OldMapPath}  vs  {NewMapPath}\n(idx mới | material mới | <- idx cũ | material cũ)\n");

        var ce = UnityEngine.Object.FindObjectsByType<ChangeEnvironment>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
        var prefabCe = ce ? PrefabUtility.GetCorrespondingObjectFromSource(ce) : null;
        if (prefabCe == null) return sb.Append("!! Không thấy ChangeEnvironment prefab instance").ToString();
        var prefabPath = AssetDatabase.GetAssetPath(prefabCe);

        var mapInst = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(t => PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject)
                                 && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject) == NewMapPath);
        if (mapInst == null) return sb.Append("!! Không thấy map mới trong scene").ToString();

        var oldR = RenderersByPath(AssetDatabase.LoadAssetAtPath<GameObject>(OldMapPath).transform);
        var newR = RenderersByPath(AssetDatabase.LoadAssetAtPath<GameObject>(NewMapPath).transform);

        var so = new SerializedObject(ce);
        var datas = so.FindProperty("datas");
        int envCount = datas.arraySize;
        int slotCount = datas.GetArrayElementAtIndex(0).FindPropertyRelative("listRenderAndMat").arraySize;

        // Mảng gốc (theo thứ tự FBX cũ) đang nằm trong prefab
        var soP = new SerializedObject(prefabCe);
        var datasP = soP.FindProperty("datas");
        var original = new Material[envCount][][];
        for (int i = 0; i < envCount; i++)
        {
            var lp = datasP.GetArrayElementAtIndex(i).FindPropertyRelative("listRenderAndMat");
            original[i] = new Material[slotCount][];
            for (int s = 0; s < slotCount && s < lp.arraySize; s++)
                original[i][s] = ReadMats(lp.GetArrayElementAtIndex(s).FindPropertyRelative("materials"));
        }

        // Tính mảng mới cho từng slot
        var result = new Material[envCount][][];
        for (int i = 0; i < envCount; i++) result[i] = new Material[slotCount][];
        var renderers = new Renderer[slotCount];
        for (int s = 0; s < slotCount; s++)
        {
            var r = datas.GetArrayElementAtIndex(0).FindPropertyRelative("listRenderAndMat").GetArrayElementAtIndex(s)
                .FindPropertyRelative("render").objectReferenceValue as Renderer;
            renderers[s] = r;
            if (r == null) { rep.AppendLine($"\n[slot {s}] render = None, bỏ qua"); continue; }
            var path = PathFrom(r.transform, mapInst);
            if (!newR.TryGetValue(path, out var nr)) { rep.AppendLine($"\n[slot {s}] {path}: không có trong FBX mới"); continue; }
            var newMats = nr.sharedMaterials;
            oldR.TryGetValue(path, out var orr);
            var oldMats = orr ? orr.sharedMaterials : new Material[0];

            var map = MapByName(oldMats, newMats);
            rep.AppendLine($"\n[slot {s}] {path}   cũ {oldMats.Length} -> mới {newMats.Length} material");
            for (int n = 0; n < newMats.Length; n++)
                rep.AppendLine($"   {n,2} | {Nm(newMats[n]),-28} <- {(map[n] >= 0 ? $"{map[n],2} | {Nm(oldMats[map[n]])}" : "MỚI (dùng material FBX cho mọi môi trường)")}");

            for (int i = 0; i < envCount; i++)
            {
                var orig = original[i][s];
                var res = new Material[newMats.Length];
                for (int n = 0; n < res.Length; n++)
                    res[n] = map[n] >= 0 && orig != null && map[n] < orig.Length && orig[map[n]] != null ? orig[map[n]] : newMats[n];
                result[i][s] = res;
            }
        }

        // Ghi vào prefab
        var root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            var pce = root.GetComponentInChildren<ChangeEnvironment>(true);
            var pso = new SerializedObject(pce);
            var pd = pso.FindProperty("datas");
            for (int i = 0; i < envCount && i < pd.arraySize; i++)
            {
                var list = pd.GetArrayElementAtIndex(i).FindPropertyRelative("listRenderAndMat");
                if (list.arraySize < slotCount) list.arraySize = slotCount;
                for (int s = 0; s < slotCount; s++)
                {
                    if (result[i][s] == null) continue;
                    var el = list.GetArrayElementAtIndex(s);
                    if (s >= original[i].Length || original[i][s] == null || original[i][s].Length == 0)
                        el.FindPropertyRelative("render").objectReferenceValue = null; // slot mới: render gán ở scene
                    var mp = el.FindPropertyRelative("materials");
                    mp.arraySize = result[i][s].Length;
                    for (int k = 0; k < result[i][s].Length; k++) mp.GetArrayElementAtIndex(k).objectReferenceValue = result[i][s][k];
                }
            }
            pso.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        sb.AppendLine($"Đã ghi {envCount} môi trường x {slotCount} slot vào {prefabPath}");

        // Bỏ override material trong scene để dùng giá trị prefab
        so = new SerializedObject(ce);
        int reverted = 0;
        for (int i = 0; i < envCount; i++)
            for (int s = 0; s < slotCount; s++)
            {
                var p = so.FindProperty($"datas.Array.data[{i}].listRenderAndMat.Array.data[{s}].materials");
                if (p != null && p.prefabOverride) { PrefabUtility.RevertPropertyOverride(p, InteractionMode.AutomatedAction); reverted++; }
            }
        // Renderer của map: bỏ override material tôi đã gán (ChangeEnvironment tự gán lúc chạy)
        foreach (var r in renderers.Where(x => x != null).Distinct())
        {
            var rso = new SerializedObject(r);
            var mp = rso.FindProperty("m_Materials");
            if (mp.prefabOverride) { PrefabUtility.RevertPropertyOverride(mp, InteractionMode.AutomatedAction); reverted++; }
        }
        sb.AppendLine($"Bỏ {reverted} override material trong scene.");

        System.IO.Directory.CreateDirectory("Logs");
        System.IO.File.WriteAllText(CompareReport, rep.ToString(), Encoding.UTF8);
        sb.AppendLine("Bảng so sánh: " + CompareReport);
        EditorSceneManager.MarkSceneDirty(ce.gameObject.scene);
        return sb.ToString();
    }

    /// <summary>idx mới -> idx cũ. Ghép theo tên (vị trí chưa dùng đầu tiên); không thấy tên thì giữ vị trí cũ
    /// nếu ô cũ đó chưa dùng và material cũ ở ô đó không còn xuất hiện trong mesh mới (đổi tại chỗ).</summary>
    static int[] MapByName(Material[] oldMats, Material[] newMats)
    {
        var map = Enumerable.Repeat(-1, newMats.Length).ToArray();
        var used = new bool[oldMats.Length];
        for (int n = 0; n < newMats.Length; n++)
            for (int k = 0; k < oldMats.Length; k++)
                if (!used[k] && Nm(oldMats[k]) == Nm(newMats[n])) { map[n] = k; used[k] = true; break; }
        var newNames = new HashSet<string>(newMats.Select(Nm));
        for (int n = 0; n < newMats.Length; n++)
            if (map[n] < 0 && n < oldMats.Length && !used[n] && !newNames.Contains(Nm(oldMats[n]))
                || map[n] < 0 && n < oldMats.Length && !used[n] && oldMats.Take(n).Count(m => Nm(m) == Nm(oldMats[n])) > 0)
            { map[n] = n; used[n] = true; }
        return map;
    }

    static string Nm(Material m) => m ? m.name : "null";

    static Dictionary<string, Renderer> RenderersByPath(Transform root)
    {
        var d = new Dictionary<string, Renderer>();
        foreach (var r in root.GetComponentsInChildren<Renderer>(true)) d[PathFrom(r.transform, root)] = r;
        return d;
    }

    static string PathFrom(Transform t, Transform root)
    {
        var parts = new List<string>();
        for (var c = t; c != null && c != root; c = c.parent)
        {
            int dup = 0;
            if (c.parent != null)
                for (int i = 0; i < c.parent.childCount && c.parent.GetChild(i) != c; i++)
                    if (c.parent.GetChild(i).name == c.name) dup++;
            parts.Add(dup == 0 ? c.name : c.name + "#" + dup);
        }
        parts.Reverse();
        return string.Join("/", parts);
    }

    // ------------------------------------------------------------------ SCREENSHOTS (so sánh)

    /// <summary>Chụp top-down map mới (hiện tại) và map cũ (tạm tạo rồi xoá) ra thư mục Logs/MapShots.</summary>
    public static string CompareShots()
    {
        var sb = new StringBuilder("[MapReplacer] Shots\n");
        var newMap = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(t => PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject)
                                 && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject) == NewMapPath);
        if (newMap == null) return sb.Append("!! Không thấy map mới").ToString();
        System.IO.Directory.CreateDirectory("Logs/MapShots");

        var oldGo = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(OldMapPath), newMap.gameObject.scene);
        try
        {
            oldGo.transform.SetPositionAndRotation(newMap.position, newMap.rotation);
            oldGo.transform.localScale = newMap.lossyScale;
            // map cũ dùng đúng material cũ của từng renderer (Normal = material FBX cũ đã remap)
            var floorCopy = UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(m => KeepOldMesh.Contains(m.name));

            var b = Bounds(newMap.gameObject);
            b.Encapsulate(Bounds(oldGo));
            sb.AppendLine($"Bounds {b.center} / {b.size}");

            oldGo.SetActive(false);
            Shot(b, "new_full", 600, 2048);
            Shot(new Bounds(new Vector3(b.center.x, b.center.y, newMap.position.z - 185f), new Vector3(b.size.x, b.size.y, 160f)), "new_home", 1024, 1024);
            oldGo.SetActive(true);
            newMap.gameObject.SetActive(false);
            bool fc = floorCopy && floorCopy.gameObject.activeSelf;
            Shot(b, "old_full", 600, 2048);
            Shot(new Bounds(new Vector3(b.center.x, b.center.y, newMap.position.z - 185f), new Vector3(b.size.x, b.size.y, 160f)), "old_home", 1024, 1024);
            newMap.gameObject.SetActive(true);
            sb.AppendLine("Đã chụp Logs/MapShots/{new,old}_{full,home}.png");
        }
        finally { UnityEngine.Object.DestroyImmediate(oldGo); newMap.gameObject.SetActive(true); }
        return sb.ToString();
    }

    static Bounds Bounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>(true);
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static void Shot(Bounds b, string name, int w, int h)
    {
        var camGo = new GameObject("__shotcam") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.transform.position = b.center + Vector3.up * (b.extents.y + 100f);
            cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            cam.orthographicSize = Mathf.Max(b.extents.z, b.extents.x * h / (float)w);
            cam.aspect = w / (float)h;
            cam.nearClipPlane = 1f; cam.farClipPlane = b.size.y + 400f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            System.IO.File.WriteAllBytes($"Logs/MapShots/{name}.png", tex.EncodeToPNG());
            RenderTexture.active = null; cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(tex);
        }
        finally { UnityEngine.Object.DestroyImmediate(camGo); }
    }

    static Material[] ReadMats(SerializedProperty arr)
    {
        var m = new Material[arr.arraySize];
        for (int i = 0; i < m.Length; i++) m[i] = arr.GetArrayElementAtIndex(i).objectReferenceValue as Material;
        return m;
    }

    // ------------------------------------------------------------------ HELPERS

    static bool IsFromAsset(Transform t, string assetPath)
    {
        var src = PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject);
        return src != null && AssetDatabase.GetAssetPath(src) == assetPath;
    }

    static void Collect(Transform t, string path, string assetPath, Dictionary<Transform, string> pathOf, List<AddedObj> added)
    {
        pathOf[t] = path;
        var seen = new Dictionary<string, int>();
        for (int i = 0; i < t.childCount; i++)
        {
            var c = t.GetChild(i);
            if (IsFromAsset(c, assetPath))
            {
                seen.TryGetValue(c.name, out int n);
                seen[c.name] = n + 1;
                var name = n == 0 ? c.name : c.name + "#" + n;
                Collect(c, path == "" ? name : path + "/" + name, assetPath, pathOf, added);
            }
            else
            {
                added.Add(new AddedObj { t = c, parentPath = path, pos = c.localPosition, rot = c.localRotation, scale = c.localScale });
            }
        }
    }

    static List<RefInfo> CollectRefs(UnityEngine.SceneManagement.Scene scene, Dictionary<Transform, string> oldPathOf)
    {
        var list = new List<RefInfo>();
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var comp in root.GetComponentsInChildren<Component>(true))
            {
                if (comp == null || comp is Transform) continue;
                if (oldPathOf.ContainsKey(comp.transform)) continue; // node của map cũ, xử lý riêng
                var so = new SerializedObject(comp);
                var it = so.GetIterator();
                while (it.Next(true))
                {
                    if (it.propertyType != SerializedPropertyType.ObjectReference) continue;
                    if (SkipProps.Contains(it.name)) continue;
                    var o = it.objectReferenceValue;
                    if (o == null) continue;
                    Transform tt = o is GameObject g ? g.transform : o is Component c ? c.transform : null;
                    if (tt == null || !oldPathOf.TryGetValue(tt, out var p)) continue;
                    var info = new RefInfo
                    {
                        owner = comp, propertyPath = it.propertyPath, targetPath = p,
                        isGameObject = o is GameObject, targetType = o.GetType()
                    };
                    if (!info.isGameObject)
                        info.componentIndex = Array.IndexOf(tt.GetComponents(o.GetType()), o);
                    list.Add(info);
                }
            }
        }
        return list;
    }

    static void RemapMaterials(StringBuilder log)
    {
        var oldImp = AssetImporter.GetAtPath(OldMapPath) as ModelImporter;
        var newImp = AssetImporter.GetAtPath(NewMapPath) as ModelImporter;
        if (oldImp == null || newImp == null) { log.AppendLine("  ! Không đọc được ModelImporter."); return; }
        var current = newImp.GetExternalObjectMap();
        int n = 0;
        foreach (var kv in oldImp.GetExternalObjectMap())
        {
            if (kv.Key.type != typeof(Material) || kv.Value == null) continue;
            if (current.TryGetValue(kv.Key, out var cur) && cur == kv.Value) continue;
            newImp.AddRemap(kv.Key, kv.Value);
            n++;
        }
        if (n > 0) newImp.SaveAndReimport();
        log.AppendLine($"Remap {n} material của FBX mới về MatMap.");
    }

    static void AddZoneSlots(List<Renderer> renderers, StringBuilder log)
    {
        if (renderers.Count == 0) return;
        var ce = UnityEngine.Object.FindObjectsByType<ChangeEnvironment>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
        if (ce == null) { log.AppendLine("  ! Không thấy ChangeEnvironment."); return; }
        var so = new SerializedObject(ce);
        var datas = so.FindProperty("datas");
        int added = 0;
        for (int i = 0; i < datas.arraySize; i++)
        {
            var list = datas.GetArrayElementAtIndex(i).FindPropertyRelative("listRenderAndMat");
            foreach (var r in renderers)
            {
                bool exists = false;
                for (int j = 0; j < list.arraySize; j++)
                    if (list.GetArrayElementAtIndex(j).FindPropertyRelative("render").objectReferenceValue == r) { exists = true; break; }
                if (exists) continue;
                list.arraySize++;
                var el = list.GetArrayElementAtIndex(list.arraySize - 1);
                el.FindPropertyRelative("render").objectReferenceValue = r;
                var mats = el.FindPropertyRelative("materials");
                var shared = r.sharedMaterials;
                mats.arraySize = shared.Length;
                for (int k = 0; k < shared.Length; k++) mats.GetArrayElementAtIndex(k).objectReferenceValue = shared[k];
                added++;
            }
        }
        so.ApplyModifiedProperties();
        log.AppendLine($"ChangeEnvironment: thêm {added} slot cho vùng mới (material tạm = material Normal, art cần thay cho Lava/Night/Water/Radio/Heaven).");
    }

    static void RemapSceneMeshes(UnityEngine.SceneManagement.Scene scene, StringBuilder log)
    {
        var newMeshes = AssetDatabase.LoadAllAssetsAtPath(NewMapPath).OfType<Mesh>()
            .GroupBy(m => m.name).ToDictionary(g => g.Key, g => g.First());
        int n = 0;
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                if (IsOldMesh(mf.sharedMesh))
                {
                    if (newMeshes.TryGetValue(mf.sharedMesh.name, out var m)) { Undo.RecordObject(mf, "Replace Map"); mf.sharedMesh = m; n++; }
                    else log.AppendLine($"  ! Map mới không có mesh '{mf.sharedMesh.name}' ({mf.name})");
                }
            foreach (var mc in root.GetComponentsInChildren<MeshCollider>(true))
                if (IsOldMesh(mc.sharedMesh))
                {
                    var mf = mc.GetComponent<MeshFilter>();
                    Mesh m = mf != null && !IsOldMesh(mf.sharedMesh) ? mf.sharedMesh : null;
                    if (m == null) newMeshes.TryGetValue(mc.sharedMesh.name, out m);
                    if (m != null) { Undo.RecordObject(mc, "Replace Map"); mc.sharedMesh = m; n++; }
                    else log.AppendLine($"  ! Map mới không có mesh '{mc.sharedMesh.name}' ({mc.name})");
                }
        }
        log.AppendLine($"Đổi {n} tham chiếu mesh từ FBX cũ sang FBX mới.");
    }

    static bool IsOldMesh(Mesh m) => m != null && AssetDatabase.GetAssetPath(m) == OldMapPath;

    static int SubMeshCount(Renderer r)
    {
        var mf = r.GetComponent<MeshFilter>();
        if (mf != null && mf.sharedMesh != null) return mf.sharedMesh.subMeshCount;
        if (r is SkinnedMeshRenderer s && s.sharedMesh != null) return s.sharedMesh.subMeshCount;
        return r.sharedMaterials.Length;
    }

    // ------------------------------------------------------------------ VALIDATE

    public static string Validate(bool dialog)
    {
        var sb = new StringBuilder("[MapReplacer] Validate\n");
        int errors = 0, warnings = 0;

        foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (IsOldMesh(mf.sharedMesh) && !KeepOldMesh.Contains(mf.name)) { sb.AppendLine($"  ERROR MeshFilter {mf.name} vẫn dùng mesh FBX cũ"); errors++; }
        foreach (var mc in UnityEngine.Object.FindObjectsByType<MeshCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (IsOldMesh(mc.sharedMesh) && !KeepOldMesh.Contains(mc.name)) { sb.AppendLine($"  ERROR MeshCollider {mc.name} vẫn dùng mesh FBX cũ"); errors++; }

        var ce = UnityEngine.Object.FindObjectsByType<ChangeEnvironment>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
        if (ce == null) { sb.AppendLine("  ERROR không có ChangeEnvironment"); errors++; }
        else
        {
            var datas = new SerializedObject(ce).FindProperty("datas");
            for (int i = 0; i < datas.arraySize; i++)
            {
                var d = datas.GetArrayElementAtIndex(i);
                var type = d.FindPropertyRelative("type").enumDisplayNames[d.FindPropertyRelative("type").enumValueIndex];
                var list = d.FindPropertyRelative("listRenderAndMat");
                for (int j = 0; j < list.arraySize; j++)
                {
                    var el = list.GetArrayElementAtIndex(j);
                    var r = el.FindPropertyRelative("render").objectReferenceValue as Renderer;
                    int matCount = el.FindPropertyRelative("materials").arraySize;
                    if (r == null) { sb.AppendLine($"  ERROR {type}[{j}] render = None"); errors++; continue; }
                    int sub = SubMeshCount(r);
                    if (sub != matCount) { sb.AppendLine($"  WARN  {type}[{j}] {r.name}: {matCount} material / {sub} submesh"); warnings++; }
                }
            }
        }

        var newMap = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(t => PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject)
                                 && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject) == NewMapPath);
        if (newMap != null)
        {
            foreach (var mf in newMap.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!IsFromAsset(mf.transform, NewMapPath)) continue;
                if (mf.gameObject.layer == GroundLayer && mf.GetComponent<MeshCollider>() == null)
                { sb.AppendLine($"  WARN  {mf.name} layer Ground nhưng không có MeshCollider"); warnings++; }
                if (mf.name.StartsWith(NewZonePrefix) && mf.gameObject.layer != GroundLayer)
                { sb.AppendLine($"  WARN  {mf.name} chưa ở layer Ground"); warnings++; }
            }
        }
        else sb.AppendLine("  (Chưa có map mới trong scene)");

        sb.AppendLine($"=> {errors} lỗi, {warnings} cảnh báo.");
        if (errors > 0) Debug.LogError(sb.ToString());
        else if (warnings > 0) Debug.LogWarning(sb.ToString());
        else Debug.Log(sb.ToString());
        if (dialog) EditorUtility.DisplayDialog("Validate Map", $"{errors} lỗi, {warnings} cảnh báo. Xem Console.", "OK");
        return sb.ToString();
    }
}
