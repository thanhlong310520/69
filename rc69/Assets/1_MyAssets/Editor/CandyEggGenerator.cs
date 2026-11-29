using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Raccoon.Data;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tạo prefab + data cho 4 trứng / 4 monster zone Candy theo đúng mẫu các zone cũ:
///  - Prefabs/Monsters/Candy/MonsterX.prefab : variant BotDefault, model dưới "Model", Animator + override controller
///  - Datas/Monsters/Candy/MonsterX.asset    : BotDataSO
///  - Prefabs/Egg/Candy/EggX.prefab          : variant _EggDefault, model dưới "HolderModel"
///  - Datas/Egg/Candy/EggX.asset             : EggDataSO -> monsterSO
/// Chạy lại được: asset đã có thì chỉ cập nhật, không tạo trùng.
/// </summary>
public static class CandyEggGenerator
{
    const string EggModelDir = "Assets/1_MyAssets/Models/1NewAsset/Egg/Candy";
    const string MonsterModelDir = "Assets/1_MyAssets/Models/1NewAsset/Monster/Candy";
    const string EggDefault = "Assets/1_MyAssets/Prefabs/Egg/_EggDefault.prefab";
    const string BotDefault = "Assets/1_MyAssets/Prefabs/Monsters/BotDefault.prefab";
    const string EggPrefabDir = "Assets/1_MyAssets/Prefabs/Egg/Candy";
    const string MonsterPrefabDir = "Assets/1_MyAssets/Prefabs/Monsters/Candy";
    const string EggDataDir = "Assets/1_MyAssets/Datas/Egg/Candy";
    const string MonsterDataDir = "Assets/1_MyAssets/Datas/Monsters/Candy";

    struct Entry
    {
        public string key, name, eggFbx, monsterFbx, controller;
        public RarityType rarity;
        public long cost, income;
        public int growH, growM;
    }

    // Chỉ số mặc định: zone Candy đứng sau Prehistoric, income = cost / 100 như các zone cũ. Chỉnh trong Inspector nếu cần.
    static readonly Entry[] Entries =
    {
        new Entry { key = "JellyFish",  name = "Jelly Fish",  eggFbx = "JellyFish.fbx",  monsterFbx = "Jelly fish idle move.fbx", controller = "Jelly Fish_Override.overrideController",  rarity = RarityType.Mythic,  cost = 20_000_000,      income = 200_000,     growH = 0, growM = 6 },
        new Entry { key = "Unicorn",    name = "Unicorn",     eggFbx = "Unicon.fbx",     monsterFbx = "Unicon idle.fbx",          controller = "Unicorn_Override.overrideController",     rarity = RarityType.Cosmic,  cost = 250_000_000,     income = 2_500_000,   growH = 0, growM = 12 },
        new Entry { key = "PinkDragon", name = "Pink Dragon", eggFbx = "PinkDragon.fbx", monsterFbx = "Pink Dragon idle.fbx",     controller = "Pink Dragon_Override.overrideController", rarity = RarityType.Secret,  cost = 4_000_000_000,   income = 40_000_000,  growH = 3, growM = 30 },
        new Entry { key = "WorldTiger", name = "World Tiger", eggFbx = "WorldTiger.fbx", monsterFbx = "World tiger idle.fbx",     controller = "World Tiger_Override.overrideController", rarity = RarityType.Eternal, cost = 25_000_000_000,  income = 250_000_000, growH = 6, growM = 30 },
    };

    [MenuItem("Tools/Raccoon/Generate Candy Eggs + Monsters")]
    static void Menu() => Debug.Log(Generate());

