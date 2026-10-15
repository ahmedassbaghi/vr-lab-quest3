using System;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.UI;

public static class PrismaDemoBuilder
{
    const string ScenePath = "Assets/Scenes/PrismaDemo.unity";
    static readonly Color Neutral = new Color(0.28f, 0.42f, 0.52f);
    static double playReadyAt;

    public static void PlayCheck()
    {
        EditorSceneManager.OpenScene(ScenePath);
        SessionState.SetBool("PRISMA_PLAY_CHECK", true);
        EditorApplication.isPlaying = true;
    }

    [InitializeOnLoadMethod]
    static void ResumePlayCheck()
    {
        if (!SessionState.GetBool("PRISMA_PLAY_CHECK", false)) return;
        playReadyAt = 0;
        EditorApplication.update += CheckPlay;
    }

    static void CheckPlay()
    {
        if (!EditorApplication.isPlaying) return;
        if (playReadyAt == 0) { playReadyAt = EditorApplication.timeSinceStartup + 3; return; }
        if (EditorApplication.timeSinceStartup < playReadyAt) return;
        EditorApplication.update -= CheckPlay;
        SessionState.SetBool("PRISMA_PLAY_CHECK", false);
        try
        {
            var station = UnityEngine.Object.FindFirstObjectByType<PrismaStation>();
            if (!station.desktopInterface.activeSelf || station.xrOrigin.activeSelf)
                throw new Exception("Desktop fallback did not activate without a headset.");
            var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(station.amberButtons[1].gameObject, pointer, ExecuteEvents.pointerClickHandler);
            if (station.Mode != "AMBAR" || station.Activations != 1 || station.core.material.color != PrismaStation.Amber)
                throw new Exception("Amber UI click failed in Play mode.");
            ExecuteEvents.Execute(station.cyanButtons[1].gameObject, pointer, ExecuteEvents.pointerClickHandler);
            if (station.Mode != "CIAN" || station.Activations != 2 || station.core.material.color != PrismaStation.Cyan)
                throw new Exception("Cyan UI click failed in Play mode.");
            RenderPreview(station.desktopCamera, "PrismaDemo-Cyan");
            ExecuteEvents.Execute(station.cyanButtons[1].gameObject, pointer, ExecuteEvents.pointerClickHandler);
            if (station.Activations != 3 || !station.desktopStatus.text.Contains("3"))
                throw new Exception("Repeated UI click did not increment the counter.");
            Debug.Log("PRISMA_PLAY_CHECK_PASSED: desktop fallback, both UI clicks, colors, status and repeated clicks.");
            EditorApplication.Exit(0);
        }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }

    public static void Create()
    {
        Directory.CreateDirectory("Assets/Prisma/Materials");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.18f, 0.23f, 0.3f);
        var dark = Material("Midnight", new Color(0.035f, 0.055f, 0.09f));
        var steel = Material("Steel", new Color(0.11f, 0.17f, 0.23f));
        var glow = Material("Core", Neutral, true);
        var rim = Material("Indicators", Neutral, true);
        Geometry("Floor", PrimitiveType.Cube, new Vector3(0, -0.08f, 2), new Vector3(12, 0.16f, 12), dark);
        Geometry("Station plinth", PrimitiveType.Cylinder, new Vector3(0, 0.5f, 2), new Vector3(1.25f, 0.5f, 1.25f), steel);
        Geometry("Station top", PrimitiveType.Cylinder, new Vector3(0, 1.04f, 2), new Vector3(1.38f, 0.045f, 1.38f), dark);
        var lowerRim = Geometry("Energy ring", PrimitiveType.Cylinder, new Vector3(0, 1.11f, 2), new Vector3(0.78f, 0.035f, 0.78f), rim);
        Geometry("Core support", PrimitiveType.Cylinder, new Vector3(0, 1.18f, 2), new Vector3(0.4f, 0.06f, 0.4f), dark);
        var core = Geometry("PRISMA nucleus", PrimitiveType.Sphere, new Vector3(0, 1.52f, 2), Vector3.one * 0.52f, glow);
        var left = Geometry("Left status strip", PrimitiveType.Cube, new Vector3(-1.3f, 0.02f, 2), new Vector3(0.04f, 0.02f, 3.5f), rim);
        var right = Geometry("Right status strip", PrimitiveType.Cube, new Vector3(1.3f, 0.02f, 2), new Vector3(0.04f, 0.02f, 3.5f), rim);
        var key = new GameObject("Soft key light").AddComponent<Light>();
        key.type = LightType.Directional; key.intensity = 1.1f;
        key.transform.rotation = Quaternion.Euler(45, -30, 0);
        var coreLight = new GameObject("Nucleus light").AddComponent<Light>();
        coreLight.type = LightType.Point; coreLight.intensity = 3; coreLight.range = 4;
        coreLight.color = Neutral; coreLight.transform.position = new Vector3(0, 1.5f, 1.6f);

