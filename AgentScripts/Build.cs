using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;
using SsrShort;

// Scene builder for the SSR short. Re-running it regenerates the generated
// assets and the whole Main scene. Textures come from AgentScripts/textures.py.
public static class Build
{
    const string ScenePath = "Assets/Scenes/Main.unity";

    public static string All()
    {
        ProjectSettings();
        AudioImport();
        TextureImport();
        Meshes();
        Materials();
        Profiles.All();
        PanelSettingsSetup();
        Scene();
        return "Built " + ScenePath;
    }

    #region Project settings

    // Renderer indices in the URP asset
    public const int DefaultRenderer = 0; // SSAO + SSR
    public const int PlainRenderer = 1;   // no renderer features

    public static void ProjectSettings()
    {
        const string plainPath = "Assets/URP/PlainRenderer.asset";
        if (AssetDatabase.LoadAssetAtPath<UniversalRendererData>(plainPath) == null)
        {
            AssetDatabase.CopyAsset("Assets/URP/DefaultRenderer.asset", plainPath);
            var plainData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(plainPath);
            foreach (var f in plainData.rendererFeatures.ToArray())
                if (f != null) Object.DestroyImmediate(f, true);
            var pso = new SerializedObject(plainData);
            pso.FindProperty("m_RendererFeatures").arraySize = 0;
            pso.FindProperty("m_RendererFeatureMap").arraySize = 0;
            pso.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }
        var plain = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(plainPath);
        var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/URP/DefaultRenderer.asset");
        data.renderingMode = RenderingMode.ForwardPlus;
        plain.renderingMode = RenderingMode.ForwardPlus;
        EditorUtility.SetDirty(data);
        EditorUtility.SetDirty(plain);

        var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/URP/URP.asset");
        var so = new SerializedObject(urp);
        so.FindProperty("m_MSAA").intValue = 4;
        // A coarse shadow map widens the soft shadow filter's penumbra (URP
        // has no penumbra size setting), giving the soft pastel shadows.
        so.FindProperty("m_ShadowDistance").floatValue = 24;
        so.FindProperty("m_MainLightShadowmapResolution").intValue = 1024;
        so.FindProperty("m_SoftShadowQuality").intValue = 3;
        so.FindProperty("m_SupportsHDR").boolValue = true;
        var list = so.FindProperty("m_RendererDataList");
        list.arraySize = 2;
        list.GetArrayElementAtIndex(DefaultRenderer).objectReferenceValue = data;
        list.GetArrayElementAtIndex(PlainRenderer).objectReferenceValue = plain;
        so.FindProperty("m_DefaultRendererIndex").intValue = DefaultRenderer;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(urp);

        SetupSSAO(data);
        SetupSSR(data);
        SetupAfterSSR(data);
        AssetDatabase.SaveAssets();
    }