    public static string Generate()
    {
        var log = new StringBuilder("[CandyEggGenerator]\n");
        foreach (var d in new[] { EggPrefabDir, MonsterPrefabDir, EggDataDir, MonsterDataDir }) EnsureFolder(d);

        var eggBase = AssetDatabase.LoadAssetAtPath<GameObject>(EggDefault);
        var botBase = AssetDatabase.LoadAssetAtPath<GameObject>(BotDefault);
        if (eggBase == null || botBase == null) return log.Append("!! Thiếu _EggDefault hoặc BotDefault").ToString();

        float eggRef = MedianHeight("Assets/1_MyAssets/Prefabs/Egg", "HolderModel");
        float monRef = MedianHeight("Assets/1_MyAssets/Prefabs/Monsters", "Model");
        log.AppendLine($"Chiều cao tham chiếu: trứng {eggRef:0.###}, monster {monRef:0.###}");

        foreach (var e in Entries)
        {
            var eggModel = AssetDatabase.LoadAssetAtPath<GameObject>($"{EggModelDir}/{e.eggFbx}");
            var monModel = AssetDatabase.LoadAssetAtPath<GameObject>($"{MonsterModelDir}/{e.monsterFbx}");
            var ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>($"{MonsterModelDir}/{e.controller}");
            if (eggModel == null || monModel == null) { log.AppendLine($"!! {e.key}: thiếu model (egg={eggModel != null}, monster={monModel != null})"); continue; }
            if (ctrl == null) log.AppendLine($"!  {e.key}: không thấy {e.controller}");

            // Monster prefab
            var monPath = $"{MonsterPrefabDir}/Monster{e.key}.prefab";
            var monPrefab = BuildPrefab(botBase, monPath, $"Monster{e.key}", "Model", monModel, ctrl, monRef, false, log);

            // Monster data
            var monData = LoadOrCreate<BotDataSO>($"{MonsterDataDir}/Monster{e.key}.asset");
            monData.itemName = e.name;
            monData.itemType = ItemType.Brainrot;
            monData.rarityType = e.rarity;
            monData.colorType = ZoneType.Candy;
            monData.prefab = monPrefab;
            monData.cost = e.cost;
            monData.income = e.income;
            EditorUtility.SetDirty(monData);

            // Egg prefab
            var eggPath = $"{EggPrefabDir}/Egg{e.key}.prefab";
            var eggPrefab = BuildPrefab(eggBase, eggPath, $"Egg{e.key}", "HolderModel", eggModel, null, eggRef, true, log);

            // Egg data
            var eggData = LoadOrCreate<EggDataSO>($"{EggDataDir}/Egg{e.key}.asset");
            eggData.itemName = e.name;
            eggData.itemType = ItemType.Egg;
            eggData.rarityType = e.rarity;
            eggData.colorType = ZoneType.Candy;
            eggData.prefab = eggPrefab;
            eggData.cost = e.cost;
            eggData.monsterSO = monData;
            eggData.growTime = new GrowTime { hours = e.growH, minutes = e.growM, seconds = 0 };
            EditorUtility.SetDirty(eggData);

            log.AppendLine($"OK {e.key}: {eggPath}, {monPath} ({e.rarity}, cost {e.cost:N0}, income {e.income:N0}, nở {e.growH}h{e.growM}m)");
        }
        AssetDatabase.SaveAssets();
        log.AppendLine("Chưa có icon (spriteIcon) cho Candy, cần gán sau.");
        return log.ToString();
    }

    /// <summary>Thêm data trứng / monster Candy vào GamePlayControl.eggDataSOs / botDataSOs của scene Movement.</summary>
    public static string RegisterInScene()
    {
        const string scenePath = "Assets/1_MyAssets/Scenes/Movement.unity";
        var log = new StringBuilder("[CandyEggGenerator] Register\n");
        if (EditorApplication.isPlayingOrWillChangePlaymode) return log.Append("!! Đang Play mode, hãy thoát Play rồi chạy lại.").ToString();
        var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(scenePath);
        bool opened = false;
        if (!scene.isLoaded)
        {
            scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scenePath, UnityEditor.SceneManagement.OpenSceneMode.Additive);
            opened = true;
        }
        var gpc = scene.GetRootGameObjects()
            .SelectMany(r => r.GetComponentsInChildren<Raccoon.Controller.GamePlayControl>(true)).FirstOrDefault();
        if (gpc == null) return log.Append("!! Không thấy GamePlayControl").ToString();

        var so = new SerializedObject(gpc);
        int added = 0;
        added += AddAll(so.FindProperty("eggDataSOs"), EggDataDir, log);
        added += AddAll(so.FindProperty("botDataSOs"), MonsterDataDir, log);
        so.ApplyModifiedProperties();

