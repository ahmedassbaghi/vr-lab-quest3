using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.UI;

public static class MemoryGardenBuilder
{
    static double readyAt;

    [MenuItem("PRISMA/Abrir jardin de recuerdos")]
    public static void Open()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene(MemoryGarden.ScenePath);
        Selection.activeObject = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(MemoryGarden.ScenePath);
        EditorGUIUtility.PingObject(Selection.activeObject);
    }

    public static void CreateAndCheck()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var rig = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Samples/XR Interaction Toolkit/3.5.1/Starter Assets/Prefabs/XR Origin (XR Rig).prefab"));
        rig.name = "Quest XR Origin";
        new GameObject("XR Interaction Manager").AddComponent<XRInteractionManager>();
        var events = new GameObject("EventSystem", typeof(EventSystem), typeof(XRUIInputModule));
        events.GetComponent<XRUIInputModule>().enableMouseInput = true;
        events.GetComponent<XRUIInputModule>().enableXRInput = true;
        var camera = new GameObject("Desktop camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
        camera.tag = "MainCamera";
        camera.transform.position = new Vector3(-0.25f, 2.05f, -1.2f);
        camera.transform.LookAt(new Vector3(-0.4f, 1.35f, 2.35f));
        camera.fieldOfView = 50; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(0.025f, 0.045f, 0.065f);
        var garden = new GameObject("PRISMA / restoration experience").AddComponent<MemoryGarden>();
        garden.xrOrigin = rig; garden.desktopCamera = camera;
        rig.SetActive(false);
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), MemoryGarden.ScenePath);
        AssetDatabase.SaveAssets();
        SessionState.SetBool("MEMORY_GARDEN_CHECK", true);
        EditorApplication.isPlaying = true;
    }

    [InitializeOnLoadMethod]
    static void ResumeCheck()
    {
        if (!SessionState.GetBool("MEMORY_GARDEN_CHECK", false)) return;
        readyAt = 0; EditorApplication.update += Check;
    }

    static void Check()
    {
        if (!EditorApplication.isPlaying) return;
        if (readyAt == 0) { readyAt = EditorApplication.timeSinceStartup + 4; return; }
        if (EditorApplication.timeSinceStartup < readyAt) return;
        EditorApplication.update -= Check;
        SessionState.SetBool("MEMORY_GARDEN_CHECK", false);
        try
        {
            var garden = UnityEngine.Object.FindFirstObjectByType<MemoryGarden>();
            Require(garden != null && garden.Desktop, "Desktop preview is active without a headset");
            Require(!garden.Restored && garden.MatchingConditions == 0, "Starts dormant with four unmet conditions");
            Capture(garden.desktopCamera, "MemoryGarden-Dormant");
            var start = garden.Crystal.position;
            var size = garden.Crystal.localScale;
            Vector2 pickup = garden.desktopCamera.WorldToScreenPoint(start);
            pickup += new Vector2(3, 2);
            Require(garden.BeginDesktopDrag(pickup), "Mouse picks the visible crystal");
            garden.MoveDesktopDrag(pickup);
            Require(Vector3.Distance(start, garden.Crystal.position) < 0.001f, "Pickup does not jump");
            float depth = garden.desktopCamera.WorldToScreenPoint(start).z;
            garden.MoveDesktopDrag(pickup + new Vector2(70, 45));
            Require(Mathf.Abs(garden.desktopCamera.WorldToScreenPoint(garden.Crystal.position).z - depth) < 0.001f && garden.Crystal.localScale == size, "Dragging preserves depth and size");
            var offset = (Vector2)garden.desktopCamera.WorldToScreenPoint(start) - pickup;
            garden.MoveDesktopDrag((Vector2)garden.desktopCamera.WorldToScreenPoint(garden.Receiver.position) - offset);
            garden.EndDesktopDrag();
            Require(Vector3.Distance(garden.Crystal.position, garden.Receiver.position) < 0.001f && !garden.Restored, "Release snaps position without solving other conditions");
            Click("ACERCAR AL RECEPTOR");
            Require(!garden.Restored && garden.MatchingConditions == 1, "Position alone cannot solve the puzzle");
            Click("AMBAR");
            Require(!garden.Restored && garden.CrystalColor == "AMBAR", "Amber UI sets the color but does not solve the puzzle");
            Click("GIRO +15"); Click("GIRO +15"); Click("GIRO +15"); Click("INCLINAR +15");
            garden.Evaluate();
            Require(!garden.Restored && garden.MatchingConditions == 3, "Orientation matches; wrong size is rejected");
            garden.SetScale(1); Require(Mathf.Approximately(garden.Crystal.localScale.x, 0.65f), "Upper size limit clamps");
            garden.SetScale(-1); Require(Mathf.Approximately(garden.Crystal.localScale.x, 0.28f), "Lower size limit clamps");
            var sliders = UnityEngine.Object.FindObjectsByType<Slider>(FindObjectsSortMode.None);
            foreach (var slider in sliders) if (Mathf.Approximately(slider.maxValue, 0.65f)) slider.value = MemoryGarden.RequiredScale;
            garden.Evaluate(); Require(garden.Restored && garden.MatchingConditions == 4, "Complete pose restores the garden");
            Capture(garden.desktopCamera, "MemoryGarden-Restored");
            Click("NAVEGACION: TELETRANSPORTE"); Require(garden.ContinuousNavigation, "Navigation mode changes through UI");
            Click("GIRO: PASOS DE 30"); Require(garden.SmoothTurn, "Turn preference changes through UI");
            garden.SetSpeed(9); Require(Mathf.Approximately(garden.MovementSpeed, 2), "Movement speed clamps");
            Click("REINICIAR RECUERDO");
            Require(!garden.Restored && garden.CrystalColor == "CIAN" && Vector3.Distance(garden.Crystal.position, new Vector3(-0.72f, 1.45f, 1.65f)) < 0.01f, "Reset returns a fresh puzzle");
            Debug.Log("MEMORY_GARDEN_CHECK_PASSED: UI picking, partial rejection, pose, scale clamps, restoration, reset and navigation configuration.");
            EditorApplication.Exit(0);
        }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }

    static void Click(string title)
    {
        foreach (var button in UnityEngine.Object.FindObjectsByType<Button>(FindObjectsSortMode.None))
        {
            if (button.name != title) continue;
            var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            pointer.position = RectTransformUtility.WorldToScreenPoint(button.GetComponentInParent<Canvas>().worldCamera, button.transform.position);
            var hits = new System.Collections.Generic.List<RaycastResult>(); EventSystem.current.RaycastAll(pointer, hits);
            Require(hits.Exists(hit => hit.gameObject == button.gameObject), "Mouse ray reaches " + title);
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            return;
        }
        throw new Exception("Button missing: " + title);
    }
    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); Debug.Log("CHECK: " + message); }
    static void Capture(Camera camera, string name)
    {
        ShaderUtil.allowAsyncCompilation = false; Canvas.ForceUpdateCanvases();
        var target = new RenderTexture(1540, 1008, 24); camera.targetTexture = target; camera.Render();
        var previous = RenderTexture.active; RenderTexture.active = target;
        var texture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); texture.Apply();
        Directory.CreateDirectory("Preview"); File.WriteAllBytes("Preview/" + name + ".png", texture.EncodeToPNG());
        camera.targetTexture = null; RenderTexture.active = previous; UnityEngine.Object.DestroyImmediate(texture); UnityEngine.Object.DestroyImmediate(target);
    }
}