    static T AddFeature<T>(UniversalRendererData data, string name) where T : ScriptableRendererFeature
    {
        var feature = data.rendererFeatures.OfType<T>().FirstOrDefault();
        if (feature != null) return feature;
        feature = ScriptableObject.CreateInstance<T>();
        feature.name = name;
        AssetDatabase.AddObjectToAsset(feature, data);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long localId);
        var dso = new SerializedObject(data);
        var features = dso.FindProperty("m_RendererFeatures");
        var map = dso.FindProperty("m_RendererFeatureMap");
        features.arraySize++;
        features.GetArrayElementAtIndex(features.arraySize - 1).objectReferenceValue = feature;
        map.arraySize++;
        map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
        dso.ApplyModifiedPropertiesWithoutUndo();
        return feature;
    }

    static void SetupSSAO(UniversalRendererData data)
    {
        // URP 17.7 reads the AO settings only from the volume stack
        // (ScreenSpaceAmbientOcclusionVolumeOverride in the profiles); the
        // feature's own settings are ignored.
        var ssao = AddFeature<ScreenSpaceAmbientOcclusion>(data, "SSAO");
        EditorUtility.SetDirty(ssao);
        EditorUtility.SetDirty(data);
    }

    // SSR is composited after the opaque pass from the current frame's
    // color. (The default mode reads the previous frame through motion
    // vectors, which ties a frame to the one rendered before it; Edit Mode
    // scrubbing and still frames need each frame to stand alone.)
    static void SetupSSR(UniversalRendererData data)
    {
        var ssr = AddFeature<ScreenSpaceReflectionRendererFeature>(data, "SSR");
        ssr.afterOpaque = true;
        EditorUtility.SetDirty(ssr);
        EditorUtility.SetDirty(data);
    }

    // Layer drawn after the SSR composite (which comes after the regular
    // transparent pass). The night shots' far-road darkness lives here so
    // that it also covers the SSR reflections, which ignore the fog.
    public const int AfterSSRLayer = 8;

    static void SetupAfterSSR(UniversalRendererData data)
    {
        var tags = new SerializedObject(AssetDatabase.LoadMainAssetAtPath("ProjectSettings/TagManager.asset"));
        tags.FindProperty("layers").GetArrayElementAtIndex(AfterSSRLayer).stringValue = "After SSR";
        tags.ApplyModifiedPropertiesWithoutUndo();

        var mask = ~(1 << AfterSSRLayer);
        data.opaqueLayerMask = mask;
        data.transparentLayerMask = mask;

        var ro = AddFeature<RenderObjects>(data, "After SSR");
        ro.settings.passTag = "After SSR";
        ro.settings.Event = RenderPassEvent.AfterRenderingTransparents;
        ro.settings.filterSettings.RenderQueueType = RenderQueueType.Transparent;
        ro.settings.filterSettings.LayerMask = 1 << AfterSSRLayer;
        EditorUtility.SetDirty(ro);
        EditorUtility.SetDirty(data);
    }

    public static void AudioImport()
    {
        for (var i = 1; i <= 12; i++)
        {
            var imp = (AudioImporter)AssetImporter.GetAtPath($"Assets/Audio/{i:00}.wav");
            var st = imp.defaultSampleSettings;
            st.loadType = AudioClipLoadType.DecompressOnLoad;
            st.compressionFormat = AudioCompressionFormat.PCM;
            st.preloadAudioData = true;
            imp.defaultSampleSettings = st;
            imp.loadInBackground = false;
            imp.SaveAndReimport();
        }
    }

    public static void TextureImport()
    {
        AssetDatabase.Refresh();
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Textures/Pixel" }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = true;
            imp.alphaIsTransparency = true;
            imp.mipmapEnabled = false;
            imp.filterMode = FilterMode.Point;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();
        }
        Tex("Assets/Textures/CoinFront.png", TextureWrapMode.Clamp);
        Tex("Assets/Textures/CoinBack.png", TextureWrapMode.Clamp);
        Tex("Assets/Textures/WetAlbedo.png", TextureWrapMode.Repeat);
        Tex("Assets/Textures/WetMask.png", TextureWrapMode.Repeat, srgb: false);
        Tex("Assets/Textures/WetNormal.png", TextureWrapMode.Repeat, normal: true);
        Tex("Assets/Textures/NightFade.png", TextureWrapMode.Clamp, srgb: false);
        Tex("Assets/Textures/IceSurface.png", TextureWrapMode.Repeat);
        Tex("Assets/Textures/ManualPage.png", TextureWrapMode.Clamp);
    }

    static void Tex(string path, TextureWrapMode wrap, bool srgb = true, bool normal = false)
    {
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        imp.sRGBTexture = srgb && !normal;
        imp.mipmapEnabled = true;
        imp.anisoLevel = 16;
        imp.filterMode = FilterMode.Trilinear;
        imp.wrapMode = wrap;
        imp.npotScale = TextureImporterNPOTScale.None;
        imp.maxTextureSize = 4096;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.SaveAndReimport();
    }

    #endregion

    #region Meshes

    public static void Meshes()
    {
        Save(RoundedBox(Vector3.one, 0.12f, 8, "RoundedCube"), "Assets/Meshes/RoundedCube.asset");
        Save(RoundedBox(Vector3.one, 0.5f, 18, "Ball"), "Assets/Meshes/Ball.asset");
        Save(RoundedBox(Vector3.one, 0.04f, 6, "Slab"), "Assets/Meshes/Slab.asset");
        Save(RoundedBox(new Vector3(0.09f, 1.0f, 0.09f), 0.045f, 8, "Pole"), "Assets/Meshes/Pole.asset");
        Save(Disc(1, 128, "Disc"), "Assets/Meshes/Disc.asset");
        Save(Lathe(TorusProfile(1, 0.06f, 24), 160, "Ring"), "Assets/Meshes/Ring.asset");
        Save(Lathe(TorusProfile(1, 0.012f, 16), 160, "ThinRing"), "Assets/Meshes/ThinRing.asset");
        Save(Lathe(DiscProfile(0.3f, 0.026f, 0.014f, 8), 128, "CoinBody"), "Assets/Meshes/CoinBody.asset");
        Save(Disc(0.284f, 128, "CoinFace"), "Assets/Meshes/CoinFace.asset");
    }

    // Surface of revolution around the Z axis. The profile is a list of
    // (radius, z) points with their normals, ordered so that the outward
    // side is on the right when walking along the profile in the (r, z)
    // plane (e.g. from the -Z pole outward).
    static Mesh Lathe(List<(Vector2 p, Vector2 n)> profile, int seg, string name)
    {
        var verts = new List<Vector3>();
        var norms = new List<Vector3>();
        var tris = new List<int>();
        for (var j = 0; j <= seg; j++)
        {
            var a = 2 * Mathf.PI * j / seg;
            var (c, s) = (Mathf.Cos(a), Mathf.Sin(a));
            foreach (var (p, n) in profile)
            {
                verts.Add(new Vector3(p.x * c, p.x * s, p.y));
                norms.Add(new Vector3(n.x * c, n.x * s, n.y));
            }
        }
        var w = profile.Count;
        for (var j = 0; j < seg; j++)
        {
            for (var k = 0; k < w - 1; k++)
            {
                var i0 = j * w + k;
                var i1 = i0 + w;
                var i2 = i0 + 1;
                var i3 = i1 + 1;
                tris.AddRange(new[] { i0, i1, i2, i1, i3, i2 });
            }
        }
        var mesh = new Mesh { name = name };
        mesh.indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.SetVertices(verts);
        mesh.SetNormals(norms);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    // Thick disc with rounded edges: radius, half thickness, edge radius
    static List<(Vector2, Vector2)> DiscProfile(float radius, float half, float edge, int seg)
    {
        var list = new List<(Vector2, Vector2)> { (new Vector2(0, -half), Vector2.down) };
        for (var i = 0; i <= seg; i++)
        {
            var a = Mathf.PI * 0.5f * i / seg;
            var n = new Vector2(Mathf.Sin(a), -Mathf.Cos(a));
            list.Add((new Vector2(radius - edge, -half + edge) + n * edge, n));
        }
        for (var i = 0; i <= seg; i++)
        {
            var a = Mathf.PI * 0.5f * i / seg;
            var n = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            list.Add((new Vector2(radius - edge, half - edge) + n * edge, n));
        }
        list.Add((new Vector2(0, half), Vector2.up));
        return list;
    }

    // Ring with a circular cross section centered on z = 0
    static List<(Vector2, Vector2)> TorusProfile(float radius, float thickness, int seg)
    {
        var list = new List<(Vector2, Vector2)>();
        for (var i = 0; i <= seg; i++)
        {
            var a = 2 * Mathf.PI * i / seg;
            var n = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            list.Add((new Vector2(radius, 0) + n * thickness, n));
        }
        return list;
    }

    // Flat disc facing -Z with a planar UV mapping (unmirrored from the front)
    static Mesh Disc(float radius, int seg, string name)
    {
        var verts = new List<Vector3> { Vector3.zero };
        var uvs = new List<Vector2> { new Vector2(0.5f, 0.5f) };
        var tris = new List<int>();
        for (var i = 0; i <= seg; i++)
        {
            var a = 2 * Mathf.PI * i / seg;
            var (c, s) = (Mathf.Cos(a), Mathf.Sin(a));
            verts.Add(new Vector3(c, s, 0) * radius);
            uvs.Add(new Vector2(0.5f + c * 0.5f, 0.5f + s * 0.5f));
            if (i > 0) tris.AddRange(new[] { 0, i + 1, i });
        }
        var mesh = new Mesh { name = name };
        mesh.SetVertices(verts);
        mesh.SetNormals(Enumerable.Repeat(Vector3.back, verts.Count).ToList());
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        return mesh;
    }

    // Rounded box built from six face grids projected onto the rounded
    // surface. Grid lines are packed into the rounded zones.
    static Mesh RoundedBox(Vector3 size, float radius, int seg, string name)
    {
        var h = size * 0.5f;
        var r = Mathf.Min(radius, Mathf.Min(h.x, Mathf.Min(h.y, h.z)));
        var coords = new[] { Coords(h.x, r, seg), Coords(h.y, r, seg), Coords(h.z, r, seg) };

        var verts = new List<Vector3>();
        var norms = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();

        for (var axis = 0; axis < 3; axis++)
        {
            for (var sign = -1; sign <= 1; sign += 2)
            {
                var b = (axis + 1) % 3;
                var c = (axis + 2) % 3;
                var cb = coords[b];
                var cc = coords[c];
                var baseIndex = verts.Count;
                for (var j = 0; j < cc.Length; j++)
                {
                    for (var i = 0; i < cb.Length; i++)
                    {
                        var p = Vector3.zero;
                        p[axis] = sign * h[axis];
                        p[b] = cb[i];
                        p[c] = cc[j];
                        var inner = new Vector3(Mathf.Clamp(p.x, -(h.x - r), h.x - r),
                                                Mathf.Clamp(p.y, -(h.y - r), h.y - r),
                                                Mathf.Clamp(p.z, -(h.z - r), h.z - r));
                        var n = (p - inner).normalized;
                        verts.Add(inner + n * r);
                        norms.Add(n);
                        uvs.Add(new Vector2((float)i / (cb.Length - 1), (float)j / (cc.Length - 1)));
                    }
                }
                var w = cb.Length;
                for (var j = 0; j < cc.Length - 1; j++)
                {
                    for (var i = 0; i < w - 1; i++)
                    {
                        var i0 = baseIndex + j * w + i;
                        var i1 = i0 + 1;
                        var i2 = i0 + w;
                        var i3 = i2 + 1;
                        // Unity front faces: cross(v1 - v0, v2 - v0) points outward.
                        if (sign > 0) tris.AddRange(new[] { i0, i1, i2, i1, i3, i2 });
                        else tris.AddRange(new[] { i0, i2, i1, i1, i2, i3 });
                    }
                }
            }
        }

        var mesh = new Mesh { name = name };
        mesh.indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.SetVertices(verts);
        mesh.SetNormals(norms);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        return mesh;
    }

    static float[] Coords(float h, float r, int seg)
    {
        var list = new List<float>();
        for (var i = 0; i <= seg; i++) list.Add(-h + r * i / seg);
        for (var i = seg; i >= 0; i--) list.Add(h - r * i / seg);
        return list.Distinct().OrderBy(x => x).ToArray();
    }

    #endregion

    #region Materials

    public static readonly Dictionary<string, Color> Palette = new Dictionary<string, Color>
    {
        { "Floor",  Hex("C9ECD6") },
        { "Yellow", Hex("FAD46A") },
        { "Pink",   Hex("F79EB6") },
        { "Blue",   Hex("8FB3F5") },
        { "Purple", Hex("BA9BEB") },
        { "Green",  Hex("A2DEA5") },
        { "Peach",  Hex("FBBE98") },
        { "Mint",   Hex("98E0D4") },
        { "White",  Hex("F5FAF8") },
        { "Gold",   Hex("F4C766") },
    };

    public static readonly Color Background = Hex("D3F2DE");

    public static Color Hex(string hex)
    {
        ColorUtility.TryParseHtmlString("#" + hex, out var c);
        return c;
    }

    static Shader Lit => Shader.Find("Universal Render Pipeline/Lit");
    static Shader Unlit => Shader.Find("Universal Render Pipeline/Unlit");

    static Material MatAsset(string name, Shader shader)
    {
        var path = $"Assets/Materials/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.shader = shader;
        return mat;
    }

    static Material LitMat(string name, Color color, float smoothness, float metallic = 0)
    {
        var mat = MatAsset(name, Lit);
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_EnvironmentReflections", 0);
        return mat;
    }

    static void Finish(Material mat)
    {
        BaseShaderGUI.SetMaterialKeywords(mat, UnityEditor.Rendering.Universal.ShaderGUI.LitGUI.SetMaterialKeywords);
        EditorUtility.SetDirty(mat);
    }

    public static void Materials()
    {
        foreach (var kv in Palette)
            Finish(LitMat(kv.Key, kv.Value, kv.Key == "Floor" ? 0.15f : 0.32f));

        // Polished floor of the SSR shots (SSR composites over it)
        Finish(LitMat("FloorGloss", Hex("8DCAB2"), 0.96f));

        // Mirror floor of the coin shot
        Finish(LitMat("FloorMirror", Hex("6FB29F"), 0.97f));

        // Ice (shot 2): transparent frosted surface over a deep blue bottom
        var ice = LitMat("Ice", Hex("E4F6FF"), 0.94f);
        ice.SetTexture("_BaseMap", Tex2D("Assets/Textures/IceSurface.png"));
        ice.SetTextureScale("_BaseMap", new Vector2(8, 8));
        ice.SetFloat("_Surface", 1);
        ice.SetFloat("_Blend", 0);
        ice.SetFloat("_ReceiveShadows", 1);
        Finish(ice);
        // The bottom must not receive the character's shadow: seen through
        // the ice it floats as a dark blob away from the feet. URP reads this
        // from the material, not from MeshRenderer.receiveShadows.
        var deep = LitMat("IceDeep", Hex("5A86CF"), 0.2f);
        deep.SetFloat("_ReceiveShadows", 0);
        Finish(deep);

        // Coin
        var front = LitMat("CoinFront", Color.white, 0.55f);
        front.SetTexture("_BaseMap", Tex2D("Assets/Textures/CoinFront.png"));
        Finish(front);
        var back = LitMat("CoinBack", Color.white, 0.55f);
        back.SetTexture("_BaseMap", Tex2D("Assets/Textures/CoinBack.png"));
        Finish(back);

        // Wet asphalt (shots 11-12)
        var wet = LitMat("Wet", Color.white, 1);
        wet.SetTexture("_BaseMap", Tex2D("Assets/Textures/WetAlbedo.png"));
        wet.SetTextureScale("_BaseMap", new Vector2(30, 30)); // 4 m tiles on the 120 m floor
        wet.SetTexture("_BumpMap", Tex2D("Assets/Textures/WetNormal.png"));
        wet.SetFloat("_BumpScale", 1);
        wet.SetTexture("_MetallicGlossMap", Tex2D("Assets/Textures/WetMask.png"));
        wet.SetFloat("_SmoothnessTextureChannel", 0);
        Finish(wet);
        Finish(LitMat("NightBlock", Hex("2F4651"), 0.4f));

        // Darkness over the far road. SSR (After Opaque) is composited after
        // the fog, so the puddles would keep sparkling up to the horizon.
        // This transparent overlay is drawn after SSR (AfterSSRLayer) and
        // hides them.
        var dark = MatAsset("NightFade", Unlit);
        dark.SetTexture("_BaseMap", Tex2D("Assets/Textures/NightFade.png"));
        dark.SetColor("_BaseColor", NightBackground);
        dark.SetFloat("_Surface", 1);
        dark.SetFloat("_Blend", 0);
        BaseShaderGUI.SetMaterialKeywords(dark);
        EditorUtility.SetDirty(dark);

        // Neon (unlit HDR colors)
        Neon("NeonPink", Hex("FF4FA0"), 5);
        Neon("NeonCyan", Hex("3FE4FF"), 5);
        Neon("NeonPurple", Hex("A070FF"), 5);
        Neon("NeonYellow", Hex("FFD45A"), 4.5f);
        Neon("NeonMint", Hex("5CFFC8"), 4.5f);

        // Mirror glass (shot 1)
        var mirror = MatAsset("Mirror", Shader.Find("SsrShort/Mirror"));
        EditorUtility.SetDirty(mirror);

        // Pixel sprites (shot 3)
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Textures/Pixel" }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var name = System.IO.Path.GetFileNameWithoutExtension(path);
            PixelMat("Pixel" + name, path, Color.white, name == "Cat" ? 8 : 1);
            PixelMat("PixelReflect" + name, path, new Color(0.62f, 0.8f, 1.0f, 0.55f), name == "Cat" ? 8 : 1);
        }
    }

    // Fog, background, and far-road darkness of the night shots
    public static readonly Color NightBackground = new Color(0.004f, 0.008f, 0.01f);

    static Texture2D Tex2D(string path) => AssetDatabase.LoadAssetAtPath<Texture2D>(path);

    static void Neon(string name, Color color, float intensity)
    {
        var mat = MatAsset(name, Unlit);
        var c = color.linear * intensity;
        mat.SetColor("_BaseColor", new Color(c.r, c.g, c.b, 1));
        EditorUtility.SetDirty(mat);
    }

    static void PixelMat(string name, string texture, Color color, int frames)
    {
        var mat = MatAsset(name, Shader.Find("SsrShort/PixelSprite"));
        mat.SetTexture("_MainTex", Tex2D(texture));
        mat.SetColor("_Color", color);
        mat.SetFloat("_Frames", frames);
        mat.SetFloat("_FlipY", name.StartsWith("PixelReflect") ? 1 : 0);
        EditorUtility.SetDirty(mat);
    }

    public static Material Mat(string name)
      => AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/{name}.mat");

    #endregion

    #region UI

    public static void PanelSettingsSetup()
    {
        var ps = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/DefaultSettings.asset");
        ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        ps.referenceResolution = new Vector2Int(2160, 2160);
        ps.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
        ps.match = 0.5f;
        EditorUtility.SetDirty(ps);
    }

    #endregion

    #region Scene

    public static void Scene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        RenderSettings.skybox = null;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
        new SceneLook().Apply();

        var post = new GameObject("Post Process").AddComponent<Volume>();
        post.isGlobal = true;
        post.priority = 0;
        post.sharedProfile = Profiles.Load("Base");

        var arena = new GameObject("Arena").transform;
        BuildArena(arena);

        var character = BuildCharacter("Character");

        // Display camera: renders nothing; the UI shows the composited view.
        var display = new GameObject("Display Camera").AddComponent<Camera>();
        display.clearFlags = CameraClearFlags.SolidColor;
        display.backgroundColor = Color.black;
        display.cullingMask = 0;
        display.tag = "MainCamera";
        var displayData = display.gameObject.AddComponent<UniversalAdditionalCameraData>();
        displayData.renderPostProcessing = false;
        displayData.renderShadows = false;
        display.gameObject.AddComponent<AudioListener>();

        var ui = new GameObject("UI");
        var doc = ui.AddComponent<UIDocument>();
        doc.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/DefaultSettings.asset");
        doc.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Main.uxml");
        var comp = ui.AddComponent<Compositor>();

        var seqGo = new GameObject("Sequencer");
        var audio = seqGo.AddComponent<AudioSource>();
        audio.playOnAwake = false;
        audio.spatialBlend = 0;
        var seq = seqGo.AddComponent<Sequencer>();
        seq.Compositor = comp;
        seq.AudioSource = audio;
        var seqSo = new SerializedObject(seq);
        seqSo.FindProperty("_compositeShader").objectReferenceValue = Shader.Find("Hidden/SsrShort/Composite");
        seqSo.ApplyModifiedPropertiesWithoutUndo();

        Shots.Build(seqGo.transform, new Shots.Common
        {
            Character = character,
            Arena = arena.gameObject
        });

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
    }

    // Pastel arena around the origin (from the motion blur short). The band
    // between r = 4.2 and 8 stays clear for the cameras.
    static void BuildArena(Transform env)
    {
        Polar(env, "Blue", -40, 2.75f, 0, 0.62f, 12);
        Polar(env, "Pink", -40, 2.75f, 0.62f, 0.58f, -6);
        Polar(env, "Yellow", -40, 2.75f, 1.2f, 0.54f, 18);

        // Stepped wall (concept-like pyramid), facing the center
        var wallCenter = PolarPoint(32, 3.1f);
        var wallRot = Quaternion.Euler(0, 32, 0);
        string[][] rows = { new[] { "Pink", "Yellow", "Purple" }, new[] { "Blue", "Green" }, new[] { "Yellow" } };
        const float s = 0.6f;
        for (var y = 0; y < rows.Length; y++)
            for (var x = 0; x < rows[y].Length; x++)
            {
                var local = new Vector3((x - (rows[y].Length - 1) * 0.5f) * s * 1.03f, y * s, y * 0.04f);
                Block(env, rows[y][x], wallCenter + wallRot * local, s, 32 + (x * 7 + y * 5) % 9 - 4);
            }

        Polar(env, "Green", -12, 3.4f, 0, 0.55f, 25);
        PolarBall(env, "Mint", 4, 3.3f, 0.5f);
        Polar(env, "Purple", 82, 2.85f, 0, 0.6f, -8);
        Polar(env, "Mint", 82, 2.85f, 0.6f, 0.55f, 12);
        PolarBall(env, "Yellow", 104, 3.3f, 0.42f);
        Polar(env, "Pink", 126, 3.0f, 0, 0.6f, 35);
        Polar(env, "Purple", 222, 3.2f, 0, 0.62f, -28);
        Polar(env, "Pink", 254, 2.9f, 0, 0.6f, 15);
        Polar(env, "Mint", 280, 3.3f, 0, 0.5f, 40);
        PolarBall(env, "Pink", 302, 3.6f, 0.45f);

        // Outer ring (seen in the background and in the mirror)
        var rnd = new System.Random(7);
        var names = new[] { "Yellow", "Pink", "Blue", "Purple", "Green", "Peach", "Mint" };
        for (var i = 0; i < 34; i++)
        {
            var a = i * Mathf.PI * 2 / 34 + (float)rnd.NextDouble() * 0.12f;
            var d = 9.0f + (float)rnd.NextDouble() * 4.0f;
            var pos = new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d);
            var name = names[rnd.Next(names.Length)];
            var size = 0.6f + (float)rnd.NextDouble() * 0.5f;
            if (rnd.NextDouble() < 0.3) Ball(env, name, pos, size);
            else
            {
                Block(env, name, pos, size, rnd.Next(-40, 40));
                if (rnd.NextDouble() < 0.4)
                    Block(env, names[rnd.Next(names.Length)], pos + Vector3.up * size, size * 0.85f, rnd.Next(-40, 40));
            }
        }
    }

    public static Vector3 PolarPoint(float angle, float radius)
      => Quaternion.Euler(0, angle, 0) * Vector3.forward * radius;

    static Transform Polar(Transform parent, string color, float angle, float radius, float height, float size, float yaw)
      => Block(parent, color, PolarPoint(angle, radius) + Vector3.up * height, size, angle + yaw);

    static Transform PolarBall(Transform parent, string color, float angle, float radius, float size)
      => Ball(parent, color, PolarPoint(angle, radius), size);

    public static Transform Prim(string name, Transform parent, string mesh, string mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>($"Assets/Meshes/{mesh}.asset");
        go.AddComponent<MeshRenderer>().sharedMaterial = Mat(mat);
        return go.transform;
    }

    public static Transform Block(Transform parent, string color, Vector3 bottom, float size, float yaw)
    {
        var t = Prim("Block " + color, parent, "RoundedCube", color);
        t.localPosition = bottom + Vector3.up * size * 0.5f;
        t.localRotation = Quaternion.Euler(0, yaw, 0);
        t.localScale = Vector3.one * size;
        return t;
    }

    public static Transform Ball(Transform parent, string color, Vector3 bottom, float size)
    {
        var t = Prim("Ball " + color, parent, "Ball", color);
        t.localPosition = bottom + Vector3.up * size * 0.5f;
        t.localScale = Vector3.one * size;
        return t;
    }

    public static Transform Floor(Transform parent, string material, float size = 120)
    {
        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "Floor";
        Object.DestroyImmediate(floor.GetComponent<Collider>());
        floor.transform.SetParent(parent, false);
        floor.transform.localScale = new Vector3(size / 10, 1, size / 10);
        floor.GetComponent<MeshRenderer>().sharedMaterial = Mat(material);
        return floor.transform;
    }

    // Character root sits at the feet; the model child is offset so that
    // squash and stretch scale around the ground contact point.
    public static Transform BuildCharacter(string name)
    {
        var root = new GameObject(name).transform;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Character/character-multiview.glb");
        var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        model.name = "Model";
        model.transform.SetParent(root, false);
        model.transform.localPosition = new Vector3(0, 0.5f, 0);
        model.transform.localRotation = Quaternion.Euler(0, Shots.ModelYaw, 0);
        foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
            r.shadowCastingMode = ShadowCastingMode.On;
        return root;
    }

    #endregion

    #region Helpers

    public static void Save(Mesh mesh, string path)
    {
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null)
        {
            EditorUtility.CopySerialized(mesh, existing);
            EditorUtility.SetDirty(existing);
        }
        else
        {
            AssetDatabase.CreateAsset(mesh, path);
        }
    }

    #endregion
}

