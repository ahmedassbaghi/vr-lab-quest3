using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.OpenXR;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.OpenXR;

public static class EspectroBuild
{
    const string ScenePath = "Assets/Espectro/EspectroDeSala.unity";

    [MenuItem("Espectro de sala/Preparar escena y perfiles")]
    public static void Prepare()
    {
        Configure();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        new GameObject("Espectro de sala").AddComponent<EspectroGame>();
        var mrukPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Packages/com.meta.xr.mrutilitykit/Core/Tools/MRUK.prefab");
        if (!mrukPrefab) throw new System.InvalidOperationException("No se encontró el prefab MRUK. Espera a que Unity resuelva los paquetes.");
        var mrukObject = (GameObject)PrefabUtility.InstantiatePrefab(mrukPrefab, scene);
        var mruk = mrukObject.GetComponent<Meta.XR.MRUtilityKit.MRUK>();
        if (!mruk) throw new System.InvalidOperationException("El prefab de MRUK no contiene el gestor esperado.");
        mruk.EnableWorldLock = false;
        mruk.SceneSettings.DataSource = Meta.XR.MRUtilityKit.MRUK.SceneDataSource.Device;
        mruk.SceneSettings.LoadSceneOnStartup = true;
        mruk.SceneSettings.EnableHighFidelityScene = true;
        // The Quest runtime creates its camera rig; the script activates MRUK after it exists.
        mrukObject.SetActive(false);
        PrefabUtility.RecordPrefabInstancePropertyModifications(mruk);
        PrefabUtility.RecordPrefabInstancePropertyModifications(mrukObject);
        EditorUtility.SetDirty(mruk);
        PlayerSettings.companyName = "SGI";
        PlayerSettings.productName = "Espectro de sala";
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        ConfigureTargetTextures();
        AssetDatabase.SaveAssets();
    }