        if (added > 0)
        {
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
            log.AppendLine(UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene) ? "Đã lưu scene." : "!! Không lưu được scene.");
        }
        if (opened) UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
        log.AppendLine($"Thêm {added} data.");
        return log.ToString();
    }

    static int AddAll(SerializedProperty list, string dir, StringBuilder log)
    {
        int n = 0;
        foreach (var g in AssetDatabase.FindAssets("t:ItemDataSO", new[] { dir }))
        {
            var a = AssetDatabase.LoadAssetAtPath<ItemDataSO>(AssetDatabase.GUIDToAssetPath(g));
            bool exists = false;
            for (int i = 0; i < list.arraySize; i++)
                if (list.GetArrayElementAtIndex(i).objectReferenceValue == a) { exists = true; break; }
            if (exists) { log.AppendLine($"   đã có {list.name}: {a.name}"); continue; }
            list.arraySize++;
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = a;
            log.AppendLine($"   + {list.name}: {a.name}");
            n++;
        }
        return n;
    }

    static GameObject BuildPrefab(GameObject basePrefab, string path, string name, string holderName,
        GameObject model, RuntimeAnimatorController ctrl, float refHeight, bool alwaysFit, StringBuilder log)
    {
        GameObject root;
        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(path) != null;
        if (exists) root = PrefabUtility.LoadPrefabContents(path);
        else { root = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab); root.name = name; }
        try
        {
            var holder = root.transform.Find(holderName);
            if (holder == null) { log.AppendLine($"!! {name}: base không có '{holderName}'"); return null; }
            for (int i = holder.childCount - 1; i >= 0; i--) Object.DestroyImmediate(holder.GetChild(i).gameObject);

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model, holder);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            SetLayer(inst.transform, root.layer);

            if (ctrl != null)
            {
                var anim = inst.GetComponent<Animator>();
                if (anim == null) anim = inst.AddComponent<Animator>();
                anim.runtimeAnimatorController = ctrl;
                anim.applyRootMotion = false;
            }

            // Chỉnh kích thước theo chiều cao tham chiếu
            float h = Height(inst);
            if (refHeight > 0 && h > 0)
            {
                float ratio = refHeight / h;
                if (alwaysFit || ratio > 2f || ratio < 0.5f)
                {
                    inst.transform.localScale = Vector3.one * ratio;
                    log.AppendLine($"   {name}: cao {h:0.###} -> scale {ratio:0.###}");
                }
                else log.AppendLine($"   {name}: cao {h:0.###} (giữ scale 1)");
            }

            GameObject saved = exists ? PrefabUtility.SaveAsPrefabAsset(root, path) : PrefabUtility.SaveAsPrefabAsset(root, path, out _);
            return saved;
        }
        finally
        {
            if (exists) PrefabUtility.UnloadPrefabContents(root);
            else Object.DestroyImmediate(root);
        }
    }

    static float MedianHeight(string dir, string holderName)
    {
        var hs = new List<float>();
        foreach (var g in AssetDatabase.FindAssets("t:Prefab", new[] { dir }))
        {
            var p = AssetDatabase.GUIDToAssetPath(g);
            if (p.Contains("/Candy/")) continue;
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
            var holder = go ? go.transform.Find(holderName) : null;
            if (holder == null || holder.childCount == 0) continue;
            var inst = (GameObject)Object.Instantiate(holder.gameObject);
            try { float h = Height(inst); if (h > 0) hs.Add(h); }
            finally { Object.DestroyImmediate(inst); }
        }
        if (hs.Count == 0) return 0;
        hs.Sort();
        return hs[hs.Count / 2];
    }

    static float Height(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>(true).Where(r => !(r is ParticleSystemRenderer)).ToArray();
        if (rs.Length == 0) return 0;
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b.size.y;
    }

    static T LoadOrCreate<T>(string path) where T : ScriptableObject
    {
        var a = AssetDatabase.LoadAssetAtPath<T>(path);
        if (a != null) return a;
        a = ScriptableObject.CreateInstance<T>();
        AssetDatabase.CreateAsset(a, path);
        return a;
    }

    static void SetLayer(Transform t, int layer)
    {
        t.gameObject.layer = layer;
        foreach (Transform c in t) SetLayer(c, layer);
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        var parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