// Volume profiles: the base look (global) and per-shot overrides
public static class Profiles
{
    const string Folder = "Assets/URP/Profiles";

    public static VolumeProfile Load(string name)
      => AssetDatabase.LoadAssetAtPath<VolumeProfile>($"{Folder}/{name}.asset");

    public static void All()
    {
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/URP", "Profiles");

        // Base: pastel look without tone mapping, SSR off
        Create("Base", p =>
        {
            var tone = p.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.None);

            var bloom = p.Add<Bloom>(true);
            bloom.threshold.Override(0.8f);
            bloom.intensity.Override(0.35f);
            bloom.scatter.Override(0.75f);
            bloom.tint.Override(Color.white);
            bloom.highQualityFiltering.Override(true);

            var vig = p.Add<Vignette>(true);
            vig.intensity.Override(0.16f);
            vig.smoothness.Override(0.5f);
            vig.color.Override(Build.Hex("3B6660"));

            var color = p.Add<ColorAdjustments>(true);
            color.contrast.Override(0);
            color.saturation.Override(14);

            // Soft, wide contact shadows (the sun's shadows are light)
            AO(p, ScreenSpaceAmbientOcclusionQuality.High, intensity: 1.0f, radius: 0.6f, direct: 0.3f);

            var ssr = p.Add<ScreenSpaceReflectionVolumeSettings>(true);
            ssr.mode.Override(ScreenSpaceReflectionVolumeSettings.ReflectionMode.Disabled);
        });

