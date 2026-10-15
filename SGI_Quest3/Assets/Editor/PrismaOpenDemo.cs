using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

public static class PrismaOpenDemo
{
    const string ScenePath = "Assets/Scenes/PrismaDemo.unity";

    [MenuItem("PRISMA/Abrir demo")]
    public static void Open()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene(ScenePath);
        Selection.activeObject = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(ScenePath);
        EditorGUIUtility.PingObject(Selection.activeObject);
    }

    [InitializeOnLoadMethod]
    static void OfferInitialScene()
    {
        if (UnityEngine.Application.isBatchMode || SessionState.GetBool("PRISMA_DEMO_OPENED", false)) return;
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) return;
            SessionState.SetBool("PRISMA_DEMO_OPENED", true);
            Open();
        };
    }
}
