using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>So sánh cấu trúc / renderer / material / shader giữa trứng cũ và trứng Candy.</summary>
public static class EggDiff
{
    static readonly string[] Paths =
    {
        "Assets/1_MyAssets/Prefabs/Egg/Volcano/EggPhoenix.prefab",
        "Assets/1_MyAssets/Prefabs/Egg/Prehistoric/EggDoddo.prefab",
        "Assets/1_MyAssets/Prefabs/Egg/Candy/EggJellyFish.prefab",
        "Assets/1_MyAssets/Prefabs/Egg/Candy/EggWorldTiger.prefab",
    };

    static bool Dumping;

    public static string Bounds() { Dumping = false; return Run(); }

    public static string Run()
    {
        var sb = new StringBuilder("[EggDiff]\n");
        foreach (var p in Paths)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
            if (go == null) { sb.AppendLine("!! không có " + p); continue; }
            var inst = (GameObject)Object.Instantiate(go);
            try
            {
                var rs = inst.GetComponentsInChildren<Renderer>(true).Where(r => r is MeshRenderer || r is SkinnedMeshRenderer).ToArray();
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                sb.AppendLine($"== {p}\n   bounds (gốc prefab ở 0): min {b.min}  max {b.max}  size {b.size}");
            }
            finally { Object.DestroyImmediate(inst); }
            if (Dumping) Dump(go.transform, 0, sb);
        }
        return sb.ToString();
    }

    static void Dump(Transform t, int d, StringBuilder sb)
    {
        var comps = t.GetComponents<Component>().Where(c => c && !(c is Transform)).Select(c => c.GetType().Name);
        sb.AppendLine($"{new string(' ', d * 2)}{t.name} [L{t.gameObject.layer}{(t.gameObject.activeSelf ? "" : " OFF")}] scale={t.localScale} {{{string.Join(",", comps)}}}");
        var r = t.GetComponent<Renderer>();
        if (r)
        {
            foreach (var m in r.sharedMaterials)
            {
                if (!m) { sb.AppendLine($"{new string(' ', d * 2 + 2)}mat: null"); continue; }
                var tex = m.mainTexture ? m.mainTexture.name : "-";
                string emis = m.HasProperty("_EmissionColor") ? m.GetColor("_EmissionColor").ToString() : "-";
                sb.AppendLine($"{new string(' ', d * 2 + 2)}mat: {m.name} | shader {m.shader.name} | tex {tex} | color {(m.HasProperty("_Color") ? m.color.ToString() : "-")} | emis {emis} | kw [{string.Join(" ", m.shaderKeywords)}] | path {AssetDatabase.GetAssetPath(m)}");
            }
        }
        if (d < 6) foreach (Transform c in t) Dump(c, d + 1, sb);
    }
}