        // SSR on the polished floor of the pastel arena (mirror-like
        // reflections for the explanation). The thick hit test (without the
        // finer check) lets rays passing behind the character take the color
        // of the surface in front, which fills the parts hidden from the camera
        // (under the chin, between the legs). Otherwise the head's reflection
        // floats apart from the body. A light blur smooths out the streaks
        // that this leaves.
        Create("SSR", p => SSR(p, strength: 0.72f, minSmooth: 0.7f, fadeStart: 0.85f, rough: true, thickness: 0.025f,
                               fineThickness: 1, roughScale: -1));

        // Coin over a mirror floor
        Create("Coin", p => SSR(p, strength: 0.85f, minSmooth: 0.7f, fadeStart: 0.85f, rough: false, thickness: 0.012f));

        // Night: wet asphalt with puddles, stronger bloom
        Create("Night", p =>
        {
            SSR(p, strength: 1.0f, minSmooth: 0.55f, fadeStart: 0.8f, rough: true, thickness: 0.01f);
            // AgX rolls bright neons off toward white, so they read as
            // light sources rather than flat colors.
            var tone = p.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.AgX);
            var bloom = p.Add<Bloom>(true);
            bloom.threshold.Override(1.2f);
            bloom.intensity.Override(0.3f);
            bloom.scatter.Override(0.5f);
            bloom.highQualityFiltering.Override(true);
            var vig = p.Add<Vignette>(true);
            vig.intensity.Override(0.32f);
            vig.color.Override(Color.black);
            var color = p.Add<ColorAdjustments>(true);
            color.contrast.Override(14);
            color.saturation.Override(18);
            AO(p, ScreenSpaceAmbientOcclusionQuality.Medium, intensity: 0.4f, radius: 0.3f, direct: 0.25f);
        });

        AssetDatabase.SaveAssets();
    }

    static void AO(VolumeProfile p, ScreenSpaceAmbientOcclusionQuality quality, float intensity, float radius, float direct)
    {
        var ao = p.Add<ScreenSpaceAmbientOcclusionVolumeOverride>(true);
        ao.mode = ScreenSpaceAmbientOcclusionMode.GTAO;
        ao.quality = quality;
        ao.intensity = intensity;
        ao.radius = radius;
        ao.directLightingStrength = direct;
    }

    // Note: the object thickness is relative to the depth (0.01 = 1% of the
    // distance from the camera).
    static void SSR(VolumeProfile p, float strength, float minSmooth, float fadeStart, bool rough, float thickness,
                    float fineThickness = 0.2f, float roughScale = 0)
    {
        var s = p.Add<ScreenSpaceReflectionVolumeSettings>(true);
        s.mode.Override(ScreenSpaceReflectionVolumeSettings.ReflectionMode.OpaquesOnly);
        s.reflectionStrength.Override(strength);
        s.resolution.Override(ScreenSpaceReflectionVolumeSettings.Resolution.Full);
        s.upscalingMethod.Override(ScreenSpaceReflectionVolumeSettings.UpscalingMethod.Bilateral);
        s.marchingMethod.Override(ScreenSpaceReflectionVolumeSettings.MarchingMethod.Linear);
        s.maxRaySteps.Override(256);
        s.maxRayLength.Override(12);
        s.hitRefinementSteps.Override(8);
        s.finalThicknessMultiplier.Override(fineThickness);
        s.objectThickness.Override(thickness);
        s.roughnessFilter.Override(rough ? ScreenSpaceReflectionVolumeSettings.RoughReflectionsQuality.GaussianBlur
                                         : ScreenSpaceReflectionVolumeSettings.RoughReflectionsQuality.Disabled);
        s.roughnessScale.Override(roughScale);
        s.minimumSmoothness.Override(minSmooth);
        s.smoothnessFadeStart.Override(fadeStart);
        s.screenEdgeFadeDistance.Override(0.06f);
        s.reflectSky.Override(false);
        s.temporalFiltering.Override(false);
    }

    static void Create(string name, System.Action<VolumeProfile> setup)
    {
        var path = $"{Folder}/{name}.asset";
        AssetDatabase.DeleteAsset(path);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, path);
        setup(profile);
        foreach (var c in profile.components)
        {
            c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(c, profile);
        }
        EditorUtility.SetDirty(profile);
    }
}

// Shot construction (one GameObject per script paragraph)
public static class Shots
{
    // Rotation applied to the imported model so that it faces +Z
    public const float ModelYaw = 90;

    const float Fps = 60;

    public sealed class Common
    {
        public Transform Character;
        public GameObject Arena;
        public GameObject[] Day => new[] { Arena, Character.gameObject };
    }

