using System;
using System.Reflection;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class SGILabSetup
{
    public static void Configure()
    {
        PlayerSettings.companyName = "SGI";
        PlayerSettings.productName = "SGI Quest 3";
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.sgi.quest3");
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        var method = typeof(OVRProjectSetup).GetMethod("FixTasks", BindingFlags.Static | BindingFlags.NonPublic);
        var filterType = method.GetParameters()[1].ParameterType;
        var taskType = filterType.GetGenericArguments()[0].GetGenericArguments()[0];
        var filterMethod = typeof(SGILabSetup).GetMethod(nameof(AutomaticSettings)).MakeGenericMethod(taskType);
        var filter = Delegate.CreateDelegate(filterType, filterMethod);
        foreach (var group in new[] { BuildTargetGroup.Standalone, BuildTargetGroup.Android })
            method.Invoke(null, new object[] { group, filter, Enum.Parse(method.GetParameters()[2].ParameterType, "Disabled"), true, null });
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();
        Debug.Log("SGI_SETUP_COMPLETE: Unity " + Application.unityVersion);
    }
    public static List<T> AutomaticSettings<T>(IEnumerable<T> tasks)
    {
        // Keep external installers and manual account steps out of project configuration.
        return tasks.Where(task =>
            (bool)typeof(T).GetProperty("FixAutomatic").GetValue(task) &&
            typeof(T).GetProperty("AsyncFixAction").GetValue(task) == null).ToList();
    }
}
