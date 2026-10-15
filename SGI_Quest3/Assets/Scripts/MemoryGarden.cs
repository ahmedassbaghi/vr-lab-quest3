using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>One complete restoration puzzle, shared by desktop and tracked VR input.</summary>
public class MemoryGarden : MonoBehaviour
{
    public GameObject xrOrigin;
    public Camera desktopCamera;
    public bool Desktop { get; private set; }
    public bool Restored { get; private set; }
    public bool ContinuousNavigation { get; private set; }
    public bool SmoothTurn { get; private set; }
    public float MovementSpeed { get; private set; } = 1f;
    public string CrystalColor { get; private set; } = "CIAN";
    public Transform Crystal => crystal;
    public Transform Receiver => receiver;
    public int MatchingConditions { get; private set; }
    public const float RequiredScale = 0.46f;
    public static readonly Quaternion RequiredRotation = Quaternion.Euler(0, 45, 15);
    public const string ScenePath = "Assets/Scenes/MemoryGarden.unity";

    Transform crystal, receiver, butterfly;
    XRGrabInteractable grab;
    Renderer crystalRenderer;
    Material crystalMaterial, targetMaterial, gardenMaterial, flowerMaterial;
    readonly List<Transform> plants = new List<Transform>();
    readonly List<Vector3> plantScales = new List<Vector3>();
    readonly List<TMP_Text> statusLabels = new List<TMP_Text>();
    readonly List<TMP_Text> navigationLabels = new List<TMP_Text>();
    readonly List<TMP_Text> turnLabels = new List<TMP_Text>();
    readonly List<TMP_Text> sizeLabels = new List<TMP_Text>();
    readonly List<TMP_Text> speedLabels = new List<TMP_Text>();
    readonly List<Slider> scaleSliders = new List<Slider>();
    Canvas desktopUI, worldUI;
    AudioSource audioSource;
    Light gardenLight;
    Vector3 cradle = new Vector3(-0.72f, 1.45f, 1.65f);
    bool dragging, selected, hovering;
    Plane desktopDragPlane;
    Vector3 desktopDragOffset;
    float handDistance, handScale, cameraPitch;
    float restoreTime;
    int lastConditions = -1;
    ContinuousMoveProvider move;
    SnapTurnProvider snap;
    ContinuousTurnProvider turn;
    TeleportationProvider teleport;
    Material MakeMaterial(string name, Color color, float emission = 0)
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
        material.color = color;
        if (emission > 0) { material.EnableKeyword("_EMISSION"); material.SetColor("_EmissionColor", color * emission); }
        return material;
    }

    void Awake()
    {
        BuildWorld();
        audioSource = gameObject.AddComponent<AudioSource>(); audioSource.playOnAwake = false;
        move = xrOrigin.GetComponentInChildren<ContinuousMoveProvider>(true);
        snap = xrOrigin.GetComponentInChildren<SnapTurnProvider>(true);
        turn = xrOrigin.GetComponentInChildren<ContinuousTurnProvider>(true);
        teleport = xrOrigin.GetComponentInChildren<TeleportationProvider>(true);
        BuildInterface();
        Evaluate();
    }

    IEnumerator Start()
    {
        float deadline = Time.realtimeSinceStartup + 1.5f;
        while (!XRSettings.isDeviceActive && Time.realtimeSinceStartup < deadline) yield return null;
        cameraPitch = Mathf.DeltaAngle(0, desktopCamera.transform.eulerAngles.x);
        Desktop = !XRSettings.isDeviceActive && Application.platform != RuntimePlatform.Android;
        xrOrigin.SetActive(!Desktop); desktopCamera.gameObject.SetActive(Desktop);
        desktopUI.gameObject.SetActive(Desktop); worldUI.gameObject.SetActive(!Desktop);
        ApplyNavigation();
    }

    void BuildWorld()
    {
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.15f, 0.19f, 0.23f);
        var dark = MakeMaterial("Obsidian", new Color(0.035f, 0.055f, 0.065f));
        var stone = MakeMaterial("Slate", new Color(0.15f, 0.19f, 0.22f));
        var line = MakeMaterial("Guide light", new Color(0.24f, 0.7f, 0.7f), 0.8f);
        gardenMaterial = MakeMaterial("Dormant leaves", new Color(0.24f, 0.28f, 0.27f));
        flowerMaterial = MakeMaterial("Dormant petals", new Color(0.32f, 0.33f, 0.31f));
        crystalMaterial = MakeMaterial("Crystal", PrismaStation.Cyan, 0.7f);
        targetMaterial = MakeMaterial("Receiver outline", new Color(1f, 0.64f, 0.2f), 0.8f);
        Shape("Laboratory floor", PrimitiveType.Cube, new Vector3(0, -0.08f, 2), new Vector3(12, 0.16f, 12), dark);
        Shape("Memory altar", PrimitiveType.Cylinder, new Vector3(0, 0.45f, 2.65f), new Vector3(3.1f, 0.45f, 2.1f), stone);
        Shape("Memory basin", PrimitiveType.Cylinder, new Vector3(0, 0.95f, 2.65f), new Vector3(2.9f, 0.07f, 1.95f), dark);
        Shape("Crystal cradle", PrimitiveType.Cylinder, new Vector3(-0.72f, 1.07f, 1.65f), new Vector3(0.48f, 0.06f, 0.48f), stone);
        for (int i = -1; i <= 1; i += 2)
            Shape("Navigation guide", PrimitiveType.Cube, new Vector3(i * 2.4f, 0.008f, 2), new Vector3(0.025f, 0.01f, 6), line);
        var light = new GameObject("Museum key light").AddComponent<Light>();
        light.type = LightType.Directional; light.intensity = 1.15f; light.transform.rotation = Quaternion.Euler(45, -25, 0);
        gardenLight = new GameObject("Memory glow").AddComponent<Light>();
        gardenLight.type = LightType.Point; gardenLight.range = 5; gardenLight.intensity = 0;
        gardenLight.transform.position = new Vector3(0, 2, 2.7f); gardenLight.color = PrismaStation.Amber;

        receiver = new GameObject("Receiver / required pose").transform;
        receiver.position = new Vector3(0.72f, 1.45f, 1.85f); receiver.rotation = RequiredRotation;
        var mesh = CrystalMesh();
        var outline = new GameObject("Target silhouette", typeof(MeshFilter), typeof(MeshRenderer));
        outline.transform.SetParent(receiver, false); outline.transform.localScale = Vector3.one * RequiredScale;
        outline.GetComponent<MeshFilter>().sharedMesh = mesh;
        var wire = new GameObject("Target edges").transform; wire.SetParent(receiver, false);
        var vertices = mesh.vertices;
        foreach (var edge in new[] { new[]{0,2}, new[]{0,3}, new[]{0,4}, new[]{0,5}, new[]{1,2}, new[]{1,3}, new[]{1,4}, new[]{1,5}, new[]{2,3}, new[]{3,4}, new[]{4,5}, new[]{5,2} })
        {
            var renderer = new GameObject("Hologram edge").AddComponent<LineRenderer>(); renderer.transform.SetParent(wire, false);
            renderer.useWorldSpace = false; renderer.positionCount = 2; renderer.startWidth = renderer.endWidth = 0.008f;
            renderer.sharedMaterial = targetMaterial; renderer.SetPosition(0, vertices[edge[0]] * RequiredScale); renderer.SetPosition(1, vertices[edge[1]] * RequiredScale);
        }
        outline.GetComponent<MeshRenderer>().enabled = false;
        var crystalObject = new GameObject("Memory crystal", typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider), typeof(Rigidbody));
        crystal = crystalObject.transform; crystal.position = cradle; crystal.localScale = Vector3.one * 0.34f;
        crystalObject.GetComponent<MeshFilter>().sharedMesh = mesh;
        crystalRenderer = crystalObject.GetComponent<MeshRenderer>(); crystalRenderer.sharedMaterial = crystalMaterial;
        var collider = crystalObject.GetComponent<MeshCollider>(); collider.sharedMesh = mesh; collider.convex = true;
        var body = crystalObject.GetComponent<Rigidbody>(); body.isKinematic = true; body.useGravity = false;
        grab = crystalObject.AddComponent<XRGrabInteractable>(); grab.selectMode = InteractableSelectMode.Multiple;
        grab.movementType = XRBaseInteractable.MovementType.Kinematic;
        grab.trackScale = false; grab.throwOnDetach = false;
        grab.selectEntered.AddListener(_ => { selected = true; handDistance = 0; Haptic(0.18f); });
        grab.selectExited.AddListener(_ => { handDistance = 0; if (!grab.isSelected) Evaluate(); });
        grab.hoverEntered.AddListener(_ => hovering = true); grab.hoverExited.AddListener(_ => hovering = false);

        for (int i = 0; i < 5; i++)
        {
            float x = -1.0f + i * 0.45f, z = 2.6f + (i % 2) * 0.28f;
            Shape("Miniature trunk", PrimitiveType.Cylinder, new Vector3(x, 1.19f, z), new Vector3(0.065f, 0.2f, 0.065f), stone);
            var leaf = Shape("Sleeping crown", PrimitiveType.Sphere, new Vector3(x, 1.55f + (i % 2) * 0.12f, z), new Vector3(0.36f, 0.48f, 0.36f), gardenMaterial).transform;
            plants.Add(leaf); plantScales.Add(leaf.localScale);
        }
        for (int i = 0; i < 10; i++)
        {
            float angle = i * Mathf.PI * 2 / 10;
            var bloom = Shape("Sleeping flower", PrimitiveType.Sphere, new Vector3(Mathf.Cos(angle) * 0.85f, 1.065f, 2.7f + Mathf.Sin(angle) * 0.45f), Vector3.one * 0.09f, flowerMaterial).transform;
            plants.Add(bloom); plantScales.Add(bloom.localScale);
        }
        butterfly = new GameObject("Memory butterfly").transform;
        var wing = Shape("Left wing", PrimitiveType.Cube, Vector3.zero, new Vector3(0.12f, 0.01f, 0.06f), targetMaterial).transform;
        wing.SetParent(butterfly, false); wing.localPosition = new Vector3(-0.055f, 0, 0);
        wing = Shape("Right wing", PrimitiveType.Cube, Vector3.zero, new Vector3(0.12f, 0.01f, 0.06f), targetMaterial).transform;
        wing.SetParent(butterfly, false); wing.localPosition = new Vector3(0.055f, 0, 0);
        butterfly.gameObject.SetActive(false);
        var area = GameObject.Find("Laboratory floor").AddComponent<TeleportationArea>();
        area.teleportationProvider = xrOrigin.GetComponentInChildren<TeleportationProvider>(true);
    }

    static Mesh CrystalMesh()
    {
        var mesh = new Mesh { name = "Asymmetric faceted crystal" };
        mesh.vertices = new[] { new Vector3(0,1,0), new Vector3(0,-0.7f,0), new Vector3(0.5f,0,0), new Vector3(0,0,0.32f), new Vector3(-0.5f,0,0), new Vector3(0,0,-0.32f) };
        mesh.triangles = new[] { 0,3,2, 0,4,3, 0,5,4, 0,2,5, 1,2,3, 1,3,4, 1,4,5, 1,5,2 };
        mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
    }

    Renderer Shape(string name, PrimitiveType type, Vector3 position, Vector3 scale, Material material)
    {
        var obj = GameObject.CreatePrimitive(type); obj.name = name; obj.transform.SetParent(transform, false);
        obj.transform.position = position; obj.transform.localScale = scale; obj.GetComponent<Renderer>().sharedMaterial = material;
        if (name != "Laboratory floor" && name != "Memory altar" && name != "Memory basin") Destroy(obj.GetComponent<Collider>());
        return obj.GetComponent<Renderer>();
    }

    void Update()
    {
        if (Desktop) DesktopInput();
        if (!Restored && grab.interactorsSelecting.Count >= 2)
        {
            float distance = Vector3.Distance(grab.interactorsSelecting[0].transform.position, grab.interactorsSelecting[1].transform.position);
            if (handDistance == 0) { handDistance = Mathf.Max(distance, 0.05f); handScale = crystal.localScale.x; }
            SetScale(handScale * distance / handDistance);
        }
        else handDistance = 0;
        if (grab.isSelected && !Restored)
        {
            var controller = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (controller.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out Vector2 stick))
            {
                if (Mathf.Abs(stick.y) > 0.25f) SetScale(crystal.localScale.x + stick.y * Time.deltaTime * 0.12f);
                if (Mathf.Abs(stick.x) > 0.25f) crystal.Rotate(Vector3.up, stick.x * Time.deltaTime * 45, Space.World);
            }
        }
        if (!Restored)
        {
            crystalMaterial.SetColor("_EmissionColor", crystalMaterial.color * (hovering || selected ? 1.3f : 0.65f));
            if (crystal.position.y < 0.2f || Vector3.Distance(crystal.position, cradle) > 8) ResetCrystal();
            Evaluate();
        }
        else
        {
            float t = Mathf.Clamp01((Time.time - restoreTime) / 1.2f);
            for (int i = 0; i < plants.Count; i++) plants[i].localScale = plantScales[i] * Mathf.Lerp(0.55f, 1, t);
            butterfly.position = new Vector3(Mathf.Cos(Time.time * 0.6f) * 0.65f, 1.85f + Mathf.Sin(Time.time * 2) * 0.1f, 2.75f + Mathf.Sin(Time.time * 0.6f) * 0.35f);
            butterfly.rotation = Quaternion.Euler(Mathf.Sin(Time.time * 15) * 15, -Time.time * 35, 0);
        }
        ApplyNavigation();
    }

    void DesktopInput()
    {
        var mouse = Mouse.current; var keyboard = Keyboard.current;
        if (mouse != null)
        {
            bool overUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            if (mouse.leftButton.wasPressedThisFrame && !overUI && !Restored)
            {
                BeginDesktopDrag(mouse.position.ReadValue());
            }
            if (dragging && mouse.leftButton.isPressed)
            {
                MoveDesktopDrag(mouse.position.ReadValue());
            }
            if (mouse.leftButton.wasReleasedThisFrame) EndDesktopDrag();
            if (selected && !dragging && !overUI && mouse.scroll.ReadValue().y != 0) SetScale(crystal.localScale.x + Mathf.Sign(mouse.scroll.ReadValue().y) * 0.02f);
            if (!dragging && mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue(); desktopCamera.transform.Rotate(Vector3.up, delta.x * 0.12f, Space.World);
                cameraPitch = Mathf.Clamp(cameraPitch - delta.y * 0.12f, -30, 45);
                desktopCamera.transform.localEulerAngles = new Vector3(cameraPitch, desktopCamera.transform.eulerAngles.y, 0);
            }
        }
        if (keyboard == null) return;
        if (selected && !Restored)
        {
            if (keyboard.qKey.wasPressedThisFrame) RotateLeft(); if (keyboard.eKey.wasPressedThisFrame) RotateRight();
            if (keyboard.rKey.wasPressedThisFrame) TiltUp(); if (keyboard.fKey.wasPressedThisFrame) TiltDown();
        }
        if (ContinuousNavigation && !dragging)
        {
            Vector3 direction = Vector3.zero;
            if (keyboard.wKey.isPressed) direction += desktopCamera.transform.forward;
            if (keyboard.sKey.isPressed) direction -= desktopCamera.transform.forward;
            if (keyboard.aKey.isPressed) direction -= desktopCamera.transform.right;
            if (keyboard.dKey.isPressed) direction += desktopCamera.transform.right;
            direction.y = 0; desktopCamera.transform.position += Vector3.ClampMagnitude(direction, 1) * MovementSpeed * Time.deltaTime;
            var p = desktopCamera.transform.position; p.x = Mathf.Clamp(p.x, -3, 3); p.z = Mathf.Clamp(p.z, -2, 4); desktopCamera.transform.position = p;
        }
    }

    public bool BeginDesktopDrag(Vector2 screenPosition)
    {
        if (!Desktop || Restored) return false;
        var ray = desktopCamera.ScreenPointToRay(screenPosition);
        Physics.SyncTransforms();
        if (!crystal.GetComponent<Collider>().Raycast(ray, out var hit, 12)) return false;
        // Keep the pickup point under the cursor and preserve camera depth.
        desktopDragPlane = new Plane(desktopCamera.transform.forward, crystal.position);
        if (!desktopDragPlane.Raycast(ray, out var distance)) return false;
        desktopDragOffset = crystal.position - ray.GetPoint(distance);
        dragging = selected = true;
        return true;
    }

    public void MoveDesktopDrag(Vector2 screenPosition)
    {
        if (!dragging) return;
        var ray = desktopCamera.ScreenPointToRay(screenPosition);
        if (desktopDragPlane.Raycast(ray, out var distance))
            crystal.position = ray.GetPoint(distance) + desktopDragOffset;
    }

    public void EndDesktopDrag()
    {
        if (!dragging) return;
        var crystalScreen = desktopCamera.WorldToScreenPoint(crystal.position);
        var receiverScreen = desktopCamera.WorldToScreenPoint(receiver.position);
        if (receiverScreen.z > 0 && Vector2.Distance(crystalScreen, receiverScreen) < desktopCamera.pixelHeight * 0.055f)
            crystal.position = receiver.position;
        dragging = false;
        Evaluate();
    }

    public void SetAmber() => SetColor("AMBAR", PrismaStation.Amber);
    public void SetCyan() => SetColor("CIAN", PrismaStation.Cyan);
    void SetColor(string name, Color color) { if (Restored) return; selected = true; CrystalColor = name; crystalMaterial.color = color; Tone(name == "AMBAR" ? 440 : 660); }
    public void RotateLeft() { if (!Restored) { selected = true; crystal.Rotate(Vector3.up, -15, Space.World); } }
    public void RotateRight() { if (!Restored) { selected = true; crystal.Rotate(Vector3.up, 15, Space.World); } }
    public void TiltUp() { if (!Restored) { selected = true; crystal.Rotate(Vector3.forward, 15, Space.Self); } }
    public void TiltDown() { if (!Restored) { selected = true; crystal.Rotate(Vector3.forward, -15, Space.Self); } }
    public void SetScale(float value)
    {
        if (Restored) return; selected = true; value = Mathf.Clamp(value, 0.28f, 0.65f); crystal.localScale = Vector3.one * value;
        foreach (var slider in scaleSliders) slider.SetValueWithoutNotify(value);
        foreach (var label in sizeLabels) label.text = $"TAMANO {value:0.00} / OBJETIVO 0.46";
    }
    public void PlaceAtReceiver() { if (Restored || grab.isSelected) return; selected = true; crystal.position = receiver.position; Evaluate(); }
    public void ToggleNavigation() { ContinuousNavigation = !ContinuousNavigation; ApplyNavigation(); }
    public void ToggleTurning() { SmoothTurn = !SmoothTurn; ApplyNavigation(); }
    public void SetSpeed(float value) { MovementSpeed = Mathf.Clamp(value, 0.5f, 2); foreach (var label in speedLabels) label.text = $"VELOCIDAD {MovementSpeed:0.0} m/s"; }
    void ApplyNavigation()
    {
        if (move != null) { move.enabled = !Desktop && ContinuousNavigation; move.moveSpeed = MovementSpeed; }
        if (teleport != null) teleport.enabled = !Desktop && !ContinuousNavigation;
        bool manipulating = grab != null && grab.isSelected;
        if (snap != null) { snap.enabled = !Desktop && !SmoothTurn && !manipulating; snap.turnAmount = 30; }
        if (turn != null) { turn.enabled = !Desktop && SmoothTurn && !manipulating; turn.turnSpeed = 45; }
        foreach (var label in navigationLabels) label.text = ContinuousNavigation ? "NAVEGACION: CONTINUA" : "NAVEGACION: TELETRANSPORTE";
        foreach (var label in turnLabels) label.text = SmoothTurn ? "GIRO: SUAVE" : "GIRO: PASOS DE 30";
    }
    public void ViewEntrance() => StartCoroutine(JumpTo(new Vector3(0, 0, -0.5f)));
    public void ViewGarden() => StartCoroutine(JumpTo(new Vector3(1.8f, 0, 0.5f)));
    IEnumerator JumpTo(Vector3 destination)
    {
        if (grab.isSelected || dragging) yield break;
        // Brief fade uses a camera-facing canvas and works in both stereo and local preview.
        var camera = Desktop ? desktopCamera : xrOrigin.GetComponentInChildren<Camera>();
        var fade = new GameObject("Teleport fade", typeof(RectTransform), typeof(Canvas));
        var canvas = fade.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = camera.nearClipPlane + 0.03f; canvas.sortingOrder = 100;
        var screen = new GameObject("Fade", typeof(RectTransform), typeof(Image)); screen.transform.SetParent(fade.transform, false);
        var rect = (RectTransform)screen.transform; rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
        var image = screen.GetComponent<Image>(); image.raycastTarget = false;
        for (float t = 0; t < 0.12f; t += Time.deltaTime) { image.color = new Color(0, 0, 0, t / 0.12f); yield return null; }
        if (Desktop) { desktopCamera.transform.position = destination + Vector3.up * 1.85f; desktopCamera.transform.LookAt(new Vector3(0, 1.3f, 2.4f)); cameraPitch = desktopCamera.transform.eulerAngles.x; }
        else { Vector3 offset = camera.transform.position - xrOrigin.transform.position; offset.y = 0; xrOrigin.transform.position = destination - offset; }
        for (float t = 0.12f; t > 0; t -= Time.deltaTime) { image.color = new Color(0, 0, 0, t / 0.12f); yield return null; }
        Destroy(fade); Tone(330);
    }

    public void Evaluate()
    {
        if (Restored) return;
        bool position = Vector3.Distance(crystal.position, receiver.position) <= 0.14f;
        bool angle = Quaternion.Angle(crystal.rotation, RequiredRotation) <= 12;
        bool scale = Mathf.Abs(crystal.localScale.x - RequiredScale) <= 0.025f;
        bool color = CrystalColor == "AMBAR";
        MatchingConditions = (position ? 1 : 0) + (angle ? 1 : 0) + (scale ? 1 : 0) + (color ? 1 : 0);
        string text = $"{MatchingConditions}/4 CONDICIONES\n{Mark(position)} Posicion  {Mark(angle)} Orientacion\n{Mark(scale)} Tamano  {Mark(color)} Ambar";
        foreach (var label in statusLabels) label.text = text;
        targetMaterial.SetColor("_EmissionColor", (MatchingConditions == 4 ? Color.green : PrismaStation.Amber) * 1.5f);
        if (lastConditions >= 0 && MatchingConditions > lastConditions) { Tone(300 + MatchingConditions * 100); Haptic(0.1f); }
        lastConditions = MatchingConditions;
        if (MatchingConditions == 4 && !dragging && !grab.isSelected) Restore();
    }
    static string Mark(bool value) => value ? "<color=#A4F4B0>OK</color>" : "<color=#FFC88A>--</color>";
    void Restore()
    {
        Restored = true; selected = false; crystal.SetPositionAndRotation(receiver.position, RequiredRotation);
        crystal.localScale = Vector3.one * RequiredScale; grab.enabled = false;
        gardenMaterial.color = new Color(0.3f, 0.65f, 0.35f); flowerMaterial.color = new Color(1, 0.55f, 0.21f);
        gardenLight.intensity = 2.5f; butterfly.gameObject.SetActive(true); restoreTime = Time.time;
        foreach (var label in statusLabels) label.text = "<color=#A4F4B0>RECUERDO RESTAURADO</color>\nEl jardin vuelve a respirar.\nExploralo o pulsa Reiniciar.";
        Tone(880); Haptic(0.45f);
    }
    public void ResetMemory()
    {
        if (grab.isSelected) return;
        Restored = false; grab.enabled = true; selected = dragging = false; lastConditions = -1;
        gardenMaterial.color = new Color(0.24f, 0.28f, 0.27f); flowerMaterial.color = new Color(0.32f, 0.33f, 0.31f);
        gardenLight.intensity = 0; butterfly.gameObject.SetActive(false);
        for (int i = 0; i < plants.Count; i++) plants[i].localScale = plantScales[i];
        ResetCrystal();
    }
    void ResetCrystal() { crystal.SetPositionAndRotation(cradle, Quaternion.identity); CrystalColor = "CIAN"; crystalMaterial.color = PrismaStation.Cyan; SetScale(0.34f); selected = false; Evaluate(); }
    void Haptic(float strength) { foreach (var node in new[] { XRNode.LeftHand, XRNode.RightHand }) { var device = InputDevices.GetDeviceAtXRNode(node); if (device.TryGetHapticCapabilities(out var capabilities) && capabilities.supportsImpulse) device.SendHapticImpulse(0, strength, 0.06f); } }
    void Tone(float frequency)
    {
        if (audioSource == null) return;
        var samples = new float[2205]; for (int i = 0; i < samples.Length; i++) samples[i] = Mathf.Sin(2 * Mathf.PI * frequency * i / 22050) * 0.07f * (1f - (float)i / samples.Length);
        var clip = AudioClip.Create("Memory feedback", samples.Length, 1, 22050, false); clip.SetData(samples, 0); audioSource.PlayOneShot(clip); Destroy(clip, 0.3f);
    }

    void BuildInterface()
    {
        desktopUI = MakeCanvas("Desktop restoration panel", false);
        worldUI = MakeCanvas("World restoration panel", true);
        worldUI.transform.position = new Vector3(-1.45f, 1.55f, 1.3f); worldUI.transform.rotation = Quaternion.Euler(0, -25, 0); worldUI.transform.localScale = Vector3.one * 0.0015f;
        foreach (var canvas in new[] { desktopUI, worldUI })
        {
            bool desktop = canvas == desktopUI; float x = desktop ? -375 : 0;
            var panel = new GameObject("Panel background", typeof(RectTransform), typeof(Image)); panel.transform.SetParent(canvas.transform, false);
            var rect = (RectTransform)panel.transform; rect.anchoredPosition = new Vector2(x, 0); rect.sizeDelta = new Vector2(290, 670);
            panel.GetComponent<Image>().color = new Color(0.025f, 0.055f, 0.07f, 0.95f);
            Text(canvas.transform, "PRISMA / MEMORIA 01", x, 307, 21);
            Text(canvas.transform, "EL JARDIN DORMIDO", x, 272, 25);
            Text(canvas.transform, "Encaja el cristal en la silueta.\nObjetivo: ambar, giro 45, inclinacion 15.", x, 230, 13);
            statusLabels.Add(Text(canvas.transform, "", x, 171, 16, 82));
            Button(canvas.transform, "AMBAR", x - 66, 103, SetAmber, PrismaStation.Amber, 120);
            Button(canvas.transform, "CIAN", x + 66, 103, SetCyan, PrismaStation.Cyan, 120);
            Button(canvas.transform, "GIRO -15", x - 66, 60, RotateLeft, Color.gray, 120);
            Button(canvas.transform, "GIRO +15", x + 66, 60, RotateRight, Color.gray, 120);
            Button(canvas.transform, "INCLINAR -15", x - 66, 18, TiltDown, Color.gray, 120);
            Button(canvas.transform, "INCLINAR +15", x + 66, 18, TiltUp, Color.gray, 120);
            sizeLabels.Add(Text(canvas.transform, "TAMANO 0.34 / OBJETIVO 0.46", x, -19, 13));
            var size = Slider(canvas.transform, x, -46, 0.28f, 0.65f, 0.34f); scaleSliders.Add(size); size.onValueChanged.AddListener(SetScale);
            if (desktop) Button(canvas.transform, "ACERCAR AL RECEPTOR", x, -84, PlaceAtReceiver, new Color(0.4f, 0.65f, 0.7f), 252);
            else Text(canvas.transform, "Dos manos: separa para escalar.\nStick derecho al coger: giro y tamano.", x, -84, 13);
            navigationLabels.Add(Button(canvas.transform, "NAVEGACION: TELETRANSPORTE", x, -130, ToggleNavigation, Color.gray, 252));
            turnLabels.Add(Button(canvas.transform, "GIRO: PASOS DE 30", x, -172, ToggleTurning, Color.gray, 252));
            speedLabels.Add(Text(canvas.transform, "VELOCIDAD 1.0 m/s", x, -208, 13));
            var speed = Slider(canvas.transform, x, -231, 0.5f, 2, 1); speed.onValueChanged.AddListener(SetSpeed);
            Button(canvas.transform, "ENTRADA", x - 66, -269, ViewEntrance, new Color(0.45f, 0.65f, 0.6f), 120);
            Button(canvas.transform, "JARDIN", x + 66, -269, ViewGarden, new Color(0.45f, 0.65f, 0.6f), 120);
            Button(canvas.transform, "REINICIAR RECUERDO", x, -313, ResetMemory, new Color(0.7f, 0.6f, 0.45f), 252);
            if (desktop) Text(canvas.transform, "ARRASTRAR: raton   /   Q-E: girar   /   R-F: inclinar\nRUEDA: tamano   /   WASD: movimiento continuo   /   RMB: mirar", 155, -290, 13).rectTransform.sizeDelta = new Vector2(720, 50);
        }
        worldUI.gameObject.SetActive(false);
    }
    Canvas MakeCanvas(string name, bool world)
    {
        var obj = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler)); obj.transform.SetParent(transform, false);
        var canvas = obj.GetComponent<Canvas>(); canvas.renderMode = world ? RenderMode.WorldSpace : RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = world ? xrOrigin.GetComponentInChildren<Camera>(true) : desktopCamera; canvas.planeDistance = 0.5f;
        ((RectTransform)obj.transform).sizeDelta = new Vector2(1100, 720);
        if (world) obj.AddComponent<TrackedDeviceGraphicRaycaster>();
        else { obj.AddComponent<GraphicRaycaster>(); var scaler = obj.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1100, 720); scaler.matchWidthOrHeight = 0.5f; }
        return canvas;
    }
    TMP_Text Text(Transform parent, string value, float x, float y, float fontSize, float height = 50)
    {
        var obj = new GameObject(value, typeof(RectTransform), typeof(TextMeshProUGUI)); obj.transform.SetParent(parent, false);
        var rect = (RectTransform)obj.transform; rect.anchoredPosition = new Vector2(x, y); rect.sizeDelta = new Vector2(parent.name.Contains("panel") ? 275 : 700, height);
        var text = obj.GetComponent<TextMeshProUGUI>(); text.text = value; text.font = TMP_Settings.defaultFontAsset; text.fontSize = fontSize; text.alignment = TextAlignmentOptions.Center; text.raycastTarget = false; return text;
    }
    TMP_Text Button(Transform parent, string value, float x, float y, UnityEngine.Events.UnityAction action, Color color, float width)
    {
        var obj = new GameObject(value, typeof(RectTransform), typeof(Image), typeof(Button)); obj.transform.SetParent(parent, false);
        var rect = (RectTransform)obj.transform; rect.anchoredPosition = new Vector2(x, y); rect.sizeDelta = new Vector2(width, 34);
        obj.GetComponent<Image>().color = color;
        var button = obj.GetComponent<Button>(); button.onClick.AddListener(action);
        var text = Text(obj.transform, value, 0, 0, 13, 30); ((RectTransform)text.transform).sizeDelta = new Vector2(width - 8, 30); text.color = new Color(0.025f, 0.04f, 0.05f);
        return text;
    }
    Slider Slider(Transform parent, float x, float y, float min, float max, float initial)
    {
        var obj = new GameObject("Adjustment slider", typeof(RectTransform), typeof(Image), typeof(Slider)); obj.transform.SetParent(parent, false);
        var rect = (RectTransform)obj.transform; rect.anchoredPosition = new Vector2(x, y); rect.sizeDelta = new Vector2(246, 18); obj.GetComponent<Image>().color = new Color(0.15f, 0.25f, 0.3f);
        var handle = new GameObject("Handle", typeof(RectTransform), typeof(Image)); handle.transform.SetParent(obj.transform, false); ((RectTransform)handle.transform).sizeDelta = new Vector2(18, 25); handle.GetComponent<Image>().color = PrismaStation.Amber;
        var slider = obj.GetComponent<Slider>(); slider.handleRect = (RectTransform)handle.transform; slider.targetGraphic = handle.GetComponent<Image>(); slider.minValue = min; slider.maxValue = max; slider.SetValueWithoutNotify(initial); return slider;
    }
}