    // Shot timing (lead-in and tail around the narration)
    static readonly (float lead, float tail)[] Timing =
    {
        (0.5f, 0.3f),  // 01 Vanity
        (0.0f, 0.7f),  // 02 Classic (the Korean clip has 0.26 s of silence at the head)
        (0.2f, 0.6f),  // 03 Pixel
        (0.2f, 0.2f),  // 04 SSR
        (0.2f, 0.4f),  // 05 Close-up
        (0.2f, 0.3f),  // 06 Highlight
        (0.2f, 0.3f),  // 07 Manual
        (0.2f, 0.2f),  // 08 Limits
        (0.2f, 0.9f),  // 09 Off-screen
        (0.2f, 0.8f),  // 10 Coin
        (0.2f, 0.0f),  // 11 Night
        (0.0f, 1.6f),  // 12 Night (closing; the last 0.5 s fades out in master.py)
    };

    // Snapped duration of a shot (the sequencer snaps to the frame grid)
    static float Duration(int n)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Audio/{n:00}.wav");
        var (lead, tail) = Timing[n - 1];
        return Mathf.Round((lead + clip.length + tail) * Fps) / Fps;
    }

    // Close-up timing (shots 5 and 6): the dance freezes at this local time
    // of shot 5.
    const float FreezeAt = 0.35f;
    const float CloseUpZoom = 12;

    public static void Build(Transform root, Common c)
    {
        Shot01(root, c);
        Shot02(root, c);
        Shot03(root, c);
        Shot04(root, c);
        Shot05(root, c);
        Shot06(root, c);
        Shot07(root, c);
        Shot08(root, c);
        Shot09(root, c);
        Shot10(root, c);
        Shot11(root, c);
        Shot12(root, c);
        for (var i = 1; i < root.childCount; i++) root.GetChild(i).gameObject.SetActive(false);
    }

    // 1. A vanity mirror with an exact planar reflection
    static void Shot01(Transform root, Common c)
    {
        var s = NewShot<LiveShot>(root, "01 Vanity", 1,
            C(0.0f, "반사 표현은 게임 그래픽스에서"),
            C(1.95f, "가장 큰 테마 중 하나입니다"));
        s.Shared = c.Day;
        global::Build.Floor(s.transform, "Floor");
        // Side light from the right of the vanity: lights the face in the
        // mirror and models the character's back
        Sun(s.transform, 40, -115);

        var cam = NewCamera(s.transform, "Camera", 30);
        s.Camera = cam;
        s.Mirror = Vanity(s.transform, new Vector3(0, 0, 0.95f), 0.8f, 0.25f);
        var reflection = NewCamera(s.transform, "Mirror Camera", 30);
        var rdata = reflection.GetUniversalAdditionalCameraData();
        rdata.renderPostProcessing = false;
        rdata.dithering = false;
        s.Mirror.ReflectionCamera = reflection;
        // The character's self shadows (under the chin) stepped through the
        // shadow map texels in the reflection as it moved. SSAO still grounds
        // the head on the body. Its floor shadow is outside the glass.
        s.Mirror.ShadowlessInReflection = c.Character.GetComponentsInChildren<Renderer>();

        var rig = Anim<OrbitCamera>(s.transform, "Camera Rig");
        rig.Targets = new[] { cam.transform };
        // From the right front: the character's back on the left, its face
        // in the mirror on the right
        rig.Pivot = new Vector3(-0.12f, 0.7f, 0.7f);
        rig.Distance = 2.8f; rig.Pitch = 11; rig.Yaw = -36; rig.YawSpeed = 1.6f; rig.PushIn = 0.05f; rig.PitchOffset = 3.5f;
        cam.fieldOfView = 34;

        var idle = Idle(s.transform, c.Character, new Vector3(-0.42f, 0, 0.2f), 28);
        idle.LeanAngle = 9; idle.LeanSwing = 3;
        idle.TiltAngle = 9; idle.TiltRate = 0.35f;
        idle.SwayAngle = 10; idle.SwayRate = 0.2f;
    }

    // Dressing table with an oval mirror. Returns the mirror glass. A low
    // cabinet keeps the mirror's lower edge down, so the reflection shows the
    // character's body as well as its head.
    static PlanarMirror Vanity(Transform parent, Vector3 position, float scale, float height)
    {
        var v = new GameObject("Vanity").transform;
        v.SetParent(parent, false);
        v.localPosition = position;
        v.localScale = Vector3.one * scale;

        var cabinet = Part(v, "Cabinet", "Slab", "Pink");
        cabinet.localPosition = new Vector3(0, height * 0.5f, 0.05f);
        cabinet.localScale = new Vector3(1.25f, height, 0.5f);
        for (var i = -1; i <= 1; i += 2)
        {
            var drawer = Part(v, "Drawer", "Slab", "Peach");
            drawer.localPosition = new Vector3(i * 0.31f, height * 0.52f, -0.205f);
            drawer.localScale = new Vector3(0.54f, height * 0.69f, 0.03f);
            var knob = Part(v, "Knob", "Ball", "Yellow");
            knob.localPosition = new Vector3(i * 0.31f, height * 0.52f, -0.235f);
            knob.localScale = Vector3.one * 0.075f;
        }
        var top = Part(v, "Top", "Slab", "White");
        top.localPosition = new Vector3(0, height + 0.025f, 0.05f);
        top.localScale = new Vector3(1.35f, 0.05f, 0.56f);

        var surface = height + 0.05f;
        var center = new Vector3(0, surface + 0.53f, 0.14f);
        var frame = Part(v, "Frame", "Ring", "White");
        frame.localPosition = center;
        frame.localScale = new Vector3(0.42f, 0.54f, 0.6f);
        var backing = Part(v, "Backing", "Disc", "Purple");
        backing.localPosition = center + new Vector3(0, 0, 0.02f);
        backing.localRotation = Quaternion.Euler(0, 180, 0);
        backing.localScale = new Vector3(0.42f, 0.54f, 1);
        var glass = Part(v, "Glass", "Disc", "Mirror");
        glass.localPosition = center;
        glass.localScale = new Vector3(0.4f, 0.52f, 1);
        glass.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

        for (var i = -1; i <= 1; i += 2)
        {
            var post = Part(v, "Post", "Pole", "White");
            post.localPosition = new Vector3(i * 0.5f, surface + 0.27f, center.z);
            post.localScale = new Vector3(1, 0.54f, 1);
            var arm = Part(v, "Arm", "Slab", "White");
            arm.localPosition = new Vector3(i * 0.455f, center.y - 0.25f, center.z);
            arm.localScale = new Vector3(0.1f, 0.05f, 0.05f);
            var finial = Part(v, "Finial", "Ball", "Yellow");
            finial.localPosition = new Vector3(i * 0.5f, surface + 0.56f, center.z);
            finial.localScale = Vector3.one * 0.1f;
        }

        var mirror = glass.gameObject.AddComponent<PlanarMirror>();
        // The backing sits right behind the glass, inside the reflection's view
        mirror.HiddenInReflection = new Renderer[] { backing.GetComponent<MeshRenderer>() };
        return mirror;
    }

    // 2. The classic trick: a flipped copy placed under the floor
    static void Shot02(Transform root, Common c)
    {
        var s = NewShot<LiveShot>(root, "02 Classic", 2,
            C(0.0f, "고전적인 접근 방식으로는"),
            C(2.00f, "반전된 오브젝트를\n배치하는 방법이 있습니다"));
        s.Shared = new[] { c.Character.gameObject };
        Sun(s.transform, 45, 40);

        var ice = global::Build.Floor(s.transform, "Ice", 60);
        ice.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        var deep = global::Build.Floor(s.transform, "IceDeep", 60);
        deep.localPosition = new Vector3(0, -1.4f, 0);
        deep.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

        var cam = NewCamera(s.transform, "Camera", 32);
        s.Camera = cam;
        var rig = Anim<OrbitCamera>(s.transform, "Camera Rig");
        rig.Targets = new[] { cam.transform };
        // Centered on the character (the copy slides out to the right)
        rig.Pivot = Vector3.zero;
        rig.Distance = 6.0f; rig.Pitch = 22; rig.Yaw = -6; rig.YawSpeed = 1.5f; rig.PitchOffset = 4.5f;

        var idle = Idle(s.transform, c.Character, Vector3.zero, 180);
        idle.SwayAngle = 7;
        // The tilt sinks a foot about 1 cm into the ice, and the flipped copy
        // mirrors it as a foot poking up through the surface
        idle.FootSpan = 0.115f;

        var copy = global::Build.BuildCharacter("Character Copy");
        copy.SetParent(s.transform, false);
        foreach (var r in copy.GetComponentsInChildren<MeshRenderer>())
            r.shadowCastingMode = ShadowCastingMode.Off;

        var mc = Anim<MirrorCopy>(s.transform, "Mirror Copy");
        mc.Source = idle;
        mc.Original = c.Character;
        mc.Copy = copy;
        mc.SideOffset = new Vector3(1.05f, 0, 0);
        mc.DepthOffset = new Vector3(0, 0, 0.05f);
        // The flip starts on "반전된" (2.02 s)
        mc.OutStart = 0.7f; mc.OutDuration = 0.6f;
        mc.FlipStart = 2.0f; mc.FlipDuration = 0.8f;
        mc.BackStart = 3.0f; mc.BackDuration = 0.8f;
        mc.SinkDepth = 0.2f;
    }

    // 3. A pixel art side-scroller with a flipped sprite on the ice
    static void Shot03(Transform root, Common c)
    {
        var s = NewShot<LiveShot>(root, "03 Pixel", 3,
            C(0.0f, "이것은 특히 2D 게임에서는\n지금도 유력한 기법이죠"));
        s.Shared = new GameObject[0];
        s.PixelSize = new Vector2Int(144, 144);

        var stage = new GameObject("Stage").transform;
        stage.SetParent(s.transform, false);

        var cam = NewCamera(stage, "Camera", 30, global::Build.PlainRenderer);
        cam.orthographic = true;
        cam.orthographicSize = 72;
        cam.transform.localPosition = new Vector3(72, 72, -100);
        cam.nearClipPlane = 1;
        cam.farClipPlane = 300;
        cam.allowMSAA = false;
        cam.backgroundColor = global::Build.Hex("BCE6DA");
        var data = cam.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = false;
        data.dithering = false;
        data.renderShadows = false;
        s.Camera = cam;

        const float ground = 70;
        Sprite(stage, "Sky", "PixelSky", new Vector2(0, 0), new Vector2Int(144, 144), 90);
        Sprite(stage, "Hills", "PixelHills", new Vector2(0, ground), new Vector2Int(144, 30), 80);
        var c1 = Sprite(stage, "Cloud 1", "PixelCloud1", new Vector2(18, 114), new Vector2Int(32, 13), 85);
        var c2 = Sprite(stage, "Cloud 2", "PixelCloud2", new Vector2(92, 124), new Vector2Int(24, 11), 85);
        Drift(c1, 4);
        Drift(c2, 2.5f);
        Sprite(stage, "Ice", "PixelIce", new Vector2(0, 0), new Vector2Int(144, 70), 40);
        Sprite(stage, "Sheen", "PixelSheen", new Vector2(0, 0), new Vector2Int(144, 70), 25);

        // Blocks on the ice and their flipped copies
        void Stack(float x, params string[] colors)
        {
            for (var i = 0; i < colors.Length; i++)
            {
                Sprite(stage, "Block " + colors[i], "PixelBlock" + colors[i], new Vector2(x, ground + 16 * i), new Vector2Int(16, 16), 20);
                Sprite(stage, "Reflection " + colors[i], "PixelReflectBlock" + colors[i], new Vector2(x, ground - 16 * (i + 1)), new Vector2Int(16, 16), 30);
            }
        }
        Stack(6, "Blue", "Pink");
        Stack(122, "Yellow", "Mint", "Purple");

        // HUD
        for (var i = 0; i < 3; i++)
            Sprite(stage, "Heart", "PixelHeart", new Vector2(110 + i * 9, 130), new Vector2Int(7, 7), 5);

        var actor = Anim<PixelActor>(s.transform, "Character Motion");
        actor.Sprite = Sprite(stage, "Cat", "PixelCat", Vector2.zero, new Vector2Int(24, 26), 10).GetComponent<Renderer>();
        actor.Reflection = Sprite(stage, "Cat Reflection", "PixelReflectCat", Vector2.zero, new Vector2Int(24, 26), 30).GetComponent<Renderer>();
        actor.Size = new Vector2Int(24, 26);
        actor.GroundY = ground;
        actor.Depth = 10;
        actor.ReflectionDepth = 30;
        actor.JumpHeight = 18;
        actor.StridePixels = 4;
        actor.Moves = new[]
        {
            M(0.0f, 44, PixelMove.Mode.Idle),
            M(0.4f, 44, PixelMove.Mode.Walk),
            M(1.9f, 92, PixelMove.Mode.Slide),
            M(2.3f, 100, PixelMove.Mode.Idle),
            M(2.6f, 100, PixelMove.Mode.Jump),
            M(3.2f, 76, PixelMove.Mode.Walk),
            M(4.2f, 58, PixelMove.Mode.Idle),
        };
    }

    static PixelMove M(float t, float x, PixelMove.Mode mode)
      => new PixelMove { Time = t, X = x, Action = mode };

    static Transform Sprite(Transform parent, string name, string material, Vector2 bottomLeft, Vector2Int size, float z)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localScale = new Vector3(size.x, size.y, 1);
        go.transform.localPosition = new Vector3(bottomLeft.x + size.x * 0.5f, bottomLeft.y + size.y * 0.5f, z);
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = global::Build.Mat(material);
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return go.transform;
    }

    static void Drift(Transform t, float speed)
    {
        var d = t.gameObject.AddComponent<PixelDrift>();
        d.Origin = t.localPosition;
        d.Speed = speed;
        d.WrapMin = -40;
        d.WrapWidth = 224;
    }

    // 4-6. Dance on the polished floor with SSR. Shots 5 and 6 continue the
    // same scene (frozen for the close-up and the highlights).
    static float DanceFreezeTime => Duration(4) + FreezeAt;

    static (LiveShot shot, CharacterDance dance) DanceShot(Transform root, Common c, string name, int narration, params Caption[] captions)
    {
        var s = NewShot<LiveShot>(root, name, narration, captions);
        s.Shared = c.Day;
        global::Build.Floor(s.transform, "FloorGloss");
        ShotVolume(s.transform, "SSR");
        Sun(s.transform, 45, 40);
        global::Build.Block(s.transform, "Pink", new Vector3(1.0f, 0, -0.3f), 0.42f, 28);

        var cam = NewCamera(s.transform, "Camera", 30);
        s.Camera = cam;
        var rig = Anim<OrbitCamera>(s.transform, "Camera Rig");
        rig.Targets = new[] { cam.transform };
        rig.Pivot = new Vector3(0.15f, 0.2f, 0);
        rig.Distance = 6.4f; rig.Pitch = 17; rig.Yaw = -16; rig.YawSpeed = 2.2f; rig.PitchOffset = 2.5f;

        var dance = Anim<CharacterDance>(s.transform, "Character Motion");
        dance.Target = c.Character;
        dance.Position = Vector3.zero;
        dance.Yaw = 180 - 10;
        // Phase: the freeze lands on the first beat of a bar (on the ground,
        // facing the camera, no spin)
        var beat = DanceFreezeTime * dance.Bpm / 60;
        dance.Phase = Mathf.Ceil(beat / 8) * 8 - beat;
        return (s, dance);
    }

    static void Shot04(Transform root, Common c)
    {
        DanceShot(root, c, "04 SSR", 4,
            C(0.0f, "3D 그래픽스의 경우"),
            C(1.38f, "현재 자주 쓰이는\n기법 중 하나가"),
            C(3.53f, "스크린 스페이스 리플렉션"),
            C(5.52f, "줄여서 SSR입니다"));
    }

    static void Shot05(Transform root, Common c)
    {
        var (s, _) = DanceShot(root, c, "05 Close-up", 5,
            C(0.0f, "SSR은 아주 대략적으로 말하면"),
            C(2.34f, "화면상의 정보를 이용해\n반사를 시뮬레이션하는 기법입니다"));
        s.TimeOffset = Duration(4);
        s.FreezeStart = FreezeAt;
        var d = CloseUp(s, c);
        d.ZoomInStart = 0.6f; d.ZoomInDuration = 1.4f;
        // Real pixel -> arrow -> reflected pixel
        // On "화면상의" (2.54 s in shot time) and "반사를" (3.92 s)
        d.RealCircleTime = 2.55f;
        d.ArrowStart = 3.1f; d.ArrowDuration = 0.8f;
        d.ReflectionCircleTime = 3.95f;
    }

    static void Shot06(Transform root, Common c)
    {
        var (s, _) = DanceShot(root, c, "06 Highlight", 6,
            C(0.0f, "이미 화면에 있는 정보를\n재활용함으로써"),
            C(2.46f, "비교적 정확한 반사를\n적당한 비용으로 구현할 수 있다는"),
            C(5.50f, "것이 특징입니다"));
        s.TimeOffset = DanceFreezeTime;
        s.FreezeStart = 0;
        s.FreezeEnd = 5.2f;
        var d = CloseUp(s, c);
        d.StartZoomed = true;
        d.ZoomOutStart = 0.25f; d.ZoomOutDuration = 1.0f;
        d.ReflectionCircleTime = -1; d.ArrowStart = -2; d.RealCircleTime = -1;
        d.MarkersOutTime = 0.1f;
        d.SpotTargets = c.Character.GetComponentsInChildren<Renderer>();
        d.SpotOn = 1.3f;
        d.SpotOff = 4.9f;
        d.Spots = new[] { new SpotKey { Time = 1.3f, Mirror = false }, new SpotKey { Time = 3.0f, Mirror = true } };
    }

    // Close-up on a pixel pair: a point at the front of the foot and its
    // reflection
    static ViewDirector CloseUp(LiveShot s, Common c)
    {
        var d = s.gameObject.AddComponent<ViewDirector>();
        s.Director = d;
        d.ZoomFactor = CloseUpZoom;
        d.FocusTime = DanceFreezeTime;
        // A little above the default (0.6): the lower circle clears the
        // caption band
        d.FocusAnchor = new Vector2(0.5f, 0.63f);
        d.ShowMarkers = true;
        d.CircleRadius = 3.0f;
        var (space, local) = FootPoint(c.Character);
        d.TargetSpace = space;
        d.TargetLocal = local;
        return d;
    }

    // A vertex near the ground at the front of the model (character space:
    // the root at the feet, facing +Z): the right foot (+X), which is on the
    // left of the screen at the freeze (facing the camera). The dance leans
    // the body toward this foot at the freeze (about 9 degrees), so the band
    // is higher than on a level foot; the point ends up about 7 cm above the
    // floor.
    static (Transform, Vector3) FootPoint(Transform character)
    {
        var filter = character.GetComponentInChildren<MeshFilter>();
        var verts = filter.sharedMesh.vertices;
        var best = -1;
        var bestZ = float.MinValue;
        for (var i = 0; i < verts.Length; i++)
        {
            var p = character.InverseTransformPoint(filter.transform.TransformPoint(verts[i]));
            if (p.y < 0.085f || p.y > 0.1f || p.x < 0.04f || p.x > 0.2f) continue;
            if (p.z > bestZ) { bestZ = p.z; best = i; }
        }
        if (best < 0) best = 0;
        return (filter.transform, verts[best]);
    }

    // 7. The URP manual page on SSR
    static void Shot07(Transform root, Common c)
    {
        var s = NewShot<ImageShot>(root, "07 Manual", 7,
            C(0.0f, "Unity에서는 Unity 6.7부터"),
            C(2.48f, "URP에서도 SSR이 지원됩니다"));
        s.Shared = new GameObject[0];
        s.Image = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/ManualPage.png");
        s.Focus = new Vector2(0.3f, 0.83f);
        s.ZoomFrom = 1;
        s.ZoomTo = 1.25f;
    }

    // 8-9. Standing character next to a cube; the view shrinks to show the
    // screen edges, then the camera tilts down so that the character leaves
    // the screen (its reflection disappears) and comes back.
    static float LimitsTiltStart => Duration(8);

    static LiveShot LimitsShot(Transform root, Common c, string name, int narration, params Caption[] captions)
    {
        var s = NewShot<LiveShot>(root, name, narration, captions);
        s.Shared = c.Day;
        global::Build.Floor(s.transform, "FloorGloss");
        ShotVolume(s.transform, "SSR");
        Sun(s.transform, 45, 40);
        global::Build.Block(s.transform, "Pink", new Vector3(0.85f, 0, -0.45f), 0.42f, 28);

        var cam = NewCamera(s.transform, "Camera", 30);
        s.Camera = cam;
        var rig = Anim<OrbitCamera>(s.transform, "Camera Rig");
        rig.Targets = new[] { cam.transform };
        rig.Pivot = new Vector3(0.25f, 0.25f, 0);
        rig.Distance = 5.6f; rig.Pitch = 18; rig.Yaw = -12; rig.YawSpeed = 0.8f; rig.PitchOffset = 1;
        var t0 = LimitsTiltStart;
        // Shot 9 local time: the second line ("화면 밖으로...") starts at 2.2 s
        rig.TiltCurve = Smooth((t0 + 1.0f, 0), (t0 + 2.2f, 16), (t0 + 3.8f, 16), (t0 + 5.0f, 0));

        var idle = Idle(s.transform, c.Character, new Vector3(0, 0, 0), 180 - 12);
        idle.SwayAngle = 9;
        return s;
    }

    static void Shot08(Transform root, Common c)
    {
        var s = LimitsShot(root, c, "08 Limits", 8,
            C(0.0f, "SSR은 잘 맞아떨어지면\n이상적인 솔루션이지만"),
            C(3.95f, "근사적인 처리이기 때문에\n제약도 많습니다"));
        var d = s.gameObject.AddComponent<ViewDirector>();
        s.Director = d;
        d.ShrinkFrom = 1; d.ShrinkTo = Shrunk;
        d.ShrinkStart = 1.0f; d.ShrinkDuration = 5.4f;
    }

    const float Shrunk = 0.7f;

    static void Shot09(Transform root, Common c)
    {
        var s = LimitsShot(root, c, "09 Off-screen", 9,
            C(0.0f, "화면상의 정보를 이용하기 때문에"),
            C(2.00f, "화면 밖으로 벗어난 오브젝트는\n반사할 수 없습니다"));
        s.TimeOffset = Duration(8);
        var d = s.gameObject.AddComponent<ViewDirector>();
        s.Director = d;
        d.ShrinkFrom = Shrunk; d.ShrinkTo = Shrunk;
        d.SpotTargets = c.Character.GetComponentsInChildren<Renderer>();
        d.Spots = new[] { new SpotKey { Time = 0, Mirror = true } };
        d.SpotOn = 1.4f;
        d.SpotOff = 5.5f;
        d.SpotPadding = 70;
    }

    // 10. A floating coin over a mirror floor: SSR can't show its back face.
    static void Shot10(Transform root, Common c)
    {
        var s = NewShot<LiveShot>(root, "10 Coin", 10,
            C(0.0f, "또한 오브젝트의\n가려진 부분이나"),
            C(2.18f, "뒷면의 정보도 재현할 수 없죠"));
        s.Shared = new GameObject[0];
        Sun(s.transform, 45, 40);
        global::Build.Floor(s.transform, "FloorMirror");
        ShotVolume(s.transform, "Coin");

        var cam = NewCamera(s.transform, "Camera", 30);
        s.Camera = cam;
        var rig = Anim<OrbitCamera>(s.transform, "Camera Rig");
        rig.Targets = new[] { cam.transform };
        rig.Pivot = Vector3.zero;
        rig.Distance = 4.3f; rig.Pitch = 40; rig.Yaw = -18; rig.YawSpeed = 3; rig.PitchOffset = 2.5f;

        // Props around the coin (their reflections work as expected)
        global::Build.Block(s.transform, "Blue", new Vector3(-1.05f, 0, -0.1f), 0.32f, 20);
        global::Build.Block(s.transform, "Yellow", new Vector3(-0.85f, 0, 0.75f), 0.26f, 40);
        global::Build.Ball(s.transform, "Mint", new Vector3(1.0f, 0, 0.55f), 0.3f);
        global::Build.Block(s.transform, "Pink", new Vector3(1.05f, 0, -0.35f), 0.28f, -15);

        var coin = new GameObject("Coin").transform;
        coin.SetParent(s.transform, false);
        var body = new GameObject("Body").transform;
        body.SetParent(coin, false);
        body.localRotation = Quaternion.Euler(90, 0, 0);
        Part(body, "Rim", "CoinBody", "Gold");
        var front = Part(body, "Front", "CoinFace", "CoinFront");
        front.localPosition = new Vector3(0, 0, -0.0262f);
        front.localRotation = Quaternion.Euler(0, 0, 180);
        var back = Part(body, "Back", "CoinFace", "CoinBack");
        back.localPosition = new Vector3(0, 0, 0.0262f);
        back.localRotation = Quaternion.Euler(0, 180, 0);

        var flip = Anim<CoinFlip>(s.transform, "Coin Motion");
        flip.Target = coin;
        flip.Position = new Vector3(0, 0.42f, 0);
        flip.Yaw = 160;
        flip.YawSpeed = 8;
        flip.FirstFlip = 0.9f;
        flip.Interval = 1.6f;
        flip.FlipDuration = 0.55f;
        flip.HopHeight = 0.22f;
    }

    // 11-12. Night: wet asphalt with puddles, neon lights, dancing
    static void Shot11(Transform root, Common c)
    {
        var s = NightShot(root, c, "11 Night", 11,
            C(0.0f, "이러한 약점을\n잘 감출 수 있다면"),
            C(2.30f, "강력한 이펙트입니다"));
    }

    static void Shot12(Transform root, Common c)
    {
        var s = NightShot(root, c, "12 Closing", 12,
            C(0.0f, "꼭 효과적으로 활용해 보세요"));
        s.TimeOffset = Duration(11);
    }

    static LiveShot NightShot(Transform root, Common c, string name, int narration, params Caption[] captions)
    {
        var s = NewShot<LiveShot>(root, name, narration, captions);
        s.Shared = new[] { c.Character.gameObject };
        // Almost no ambient: the lights below shape the scene
        s.Look = new SceneLook
        {
            AmbientSky = new Color(0.035f, 0.06f, 0.08f),
            AmbientEquator = new Color(0.025f, 0.04f, 0.05f),
            AmbientGround = new Color(0.01f, 0.015f, 0.02f),
            // The road fades into the dark well before its edge
            Fog = true,
            FogColor = global::Build.NightBackground,
            FogStart = 8,
            FogEnd = 20
        };
        global::Build.Floor(s.transform, "Wet", 120);
        var fade = global::Build.Floor(s.transform, "NightFade", 120);
        fade.name = "Far Darkness";
        fade.gameObject.layer = global::Build.AfterSSRLayer;
        fade.localPosition = Vector3.up * 0.01f;
        fade.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        ShotVolume(s.transform, "Night");

        // Key: a street light high on the left. A narrow cone makes a pool of
        // light on the asphalt, and the character casts a clear shadow.
        var key = new GameObject("Street Light").AddComponent<Light>();
        key.transform.SetParent(s.transform, false);
        key.transform.localPosition = new Vector3(-2.2f, 4.2f, -1.2f);
        key.transform.localRotation = Quaternion.LookRotation(new Vector3(0, 0.4f, 0.1f) - key.transform.localPosition);
        key.type = LightType.Spot;
        key.color = global::Build.Hex("FFE2C4");
        key.intensity = 40;
        key.range = 12;
        key.spotAngle = 46;
        key.innerSpotAngle = 18;
        key.shadows = LightShadows.Soft;
        key.shadowStrength = 1;
        var keyData = key.GetComponent<UniversalAdditionalLightData>() ?? key.gameObject.AddComponent<UniversalAdditionalLightData>();
        keyData.softShadowQuality = SoftShadowQuality.High;

        // Moonlight from behind: a cool rim and a sheen on the wet road
        var moon = new GameObject("Moon").AddComponent<Light>();
        moon.transform.SetParent(s.transform, false);
        moon.type = LightType.Directional;
        moon.color = new Color(0.62f, 0.82f, 1.0f);
        moon.intensity = 0.15f;
        moon.shadows = LightShadows.Soft;
        moon.shadowStrength = 0.8f;
        moon.transform.localRotation = Quaternion.Euler(28, 200, 0);

        // Colored rim lights from the neons behind the character
        PointLight(s.transform, new Vector3(1.1f, 1.8f, 1.0f), global::Build.Hex("FF4FA0"), 2.0f, 3);
        PointLight(s.transform, new Vector3(-1.2f, 1.6f, 1.0f), global::Build.Hex("3FE4FF"), 1.8f, 3);

        // Neon pillars on an arc behind the character
        var neon = new[] { "NeonPink", "NeonCyan", "NeonYellow", "NeonCyan", "NeonPink", "NeonYellow", "NeonCyan" };
        var colors = new[] { "FF4FA0", "3FE4FF", "FFD45A", "3FE4FF", "FF4FA0", "FFD45A", "3FE4FF" };
        for (var i = 0; i < neon.Length; i++)
        {
            var a = -72 + i * 24f;
            var pos = global::Build.PolarPoint(a, 3.7f + (i % 2) * 0.5f);
            var pillar = Part(s.transform, "Pillar", "Pole", neon[i]);
            var h = 1.6f + (i * 37 % 5) * 0.25f;
            pillar.localPosition = pos + Vector3.up * h * 0.5f;
            pillar.localScale = new Vector3(0.8f, h, 0.8f);
            pillar.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            PointLight(s.transform, pos + Vector3.up * h * 0.6f, global::Build.Hex(colors[i]), 1.0f, 3.5f);
        }

        // Neon arch
        var arch = Part(s.transform, "Arch", "Ring", "NeonPink");
        arch.localPosition = new Vector3(0, 0.9f, 5.2f);
        arch.localScale = Vector3.one * 2.4f;
        arch.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        PointLight(s.transform, new Vector3(0, 2.4f, 4.6f), global::Build.Hex("FF4FA0"), 1.2f, 7);

        // Floating orbs
        void Orb(Vector3 pos, string mat, string color, float phase)
        {
            var orb = Part(s.transform, "Orb", "Ball", mat);
            orb.localPosition = pos;
            orb.localScale = Vector3.one * 0.26f;
            orb.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            var m = orb.gameObject.AddComponent<PropMotion>();
            m.CaptureBase();
            m.SlideOffset = Vector3.up * 0.25f;
            m.SlidePeriod = 3.2f;
            m.Phase = phase;
            var l = PointLight(orb, Vector3.zero, global::Build.Hex(color), 1.1f, 2.5f);
            l.transform.localScale = Vector3.one;
        }
        Orb(new Vector3(-1.6f, 0.75f, 1.0f), "NeonYellow", "FFD45A", 0);
        Orb(new Vector3(1.8f, 1.0f, 1.6f), "NeonMint", "5CFFC8", 1.1f);
        Orb(new Vector3(-2.4f, 1.3f, 2.6f), "NeonCyan", "3FE4FF", 2.0f);

        // Dark blocks for silhouettes
        global::Build.Block(s.transform, "NightBlock", new Vector3(-2.3f, 0, 0.3f), 0.6f, 20);
        global::Build.Block(s.transform, "NightBlock", new Vector3(-2.2f, 0.6f, 0.32f), 0.42f, 40);
        global::Build.Block(s.transform, "NightBlock", new Vector3(2.4f, 0, 0.5f), 0.55f, -18);
        global::Build.Ball(s.transform, "NightBlock", new Vector3(1.6f, 0, -0.9f), 0.4f);

        var cam = NewCamera(s.transform, "Camera", 34);
        cam.backgroundColor = global::Build.NightBackground;
        s.Camera = cam;
        var rig = Anim<OrbitCamera>(s.transform, "Camera Rig");
        rig.Targets = new[] { cam.transform };
        rig.Pivot = new Vector3(0, 0.55f, 0.3f);
        rig.Distance = 5.0f; rig.Pitch = 9; rig.Yaw = -28; rig.YawSpeed = 7; rig.PushIn = 0.12f; rig.PitchOffset = 1.5f;

        var dance = Anim<CharacterDance>(s.transform, "Character Motion");
        dance.Target = c.Character;
        dance.Position = Vector3.zero;
        dance.Yaw = 180 - 20;
        dance.SpinEvery = 8;
        return s;
    }

    // Daylight key. Each shot has its own sun so that the light direction
    // can suit the camera (side or three-quarter light rather than light
    // from behind the camera). The strong sky fill (SceneLook) keeps the
    // shadows light; the low-resolution shadow map (ProjectSettings) gives
    // them soft edges.
    static Light Sun(Transform parent, float pitch, float yaw)
    {
        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.transform.SetParent(parent, false);
        sun.transform.localRotation = Quaternion.Euler(pitch, yaw, 0);
        sun.type = LightType.Directional;
        sun.color = global::Build.Hex("FFEDE4");
        sun.intensity = 0.75f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 1;
        var data = sun.GetComponent<UniversalAdditionalLightData>() ?? sun.gameObject.AddComponent<UniversalAdditionalLightData>();
        data.softShadowQuality = SoftShadowQuality.High;
        return sun;
    }

    static Light PointLight(Transform parent, Vector3 position, Color color, float intensity, float range)
    {
        var l = new GameObject("Light").AddComponent<Light>();
        l.transform.SetParent(parent, false);
        l.transform.localPosition = position;
        l.type = LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.shadows = LightShadows.None;
        return l;
    }

    // Helpers

    static AnimationCurve Smooth(params (float t, float v)[] keys)
    {
        var curve = new AnimationCurve(keys.Select(k => new Keyframe(k.t, k.v, 0, 0)).ToArray());
        return curve;
    }

    static void ShotVolume(Transform parent, string profile)
    {
        var v = new GameObject("Volume").AddComponent<Volume>();
        v.transform.SetParent(parent, false);
        v.isGlobal = true;
        v.priority = 10;
        v.sharedProfile = Profiles.Load(profile);
    }

    static Transform Part(Transform parent, string name, string mesh, string mat)
      => global::Build.Prim(name, parent, mesh, mat);

    // narration: index of the narration clip (Assets/Audio/NN.wav)
    static T NewShot<T>(Transform parent, string name, int narration, params Caption[] captions) where T : Shot
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var shot = go.AddComponent<T>();
        shot.Narration = AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Audio/{narration:00}.wav");
        (shot.LeadIn, shot.Tail) = Timing[narration - 1];
        shot.Captions = captions;
        return shot;
    }

    static Caption C(float time, string text) => new Caption { Time = time, Text = text };

    static Camera NewCamera(Transform parent, string name, float fov, int renderer = global::Build.DefaultRenderer)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var cam = go.AddComponent<Camera>();
        cam.enabled = false;
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 80;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = global::Build.Background;
        cam.allowMSAA = true;
        cam.allowHDR = true;
        var data = cam.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = true;
        data.antialiasing = AntialiasingMode.None;
        data.dithering = true;
        data.renderShadows = true;
        data.SetRenderer(renderer);
        return cam;
    }

    static T Anim<T>(Transform parent, string name) where T : TimeAnimator
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.AddComponent<T>();
    }

    static CharacterIdle Idle(Transform parent, Transform character, Vector3 pos, float yaw)
    {
        var idle = Anim<CharacterIdle>(parent, "Character Motion");
        idle.Target = character;
        idle.Position = pos;
        idle.Yaw = yaw;
        return idle;
    }
}
