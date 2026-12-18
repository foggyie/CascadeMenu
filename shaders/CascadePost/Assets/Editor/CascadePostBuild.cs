using System.IO;
using UnityEditor;
using UnityEditor.Build.Pipeline;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Builds the Cascade screen shaders into one AssetBundle for Windows.
/// Run from the command line (shaders/build-shaders.ps1) or from the
/// "Cascade > Build shader bundle" menu.
/// </summary>
public static class CascadePostBuild
{
    // Every shader in Assets/CascadePost goes in the one bundle (screen shaders,
    // chams looks, glass blur, UI glass).
    private const string ShaderFolder = "Assets/CascadePost";
    private const string BundleName = "cascadepost.bundle";

    private static string[] ShaderAssets()
    {
        string[] guids = AssetDatabase.FindAssets("t:Shader", new[] { ShaderFolder });
        var paths = new string[guids.Length];
        for (int i = 0; i < guids.Length; i++) paths[i] = AssetDatabase.GUIDToAssetPath(guids[i]);
        System.Array.Sort(paths, System.StringComparer.Ordinal);
        Debug.Log("[Cascade] Shaders in the bundle: " + string.Join(", ", paths));
        return paths;
    }

    [MenuItem("Cascade/Build shader bundle")]
    public static void Build()
    {
        // The game renders VR in single-pass instanced: keep those shader variants.
        PlayerSettings.stereoRenderingPath = StereoRenderingPath.Instancing;

        // Without an active URP asset, Unity strips every shader tagged
        // RenderPipeline=UniversalPipeline and the bundle ships empty shaders.
        // Recreated every build, renderer saved too: a pipeline asset whose
        // renderer only lived in memory reloads as "Default Renderer is missing"
        // and URP then strips everything again.
        const string PipelinePath = "Assets/CascadePost/BuildPipeline.asset";
        const string RendererPath = "Assets/CascadePost/BuildRenderer.asset";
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
            Debug.LogError("[Cascade] Shader bundle build FAILED (see the errors above).");
            if (Application.isBatchMode) EditorApplication.Exit(1);
            return;
        }
        Debug.Log("[Cascade] Shader bundle built: " + Path.Combine(output, BundleName));
    }
}
