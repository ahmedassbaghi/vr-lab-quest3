using System;
using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;

public sealed class ReboteGame : MonoBehaviour
{
    public Shader lit, roomDepth;
    readonly List<Control> controls = new();
    readonly List<Control> markers = new();
    readonly AudioClip[] notes = new AudioClip[3];
    Camera eye;
    ReboteRoom room;
    ReboteStage stage;
    ReboteHands hands;
    ReboteFlight.Course course;
    ReboteFlight flight;
    ReboteFlight.Spring committed, edit;
    Transform panel, cursor;
    LineRenderer pointerLine;
    TextMesh trackingLabel;
    bool selectionPanelPlaced, capturePaused;
    Control hoveredButton;
    TextMesh message, speedLabel, launchLabel;
    AudioSource audioSource;
    Coroutine phrase;
    bool simulation, slow, grabbing, grabLeft, selecting = true;
    Vector3 grabOffset;
    float grabRoll, angleAtGrab, accumulator, nextScan;
    int misses, score;
    string selectionOverride;

    sealed class Control
    {
        public Transform Shape;
        public float Radius;
        public Action Activate;
    }

    void Start()
    {
        ErrorIfMissingShaders();
        Application.targetFrameRate = 72;
        Application.runInBackground = true;
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
        simulation = Application.platform != RuntimePlatform.Android;
        var rig = ReboteStage.Group("Origen XR", null);
        var offset = ReboteStage.Group("Desplazamiento XR", rig);
        eye = new GameObject("Vista").AddComponent<Camera>();
        eye.tag = "MainCamera";
        eye.transform.SetParent(offset, false);
        eye.clearFlags = CameraClearFlags.SolidColor;
        eye.backgroundColor = simulation ? new Color(.08f,.13f,.18f) : Color.clear;
        eye.nearClipPlane = .035f;
        eye.farClipPlane = 25;
        eye.fieldOfView = 52;
        eye.gameObject.AddComponent<AudioListener>();
        if (simulation)
            eye.transform.SetPositionAndRotation(new Vector3(0,1.52f,.15f), Quaternion.Euler(20,0,0));
        else
        {
            var origin = rig.gameObject.AddComponent<XROrigin>();
            origin.Camera = eye;
            origin.CameraFloorOffsetObject = offset.gameObject;
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
            var pose = eye.gameObject.AddComponent<TrackedPoseDriver>();
            pose.positionInput = new InputActionProperty(new InputAction("Posición", binding:"<XRHMD>/centerEyePosition"));
            pose.rotationInput = new InputActionProperty(new InputAction("Giro", binding:"<XRHMD>/centerEyeRotation"));
        }

        var light = new GameObject("Luz del taller").AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.35f;
        light.transform.rotation = Quaternion.Euler(46, -36, 0);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(.56f, .61f, .65f);

        stage = new ReboteStage(lit);
        room = new ReboteRoom(rig, eye, new Material(roomDepth), stage.Material(ReboteStage.Mint), simulation);
        hands = new ReboteHands(offset);
        cursor = stage.Shape(null, PrimitiveType.Sphere, Vector3.zero, Vector3.one * .012f, ReboteStage.Paper);
        if (!simulation)
        {
            var pointerShader = Resources.Load<Shader>("RebotePointer");
            var pointerMaterial = new Material(pointerShader);
            pointerLine = new GameObject("Rayo rojo de apuntado").AddComponent<LineRenderer>();
            pointerLine.sharedMaterial = pointerMaterial;
            pointerLine.positionCount = 2;
            pointerLine.startWidth = .005f;
            pointerLine.endWidth = .003f;
            pointerLine.numCapVertices = 3;
            pointerLine.enabled = false;
            cursor.GetComponent<Renderer>().sharedMaterial = pointerMaterial;
        }
        audioSource = gameObject.AddComponent<AudioSource>();
        for (int i = 0; i < notes.Length; i++) notes[i] = MakeNote(i);
        panel = ReboteStage.Group("Atril", null);
#if !UNITY_ANDROID
        if (simulation) panel.localScale = Vector3.one * .78f;
#endif
        ShowSelection();
#if !UNITY_ANDROID
        if (Array.Exists(Environment.GetCommandLineArgs(), argument => argument == "-rebote-smoke"))
            StartCoroutine(Smoke());
#endif
    }

#if !UNITY_ANDROID
    IEnumerator Smoke()
    {
        yield return null;
        foreach (var support in room.Supports)
        {
            Choose(support);
            if (course == null) { Application.Quit(2); yield break; }
            for (int i = 0; i < 2; i++)
            {
                Launch();
                while (flight != null) yield return null;
            }
            if (!stage.Hint.gameObject.activeSelf) { Application.Quit(3); yield break; }
            committed = course.Solution;
            ReboteStage.SetSpring(stage.Spring, committed);
            ToggleSpeed();
            Launch();
            while (flight != null) yield return null;
            if (score != 3) { Application.Quit(4); yield break; }
            Debug.Log($"REBOTE_SMOKE_OK support={support.Length:F2} notes={score}");
            yield return CaptureSmokeFrame(support.Length);
            yield return new WaitForSecondsRealtime(.85f);
        }
        Application.Quit(0);
    }

