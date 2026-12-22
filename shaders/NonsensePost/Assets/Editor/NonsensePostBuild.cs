using System.IO;
using UnityEditor;
using UnityEditor.Build.Pipeline;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Builds the Nonsense screen shaders into one AssetBundle for Windows.
/// Run from the command line (shaders/build-shaders.ps1) or from the
/// "Nonsense > Build shader bundle" menu.
/// </summary>
public static class NonsensePostBuild
{
    // Every shader in Assets/NonsensePost goes in the one bundle (screen shaders,
    // chams looks, glass blur, UI glass).
    private const string ShaderFolder = "Assets/NonsensePost";
    private const string BundleName = "nonsensepost.bundle";

    private static string[] ShaderAssets()
    {
        string[] guids = AssetDatabase.FindAssets("t:Shader", new[] { ShaderFolder });
        var paths = new string[guids.Length];
        for (int i = 0; i < guids.Length; i++) paths[i] = AssetDatabase.GUIDToAssetPath(guids[i]);
        System.Array.Sort(paths, System.StringComparer.Ordinal);
        Debug.Log("[Nonsense] Shaders in the bundle: " + string.Join(", ", paths));
        return paths;
    }

    [MenuItem("Nonsense/Build shader bundle")]
    public static void Build()
    {
        // The game renders VR in single-pass instanced: keep those shader variants.
        PlayerSettings.stereoRenderingPath = StereoRenderingPath.Instancing;

        // Without an active URP asset, Unity strips every shader tagged
        // RenderPipeline=UniversalPipeline and the bundle ships empty shaders.
        // Recreated every build, renderer saved too: a pipeline asset whose
        // renderer only lived in memory reloads as "Default Renderer is missing"
        // and URP then strips everything again.
        const string PipelinePath = "Assets/NonsensePost/BuildPipeline.asset";
        const string RendererPath = "Assets/NonsensePost/BuildRenderer.asset";
        AssetDatabase.DeleteAsset(PipelinePath);
        AssetDatabase.DeleteAsset(RendererPath);
        var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
        AssetDatabase.CreateAsset(renderer, RendererPath);
        var pipeline = UniversalRenderPipelineAsset.Create(renderer);
        AssetDatabase.CreateAsset(pipeline, PipelinePath);
        AssetDatabase.SaveAssets();
        GraphicsSettings.defaultRenderPipeline = pipeline;
        QualitySettings.renderPipeline = pipeline;

        string output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "build"));
        Directory.CreateDirectory(output);

        var builds = new[]
        {
            new AssetBundleBuild
            {
                assetBundleName = BundleName,
                assetNames = ShaderAssets()
            }
        };

        // Scriptable Build Pipeline (what Addressables and the game's own bundles use).
        // The legacy BuildPipeline.BuildAssetBundles in 6000.2 wrote a bundle without
        // its AssetBundle object, which the game rejects as "not compatible".
        var manifest =CompatibilityBuildPipeline.BuildAssetBundles(output, builds,
            BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.ForceRebuildAssetBundle,
            BuildTarget.StandaloneWindows64);

        if (manifest == null)
        {
            Debug.LogError("[Nonsense] Shader bundle build FAILED (see the errors above).");
            if (Application.isBatchMode) EditorApplication.Exit(1);
            return;
        }
        Debug.Log("[Nonsense] Shader bundle built: " + Path.Combine(output, BundleName));
    }
}