        var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Samples/XR Interaction Toolkit/3.5.1/Starter Assets/Prefabs/XR Origin (XR Rig).prefab");
        if (rigPrefab == null) throw new Exception("XR rig prefab is missing.");
        var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
        rig.name = "Quest 3 XR Origin";
        rig.transform.position = Vector3.zero;
        if (UnityEngine.Object.FindFirstObjectByType<XRInteractionManager>() == null)
            new GameObject("XR Interaction Manager").AddComponent<XRInteractionManager>();
        var events = new GameObject("EventSystem", typeof(EventSystem), typeof(XRUIInputModule));
        var module = events.GetComponent<XRUIInputModule>();
        module.enableMouseInput = true;
        module.enableXRInput = true;

        var camera = new GameObject("Desktop preview camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
        camera.transform.position = new Vector3(0, 1.85f, -1.3f);
        camera.transform.LookAt(new Vector3(0, 1.24f, 2));
        camera.fieldOfView = 48;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.025f, 0.04f, 0.07f);
        var controller = new GameObject("PRISMA Station").AddComponent<PrismaStation>();
        controller.core = core;
        controller.indicators = new[] { lowerRim, left, right };
        controller.coreLight = coreLight;
        controller.xrOrigin = rig;
        controller.desktopCamera = camera;
        var world = Canvas("VR control panel", true, camera);
        world.worldCamera = rig.GetComponentInChildren<Camera>(true);
        world.transform.position = new Vector3(0, 1.5f, 1.55f);
        world.transform.localScale = Vector3.one * 0.002f;
        var desktop = Canvas("Desktop preview controls", false, camera);
        controller.worldInterface = world.gameObject;
        controller.desktopInterface = desktop.gameObject;
        controller.worldStatus = Label(world.transform, "ELIGE UN COLOR PARA EL NUCLEO", 0, -285, 28, Color.white);
        controller.desktopStatus = Label(desktop.transform, "ELIGE UN COLOR PARA EL NUCLEO", 0, -285, 25, Color.white);
        Label(world.transform, "P R I S M A", 0, 290, 52, Color.white);
        Label(world.transform, "ESTACION CROMATICA / PROTOTIPO 01", 0, 240, 23, new Color(0.65f, 0.75f, 0.85f));
        Label(desktop.transform, "P R I S M A", 0, 290, 48, Color.white);
        Label(desktop.transform, "VISTA LOCAL  /  HAZ CLIC EN UN BOTON", 0, 242, 22, new Color(0.65f, 0.75f, 0.85f));
        controller.amberButtons = new[] {
            Button(world.transform, "01  AMBAR", -190, -190, PrismaStation.Amber, controller.PressAmber),
            Button(desktop.transform, "01  AMBAR", -190, -190, PrismaStation.Amber, controller.PressAmber) };
        controller.cyanButtons = new[] {
            Button(world.transform, "02  CIAN", 190, -190, PrismaStation.Cyan, controller.PressCyan),
            Button(desktop.transform, "02  CIAN", 190, -190, PrismaStation.Cyan, controller.PressCyan) };
        rig.SetActive(false);
        world.gameObject.SetActive(false);
        desktop.gameObject.SetActive(true);
        Verify(controller);
        foreach (var button in controller.amberButtons) ResetButton(button, PrismaStation.Amber);
        foreach (var button in controller.cyanButtons) ResetButton(button, PrismaStation.Cyan);
        // Save a neutral initial state after verification.
        glow.color = Neutral; glow.SetColor("_EmissionColor", Neutral * 1.2f);
        rim.color = Neutral; rim.SetColor("_EmissionColor", Neutral * 1.2f);
        coreLight.color = Neutral;
        controller.worldStatus.text = controller.desktopStatus.text = "ELIGE UN COLOR PARA EL NUCLEO";
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        RenderPreview(camera);
        Debug.Log("PRISMA_DEMO_COMPLETE: two buttons, feedback verified, scene saved.");
    }

    static Material Material(string name, Color color, bool emission = false)
    {
        var path = "Assets/Prisma/Materials/" + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null) { material = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(material, path); }
        material.color = color;
        if (emission) { material.EnableKeyword("_EMISSION"); material.SetColor("_EmissionColor", color * 1.2f); }
        return material;
    }

    static Renderer Geometry(string name, PrimitiveType type, Vector3 position, Vector3 scale, Material material)
    {
        var obj = GameObject.CreatePrimitive(type); obj.name = name;
        obj.transform.position = position; obj.transform.localScale = scale;
        obj.GetComponent<Renderer>().sharedMaterial = material;
        return obj.GetComponent<Renderer>();
    }

    static Canvas Canvas(string name, bool world, Camera camera)
    {
        var obj = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        var canvas = obj.GetComponent<Canvas>();
        canvas.renderMode = world ? RenderMode.WorldSpace : RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = camera;
        canvas.planeDistance = 1;
        ((RectTransform)obj.transform).sizeDelta = new Vector2(1000, 650);
        if (world) obj.AddComponent<TrackedDeviceGraphicRaycaster>();
        else { obj.AddComponent<GraphicRaycaster>(); var scaler = obj.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1000, 650); scaler.matchWidthOrHeight = 0.5f; }
        return canvas;
    }

    static TMP_Text Label(Transform parent, string text, float x, float y, float size, Color color)
    {
        var obj = new GameObject(text, typeof(RectTransform), typeof(TextMeshProUGUI));
        obj.transform.SetParent(parent, false);
        var rect = (RectTransform)obj.transform; rect.anchoredPosition = new Vector2(x, y); rect.sizeDelta = new Vector2(950, 70);
        var label = obj.GetComponent<TextMeshProUGUI>();
        label.text = text; label.fontSize = size; label.color = color;
        label.alignment = TextAlignmentOptions.Center; label.raycastTarget = false;
        label.font = TMP_Settings.defaultFontAsset;
        return label;
    }

    static Button Button(Transform parent, string title, float x, float y, Color color, UnityAction onClick)
    {
        var obj = new GameObject(title, typeof(RectTransform), typeof(Image), typeof(Button));
        obj.transform.SetParent(parent, false);
        var rect = (RectTransform)obj.transform; rect.anchoredPosition = new Vector2(x, y); rect.sizeDelta = new Vector2(330, 88);
        obj.GetComponent<Image>().color = Color.white;
        var button = obj.GetComponent<Button>(); var colors = button.colors;
        colors.normalColor = color * 0.6f; colors.normalColor = new Color(colors.normalColor.r, colors.normalColor.g, colors.normalColor.b, 1);
        colors.highlightedColor = Color.Lerp(color, Color.white, 0.25f); colors.pressedColor = color * 0.45f; colors.selectedColor = colors.highlightedColor;
        button.colors = colors;
        Label(obj.transform, title, 0, 0, 29, new Color(0.025f, 0.04f, 0.07f));
        UnityEventTools.AddPersistentListener(button.onClick, onClick);
        return button;
    }

    static void ResetButton(Button button, Color accent)
    {
        var colors = button.colors;
        colors.normalColor = new Color(accent.r * 0.6f, accent.g * 0.6f, accent.b * 0.6f, 1);
        button.colors = colors;
    }

    static void Verify(PrismaStation station)
    {
        station.PressAmber();
        if (station.Mode != "AMBAR" || station.Activations != 1 || station.core.sharedMaterial.color != PrismaStation.Amber)
            throw new Exception("Amber feedback failed.");
        station.PressCyan(); station.PressCyan();
        if (station.Mode != "CIAN" || station.Activations != 3 || !station.desktopStatus.text.Contains("3") || station.core.sharedMaterial.color != PrismaStation.Cyan)
            throw new Exception("Cyan feedback or repeated click failed.");
        foreach (var button in station.amberButtons)
            if (button.onClick.GetPersistentEventCount() != 1) throw new Exception("Amber button is not connected.");
        foreach (var button in station.cyanButtons)
            if (button.onClick.GetPersistentEventCount() != 1) throw new Exception("Cyan button is not connected.");
    }

    static void RenderPreview(Camera camera, string name = "PrismaDemo")
    {
        ShaderUtil.allowAsyncCompilation = false;
        UnityEngine.Canvas.ForceUpdateCanvases();
        var target = new RenderTexture(1400, 900, 24);
        camera.targetTexture = target; camera.Render();
        var previous = RenderTexture.active; RenderTexture.active = target;
        var image = new Texture2D(1400, 900, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, 1400, 900), 0, 0); image.Apply();
        Directory.CreateDirectory("Preview"); File.WriteAllBytes("Preview/" + name + ".png", image.EncodeToPNG());
        camera.targetTexture = null; RenderTexture.active = previous;
        UnityEngine.Object.DestroyImmediate(image); UnityEngine.Object.DestroyImmediate(target);
    }
}