    IEnumerator CaptureSmokeFrame(float width)
    {
        const int pixelsWide = 1200, pixelsHigh = 750;
        var target = RenderTexture.GetTemporary(pixelsWide, pixelsHigh, 24);
        yield return new WaitForEndOfFrame();
        var request = new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest
            { destination = target };
        UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(eye, request);
        var previous = RenderTexture.active;
        RenderTexture.active = target;
        var image = new Texture2D(pixelsWide, pixelsHigh, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, pixelsWide, pixelsHigh), 0, 0);
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(target);
        System.IO.File.WriteAllBytes(System.FormattableString.Invariant($"Rebote-{width:F2}.png"), image.EncodeToPNG());
        Destroy(image);
    }
#endif

    void ErrorIfMissingShaders()
    {
        if (!lit || !roomDepth) throw new InvalidOperationException("Faltan shaders en la escena de Orquesta.");
    }

    void ResetPanel(string title)
    {
        hoveredButton = null;
        controls.Clear();
        foreach (Transform child in panel)
        {
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
        stage.Shape(panel, PrimitiveType.Cube, Vector3.zero, new(.60f,.215f,.009f), ReboteStage.Ink);
        stage.Label(panel, new(0,.073f,-.009f), title, .034f, ReboteStage.Gold);
        message = stage.Label(panel, new(0,.023f,-.009f), "", .024f, ReboteStage.Paper);
    }

    void ShowSelection(string reason = null)
    {
        selectionOverride = reason;
        selecting = true;
        selectionPanelPlaced = false;
        course = null;
        flight = null;
        grabbing = false;
        StopPhrase();
        stage.Root.gameObject.SetActive(false);
        ResetPanel(simulation ? "SIMULACIÓN  /  ¡QUE SUENE LA MESA!" : "¡QUE SUENE LA MESA!");
        if (simulation)
        {
            AddButton(-.10f, "RECARGAR", () => Scan(true));
            AddButton(.10f, "CONTORNOS", room.ToggleBounds);
        }
        else
        {
            AddButton(-.193f, "RECARGAR", () => Scan(true));
            AddButton(0, "CAPTURAR", () => { room.Capture(); ShowSelection(); });
            AddButton(.193f, "CAJAS", room.ToggleBounds);
        }
        if (!simulation)
            trackingLabel = stage.Label(panel, new(0,-.145f,-.009f), "", .022f, ReboteStage.Paper);
        SyncMarkers();
    }

    void Scan(bool request)
    {
        if (request) room.Reload();
        else room.Scan(false);
        selectionOverride = null;
        SyncMarkers();
    }

    void SyncMarkers()
    {
        foreach (var marker in markers)
        {
            marker.Shape.gameObject.SetActive(false);
            Destroy(marker.Shape.gameObject);
        }
        markers.Clear();
        foreach (var support in room.Supports)
        {
            var root = stage.Shape(null, PrimitiveType.Sphere, support.World(Vector3.up*.12f),
                Vector3.one*.105f, support.Table ? ReboteStage.Gold : ReboteStage.Mint);
            var label = stage.Label(root, new Vector3(0,1,0), support.Table ? "MESA" : "TABLERO", .32f, ReboteStage.Paper);
            label.transform.rotation = Quaternion.LookRotation(root.position - eye.transform.position);
            markers.Add(new Control { Shape = root, Radius = .085f, Activate = () => Choose(support) });
        }
        message.text = selectionOverride ?? room.Status;
    }

    void Choose(ReboteRoom.Support support)
    {
        if (!room.CanPlay(support)) { ShowSelection("Se perdió el soporte. Pulsa Recargar."); return; }
        course = ReboteFlight.FindCourse(support);
        if (course == null) { message.text = "Prueba con otro tablero."; return; }
        foreach (var marker in markers) Destroy(marker.Shape.gameObject);
        markers.Clear();
        selecting = false;
        misses = 0;
        score = 0;
        slow = false;
        committed = course.Solution;
        committed.Angle = -30 * Mathf.Sign(course.Launch.x);
        committed.Center.y = .20f;
        stage.Place(course);
        ReboteStage.SetSpring(stage.Spring, committed);
        stage.Ball.gameObject.SetActive(false);
        stage.Score(0);
        ResetPanel(simulation ? "SIMULACIÓN  /  ATRIL" : "ATRIL DE ENSAYO");
        launchLabel = AddButton(-.214f, "LANZAR", Launch, .124f);
        AddButton(-.073f, "CANCIÓN", () => PlayPhrase(false), .124f);
        speedLabel = AddButton(.073f, "1×", ToggleSpeed, .124f);
        AddButton(.214f, "SALA", () => { room.Scan(false); ShowSelection(); }, .124f);
        message.text = simulation ? "Arrastra el asa · Q/E gira · Espacio lanza" : "Coloca el muelle y prueba la melodía.";
    }

    TextMesh AddButton(float x, string label, Action action, float width = .175f)
    {
        var center = new Vector3(x, -.056f, -.010f);
        var button = stage.Shape(panel, PrimitiveType.Cube, center, new(width, .057f, .014f), ReboteStage.Mint);
        controls.Add(new Control { Shape = button, Activate = action, Radius = width * .5f });
        return stage.Label(panel, center - Vector3.forward*.010f, label, .025f, ReboteStage.Ink);
    }

    void ToggleSpeed()
    {
        if (flight != null) return;
        slow = !slow;
        speedLabel.text = slow ? "½×" : "1×";
    }

    void Update()
    {
        if (room == null) return;
        if (selecting && !simulation && selectionOverride == null && !room.WaitingForCapture && room.Supports.Count == 0 &&
            Time.unscaledTime > nextScan)
        {
            nextScan = Time.unscaledTime + 1.5f;
            Scan(false);
        }
        if (!selecting && !room.CanPlay(course.Support)) ShowSelection("Se perdió el soporte. Pulsa Recargar.");

        cursor.gameObject.SetActive(false);
        if (pointerLine) pointerLine.enabled = false;
        SetHoveredButton(null);
        if (simulation)
        {
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;
            PositionPanel(eye.transform.TransformPoint(new Vector3(0,.245f,.74f)));
            panel.gameObject.SetActive(true);
            if (mouse != null)
            {
                var ray = eye.ScreenPointToRay(mouse.position.ReadValue());
                if (grabbing && keyboard != null)
                {
                    float direction = (keyboard.eKey.isPressed ? 1 : 0) - (keyboard.qKey.isPressed ? 1 : 0);
                    angleAtGrab = Mathf.Clamp(angleAtGrab + 105 * direction * Time.unscaledDeltaTime,-70,70);
                }
                Point(ray, mouse.leftButton.wasPressedThisFrame, mouse.leftButton.isPressed, true, false, 0);
            }
            if (!selecting && keyboard != null)
            {
                if (keyboard.spaceKey.wasPressedThisFrame) Launch();
                if (keyboard.tKey.wasPressedThisFrame) ToggleSpeed();
                if (keyboard.rKey.wasPressedThisFrame) PlayPhrase(false);
            }
        }
        else
        {
            hands.Update();
            bool leftPalm = MenuPalm(hands.Left);
            bool rightPalm = MenuPalm(hands.Right);
            if (!grabbing && !selecting && (leftPalm || rightPalm))
            {
                var holder = leftPalm ? hands.Left : hands.Right;
                PositionPanel(holder.Palm + Vector3.up * .125f + eye.transform.forward * .08f);
            }
            if (selecting)
            {
                var toPanel = panel.position - eye.transform.position;
                if (!selectionPanelPlaced || toPanel.magnitude < .35f || toPanel.magnitude > 1.5f ||
                    Vector3.Angle(eye.transform.forward, toPanel) > 48)
                {
                    PositionPanel(eye.transform.TransformPoint(new Vector3(0,.06f,.83f)));
                    selectionPanelPlaced = true;
                }
                trackingLabel.text = hands.Left.Tracked || hands.Right.Tracked
                    ? "Apunta o mira un botón y junta índice y pulgar."
                    : "Muestra una mano al visor y deja los mandos.";
            }
            panel.gameObject.SetActive(selecting || !grabbing && (leftPalm || rightPalm));

            bool useLeft = grabbing ? grabLeft :
                !hands.Right.Tracked || hands.Left.Pressed && !hands.Right.Pressed ||
                !selecting && rightPalm && !leftPalm && !hands.Right.Pressed;
            var hand = useLeft ? hands.Left : hands.Right;
            if (hand.Pressed) Debug.Log($"REBOTE_PINCH hand={(useLeft ? "left" : "right")} pointer={hand.Pointer}");
            var pointer = hand.NativeAim ? hand.Ray : new Ray(eye.transform.position, eye.transform.forward);
            Point(pointer, hand.Pressed, hand.Pinch, hand.Tracked, useLeft, WristAngle(hand), hand.NativeAim);
        }
        if (flight != null) Advance();
    }

    bool MenuPalm(ReboteHands.Hand hand) => hand.Tracked && hand.Open &&
        Vector3.Dot(hand.Up, Vector3.up) > .2f &&
        Vector3.Distance(hand.Palm, eye.transform.position) < .83f;

    float WristAngle(ReboteHands.Hand hand)
    {
        if (course == null) return 0;
        var up = Quaternion.Inverse(course.Support.Surface.rotation) * hand.WristUp;
        return Mathf.Atan2(up.x, up.y) * Mathf.Rad2Deg;
    }

    void PositionPanel(Vector3 position)
    {
        panel.SetPositionAndRotation(position, Quaternion.LookRotation(position - eye.transform.position, Vector3.up));
    }

    void Point(Ray ray, bool pressed, bool held, bool tracked, bool left, float roll, bool handAim = false)
    {
        if (!tracked)
        {
            if (grabbing) { grabbing = false; ReboteStage.SetSpring(stage.Spring, committed); }
            return;
        }
        if (grabbing)
        {
            if (!held) { grabbing = false; committed = edit; return; }
            if (OnCircuit(ray, out var point))
            {
                edit.Center.x = Mathf.Clamp(point.x + grabOffset.x,
                    -course.Support.Length/2 + .09f, course.Support.Length/2 - .09f);
                edit.Center.y = Mathf.Clamp(point.y + grabOffset.y, .077f, .36f);
            }
            edit.Angle = Mathf.Clamp(angleAtGrab + Mathf.DeltaAngle(grabRoll, roll), -70, 70);
            ReboteStage.SetSpring(stage.Spring, edit);
            var grip = stage.Spring.TransformPoint(Vector3.up*.069f);
            DrawPointer(ray, grip, handAim);
            ShowCursor(grip);
            return;
        }

        var endpoint = ray.GetPoint(2f);
        if (Physics.Raycast(ray, out var surface, 2, 1 << ReboteRoom.FurnitureLayer, QueryTriggerInteraction.Ignore))
            endpoint = ray.GetPoint(Mathf.Max(.06f, surface.distance - .012f));
        DrawPointer(ray, endpoint, handAim);
        if (panel.gameObject.activeSelf)
        {
            var plane = new Plane(panel.forward, panel.position - panel.forward*.022f);
            if (plane.Raycast(ray, out float distance))
            {
                var point = panel.InverseTransformPoint(ray.GetPoint(distance));
                foreach (var button in controls)
                {
                    if (Mathf.Abs(point.x-button.Shape.localPosition.x) > button.Radius ||
                        Mathf.Abs(point.y-button.Shape.localPosition.y) > .029f) continue;
                    DrawPointer(ray, ray.GetPoint(distance), handAim);
                    SetHoveredButton(button);
                    if (pressed)
                    {
                        Debug.Log($"REBOTE_CONTROL index={controls.IndexOf(button)} screen={(selecting ? "room" : "score")} aim={(simulation ? "mouse" : handAim ? "hand" : "gaze")}");
                        button.Activate();
                    }
                    return;
                }
            }
        }

        if (selecting)
        {
            Control target = null;
            float closest = float.PositiveInfinity;
            foreach (var marker in markers)
            {
                if (AimAt(ray, marker.Shape.position, marker.Radius, out float distance) && distance < closest)
                {
                    closest = distance;
                    target = marker;
                }
            }
            if (target != null)
            {
                DrawPointer(ray, ray.GetPoint(closest-.048f), handAim);
                ShowCursor(ray.GetPoint(closest-.048f));
                if (pressed) target.Activate();
                return;
            }
            if (!simulation && !handAim)
            {
                var gaze = ray;
                var plane = new Plane(panel.forward, panel.position - panel.forward*.026f);
                if (plane.Raycast(gaze, out float distance))
                {
                    var point = panel.InverseTransformPoint(gaze.GetPoint(distance));
                    foreach (var button in controls)
                    {
                        if (Mathf.Abs(point.x-button.Shape.localPosition.x) > button.Radius ||
                            Mathf.Abs(point.y-button.Shape.localPosition.y) > .036f) continue;
                        DrawPointer(gaze, gaze.GetPoint(distance), false);
                        SetHoveredButton(button);
                        if (pressed)
                        {
                            Debug.Log($"REBOTE_CONTROL index={controls.IndexOf(button)} screen=room aim=gaze");
                            button.Activate();
                        }
                        return;
                    }
                }
            }
            return;
        }

        if (flight != null) return;
        var handle = stage.Spring.TransformPoint(Vector3.up*.069f);
        if (!AimAt(ray, handle, .075f, out float hit)) return;
        DrawPointer(ray, ray.GetPoint(hit-.024f), handAim);
        ShowCursor(ray.GetPoint(hit-.024f));
        if (!pressed || !OnCircuit(ray, out var start)) return;
        grabOffset = committed.Center - start;
        angleAtGrab = committed.Angle;
        grabRoll = roll;
        grabLeft = left;
        grabbing = true;
        edit = committed;
    }

    void DrawPointer(Ray ray, Vector3 endpoint, bool handAim)
    {
        if (!pointerLine) return;
        pointerLine.enabled = handAim && Vector3.Dot(endpoint - ray.origin, ray.direction) > .065f;
        if (pointerLine.enabled)
        {
            pointerLine.SetPosition(0, ray.GetPoint(.05f));
            pointerLine.SetPosition(1, endpoint);
        }
        ShowCursor(endpoint);
    }

    void SetHoveredButton(Control button)
    {
        if (hoveredButton == button) return;
        if (hoveredButton != null && hoveredButton.Shape)
            hoveredButton.Shape.GetComponent<Renderer>().sharedMaterial = stage.Material(ReboteStage.Mint);
        hoveredButton = button;
        if (button != null)
            button.Shape.GetComponent<Renderer>().sharedMaterial = stage.Material(ReboteStage.Gold);
    }

    void OnApplicationPause(bool paused)
    {
        if (room == null || !room.WaitingForCapture) return;
        if (paused) capturePaused = true;
        else if (capturePaused)
        {
            capturePaused = false;
            room.FinishCapture();
            nextScan = Time.unscaledTime + .5f;
        }
    }

    bool OnCircuit(Ray ray, out Vector3 local)
    {
        var planePoint = course.Support.World(new Vector3(0,0,course.Solution.Center.z));
        var plane = new Plane(course.Support.Surface.rotation * Vector3.forward, planePoint);
        if (plane.Raycast(ray, out float distance)) { local = course.Support.Local(ray.GetPoint(distance)); return true; }
        local = default;
        return false;
    }

    static bool AimAt(Ray ray, Vector3 target, float radius, out float distance)
    {
        distance = Vector3.Dot(target - ray.origin, ray.direction);
        return distance > 0 && distance < 5 && (ray.GetPoint(distance)-target).sqrMagnitude < radius*radius;
    }

    void ShowCursor(Vector3 world)
    {
        cursor.position = world;
        cursor.gameObject.SetActive(true);
    }

    void Launch()
    {
        if (course == null || flight != null || grabbing) return;
        StopPhrase();
        flight = new ReboteFlight(course, committed);
        accumulator = 0;
        score = 0;
        stage.Score(0);
        stage.Ball.localPosition = flight.Position;
        stage.Ball.gameObject.SetActive(true);
        stage.Beak.localRotation = Quaternion.Euler(0,0,-30);
        message.text = "Escucha los rebotes…";
        launchLabel.text = "EN CURSO";
    }

    void Advance()
    {
        accumulator += Mathf.Min(Time.unscaledDeltaTime, .10f) * (slow ? .5f : 1);
        while (accumulator >= ReboteFlight.StepSeconds && !flight.Finished)
        {
            accumulator -= ReboteFlight.StepSeconds;
            flight.Step();
            if (flight.Notes <= score) continue;
            audioSource.PlayOneShot(notes[score]);
            score = flight.Notes;
            stage.Score(score);
        }
        stage.Ball.localPosition = flight.Position;
        if (!flight.Finished) return;

        bool won = flight.Won;
        flight = null;
        stage.Beak.localRotation = Quaternion.identity;
        launchLabel.text = "REPETIR";
        if (won)
        {
            misses = 0;
            stage.Hint.gameObject.SetActive(false);
            message.text = "¡La mesa tiene ritmo!";
            PlayPhrase(true);
        }
        else
        {
            misses++;
            stage.Ball.gameObject.SetActive(false);
            stage.Hint.gameObject.SetActive(misses >= 2);
            message.text = misses >= 2 ? "Guía verde · alinea el muelle con la silueta" :
                "Ajusta el muelle y vuelve a lanzar.";
        }
    }

    void StopPhrase()
    {
        if (phrase != null) StopCoroutine(phrase);
        phrase = null;
        if (audioSource) audioSource.Stop();
        if (stage != null) stage.Beak.localRotation = Quaternion.identity;
    }

    void PlayPhrase(bool finale)
    {
        if (flight != null) return;
        StopPhrase();
        phrase = StartCoroutine(Perform(finale));
    }

    IEnumerator Perform(bool finale)
    {
        if (finale) yield return new WaitForSecondsRealtime(.26f);
        for (int i = 0; i < notes.Length; i++)
        {
            audioSource.PlayOneShot(notes[i]);
            stage.Beak.localRotation = Quaternion.Euler(0,0,-22);
            yield return new WaitForSecondsRealtime(.12f);
            stage.Beak.localRotation = Quaternion.identity;
            yield return new WaitForSecondsRealtime(.13f);
        }
        phrase = null;
    }

    static AudioClip MakeNote(int index)
    {
        const int rate = 44100;
        float frequency = new[] { 261.626f, 329.628f, 391.995f }[index];
        float[] samples = new float[rate/2];
        for (int i = 0; i < samples.Length; i++)
        {
            float time = i / (float)rate, phase = 2 * Mathf.PI * frequency * time;
            float attack = Mathf.Min(1, time * 400);
            float release = Mathf.Clamp01((.5f-time)*25);
            samples[i] = attack * release * (.40f*Mathf.Sin(phase)*Mathf.Exp(-9*time) +
                .11f*Mathf.Sin(phase*2)*Mathf.Exp(-21*time) +
                .045f*Mathf.Sin(phase*(2.9f+index*.075f))*Mathf.Exp(-32*time));
        }
        var clip = AudioClip.Create(new[] { "Do", "Mi", "Sol" }[index], samples.Length, 1, rate, false);
        clip.SetData(samples,0);
        return clip;
    }
}
