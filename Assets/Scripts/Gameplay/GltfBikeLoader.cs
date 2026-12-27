using System;
using System.Threading.Tasks;
using UnityEngine;
using GLTFast;
namespace ApexLean.Gameplay
{
    /// Runtime GLB loading via glTFast (com.unity.cloud.gltfast) from
    /// StreamingAssets, so the exact CC-licensed HD models from v4.1 are
    /// reused without re-import/compression: bike by salvav2 (CC BY),
    /// Jerez track by antoniopepe (CC BY), original rider. Attribution is
    /// shown in the menu HUD. If loading fails, a primitive stand-in keeps
    /// the game playable and the failure is logged, never hidden.
    public static class GltfBikeLoader
    {
        public static async Task<GameObject> LoadGlb(string fileName, Transform parent)
        {
            string url = System.IO.Path.Combine(Application.streamingAssetsPath, fileName);
            var go = new GameObject(fileName);
            go.transform.SetParent(parent, false);
            try
            {
                var import = new GltfImport();
                // timeout: a hung fetch/decode must not stall at 90%
                // forever on reload; fall back to stand-in + log.
                var loadTask = import.Load(url);
                var done = await Task.WhenAny(loadTask, Task.Delay(60000));
                bool ok = done == loadTask && loadTask.Result;
                if (done != loadTask)
                    Debug.LogError("[ApexLean] GLB load TIMEOUT 60s: " + fileName);
                if (ok && await import.InstantiateMainSceneAsync(go.transform))
                {
                    FixMaterials(go);
                    return go;
                }
                Debug.LogError("[ApexLean] glTFast failed: " + url);
            }
            catch (Exception e) { Debug.LogError("[ApexLean] GLB load error " + fileName + ": " + e.Message); }
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.transform.SetParent(go.transform, false);
            cube.transform.localScale = new Vector3(0.5f, 0.7f, 2.0f);
            cube.transform.localPosition = new Vector3(0f, 0.5f, 0f);
            return go;
        }