    static void Configure()
    {
        ConfigureRendering();
        var standalone = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Standalone);
        if (standalone)
        {
            var flag = new SerializedObject(standalone);
            flag.FindProperty("m_InitManagerOnStart").boolValue = false;
            flag.ApplyModifiedPropertiesWithoutUndo();
            var manager = standalone.AssignedSettings;
            if (manager)
            {
                foreach (var loader in manager.activeLoaders.ToArray()) manager.TryRemoveLoader(loader);
                EditorUtility.SetDirty(manager);
            }
        }
        PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
        var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        string[] enabled = {
            "com.unity.openxr.feature.metaquest", "MetaOpenXR-OpenXRLifeCycle",
            "com.unity.openxr.feature.arfoundation-meta-session", "com.unity.openxr.feature.arfoundation-meta-camera",
            "com.unity.openxr.feature.arfoundation-meta-plane", "com.unity.openxr.feature.arfoundation-meta-bounding-boxes",
            "com.unity.openxr.feature.arfoundation-meta-occlusion", "com.unity.openxr.feature.input.handtrackingsubsystem",
            "com.unity.openxr.feature.input.metahandtrackingaim", "com.unity.openxr.feature.input.handinteraction",
            "com.meta.openxr.feature.metaxr"
        };
        if (!settings) throw new System.InvalidOperationException("No está configurado OpenXR para Android.");
        var byId = settings.GetFeatures().Where(f => f).ToDictionary(f => new SerializedObject(f).FindProperty("featureIdInternal").stringValue);
        foreach (var pair in byId) pair.Value.enabled = enabled.Contains(pair.Key);
        var missing = enabled.Where(id => !byId.ContainsKey(id)).ToArray();
        if (missing.Length != 0) throw new System.InvalidOperationException("Faltan funciones OpenXR: " + string.Join(", ", missing));
        EditorUtility.SetDirty(settings);
        foreach (var f in settings.GetFeatures()) if (f) EditorUtility.SetDirty(f);
        PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, "com.sgi.espectrodesala");
        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel34;
        AssetDatabase.SaveAssets();
    }

    static void ConfigureRendering()
    {
        const string rendererPath = "Assets/Espectro/EspectroRenderer.asset";
        const string pipelinePath = "Assets/Espectro/EspectroURP.asset";
        var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
        if (!renderer)
        {
            renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
            renderer.name = "Espectro Renderer";
            AssetDatabase.CreateAsset(renderer, rendererPath);
        }
        var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);
        if (!pipeline)
        {
            pipeline = UniversalRenderPipelineAsset.Create(renderer);
            pipeline.name = "Espectro URP";
            pipeline.supportsHDR = false;
            pipeline.msaaSampleCount = 2;
            pipeline.renderScale = 1f;
            AssetDatabase.CreateAsset(pipeline, pipelinePath);
        }
        GraphicsSettings.defaultRenderPipeline = pipeline;
        QualitySettings.renderPipeline = pipeline;
        var pipelineGuid = AssetDatabase.AssetPathToGUID(pipelinePath);
        var qualityPath = "ProjectSettings/QualitySettings.asset";
        if (File.Exists(qualityPath)) File.WriteAllText(qualityPath, File.ReadAllText(qualityPath).Replace("fd42a132493b1f143a4963adcd530ef1", pipelineGuid));
        var graphicsPath = "ProjectSettings/GraphicsSettings.asset";
        if (File.Exists(graphicsPath))
        {
            var graphics = File.ReadAllText(graphicsPath).Replace("33fedc6e1cd8f18418200e3130c13882", "b14f41a94dde88c4fa9fed9ae80f7362");
            graphics = graphics.Replace("fd42a132493b1f143a4963adcd530ef1", pipelineGuid);
            File.WriteAllText(graphicsPath, graphics);
        }
        AssetDatabase.SaveAssets();
    }

    // Comprueba que los shaders propios compilan (útil sin generar un APK). Sale con código 1 si alguno falla.
    [MenuItem("Espectro de sala/Validar shaders")]
    public static void ValidateShaders()
    {
        bool failed = false;
        foreach (var name in new[] { "HoleMask", "CavityUnlit", "RoomDepthOccluder", "OpticaCircular" })
        {
            var shader = Resources.Load<Shader>(name);
            if (!shader) { UnityEngine.Debug.LogError("ESPECTRO SHADER " + name + ": no encontrado"); failed = true; continue; }
            bool error = ShaderUtil.ShaderHasError(shader);
            foreach (var m in ShaderUtil.GetShaderMessages(shader))
                UnityEngine.Debug.Log($"ESPECTRO SHADER {name}: {m.severity} línea {m.line}: {m.message}");
            UnityEngine.Debug.Log($"ESPECTRO SHADER {name}: {(error ? "ERROR" : "OK")} soportado={shader.isSupported}");
            failed |= error;
        }
        if (Application.isBatchMode) EditorApplication.Exit(failed ? 1 : 0);
    }

    [MenuItem("Espectro de sala/Compilar Windows")]
    public static void Windows()
    {
        EnsureScene();
        Build(BuildTarget.StandaloneWindows64, "../tmp/EspectroDemo/EspectroDeSala.exe");
    }

    [MenuItem("Espectro de sala/Compilar APK ARM64")]
    public static void Android()
    {
        if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
            throw new System.InvalidOperationException("No se pudo activar Android en Unity.");
        EnsureScene();
        var root = Directory.GetParent(Application.dataPath).FullName;
        var tempRoot = Path.GetFullPath(Path.Combine(root, "..", "tmp"));
        var exportPath = Path.GetFullPath(Path.Combine(tempRoot, "EspectroQuestGradle"));
        if (!exportPath.StartsWith(tempRoot + Path.DirectorySeparatorChar, System.StringComparison.OrdinalIgnoreCase))
            throw new System.InvalidOperationException("La ruta temporal Gradle debe permanecer dentro de tmp.");
        // Keep this stable export between builds. Deleting it also discards Gradle's
        // IL2CPP/CMake outputs, forcing every APK to rebuild all native libraries.
        Directory.CreateDirectory(exportPath);
        bool previousExport = EditorUserBuildSettings.exportAsGoogleAndroidProject;
        try
        {
            EditorUserBuildSettings.exportAsGoogleAndroidProject = true;
            Build(BuildTarget.Android, exportPath);
        }
        finally { EditorUserBuildSettings.exportAsGoogleAndroidProject = previousExport; }

        var editorRoot = Directory.GetParent(EditorApplication.applicationPath).FullName;
        var java = Path.Combine(editorRoot, "Data", "PlaybackEngines", "AndroidPlayer", "OpenJDK", "bin", "java.exe");
        var gradleLauncher = Path.Combine(editorRoot, "Data", "PlaybackEngines", "AndroidPlayer", "Tools", "gradle", "lib", "gradle-launcher-9.1.0.jar");
        if (!File.Exists(java) || !File.Exists(gradleLauncher)) throw new System.IO.FileNotFoundException("Faltan Java o Gradle del Android Build Support.");
        var stdout = new StringBuilder(); var stderr = new StringBuilder();
        var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = java, Arguments = $"-classpath \"{gradleLauncher}\" org.gradle.launcher.GradleMain assembleDebug",
                WorkingDirectory = exportPath, UseShellExecute = false, RedirectStandardOutput = true,
                RedirectStandardError = true, CreateNoWindow = true
            }
        };
        process.OutputDataReceived += (_, e) => { if (e.Data != null) stdout.AppendLine(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data != null) stderr.AppendLine(e.Data); };
        process.Start(); process.BeginOutputReadLine(); process.BeginErrorReadLine(); process.WaitForExit();
        if (process.ExitCode != 0) throw new System.Exception("Gradle assembleDebug falló: " + stdout + "\n" + stderr);
        var builtApk = Path.Combine(exportPath, "launcher", "build", "outputs", "apk", "debug", "launcher-debug.apk");
        if (!File.Exists(builtApk)) throw new System.IO.FileNotFoundException("Gradle terminó pero no creó el APK ARM64 esperado.", builtApk);
        var deliverable = Path.GetFullPath(Path.Combine(root, "..", "Entrega_Espectro_De_Sala", "EspectroDeSala.apk"));
        Directory.CreateDirectory(Path.GetDirectoryName(deliverable));
        File.Copy(builtApk, deliverable, true);
        UnityEngine.Debug.Log("ESPECTRO APK ARM64 generado: " + deliverable + " bytes=" + new FileInfo(deliverable).Length);
        // No borrar exportPath: ahí viven las cachés de Gradle/CMake de IL2CPP. Borrarla obligaba a
        // recompilar todo el C++ nativo en cada APK (varios minutos); conservándola sólo se recompila lo cambiado.
    }

    static void EnsureScene()
    {
        if (!File.Exists(ScenePath)) Prepare();
        else Configure();
        var scene = EditorSceneManager.OpenScene(ScenePath, UnityEditor.SceneManagement.OpenSceneMode.Single);
        var mruk = UnityEngine.Object.FindAnyObjectByType<Meta.XR.MRUtilityKit.MRUK>(UnityEngine.FindObjectsInactive.Include);
        if (mruk && !mruk.SceneSettings.EnableHighFidelityScene)
        {
            mruk.SceneSettings.EnableHighFidelityScene = true;
            PrefabUtility.RecordPrefabInstancePropertyModifications(mruk);
            EditorSceneManager.SaveScene(scene);
        }
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        ConfigureTargetTextures();
    }

    static void ConfigureTargetTextures()
    {
        SetTextureType("Assets/Espectro/Resources/Target/target_normal.png", TextureImporterType.NormalMap, true);
        SetTextureType("Assets/Espectro/Resources/Target/target_occlusionRoughnessMetallic.png", TextureImporterType.Default, false);
    }

    static void SetTextureType(string path, TextureImporterType type, bool srgb)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (!importer) return;
        if (importer.textureType == type && importer.sRGBTexture == srgb) return;
        importer.textureType = type;
        importer.sRGBTexture = srgb;
        importer.SaveAndReimport();
    }

    static void Build(BuildTarget target, string relative)
    {
        var root = Directory.GetParent(Application.dataPath).FullName;
        var destination = Path.GetFullPath(Path.Combine(root, relative));
        Directory.CreateDirectory(Path.GetDirectoryName(destination));
        var generatedBindings = Path.Combine(Path.GetDirectoryName(destination), "RuntimeActionBindings.json");
        if (File.Exists(generatedBindings)) File.Delete(generatedBindings);
        var report = BuildPipeline.BuildPlayer(new[] { ScenePath }, destination, target, BuildOptions.None);
        if (report.summary.result != BuildResult.Succeeded)
            throw new System.Exception($"Compilación {target}: {report.summary.result}, errores={report.summary.totalErrors}");
    }
}
