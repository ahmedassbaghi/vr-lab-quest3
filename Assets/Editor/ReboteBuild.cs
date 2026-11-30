using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.OpenXR;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.OpenXR;

public static class ReboteBuild
{
    const string Path = "Assets/Rebote/OrquestaDeRebote.unity";

    [MenuItem("Orquesta de rebote/Preparar escena")]
    public static void Prepare()
    {
        Configure();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var app = new GameObject("Orquesta de rebote").AddComponent<ReboteGame>();
        app.lit = Shader.Find("Universal Render Pipeline/Lit");
        PlayerSettings.productName = "Orquesta de rebote";
        app.roomDepth = Shader.Find("Aula/RoomDepth");
        if (!app.lit || !app.roomDepth) throw new System.Exception("Falta un shader.");
        EditorSceneManager.SaveScene(scene, Path);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Path, true) };
        AssetDatabase.SaveAssets();
    }

    static void Configure()
    {
        var standalone = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Standalone);
        if (standalone)
        {
            var flag = new SerializedObject(standalone);
            flag.FindProperty("m_InitManagerOnStart").boolValue = false;
            flag.ApplyModifiedPropertiesWithoutUndo();
            var manager=standalone.AssignedSettings;
            if(manager)
            {
                foreach(var loader in manager.activeLoaders.ToArray())
                    manager.TryRemoveLoader(loader);
                EditorUtility.SetDirty(manager);
            }
        }
        PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
        var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        string[] enabled = {
            "com.unity.openxr.feature.metaquest",
            "MetaOpenXR-OpenXRLifeCycle",
            "com.unity.openxr.feature.arfoundation-meta-session",
            "com.unity.openxr.feature.arfoundation-meta-camera",
            "com.unity.openxr.feature.arfoundation-meta-plane",
            "com.unity.openxr.feature.arfoundation-meta-bounding-boxes",
            "com.unity.openxr.feature.input.handtrackingsubsystem",
            "com.unity.openxr.feature.input.metahandtrackingaim",
            "com.unity.openxr.feature.input.handinteraction",
            "com.unity.openxr.feature.arfoundation-meta-occlusion"
        };
        if (settings == null) throw new System.InvalidOperationException("Falta configuración OpenXR Android.");
        var byId = settings.GetFeatures().Where(f => f).ToDictionary(
            feature => new SerializedObject(feature).FindProperty("featureIdInternal").stringValue);
        foreach (var pair in byId)
            pair.Value.enabled = enabled.Contains(pair.Key);
        EditorUtility.SetDirty(settings);
        foreach (var feature in settings.GetFeatures()) EditorUtility.SetDirty(feature);
        var required = enabled.Where(id => !byId.ContainsKey(id)).ToArray();
        if (required.Length != 0) throw new System.InvalidOperationException(string.Join(", ", required));
        PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, "com.sgi.orquestaderebote");
        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        AssetDatabase.SaveAssets();
    }

    [MenuItem("Orquesta de rebote/Compilar APK")]
    public static void Android()
    {
        ReboteVerification.Run();
        Build(BuildTarget.Android, "../Entrega_Orquesta_De_Rebote/OrquestaDeRebote.apk");
    }
    public static void Windows()
    {
        ReboteVerification.Run();
        Build(BuildTarget.StandaloneWindows64, "../tmp/ReboteDemo/OrquestaDeRebote.exe");
    }

    static void Build(BuildTarget target, string relative)
    {
        if (!File.Exists(Path)) Prepare();
        else Configure();
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        var destination = System.IO.Path.GetFullPath(relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(destination));
        var report = BuildPipeline.BuildPlayer(new[] { Path }, destination, target, BuildOptions.None);
        if (report.summary.result != BuildResult.Succeeded)
            throw new System.Exception($"Build {target}: {report.summary.result} ({report.summary.totalErrors} errores)");
    }
}