        /// glTFast shader keyword variants get stripped in WebGL builds
        /// (black/magenta materials). Rebind every material to the
        /// built-in Standard shader, preserving original HD textures
        /// and colors untouched.
        static void FixMaterials(GameObject root)
        {
            var std = Shader.Find("Standard");
            if (std == null) return;
            // Stage E texture memory: PBR maps we do not use (roughness/
            // metallic/occlusion/specular) are destroyed after rebind
            // instead of staying decoded in GPU memory. Base/normal/
            // emissive HD textures are kept untouched.
            var usedTex = new System.Collections.Generic.HashSet<Texture>();
            var candTex = new System.Collections.Generic.HashSet<Texture>();
            var srcMats = new System.Collections.Generic.HashSet<Material>();
            string[] texProps = { "baseColorTexture", "_BaseMap", "_MainTex",
                "normalTexture", "_BumpMap", "emissiveTexture", "_EmissionMap",
                "metallicRoughnessTexture", "_MetallicGlossMap", "occlusionTexture",
                "_OcclusionMap", "specularColorTexture", "specularTexture" };
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var src = mats[i];
                    if (src == null) continue;
                    var m = new Material(std);
                    Texture tex = null;
                    if (src.HasProperty("baseColorTexture")) tex = src.GetTexture("baseColorTexture");
                    if (tex == null && src.HasProperty("_BaseMap")) tex = src.GetTexture("_BaseMap");
                    if (tex == null && src.HasProperty("_MainTex")) tex = src.GetTexture("_MainTex");
                    if (tex != null) { m.mainTexture = tex; m.color = Color.white; }
                    if (tex == null && src.HasProperty("baseColorFactor")) m.color = src.GetColor("baseColorFactor");
                    else if (tex == null && src.HasProperty("_BaseColor")) m.color = src.GetColor("_BaseColor");
                    else if (src.HasProperty("_Color")) m.color = src.GetColor("_Color");
                    m.SetFloat("_Metallic", 0f); m.SetFloat("_Glossiness", 0.35f); // no env reflections in WebGL prototype: metal reads black
                    // Playtest readability: tyre/rim/suit textures are near
                    // black and read as blobs. Lift them, keep HD texture.
                    string mn = src.name != null ? src.name.ToLowerInvariant() : "";
                    if (mn.Contains("tyre") || mn.Contains("tire"))
                    { m.color = new Color(2.4f, 2.4f, 2.5f); m.SetFloat("_Glossiness", 0.18f); m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(0.055f,0.055f,0.06f)); }
                    else if (mn.Contains("rim") || mn.Contains("brake"))
                    { m.color = new Color(1.9f, 1.9f, 1.95f); m.SetFloat("_Glossiness", 0.45f); m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(0.04f,0.04f,0.045f)); }
                    else if (mn.Contains("suit_black") || mn.Contains("carbon"))
                    { m.color = new Color(0.34f, 0.37f, 0.47f); m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(0.030f,0.033f,0.045f)); }
                    else if (mn.Contains("suit_red"))
                    { m.color = new Color(1.15f, 0.10f, 0.13f); m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(0.10f,0.008f,0.01f)); }
                    else if (mn.Contains("suit_white"))
                    { m.color = new Color(1.25f, 1.25f, 1.28f); }
                    else if (mn.Contains("suit_paneled") || mn.Contains("helmet_design") || mn.Contains("helmet"))
                    { m.color = new Color(2.3f, 2.3f, 2.35f); m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(0.10f,0.10f,0.105f)); if (tex != null) m.SetTexture("_EmissionMap", tex); }
                    else if (mn.Contains("back_plate") || mn.Contains("backplate"))
                    { m.color = new Color(2.0f, 2.0f, 2.0f); m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(0.35f,0.35f,0.35f)); if (tex != null) m.SetTexture("_EmissionMap", tex); }
                    else if (mn.Contains("slider"))
                    { m.color = new Color(0.90f, 0.91f, 0.95f); m.SetFloat("_Glossiness", 0.6f); }
                    else if (mn.Contains("visor"))
                    { m.color = new Color(0.05f, 0.10f, 0.18f); m.SetFloat("_Glossiness", 0.9f); }
                    else if (mn.Contains("glove") || mn.Contains("boot"))
                    { m.color = new Color(0.55f, 0.12f, 0.14f); }
                    else if (mn.Contains("livery"))
                    { m.color = new Color(1.45f, 1.45f, 1.48f); m.SetFloat("_Glossiness", 0.55f); }
                    else if (mn.Contains("chain"))
                    { m.color = new Color(1.2f, 0.9f, 0.35f); }
                    else if (mn.Contains("mechanics") || mn.Contains("cockpit"))
                    { m.color = new Color(1.5f, 1.55f, 1.65f); }
                    else if (mn.Contains("glass"))
                    { m.color = new Color(0.35f, 0.55f, 0.75f); m.SetFloat("_Glossiness", 0.9f); }
                    if (src.HasProperty("_Smoothness")) m.SetFloat("_Glossiness", src.GetFloat("_Smoothness"));
                    if (src.HasProperty("normalTexture") && src.GetTexture("normalTexture") != null)
                    {
                        m.SetTexture("_BumpMap", src.GetTexture("normalTexture"));
                        m.EnableKeyword("_NORMALMAP");
                    }
                    if (src.HasProperty("emissiveTexture") && src.GetTexture("emissiveTexture") != null)
                    {
                        m.SetTexture("_EmissionMap", src.GetTexture("emissiveTexture"));
                        m.EnableKeyword("_EMISSION");
                    }
                    mats[i] = m;
                    srcMats.Add(src);
                    foreach (string tp in texProps)
                        if (src.HasProperty(tp) && src.GetTexture(tp) != null)
                            candTex.Add(src.GetTexture(tp));
                    foreach (string tp in texProps)
                        if (m.HasProperty(tp) && m.GetTexture(tp) != null)
                            usedTex.Add(m.GetTexture(tp));
                }
                r.sharedMaterials = mats;
            }
            int freed = 0;
            foreach (var t in candTex)
                if (!usedTex.Contains(t)) { UnityEngine.Object.Destroy(t); freed++; }
            foreach (var m in srcMats) UnityEngine.Object.Destroy(m);
            Debug.Log("[ApexLean] texture audit " + root.name + " kept=" + usedTex.Count
                + " freedUnusedPbr=" + freed);
        }
    }
}
