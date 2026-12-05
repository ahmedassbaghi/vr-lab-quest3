using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Hands;
using UnityEngine.XR;
using Meta.XR.MRUtilityKit;

/// <summary>Single-player mixed-reality gallery. The simulation and Quest adapter share one ray/score path.</summary>
public sealed class EspectroGame : MonoBehaviour
{
    public enum Mode { Menu, Practice, Round, Precision, TimeAttack, Paused, Results }
    enum WeaponMode { Rifle, Knife }
    public enum RoomKind { Clear, Asymmetric }
    public enum Family { Wall, Floor, Furniture, Free }
    public enum TargetStyle { PaperSilhouette, SteelPopper, HolographicOrb, MovingPlate, ArmoredCore, PopUp }
    public enum HitKind { Target, Blocked, Miss, Decoy, Discarded }
    [Serializable] public sealed class Options
    {
        public bool leftHanded, seated, reduceEffects, accessibleZoom;
        public float effectsVolume = .65f, spatialVolume = .7f;
    }
    public sealed class TargetData
    {
        public GameObject root; public Collider collider; public Family family;
        public Transform visualRoot; public Renderer faceRenderer; public TargetStyle style;
        public bool decoy, active, scored, resolved, revealing, reacting, debrisSpawned;
        public bool practiceResetPending, armorOpened, windowOpen = true;
        public GameObject armorShell; public Transform[] rotors;
        // Campo de tiro (Range Steel)
        public bool isRange, clacked, vertical; public RangeKind kind; public int rangePhase;
        public float telegraphAt, revealAt, windowEnd, cableLength, swingPhase;
        public Transform hinge, panel, slider; public Vector3 hiddenPos, peekPos, swingAxis;
        public LineRenderer cable; public GameObject telegraphRing, telegraphRim;
        public Vector3 home, revealFrom, normal = Vector3.up; public float visibleAt, hideAt, revealStarted, reactionStarted, practiceResetAt;
    }
    sealed class SpawnPoint { public Family family; public Vector3 position; public Quaternion rotation = Quaternion.identity; }
    [Serializable] public sealed class EventRecord
    {
        public float time; public string eventName, detail; public int index;
    }
    public sealed class PulseGrenadeBehaviour : MonoBehaviour
    {
        public EspectroGame owner; public Rigidbody body; public Transform pinRing,lever; public float bornAt,armedAt; public bool held,pinRemoved,detonated; public int bounces;
        void OnCollisionEnter(Collision collision){if(owner)owner.OnGrenadeCollision(this,collision);}
    }
    public sealed class ThrowableKnifeBehaviour : MonoBehaviour
    {
        public EspectroGame owner; public Rigidbody body; public Collider bladeCollider; public bool thrown,stuck;
        void OnCollisionEnter(Collision collision){if(owner)owner.OnKnifeCollision(this,collision);}
    }
    public sealed class PulseBurstBehaviour : MonoBehaviour
    {
        public EspectroGame owner; public LineRenderer[] rings; public Material material; public Color color; public float startedAt,duration=.72f;
        void Update(){if(!owner){Destroy(gameObject);return;}float t=Mathf.Clamp01((Time.time-startedAt)/duration);for(int r=0;r<rings.Length;r++){float radius=Mathf.Lerp(.08f,.48f,t)*(1f-r*.18f);for(int n=0;n<rings[r].positionCount;n++){float a=n*Mathf.PI*2/rings[r].positionCount;rings[r].SetPosition(n,new Vector3(Mathf.Cos(a)*radius,Mathf.Sin(a)*radius,0));}rings[r].startColor=rings[r].endColor=new Color(color.r,color.g,color.b,1-t);rings[r].widthMultiplier=Mathf.Lerp(.016f,.003f,t);}if(t>=1){Destroy(material);Destroy(gameObject);}}
    }
    public sealed class RoomRelayGate : MonoBehaviour
    {
        public EspectroGame owner; public int index;
        void OnTriggerEnter(Collider other){var grenade=other.GetComponentInParent<PulseGrenadeBehaviour>();if(owner&&grenade)owner.OnRelayGate(index,grenade);}
    }

    const int MenuLayer = 27, OccluderLayer = 28, TargetLayer = 29;
    readonly List<GameObject> roomObjects = new();
    readonly List<TargetData> targets = new();
    readonly List<SpawnPoint> spawnPoints = new();
    readonly List<EventRecord> events = new();
    readonly Queue<string> pendingLogs = new();
    readonly Queue<Vector3> throwPositions = new(); readonly Queue<float> throwTimes = new();
    readonly List<GameObject> impactMarks = new(); readonly List<GameObject> looseDebris = new();
    readonly List<GameObject> relayGates = new(); readonly List<Material> relayGateMaterials = new();
    readonly Dictionary<TargetStyle,Material> targetMaterials = new(); readonly Dictionary<TargetStyle,Material> decoyMaterials = new();
    readonly HashSet<string> practiceDone = new();
    readonly List<PulseGrenadeBehaviour> grenades = new(); readonly List<PulseBurstBehaviour> pulseBursts = new();
    readonly Dictionary<Collider,string> menuActions = new();
    readonly System.Random cosmetic = new(2701);
    Camera eye, scopeCamera; RenderTexture scopeTexture; Transform weapon, weaponArtRoot, muzzle, worldPanel, scopeDial, questHudRoot; TextMesh questHudText; GameObject scopeOverlay, muzzleFlash, breachZone; TextMesh breachZoneLabel; Material breachZoneMaterial; LineRenderer pointer, pulseTrace; GameObject reticle;
    ThrowableKnifeBehaviour knife; Transform knifeGrip; WeaponMode weaponMode=WeaponMode.Rifle; bool optionsPage;
    GameObject targetModel; Texture2D targetPaper, targetDark, targetNormal, targetProfile, targetProfileDecoy, impactTexture; Material targetPaperMaterial, targetDarkMaterial, targetProfileMaterial, targetProfileDecoyMaterial, impactMaterial, roomOcclusionMaterial;
    MRUK mruk; XRHandSubsystem hands;
    Mode mode = Mode.Menu, pausedFrom = Mode.Round; RoomKind roomKind = RoomKind.Clear;
    Options options = new();
    string status = "Elige una sala simulada o consulta el mapa espacial de Quest.";
    string practiceStep = "Agarre";
    int seed = 19371, spawnIndex, attempts, hits, misses, blocked, decoys, omitted, streak, bestStreak;
    int lens = 1, relayProgress; float roundTime, shotCooldown, pinchReleaseSince, gripSince, pauseGestureTime, pulseTraceUntil, muzzleFlashUntil, relayExpires,adsBlend,breachExpires,grenadePinSince,knifePickupCooldown;
    float aimStable = 0; bool dominantPinchWasDown, selectWasDown, gripActive, supportActive, triggerArmed = true, precisionMode;
    bool supportPinchWasDown, hasAimSample,adsActive,desktopAds,grenadePinPulling; PulseGrenadeBehaviour grabbedGrenade; Vector3 pinPullStart,pinPullDirection,lastAimPosition, lastAimDirection=Vector3.forward; Vector3 breachZonePosition;
    readonly Queue<Vector3> knifePositions=new(); readonly Queue<float> knifeTimes=new(); Pose dominantWristPose;
    bool scanValid, sim = true; int roomRevision, frozenRevision;
    Vector3 lastAimForward = Vector3.forward, desktopAim, gripPosition, gripUp = Vector3.up;
    Vector3 recoilPosition, recoilVelocity, recoilRotation, recoilAngularVelocity;
    Ray handAim = new Ray(Vector3.zero, Vector3.forward);
    Quaternion desktopRotation;
    AudioSource audioOut;
    PhysicsMaterial grenadePhysicsMaterial;
    AudioClip hitTone, blockedTone, shotTone, cueTone, pinTone, armTone, detonateTone;

    public Mode CurrentMode => mode;
    public IReadOnlyList<EventRecord> EventLog => events;
    public Options Settings => options;

    void Awake()
    {
        Application.targetFrameRate = 72;
        QualitySettings.vSyncCount = 0;
        SetupCamera(); SetupWorld(); SetupWeapon(); SetupAudio(); SetupQuestHud();
        ReadOptions();
        mruk = FindAnyObjectByType<MRUK>(FindObjectsInactive.Include);
        if (Application.isMobilePlatform)
        {
            sim = false;
            if(mruk){mruk.RegisterSceneLoadedCallback(OnMRUKLoaded);Log("mruk", $"source={mruk.SceneSettings.DataSource} startup={mruk.SceneSettings.LoadSceneOnStartup} high_fidelity={mruk.SceneSettings.EnableHighFidelityScene}");}
            else {scanValid=false;status="MRUK no está en esta escena · no se sustituirá la sala real por la maqueta de pruebas.";Log("room_missing","MRUK component absent on device");}
        }
        else { sim=true; mruk=null; SetRoom(RoomKind.Clear); }
        Log("launch", sim ? "mode=simulation" : "mode=quest");
        RefreshSpatialMenu();
    }

    void SetupCamera()
    {
#if UNITY_ANDROID
        if (Application.isMobilePlatform)
        {
            var rig = new GameObject("Origen XR · Quest");
            var manager = rig.AddComponent<OVRManager>(); manager.isInsightPassthroughEnabled = true;
            var cameraRig = rig.AddComponent<OVRCameraRig>();
            eye = cameraRig.centerEyeAnchor.GetComponent<Camera>();
            if (!eye) eye = cameraRig.centerEyeAnchor.gameObject.AddComponent<Camera>();
            // Meta's current passthrough layer is composited below the eye buffer by default.
            var passthrough = rig.AddComponent<OVRPassthroughLayer>(); passthroughLayer = passthrough;
            passthrough.passthroughLayerResumed.AddListener(_ => Log("passthrough", "resumed=true"));
            var sceneManager = FindAnyObjectByType<MRUK>(FindObjectsInactive.Include);
            if (sceneManager) sceneManager.gameObject.SetActive(true);
            eye.tag = "MainCamera"; eye.clearFlags = CameraClearFlags.SolidColor; eye.backgroundColor = Color.clear;
            eye.nearClipPlane = .035f; eye.farClipPlane = 35; eye.fieldOfView = 72;
            if (!eye.GetComponent<AudioListener>()) eye.gameObject.AddComponent<AudioListener>();
            return;
        }
#endif
        eye = Camera.main;
        if (!eye) { var go = new GameObject("Vista del jugador"); go.tag = "MainCamera"; eye = go.AddComponent<Camera>(); }
        eye.nearClipPlane = .035f; eye.farClipPlane = 35; eye.fieldOfView = 72;
        eye.transform.position = sim ? new Vector3(0, 1.62f, -3.2f) : eye.transform.position;
        eye.transform.rotation = sim ? Quaternion.identity : eye.transform.rotation;
        eye.clearFlags = CameraClearFlags.SolidColor; eye.backgroundColor = new Color(.035f, .052f, .075f);
    }

    void SetupWorld()
    {
        var light = FindAnyObjectByType<Light>();
        if (!light) { var go = new GameObject("Luz ambiental"); light = go.AddComponent<Light>(); }
        light.type = LightType.Directional; light.intensity = 1.05f; light.transform.rotation = Quaternion.Euler(42, -28, 0);
        RenderSettings.ambientLight = new Color(.5f,.56f,.62f);
        var roomShader=Resources.Load<Shader>("RoomDepthOccluder");
        if(roomShader)roomOcclusionMaterial=new Material(roomShader){name="Passthrough · oclusión de sala"};
        else Debug.LogError("No se pudo cargar RoomDepthOccluder; los blancos perderían oclusión visual en Quest.");
        if (!FindAnyObjectByType<AudioListener>()) eye.gameObject.AddComponent<AudioListener>();
    }

    // ---------- HUD de Quest ----------
    // Panel pequeño en espacio de mundo que sigue la mirada con retraso (lazy follow),
    // por debajo de la línea de visión. No va pegado a la cámara: así no tapa manos ni arma
    // y no resulta incómodo. El texto se escala a su caja midiendo la malla generada.
    const float HudDistance = .72f, HudDrop = .26f, HudWidth = .46f, HudReFollowAngle = 26f;
    static Font uiFont;
    readonly List<(TextMesh text, float width, float lineHeight)> fittedTexts = new();
    readonly Dictionary<Collider,string> hudActions = new();
    TextMesh hudWeaponLabel, hudLensLabel; GameObject hudButtonRow;
    Vector3 hudYaw = Vector3.forward, hudHead; bool hudPlaced, hudFollowing; float menuOutOfViewTime;
    // F2 en escritorio: vista previa del HUD y del panel espacial de Quest sin visor.
    bool questHudPreview;
    bool SpatialUi => !sim || questHudPreview;

    TextMesh NewText(GameObject go, string text, Color color, float width, float lineHeight, TextAnchor anchor = TextAnchor.MiddleCenter)
    {
        var t = go.AddComponent<TextMesh>();
        if (!uiFont) uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var r = go.GetComponent<MeshRenderer>(); if (!r) r = go.AddComponent<MeshRenderer>();
        if (uiFont) { t.font = uiFont; r.sharedMaterial = uiFont.material; }
        else Debug.LogError("Sin fuente integrada LegacyRuntime.ttf: el texto 3D no se verá.");
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        t.fontSize = 64; t.characterSize = width > 0 ? lineHeight / 6.4f : .01f; t.anchor = anchor;
        t.alignment = anchor == TextAnchor.UpperLeft || anchor == TextAnchor.MiddleLeft ? TextAlignment.Left : TextAlignment.Center;
        t.color = color; t.text = text;
        if (width > 0) fittedTexts.Add((t, width, lineHeight));
        return t;
    }

    // Ajusta cada texto a su caja: como mucho `width` de ancho y `lineHeight` por línea.
    void FitTexts()
    {
        for (int i = fittedTexts.Count - 1; i >= 0; i--)
        {
            var (t, width, lineHeight) = fittedTexts[i];
            if (!t) { fittedTexts.RemoveAt(i); continue; }
            var size = t.GetComponent<MeshRenderer>().localBounds.size;
            if (size.x < 1e-5f || size.y < 1e-5f) continue;
            int lines = 1; foreach (char c in t.text) if (c == '\n') lines++;
            float s = Mathf.Min(width / size.x, lineHeight * lines / size.y);
            if (s > 0 && float.IsFinite(s)) t.transform.localScale = new Vector3(s, s, s);
        }
    }

    Material UnlitMat(Color color)
    {
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (!shader) return Mat(color);
        var m = new Material(shader); m.SetColor("_BaseColor", color); m.color = color; return m;
    }

    void SetupQuestHud()
    {
        if ((!Application.isMobilePlatform && !questHudPreview) || !eye || questHudRoot) return;
        questHudRoot = new GameObject("HUD espacial · estado y gestos").transform;
        var backing = GameObject.CreatePrimitive(PrimitiveType.Quad);
        backing.name = "Fondo legible del HUD";
        Destroy(backing.GetComponent<Collider>());
        backing.transform.SetParent(questHudRoot, false);
        backing.transform.localPosition = new Vector3(0, .02f, .004f);
        backing.transform.localScale = new Vector3(HudWidth, .17f, 1);
        var backRenderer = backing.GetComponent<Renderer>(); backRenderer.sharedMaterial = UnlitMat(new Color(.012f, .03f, .045f));
        backRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var accent = GameObject.CreatePrimitive(PrimitiveType.Quad);
        accent.name = "Filo del HUD"; Destroy(accent.GetComponent<Collider>());
        accent.transform.SetParent(questHudRoot, false);
        accent.transform.localPosition = new Vector3(0, .106f, .003f);
        accent.transform.localScale = new Vector3(HudWidth, .004f, 1);
        accent.GetComponent<Renderer>().sharedMaterial = UnlitMat(new Color(.22f, .88f, 1f));
        var label = new GameObject("Texto del HUD");
        label.transform.SetParent(questHudRoot, false);
        label.transform.localPosition = new Vector3(-HudWidth * .5f + .018f, .095f, 0);
        questHudText = NewText(label, "", Color.white, HudWidth - .036f, .0165f, TextAnchor.UpperLeft);

        hudButtonRow = new GameObject("Botones del HUD");
        hudButtonRow.transform.SetParent(questHudRoot, false);
        hudButtonRow.transform.localPosition = new Vector3(0, -.1f, 0);
        HudButton("PAUSA", "pause", -.184f);
        hudWeaponLabel = HudButton("ARMA", "weapon", -.092f);
        HudButton("GRANADA", "grenade", 0f);
        HudButton("ARMERO", "rack", .092f);
        hudLensLabel = HudButton("LENTE 1×", "lens", .184f);
        UpdateQuestHud();
    }

    TextMesh HudButton(string text, string action, float x)
    {
        var button = GameObject.CreatePrimitive(PrimitiveType.Cube);
        button.name = "Botón HUD " + action; button.layer = MenuLayer;
        button.transform.SetParent(hudButtonRow.transform, false);
        button.transform.localPosition = new Vector3(x, 0, .01f);
        button.transform.localScale = new Vector3(.086f, .048f, .014f);
        button.GetComponent<Renderer>().sharedMaterial = UnlitMat(action switch { "pause" => new Color(.45f, .28f, .05f), "weapon" => new Color(.05f, .3f, .4f), "grenade" => new Color(.1f, .35f, .18f), "rack" => new Color(.28f, .14f, .38f), _ => new Color(.08f, .18f, .4f) });
        hudActions[button.GetComponent<Collider>()] = action;
        var label = new GameObject("Etiqueta"); label.layer = MenuLayer;
        label.transform.SetParent(hudButtonRow.transform, false);
        label.transform.localPosition = new Vector3(x, 0, -.002f);
        return NewText(label, text, Color.white, .076f, .02f);
    }

    void UpdateQuestHud()
    {
        if (!questHudText) return;
        bool active = mode == Mode.Round || mode == Mode.Precision || mode == Mode.TimeAttack || mode == Mode.Practice;
        string weaponName = weaponMode == WeaponMode.Rifle ? "FUSIL" : "CUCHILLO";
        string text;
        if (!active)
            text = $"ESPECTRO DE SALA  ·  {mode.ToString().ToUpperInvariant()}\n{Wrap(status, 58)}\n\nFUSIL: puño para empuñar · otra mano delante · flexiona el índice\nCUCHILLO: puño para sujetar · abre la mano al lanzar\nSONAR: palmada en la pared · PINTAR: yema del índice en la pared";
        else
        {
            string clock = mode == Mode.Practice ? "PRÁCTICA" : $"{Mathf.CeilToInt(roundTime):00} s";
            string hint = rifleHeld ? "Aumento: estira y recoge el índice de la mano de apoyo" : "Pinza de apoyo en la muñeca: cambiar arma · palmas hacia ti: pausa";
            text = $"{ModeLabel()}  ·  {clock}  ·  {weaponName}  ·  {lens}×\nPUNTOS {score}   COMBO ×{combo}   ACIERTOS {hits}/{attempts}   SIN BATIR {omitted}\n{Wrap(status, 58)}\n{hint}";
        }
        if (questHudText.text != text) questHudText.text = text;
        if (hudButtonRow && !hudButtonRow.activeSelf) hudButtonRow.SetActive(true);
        if (hudWeaponLabel) { string w = "ARMA · " + weaponName; if (hudWeaponLabel.text != w) hudWeaponLabel.text = w; }
        if (hudLensLabel) { string l = $"LENTE {lens}×"; if (hudLensLabel.text != l) hudLensLabel.text = l; }
    }

    static string Wrap(string s, int max)
    {
        if (string.IsNullOrEmpty(s) || s.Length <= max) return s ?? "";
        var sb = new System.Text.StringBuilder(); int line = 0;
        foreach (var word in s.Split(' '))
        {
            if (line > 0 && line + 1 + word.Length > max) { sb.Append('\n'); line = 0; }
            else if (line > 0) { sb.Append(' '); line++; }
            sb.Append(word); line += word.Length;
        }
        return sb.ToString();
    }

    Vector3 FlatForward()
    {
        var f = Vector3.ProjectOnPlane(eye.transform.forward, Vector3.up);
        if (f.sqrMagnitude < 1e-4f) f = Vector3.ProjectOnPlane(eye.transform.up, Vector3.up);
        return f.sqrMagnitude < 1e-4f ? hudYaw : f.normalized;
    }

    void LateUpdate()
    {
        if (!eye || !SpatialUi) { FitTexts(); return; }
        Vector3 fwd = FlatForward(), head = eye.transform.position;
        float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
        if (questHudRoot)
        {
            bool show = sim ? questHudPreview : hudVisible;
            if (questHudRoot.gameObject.activeSelf != show) { questHudRoot.gameObject.SetActive(show); if (sim) hudPlaced = false; }
            if (!sim)
            {
                questHudRoot.localScale = Vector3.one * .55f;
                if (show) questHudRoot.SetPositionAndRotation(palmHudPos, palmHudRot);
            }
            else {
            if (!hudPlaced) { hudYaw = fwd; hudHead = head; hudPlaced = true; }
            float angle = Vector3.Angle(hudYaw, fwd);
            if (angle > HudReFollowAngle) hudFollowing = true;
            if (hudFollowing) { hudYaw = Vector3.Slerp(hudYaw, fwd, 1 - Mathf.Exp(-dt * 4f)).normalized; if (angle < 2f) hudFollowing = false; }
            hudHead = Vector3.Lerp(hudHead, head, 1 - Mathf.Exp(-dt * 8f));
            float drop = options.seated ? HudDrop * .8f : HudDrop;
            Vector3 pos = hudHead + hudYaw * HudDistance + Vector3.down * drop;
            questHudRoot.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - hudHead, Vector3.up));
            }
        }
        if (worldPanel)
        {
            Vector3 toPanel = Vector3.ProjectOnPlane(worldPanel.position - head, Vector3.up);
            bool lost = toPanel.sqrMagnitude > 1e-4f && Vector3.Angle(fwd, toPanel) > 55f || toPanel.magnitude > 2.2f;
            menuOutOfViewTime = lost ? menuOutOfViewTime + dt : 0;
            if (menuOutOfViewTime > .8f) { PlaceMenuPanel(); menuOutOfViewTime = 0; }
        }
        UpdateMenuHover();
        UpdateCountdown(dt);
        FitTexts();
    }

    void PlaceMenuPanel()
    {
        if (!worldPanel) return;
        Vector3 fwd = FlatForward();
        Vector3 pos = eye.transform.position + fwd * .95f + Vector3.down * .06f;
        // +Z del panel apunta al jugador (los botones sobresalen hacia él); las etiquetas se giran 180°.
        worldPanel.SetPositionAndRotation(pos, Quaternion.LookRotation(eye.transform.position - pos, Vector3.up));
    }

    void ToggleQuestHudPreview()
    {
        questHudPreview = !questHudPreview;
        hudRect = default;
        if (questHudPreview) { SetupQuestHud(); hudVisible = true; }
        if (questHudRoot) questHudRoot.gameObject.SetActive(questHudPreview || !sim);
        hudPlaced = false;
        if (!questHudPreview && worldPanel) { Destroy(worldPanel.gameObject); worldPanel = null; menuActions.Clear(); }
        RefreshSpatialMenu();
        status = questHudPreview ? "Vista previa del HUD de Quest (F2 para volver al HUD de escritorio)." : "HUD de escritorio.";
        Log("hud_preview", questHudPreview ? "on" : "off");
    }

    bool TryHudAction(Ray ray, out string action)
    {
        action = null;
        return Physics.Raycast(ray, out var hit, 1.5f, 1 << MenuLayer, QueryTriggerInteraction.Ignore) && hudActions.TryGetValue(hit.collider, out action);
    }

    Material Mat(Color color, bool emissive = false)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var m = new Material(shader) { color = color };
        if (emissive) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", color * 1.5f); }
        return m;
    }

    GameObject Primitive(string name, PrimitiveType type, Vector3 pos, Vector3 scale, Color color, int layer, bool collider = true)
    {
        var g = GameObject.CreatePrimitive(type); g.name = name; g.layer = layer;
        g.transform.SetPositionAndRotation(pos, Quaternion.identity); g.transform.localScale = scale;
        g.GetComponent<Renderer>().sharedMaterial = Mat(color, layer == TargetLayer);
        if (!collider) Destroy(g.GetComponent<Collider>());
        roomObjects.Add(g); return g;
    }

    GameObject WeaponPart(string name, PrimitiveType shape, Vector3 position, Vector3 scale, Vector3 rotation, Color color, float metal = 0f, float smooth = .55f)
    {
        var part = Primitive(name, shape, Vector3.zero, Vector3.one, Color.white, 26, false);
        roomObjects.Remove(part);
        part.transform.SetParent(weaponArtRoot, false);
        part.transform.localPosition = position;
        part.transform.localRotation = Quaternion.Euler(rotation);
        part.transform.localScale = scale;
        // Matte, subdued finishes keep hard-edged primitive parts from blowing
        // out under the bright MR key light. Preserve a little metal on fittings.
        metal = Mathf.Min(metal, .42f);
        smooth = Mathf.Min(smooth, .48f);
        var material = Mat(color);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metal);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smooth);
        if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", smooth);
        part.GetComponent<Renderer>().sharedMaterial = material;
        return part;
    }

    void SetupWeapon()
    {
        // Bespoke, fictional pulse carbine. Separate shapes keep the silhouette readable at Quest scale.
        weapon = new GameObject("Emisor espectral · carabina modular").transform;
        weapon.SetParent(eye.transform, false); weapon.localPosition = new Vector3(.22f, -.33f, .6f);
        weaponArtRoot = new GameObject("Conjunto visual · retroceso amortiguado").transform;weaponArtRoot.SetParent(weapon,false);weaponArtRoot.localScale=Vector3.one*.62f;
        Color polymer = new(.075f,.09f,.095f), upper = new(.13f,.15f,.15f), steel = new(.22f,.25f,.25f), recess = new(.025f,.032f,.034f), optic = new(.035f,.09f,.105f);
        WeaponPart("Culata telescópica", PrimitiveType.Cube, new Vector3(0,-.015f,-.265f), new Vector3(.078f,.09f,.24f), new Vector3(0,0,0), polymer);
        WeaponPart("Almohadilla de culata", PrimitiveType.Cube, new Vector3(0,-.02f,-.385f), new Vector3(.083f,.102f,.035f), Vector3.zero, recess);
        WeaponPart("Chasis inferior", PrimitiveType.Cube, new Vector3(0,-.012f,-.015f), new Vector3(.082f,.095f,.27f), Vector3.zero, polymer);
        WeaponPart("Tapa superior del cajón", PrimitiveType.Cube, new Vector3(0,.04f,.035f), new Vector3(.074f,.038f,.21f), Vector3.zero, upper,.22f,.72f);
        WeaponPart("Guardamanos flotante", PrimitiveType.Cube, new Vector3(0,.005f,.235f), new Vector3(.09f,.092f,.31f), Vector3.zero, polymer);
        WeaponPart("Carril superior continuo", PrimitiveType.Cube, new Vector3(0,.061f,.14f), new Vector3(.036f,.012f,.51f), Vector3.zero, steel,.72f,.68f);
        for (int i=0;i<15;i++) WeaponPart("Diente Picatinny " + (i+1), PrimitiveType.Cube, new Vector3(0,.07f,-.075f+i*.031f), new Vector3(.045f,.012f,.008f), Vector3.zero, steel,.68f,.6f);
        // Ventilation slots and side accessory rails on both sides of the handguard.
        for (int side=-1;side<=1;side+=2)
        {
            for (int i=0;i<7;i++) WeaponPart("Ranura lateral", PrimitiveType.Cube, new Vector3(side*.046f,.008f,.12f+i*.032f), new Vector3(.004f,.027f,.015f), Vector3.zero, recess);
            WeaponPart("Rail M-LOK lateral", PrimitiveType.Cube, new Vector3(side*.052f,.008f,.225f), new Vector3(.012f,.014f,.22f), Vector3.zero, steel,.58f,.63f);
            for (int i=0;i<6;i++) WeaponPart("Tornillo lateral", PrimitiveType.Cylinder, new Vector3(side*.059f,.008f,.14f+i*.033f), new Vector3(.006f,.007f,.007f), new Vector3(0,0,90), recess,.8f,.72f);
        }
        // Receiver controls, ejection port, trigger guard and angled pistol grip.
        WeaponPart("Ventana de expulsión", PrimitiveType.Cube, new Vector3(.043f,.004f,.01f), new Vector3(.005f,.037f,.086f), Vector3.zero, recess);
        WeaponPart("Cerrojo", PrimitiveType.Cube, new Vector3(.047f,.012f,-.005f), new Vector3(.008f,.014f,.055f), Vector3.zero, steel,.78f,.7f);
        WeaponPart("Palanca de carga", PrimitiveType.Cylinder, new Vector3(-.052f,.032f,-.022f), new Vector3(.012f,.018f,.018f), new Vector3(90,0,0), steel,.8f,.7f);
        WeaponPart("Selector de seguro", PrimitiveType.Cylinder, new Vector3(-.047f,-.006f,-.056f), new Vector3(.008f,.008f,.012f), new Vector3(0,0,90), steel,.76f,.65f);
        WeaponPart("Guardamonte · arco frontal", PrimitiveType.Cube, new Vector3(0,-.072f,.055f), new Vector3(.008f,.034f,.07f), Vector3.zero, steel,.58f,.6f);
        WeaponPart("Guardamonte · arco inferior", PrimitiveType.Cube, new Vector3(0,-.088f,.024f), new Vector3(.008f,.007f,.065f), Vector3.zero, steel,.58f,.6f);
        WeaponPart("Gatillo", PrimitiveType.Cube, new Vector3(0,-.07f,.033f), new Vector3(.006f,.024f,.008f), new Vector3(-12,0,0), steel,.7f,.7f);
        WeaponPart("Empuñadura ergonómica", PrimitiveType.Cube, new Vector3(0,-.132f,-.018f), new Vector3(.052f,.115f,.071f), new Vector3(-12,0,0), polymer);
        for (int i=0;i<4;i++) WeaponPart("Textura de empuñadura", PrimitiveType.Cube, new Vector3(.027f,-.105f-i*.018f,-.013f), new Vector3(.003f,.006f,.047f), new Vector3(-12,0,0), recess);
        WeaponPart("Cargador recto", PrimitiveType.Cube, new Vector3(0,-.13f,.075f), new Vector3(.047f,.135f,.075f), new Vector3(-4,0,0), polymer);
        WeaponPart("Base del cargador", PrimitiveType.Cube, new Vector3(0,-.2f,.078f), new Vector3(.051f,.012f,.08f), new Vector3(-4,0,0), recess);
        for (int i=0;i<4;i++) WeaponPart("Nervio del cargador", PrimitiveType.Cube, new Vector3(.025f,-.09f-i*.026f,.075f), new Vector3(.003f,.004f,.064f), new Vector3(-4,0,0), upper);
        // Free-floating barrel and a compact, two-knob 2x optic with coated glass.
        WeaponPart("Bloque de gas", PrimitiveType.Cylinder, new Vector3(0,.015f,.37f), new Vector3(.034f,.026f,.034f), new Vector3(90,0,0), steel,.7f,.65f);
        WeaponPart("Cañón de acero", PrimitiveType.Cylinder, new Vector3(0,.018f,.445f), new Vector3(.014f,.13f,.014f), new Vector3(90,0,0), steel,.82f,.72f);
        WeaponPart("Freno de boca", PrimitiveType.Cylinder, new Vector3(0,.018f,.516f), new Vector3(.024f,.035f,.024f), new Vector3(90,0,0), recess,.8f,.68f);
        for (int i=0;i<3;i++) WeaponPart("Puerto del freno", PrimitiveType.Cube, new Vector3(.012f,.018f,.503f+i*.009f), new Vector3(.002f,.009f,.004f), Vector3.zero, steel,.65f,.7f);
        WeaponPart("Montura de óptica", PrimitiveType.Cube, new Vector3(0,.085f,.025f), new Vector3(.052f,.025f,.12f), Vector3.zero, steel,.7f,.65f);
        WeaponPart("Anillo ocular de mira", PrimitiveType.Cylinder, new Vector3(0,.132f,-.01f), new Vector3(.052f,.018f,.052f), new Vector3(90,0,0), steel,.75f,.7f);
        WeaponPart("Tubo de mira 2x", PrimitiveType.Cylinder, new Vector3(0,.132f,.045f), new Vector3(.038f,.105f,.038f), new Vector3(90,0,0), upper,.72f,.75f);
        WeaponPart("Anillo frontal de mira", PrimitiveType.Cylinder, new Vector3(0,.132f,.101f), new Vector3(.052f,.018f,.052f), new Vector3(90,0,0), steel,.8f,.74f);
        WeaponPart("Cristal ocular revestido", PrimitiveType.Cylinder, new Vector3(0,.132f,-.022f), new Vector3(.039f,.004f,.039f), new Vector3(90,0,0), optic,.12f,.94f);
        WeaponPart("Cristal frontal revestido", PrimitiveType.Cylinder, new Vector3(0,.132f,.113f), new Vector3(.039f,.004f,.039f), new Vector3(90,0,0), optic,.12f,.94f);
        WeaponPart("Torreta de elevación", PrimitiveType.Cylinder, new Vector3(0,.16f,.045f), new Vector3(.015f,.025f,.015f), Vector3.zero, steel,.78f,.7f);
        scopeDial=WeaponPart("Selector de aumentos 1x 2x 3x", PrimitiveType.Cylinder, new Vector3(.052f,.132f,.045f), new Vector3(.015f,.025f,.015f), new Vector3(0,0,90), steel,.78f,.7f).transform;
        WeaponPart("Muesca de torreta", PrimitiveType.Cube, new Vector3(.052f,.145f,.045f), new Vector3(.018f,.003f,.005f), Vector3.zero, recess);
        WeaponPart("Alza auxiliar", PrimitiveType.Cube, new Vector3(0,.094f,-.13f), new Vector3(.008f,.023f,.018f), Vector3.zero, steel,.72f,.65f);
        WeaponPart("Punto de mira auxiliar", PrimitiveType.Cylinder, new Vector3(0,.083f,.37f), new Vector3(.006f,.015f,.006f), new Vector3(90,0,0), steel,.75f,.65f);
        muzzle = new GameObject("Origen del pulso visual").transform; muzzle.SetParent(weaponArtRoot,false); muzzle.localPosition=new Vector3(0,0,.54f);
        muzzleFlash=GameObject.CreatePrimitive(PrimitiveType.Sphere);muzzleFlash.name="Destello del pulso";Destroy(muzzleFlash.GetComponent<Collider>());muzzleFlash.transform.SetParent(weaponArtRoot,false);muzzleFlash.transform.localPosition=muzzle.localPosition;muzzleFlash.transform.localScale=Vector3.one*.035f;muzzleFlash.GetComponent<Renderer>().sharedMaterial=Mat(new Color(.35f,.92f,1),true);muzzleFlash.SetActive(false);
        var pointerGo = new GameObject("Retícula de evaluación"); pointer = pointerGo.AddComponent<LineRenderer>(); pointer.positionCount=2; pointer.startWidth=.002f; pointer.endWidth=.002f; pointer.material=Mat(new Color(.2f,.9f,1),true); pointer.useWorldSpace=true;
        var pulseGo=new GameObject("Traza temporal del pulso");pulseTrace=pulseGo.AddComponent<LineRenderer>();pulseTrace.positionCount=2;pulseTrace.startWidth=.012f;pulseTrace.endWidth=.003f;pulseTrace.material=Mat(new Color(.3f,.95f,1),true);pulseTrace.useWorldSpace=true;pulseTrace.enabled=false;
        reticle = Primitive("Retícula", PrimitiveType.Sphere, Vector3.zero, Vector3.one*.025f, new Color(.2f,.95f,1), TargetLayer, false);
        roomObjects.Remove(reticle);
        targetModel=Resources.Load<GameObject>("Target/target");targetPaper=Resources.Load<Texture2D>("Target/target_baseColor");targetDark=Resources.Load<Texture2D>("Target/target_blackColor");targetNormal=Resources.Load<Texture2D>("Target/target_normal");
        targetPaperMaterial=CreateTargetMaterial(false);targetDarkMaterial=CreateTargetMaterial(true);
        foreach(TargetStyle style in Enum.GetValues(typeof(TargetStyle)))
        {
            var normal=CreateTargetGraphic(false,style);var decoy=CreateTargetGraphic(true,style);
            targetMaterials[style]=CreateGraphicMaterial("Diana · "+style,normal);decoyMaterials[style]=CreateGraphicMaterial("Señuelo · "+style,decoy);
            if(style==TargetStyle.PaperSilhouette){targetProfile=normal;targetProfileDecoy=decoy;targetProfileMaterial=targetMaterials[style];targetProfileDecoyMaterial=decoyMaterials[style];}
        }
        impactTexture=CreateImpactMarkGraphic();impactMaterial=CreateGraphicMaterial("Marca de impacto espectral",impactTexture);ConfigureTransparent(impactMaterial);
        scopeTexture = new RenderTexture(512,512,16,RenderTextureFormat.ARGB32){name="Vista óptica variable 1x-3x",antiAliasing=1,useMipMap=false,autoGenerateMips=false};
        scopeCamera = new GameObject("Cámara óptica · visor de carabina").AddComponent<Camera>();
        scopeCamera.transform.SetParent(weaponArtRoot,false);scopeCamera.transform.localPosition=new Vector3(0,.132f,-.024f);scopeCamera.transform.localRotation=Quaternion.identity;
        scopeCamera.clearFlags=CameraClearFlags.SolidColor;scopeCamera.backgroundColor=new Color(.01f,.018f,.025f,0);
        // A physically small eyepiece lives on the rifle; its field of view is calibrated to its eye relief.
        float apertureHalfAngle=Mathf.Atan(.052f*.5f/.12f);scopeCamera.fieldOfView=2f*apertureHalfAngle*Mathf.Rad2Deg;
        scopeCamera.nearClipPlane=eye.nearClipPlane;scopeCamera.farClipPlane=eye.farClipPlane;scopeCamera.cullingMask=(1<<OccluderLayer)|(1<<TargetLayer);scopeCamera.targetTexture=scopeTexture;scopeCamera.depth=eye.depth+1;scopeCamera.enabled=false;
        scopeOverlay=GameObject.CreatePrimitive(PrimitiveType.Quad);scopeOverlay.name="Cristal ocular · mira 1x 2x 3x";scopeOverlay.layer=26;Destroy(scopeOverlay.GetComponent<Collider>());scopeOverlay.transform.SetParent(weaponArtRoot,false);scopeOverlay.transform.localPosition=new Vector3(0,.132f,-.025f);scopeOverlay.transform.localRotation=Quaternion.identity;scopeOverlay.transform.localScale=new Vector3(.052f,.052f,1);
        var scopeShader=Resources.Load<Shader>("OpticaCircular")??Shader.Find("Espectro/OpticaCircular");
        if(scopeShader){var scopeMaterial=new Material(scopeShader){mainTexture=scopeTexture};scopeOverlay.GetComponent<Renderer>().sharedMaterial=scopeMaterial;scopeOverlay.SetActive(false);}
        else {scopeOverlay.SetActive(false);Debug.LogError("No se pudo cargar el shader de la óptica circular.");}
    }

    Material CreateTargetMaterial(bool decoy)
    {
        var m=new Material(Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard")){name=decoy?"Maniquí oscuro CC0":"Maniquí de entrenamiento CC0"};
        var baseTexture=decoy?targetDark:targetPaper;
        if(baseTexture){m.mainTexture=baseTexture;if(m.HasProperty("_BaseMap"))m.SetTexture("_BaseMap",baseTexture);}
        if(targetNormal){m.SetTexture("_BumpMap",targetNormal);m.EnableKeyword("_NORMALMAP");if(m.HasProperty("_BumpScale"))m.SetFloat("_BumpScale",.28f);}
        if(m.HasProperty("_Metallic"))m.SetFloat("_Metallic",.04f);
        if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness",.22f);
        return m;
    }

    Texture2D CreateTargetGraphic(bool decoy,TargetStyle style)
    {
        const int w=384,h=576;var tex=new Texture2D(w,h,TextureFormat.RGBA32,false,true){name=(decoy?"Señuelo ":"Diana ")+style,filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
        Color32 ink=style switch{TargetStyle.SteelPopper or TargetStyle.MovingPlate=>(decoy?new Color32(215,122,43,255):new Color32(207,215,211,255)),TargetStyle.HolographicOrb or TargetStyle.PopUp=>(decoy?new Color32(244,111,56,255):new Color32(36,221,255,255)),TargetStyle.ArmoredCore=>(decoy?new Color32(244,111,56,255):new Color32(250,177,49,255)),_=>(decoy?new Color32(211,113,49,255):new Color32(27,34,38,255))};var pixels=new Color32[w*h];
        Array.Clear(pixels,0,pixels.Length);
        bool Inside(float x,float y,float x0,float y0,float x1,float y1)=>x>=x0&&x<=x1&&y>=y0&&y<=y1;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)
        {
            float u=x/(float)(w-1),v=y/(float)(h-1);bool body=false;
            if(style!=TargetStyle.PaperSilhouette)
            {
                float r=Mathf.Sqrt(Mathf.Pow((u-.5f)*.82f,2)+Mathf.Pow((v-.535f)*1.38f,2));
                if(style==TargetStyle.SteelPopper)body=r<.36f;
                else if(style==TargetStyle.MovingPlate)body=Mathf.Abs(r-.32f)<.012f||Mathf.Abs(r-.23f)<.009f||Mathf.Abs(r-.13f)<.008f||Mathf.Abs(u-.5f)<.004f||Mathf.Abs(v-.535f)<.004f||Mathf.Abs((u-.5f)-(v-.535f))<.006f;
                else if(style==TargetStyle.ArmoredCore)body=Mathf.Abs(r-.34f)<.018f||Mathf.Abs(r-.25f)<.013f||Mathf.Abs(r-.13f)<.008f||Mathf.Abs(u-.5f)<.004f||Mathf.Abs(v-.535f)<.004f;
                else if(style==TargetStyle.PopUp)body=Mathf.Abs(r-.32f)<.014f||Mathf.Abs(r-.22f)<.01f||Mathf.Abs(r-.12f)<.008f||Mathf.Abs(u-.5f)<.004f||Mathf.Abs(v-.535f)<.004f||Mathf.Abs(u-.5f)<.10f&&Mathf.Abs(v-.77f)<.008f;
                else body=Mathf.Abs(r-.31f)<.012f||Mathf.Abs(r-.22f)<.008f||Mathf.Abs(r-.11f)<.006f||Mathf.Abs(u-.5f)<.003f||Mathf.Abs(v-.535f)<.003f;
                if(body)pixels[y*w+x]=ink;
                if(style==TargetStyle.SteelPopper&&(Mathf.Abs(r-.31f)<.009f||Mathf.Abs(r-.22f)<.006f||Mathf.Abs(r-.11f)<.005f))pixels[y*w+x]=decoy?new Color32(255,154,73,255):new Color32(28,38,42,255);
                continue;
            }
            float hx=(u-.5f)/.085f,hy=(v-.79f)/.064f;if(hx*hx+hy*hy<=1)body=true;
            if(Inside(u,v,.405f,.36f,.595f,.72f)||Inside(u,v,.32f,.58f,.68f,.68f)||Inside(u,v,.43f,.12f,.485f,.39f)||Inside(u,v,.515f,.12f,.57f,.39f))body=true;
            // Tapered shoulders and arms keep the silhouette recognizable at headset scale.
            if(v>=.60f&&v<=.73f&&Mathf.Abs(u-.5f)<=Mathf.Lerp(.13f,.095f,(v-.60f)/.13f))body=true;
            if(body)pixels[y*w+x]=ink;
        }
        float cx=(w-1)*.5f,cy=(h-1)*.535f;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)
        {
            float dx=((x-cx)/(w-1))*.82f,dy=((y-cy)/(h-1))*1.38f,d=Mathf.Sqrt(dx*dx+dy*dy);
            if(d<.012f||Mathf.Abs(d-.065f)<.006f||Mathf.Abs(d-.11f)<.006f||Mathf.Abs(d-.15f)<.007f)
                pixels[y*w+x]=decoy?new Color32(255,154,73,255):new Color32(196,48,37,255);
        }
        tex.SetPixels32(pixels);tex.Apply(false,false);return tex;
    }

    Texture2D CreateImpactMarkGraphic()
    {
        const int size=128;var tex=new Texture2D(size,size,TextureFormat.RGBA32,false,true){name="Anillo de impacto y quemadura",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};var pixels=new Color32[size*size];
        for(int y=0;y<size;y++)for(int x=0;x<size;x++)
        {
            float dx=(x-63.5f)/size,dy=(y-63.5f)/size,r=Mathf.Sqrt(dx*dx+dy*dy);Color32 c=new(0,0,0,0);
            if(r<.04f)c=new Color32(24,28,30,225);else if(Mathf.Abs(r-.092f)<.012f)c=new Color32(37,43,45,210);else if(Mathf.Abs(r-.133f)<.005f)c=new Color32(63,212,227,185);
            if(Mathf.Abs(dx)<.004f&&Mathf.Abs(dy)<.048f||Mathf.Abs(dy)<.004f&&Mathf.Abs(dx)<.048f)c=new Color32(39,44,45,190);
            pixels[y*size+x]=c;
        }
        tex.SetPixels32(pixels);tex.Apply(false,false);return tex;
    }

    void ConfigureTransparent(Material m)
    {
        if(m.HasProperty("_Surface"))m.SetFloat("_Surface",1);if(m.HasProperty("_ZWrite"))m.SetFloat("_ZWrite",0);
        m.SetOverrideTag("RenderType","Transparent");m.renderQueue=3000;m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");m.DisableKeyword("_ALPHATEST_ON");
    }

    Material CreateGraphicMaterial(string name,Texture2D texture)
    {
        var shader=Shader.Find("Universal Render Pipeline/Unlit")??Shader.Find("Unlit/Texture")??Shader.Find("Sprites/Default");
        var m=new Material(shader){name=name,mainTexture=texture};if(m.HasProperty("_BaseMap"))m.SetTexture("_BaseMap",texture);if(m.HasProperty("_Cull"))m.SetFloat("_Cull",0);ConfigureTransparent(m);return m;
    }

    void SetupAudio()
    {
        audioOut = gameObject.AddComponent<AudioSource>(); audioOut.spatialBlend = .25f; audioOut.playOnAwake = false;
        hitTone = Tone("confirmación", 880, .13f); blockedTone = Tone("bloqueo", 210, .21f); shotTone = Tone("pulso", 125, .09f); cueTone = Tone("señal espacial", 660, .18f);pinTone=Tone("anilla metálica",1180,.075f);armTone=Tone("espoleta armada",520,.20f);detonateTone=Tone("pulso de zona",1040,.38f);
    }
    AudioClip Tone(string n, float f, float duration)
    {
        const int sr=22050; int count=Mathf.RoundToInt(sr*duration); var a=new float[count];
        for(int i=0;i<count;i++){float t=i/(float)sr; a[i]=Mathf.Sin(t*f*Mathf.PI*2)*Mathf.Exp(-t*18)*.22f;}
        var c=AudioClip.Create(n,count,1,sr,false); c.SetData(a,0); return c;
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        if (Keyboard.current != null) UpdateDesktop(dt);
        if (!sim) UpdateHands(dt);
        UpdateWeapon(dt); UpdateTargets(dt);UpdateRoomInteractions();
        if (pulseTrace && Time.time >= pulseTraceUntil) pulseTrace.enabled = false;
        if (muzzleFlash && Time.time >= muzzleFlashUntil) muzzleFlash.SetActive(false);
        if (mode == Mode.Round || mode == Mode.Precision || mode == Mode.TimeAttack || mode == Mode.Practice)
        {
            if (!sim && (!scanValid || roomRevision != frozenRevision)) { status="Sala no localizada: ronda detenida. Revalida el puesto."; ChangeMode(Mode.Paused); }
            else if (mode != Mode.Practice && Time.time >= stringStartAt) { roundTime -= dt; if (roundTime <= 0) { roundTime=0; FinishRound(); } }
        }
        if (shotCooldown > 0) shotCooldown -= dt;
        UpdateRackPlacement(dt);
        UpdatePassthroughFx(dt);
        UpdateDamageSave();
        UpdateGrenadeArc();
        UpdateQuestHud();
        while(pendingLogs.Count>0)Debug.Log("ESPECTRO "+pendingLogs.Dequeue());
    }

    void UpdateDesktop(float dt)
    {
        var k=Keyboard.current; var m=Mouse.current;
        if (k.f2Key.wasPressedThisFrame) ToggleQuestHudPreview();
        if (questHudPreview && m != null && m.leftButton.wasPressedThisFrame && (mode==Mode.Menu||mode==Mode.Paused||mode==Mode.Results)) SelectSpatialMenu(GetAimRay());
        if (mode == Mode.Paused && k.escapeKey.wasPressedThisFrame) { ChangeMode(pausedFrom); status="Ronda reanudada."; }
        if (mode == Mode.Menu || mode == Mode.Results)
        {
            if (k.digit1Key.wasPressedThisFrame) SetRoom(RoomKind.Clear);
            if (k.digit2Key.wasPressedThisFrame) SetRoom(RoomKind.Asymmetric);
            if (k.enterKey.wasPressedThisFrame && scanValid) StartRound(false);
        }
        if (mode == Mode.Practice && k.enterKey.wasPressedThisFrame) PracticeAction();
        if ((mode==Mode.Menu||mode==Mode.Results)&&k.digit3Key.wasPressedThisFrame&&scanValid)StartTimeAttack();
        if (mode == Mode.Round || mode == Mode.Precision || mode == Mode.TimeAttack || mode == Mode.Practice)
        {
            if (k.escapeKey.wasPressedThisFrame) ChangeMode(Mode.Paused);
            if (k.qKey.wasPressedThisFrame) ToggleWeapon();
            if (k.eKey.wasPressedThisFrame&&knife&&knife.stuck&&Vector3.Distance(eye.transform.position,knife.transform.position)<1.25f)PickupKnife(eye.transform.position+eye.transform.forward*.34f-eye.transform.up*.22f,eye.transform.rotation);
            if (k.digit1Key.wasPressedThisFrame) SetLens(1,"keyboard");
            if (k.digit2Key.wasPressedThisFrame) SetLens(2,"keyboard");
            if (k.digit3Key.wasPressedThisFrame) SetLens(3,"keyboard");
            if (k.zKey.wasPressedThisFrame) SetLens(lens%3+1,"keyboard");
            if (k.vKey.wasPressedThisFrame) {desktopAds=!desktopAds;status=desktopAds?"Mira alineada · rueda o 1/2/3 cambia el aumento.":"Vista normal · acerca el visor para apuntar.";}
            if (k.gKey.wasPressedThisFrame) SpawnGrenade(true);
            if (k.hKey.wasPressedThisFrame) SpawnGrenade(false);
            if (k.pKey.wasPressedThisFrame){var ready=grenades.Where(g=>g&&!g.pinRemoved).OrderBy(g=>Vector3.Distance(g.transform.position,eye.transform.position)).FirstOrDefault();if(ready)PullGrenadePin(ready);}
            if (k.tKey.wasPressedThisFrame){var ready=grenades.Where(g=>g&&!g.held&&!g.detonated).OrderBy(g=>Vector3.Distance(g.transform.position,eye.transform.position)).FirstOrDefault();if(ready){ready.body.linearVelocity=eye.transform.forward*6.2f+eye.transform.up*1.1f;ready.body.angularVelocity=UnityEngine.Random.insideUnitSphere*7f;status=ready.pinRemoved?"Granada lanzada · busca el destello de zona.":"Granada sin armar · no detonará hasta extraer la anilla.";}}
            if (m != null)
            {
                if (m.rightButton.isPressed) { desktopRotation=Quaternion.Euler(-m.delta.ReadValue().y*.12f,m.delta.ReadValue().x*.12f,0)*eye.transform.rotation; eye.transform.rotation=desktopRotation; }
                if (Mathf.Abs(m.scroll.ReadValue().y)>.01f) SetLens(m.scroll.ReadValue().y>0?lens%3+1:(lens==1?3:lens-1),"mouse-wheel");
                float moveX=(k.dKey.isPressed?1:0)-(k.aKey.isPressed?1:0), moveZ=(k.wKey.isPressed?1:0)-(k.sKey.isPressed?1:0);
                if (sim) { var next=eye.transform.position+(eye.transform.right*moveX+eye.transform.forward*moveZ)*dt*1.35f; if(!Physics.Linecast(eye.transform.position,next,1<<OccluderLayer)) eye.transform.position=next; }
                if (m.leftButton.wasPressedThisFrame)
                {
                    var pointer=m.position.ReadValue();Log("desktop_pointer",$"position={pointer} screen={Screen.width}x{Screen.height} guiTop={Screen.height-pointer.y:0} hud={HudOwnsPointer(pointer)}");
                    if(questHudPreview&&TryHudAction(GetAimRay(),out var hudAction)){Log("hud_select",hudAction);InvokeMenuAction(hudAction);}
                    else if(questHudPreview&&mode==Mode.Practice&&Physics.Raycast(GetAimRay(),out var menuHit,2f,1<<MenuLayer,QueryTriggerInteraction.Ignore)&&menuActions.ContainsKey(menuHit.collider))SelectSpatialMenu(GetAimRay());
                    else if(!HudOwnsPointer(pointer)){if(weaponMode==WeaponMode.Knife)ThrowKnife(GetAimRay());else FirePulse();}
                }
            }
        }
    }

    // ---------- Control con manos ----------
    // Cuchillo: puño = sujetar · abrir la mano con impulso = lanzar.
    // Granada: puño junto a ella = agarrar · pinza de la otra mano en la anilla y tirar = armar · abrir = lanzar.
    // HUD: palma hacia ti + pinza pulgar-índice = mostrar/ocultar.
    Ray menuRay = new Ray(Vector3.zero, Vector3.forward);
    bool uiHover; float handDebugTimer;

    // Traza de calibración (2 Hz): curvaturas y pinza de la mano dominante, para afinar umbrales con manos reales.
    void LogHandDebug(float dt)
    {
        handDebugTimer -= dt; if (handDebugTimer > 0) return; handDebugTimer = .5f;
        var h = domHand; if (!h.tracked) return;
        Log("hand_debug", $"idx={h.indexCurl:F2} mid={h.middleCurl:F2} ring={h.ringCurl:F2} lit={h.littleCurl:F2} pinch={h.pinchDistance * 100f:F1}cm scale={h.scale * 100f:F1}cm fist={h.fist} open={h.open} palmToHead={h.palmToHead} ui={uiHover} rifle={rifleHeld}");
    }
    bool hudVisible, knifeInHand, rifleHeld; float hudToggleCooldown; bool domPinchWas, supPinchWas, domFistWas, supFistWas;
    HandFrame grenadeHand;

    void UpdateHands(float dt)
    {
        if (hands == null || !hands.running) { var list=new List<XRHandSubsystem>(); SubsystemManager.GetSubsystems(list); hands=list.FirstOrDefault(x=>x.running); }
        if (hands == null || !hands.running) { if(grabbedGrenade)ReleaseHeldGrenade(false);status="Buscando seguimiento de manos…"; triggerArmed=false;hasAimSample=false;gripActive=false;return; }
        bool left=options.leftHanded;
        ReadHand(left?hands.leftHand:hands.rightHand, domHand, dt);
        ReadHand(left?hands.rightHand:hands.leftHand, supHand, dt);
        if (hudToggleCooldown > 0) hudToggleCooldown -= dt;

        // Rayo de selección (menús y botones del HUD): aim pose de Meta, suavizado.
        var aimDevice=left?MetaAimHand.left:MetaAimHand.right;
        bool aimValid=aimDevice!=null&&aimDevice.isTracked.isPressed&&(((MetaAimFlags)aimDevice.aimFlags.ReadValue()&MetaAimFlags.Valid)!=0);
        bool menuSelect=aimValid&&aimDevice.indexPressed.isPressed;
        if(aimValid)
        {
            var desired=new Ray(aimDevice.devicePosition.ReadValue(),aimDevice.deviceRotation.ReadValue()*Vector3.forward);
            float angularStep=hasAimSample?Vector3.Angle(lastAimDirection,desired.direction):180f;float positionalStep=hasAimSample?Vector3.Distance(lastAimPosition,desired.origin):1f;
            if(angularStep>34f||positionalStep>.22f)aimStable=0;else aimStable=Mathf.Min(.6f,aimStable+dt);
            float smooth=1-Mathf.Exp(-dt*12f);
            menuRay=aimStable<=0?desired:new Ray(Vector3.Lerp(menuRay.origin,desired.origin,smooth),Vector3.Slerp(menuRay.direction,desired.direction,smooth).normalized);
            lastAimPosition=desired.origin;lastAimDirection=desired.direction;hasAimSample=true;
        }
        else { aimStable=0; hasAimSample=false; }

        // HUD de palma: se ve mientras miras la palma abierta de la mano de apoyo; se pulsa tocando con el índice.
        UpdatePalmHud(dt);

        bool active=mode==Mode.Round||mode==Mode.Precision||mode==Mode.TimeAttack||mode==Mode.Practice;

        // Prioridad de la interfaz: apuntar a un botón del HUD o del menú suelta/bloquea el fusil y el cuchillo.
        uiHover = aimValid && Physics.Raycast(menuRay, out var uiHit, 1.6f, 1 << MenuLayer, QueryTriggerInteraction.Ignore)
            && (hudActions.ContainsKey(uiHit.collider) || menuActions.ContainsKey(uiHit.collider));
        if (uiHover && rifleHeld && !triggerDown) { SetRifleHeld(false); Log("ui_priority", "rifle_released"); }
        if (uiHover) knifeInHand = false;
        LogHandDebug(dt);

        // Menús espaciales y botones del HUD: pinza con la mano dominante apuntando al panel.
        bool hudPressed=false;
        if(menuSelect&&!selectWasDown&&hudVisible&&!rifleHeld&&!knifeInHand&&TryHudAction(menuRay,out var hudAction)){hudPressed=true;Log("hud_select",hudAction);InvokeMenuAction(hudAction);}
        if(!hudPressed&&menuSelect&&!selectWasDown&&!rifleHeld&&!knifeInHand&&(mode==Mode.Menu||mode==Mode.Paused||mode==Mode.Results||mode==Mode.Practice)) SelectSpatialMenu(menuRay);
        selectWasDown=menuSelect;

        UpdateWeaponRack(dt);
        UpdateGrenadeHands(dt);
        if(weaponMode==WeaponMode.Knife) UpdateKnifeHand(dt, active); else knifeInHand=false;
        UpdateRifleHands(dt, active);
        UpdateZoomFlick();
        UpdateRubbleGrab();
        UpdateFingerPaint(dt);
        UpdateSonar(dt);

        // Cambio de arma: pinza de la mano de apoyo tocando la muñeca dominante.
        if(supHand.tracked&&supHand.pinch&&!supPinchWas&&domHand.tracked&&!supHand.palmToHead&&Vector3.Distance(supHand.thumbTip,domHand.wrist.position)<.09f&&grabbedGrenade==null)
        { ToggleWeapon(); Play(cueTone, options.effectsVolume * .4f); }

        // Pausa: ambas palmas hacia la cara durante 0,8 s.
        if(active&&supHand.palmToHead&&domHand.palmToHead&&supHand.open&&domHand.open){pauseGestureTime+=dt;if(pauseGestureTime>.8f){triggerArmed=false;ChangeMode(Mode.Paused);hudVisible=true;status="Pausa · palmas hacia ti.";pauseGestureTime=0;}}
        else pauseGestureTime=0;

        domPinchWas=domHand.pinch; supPinchWas=supHand.pinch; domFistWas=domHand.fist; supFistWas=supHand.fist;
    }

    void UpdateKnifeHand(float dt, bool active)
    {
        EnsureKnife();
        var h = domHand;
        if (!h.tracked) { knifeInHand = false; return; }
        Quaternion grip = Quaternion.LookRotation(h.Forward, -h.PalmNormal);
        // Agarre del mango: la hoja sale por el lado del pulgar, paralela al antebrazo.
        // Empuñadura de martillo: el mango cruza la palma (meñique → índice) y la hoja sale por el lado del pulgar,
        // algo inclinada hacia delante. El centro del mango (z = -0,105 en el modelo) queda en el hueco del puño.
        Vector3 across = h.indexProximal - h.littleProximal; if (across.sqrMagnitude < 1e-5f) across = h.Forward;
        Vector3 bladeDir = Vector3.Slerp(across.normalized, h.Forward, .2f).normalized;
        Quaternion knifeRot = Quaternion.LookRotation(bladeDir, -h.PalmNormal);
        if (knife.stuck)
        {
            knifeInHand = false;
            if (h.fist && !domFistWas && knifePickupCooldown <= 0 && Vector3.Distance(h.GripPoint, knife.transform.TransformPoint(new Vector3(0, 0, -.105f))) < .14f)
            { PickupKnife(KnifeHoldPosition(h.GripPoint, knifeRot), knifeRot); Play(cueTone, options.effectsVolume * .5f); }
            return;
        }
        if (knife.thrown) { knifeInHand = false; return; }
        // El cuchillo acompaña a la mano; sólo se "sujeta" con puño.
        HoldKnife(KnifeHoldPosition(h.GripPoint, knifeRot), knifeRot);
        if (h.fist && !h.pinch && !uiHover) { knifeInHand = true; return; }
        if (knifeInHand && (h.open || h.fistSince == 0))
        {
            knifeInHand = false;
            Vector3 v = ReleaseVelocity(h, 1.4f, 12f);
            if (!active) { status = "Cuchillo listo · empieza una actividad para lanzarlo."; return; }
            if (v.magnitude < 1.3f) { status = "Suelta con más impulso: cierra el puño, echa el brazo atrás y abre la mano al lanzar."; return; }
            ThrowKnifeWithVelocity(v);
        }
    }

    // HoldKnife suma rotation*(0,-.035,.055); se compensa para que el centro del mango (0,0,-.105) caiga en el puño.
    static Vector3 KnifeHoldPosition(Vector3 gripPoint, Quaternion rot) => gripPoint - rot * new Vector3(0, -.035f, .055f) - rot * new Vector3(0, 0, -.105f);

    void UpdateGrenadeHands(float dt)
    {
        if (grabbedGrenade)
        {
            var h = grenadeHand ?? supHand;
            if (!h.tracked) { ReleaseHeldGrenade(false); grenadeHand = null; return; }
            FollowHeldGrenade(new Pose(h.GripPoint - h.palm.rotation * Vector3.forward * .09f, h.palm.rotation));
            var other = h == supHand ? domHand : supHand;
            if (other.tracked) UpdatePinPull(other.pinch, new Pose(Vector3.Lerp(other.thumbTip, other.indexTip, .5f), other.palm.rotation), dt);
            if (h.open || (h.middleCurl + h.ringCurl + h.littleCurl) / 3f < .4f)
            {
                Vector3 v = ReleaseVelocity(h, 1.3f, 11f);
                ReleaseGrenadeWithVelocity(v.magnitude > 1f ? v : Vector3.zero);
                grenadeHand = null;
            }
            return;
        }
        // Agarrar: puño cerca de una granada libre (mano de apoyo, o la dominante si no sujeta arma).
        foreach (var h in new[]{ supHand, domHand })
        {
            bool fistWas = h == domHand ? domFistWas : supFistWas;
            if (h == domHand && (rifleHeld || knifeInHand)) continue;
            if (!h.tracked || !h.fist || fistWas) continue;
            var nearby = FindNearbyGrenade(h.GripPoint, .16f);
            if (nearby) { GrabGrenade(nearby); grenadeHand = h; h.positions.Clear(); h.times.Clear(); status = nearby.pinRemoved ? "Granada armada en la mano · ábrela para lanzar." : "Granada sujeta · pellizca la anilla con la otra mano y tira."; break; }
        }
    }


    void ThrowKnifeWithVelocity(Vector3 velocity)
    {
        EnsureKnife();
        if(knife.stuck||knife.thrown)return;
        // Si el gesto apunta hacia atrás (seguimiento pobre), mezcla con la mirada (receta First Steps 60/40).
        Vector3 headFwd=eye.transform.forward;
        if(Vector3.Dot(velocity.normalized,headFwd)<0f)velocity=Vector3.Slerp(velocity.normalized,headFwd,.4f)*velocity.magnitude*.6f;
        knife.thrown=true;knife.stuck=false;knifePickupCooldown=.42f;knife.transform.SetParent(null);
        Vector3 bladeUp=Vector3.ProjectOnPlane(knife.transform.up,velocity);if(bladeUp.sqrMagnitude<1e-4f)bladeUp=Vector3.up;
        knife.transform.rotation=Quaternion.LookRotation(velocity.normalized,bladeUp.normalized);
        knife.bladeCollider.enabled=true;knife.body.isKinematic=false;
        knife.body.linearVelocity=velocity;knife.body.angularVelocity=knife.transform.right*(2f*Mathf.PI*2f); // ~2 vueltas/s, estable
        Play(shotTone,options.effectsVolume*.7f);status="CUCHILLO LANZADO · acércate y cierra el puño sobre el mango para recuperarlo.";
        Log("knife_throw",$"velocity={velocity} speed={velocity.magnitude:F2}");
    }

    void ReleaseGrenadeWithVelocity(Vector3 velocity)
    {
        if(!grabbedGrenade)return;var grenade=grabbedGrenade;grabbedGrenade=null;grenade.held=false;grenade.body.isKinematic=false;
        bool thrown=velocity.sqrMagnitude>1f;
        grenade.body.linearVelocity=velocity;grenade.body.angularVelocity=thrown?UnityEngine.Random.insideUnitSphere*7f:Vector3.zero;
        if(thrown&&grenade.pinRemoved&&grenade.lever)grenade.lever.localRotation=Quaternion.Euler(0,0,78);
        status=grenade.pinRemoved?(thrown?"Granada lanzada · sigue la espoleta y confirma la zona con el destello.":"Granada armada soltada a tus pies · ¡aléjate o recógela con el puño!"):"Granada segura · ciérrala en el puño para volver a cogerla.";
        Log(thrown?"grenade_throw":"grenade_drop",$"velocity={velocity} armed={grenade.pinRemoved}");
    }

    // ---------- Gestos de mano (XR Hands) ----------
    // Lectura cruda de articulaciones para puño, mano abierta, pinza y palma hacia el usuario.
    // Todos los umbrales llevan histéresis para que el temblor del seguimiento no alterne estados.
    sealed class HandFrame
    {
        public bool tracked; public Pose wrist, palm;
        public Vector3 thumbTip, indexTip, middleTip, ringTip, littleTip, indexProximal, middleProximal, littleProximal;
        public float indexCurl, middleCurl, ringCurl, littleCurl, pinchDistance, scale = .095f;
        public bool fist, open, pinch, palmToHead;
        public float fistSince, openSince;
        public readonly Queue<Vector3> positions = new(); public readonly Queue<float> times = new();
        public Vector3 PalmNormal => palm.rotation * Vector3.down;      // OpenXR: +Y es el dorso de la mano
        public Vector3 Forward => palm.rotation * Vector3.forward;       // hacia los dedos
        public Vector3 GripPoint => palm.position + PalmNormal * .035f;  // centro del hueco del puño
    }
    readonly HandFrame domHand = new(), supHand = new();

    static bool TryJoint(XRHand hand, XRHandJointID id, out Pose pose) => hand.GetJoint(id).TryGetPose(out pose);

    // Curvatura 0 (estirado) .. 1 (cerrado) a partir de la distancia de la punta al centro de la palma,
    // normalizada por el tamaño de la mano (muñeca → base del medio).
    static float Curl(Vector3 tip, Vector3 palm, float scale, float closed, float open)
    {
        float d = Vector3.Distance(tip, palm) / Mathf.Max(.06f, scale);
        return 1f - Mathf.InverseLerp(closed, open, d);
    }

    void ReadHand(XRHand hand, HandFrame f, float dt)
    {
        Pose thumb = default, index = default, middle = default, ring = default, little = default, indexProx = default, middleProx = default, littleProx = default;
        f.tracked = hand.isTracked
            && TryJoint(hand, XRHandJointID.Wrist, out f.wrist) && TryJoint(hand, XRHandJointID.Palm, out f.palm)
            && TryJoint(hand, XRHandJointID.ThumbTip, out thumb) && TryJoint(hand, XRHandJointID.IndexTip, out index)
            && TryJoint(hand, XRHandJointID.MiddleTip, out middle) && TryJoint(hand, XRHandJointID.RingTip, out ring)
            && TryJoint(hand, XRHandJointID.LittleTip, out little)
            && TryJoint(hand, XRHandJointID.IndexProximal, out indexProx) && TryJoint(hand, XRHandJointID.MiddleProximal, out middleProx)
            && TryJoint(hand, XRHandJointID.LittleProximal, out littleProx);
        if (!f.tracked) { f.fist = f.open = f.pinch = f.palmToHead = false; f.fistSince = f.openSince = 0; f.positions.Clear(); f.times.Clear(); return; }
        f.thumbTip = thumb.position; f.indexTip = index.position; f.middleTip = middle.position; f.ringTip = ring.position; f.littleTip = little.position;
        f.indexProximal = indexProx.position; f.middleProximal = middleProx.position; f.littleProximal = littleProx.position;
        f.scale = Mathf.Lerp(f.scale, Vector3.Distance(f.wrist.position, middleProx.position), .05f);
        Vector3 p = f.palm.position;
        // Distancias punta-palma en unidades de mano: cerrado ≈ .45–.6, abierto ≈ 1.0–1.25.
        f.indexCurl = Curl(index.position, p, f.scale, .55f, 1.05f);
        f.middleCurl = Curl(middle.position, p, f.scale, .52f, 1.12f);
        f.ringCurl = Curl(ring.position, p, f.scale, .52f, 1.05f);
        f.littleCurl = Curl(little.position, p, f.scale, .5f, .92f);
        float grip3 = (f.middleCurl + f.ringCurl + f.littleCurl) / 3f;
        float all4 = (grip3 * 3f + f.indexCurl) / 4f;
        // Puño: medio+anular+meñique cerrados (el índice queda libre para el gatillo del fusil).
        bool fist = f.fist ? grip3 > .5f : grip3 > .72f;
        bool open = f.open ? all4 < .38f : all4 < .25f;
        if (fist && open) open = false;
        f.fistSince = fist ? f.fistSince + dt : 0; f.openSince = open ? f.openSince + dt : 0;
        f.fist = fist; f.open = open;
        f.pinchDistance = Vector3.Distance(thumb.position, index.position);
        f.pinch = f.pinch ? f.pinchDistance < .038f : f.pinchDistance < .022f;
        Vector3 toHead = eye.transform.position - p;
        f.palmToHead = toHead.sqrMagnitude > 1e-4f && Vector3.Dot(f.PalmNormal, toHead.normalized) > (f.palmToHead ? .45f : .62f);
        // Historial corto de la palma para estimar la velocidad de lanzamiento.
        f.positions.Enqueue(p); f.times.Enqueue(Time.time);
        while (f.times.Count > 0 && Time.time - f.times.Peek() > .2f) { f.times.Dequeue(); f.positions.Dequeue(); }
    }

    // Velocidad de lanzamiento: regresión lineal sobre los últimos ~110 ms descartando los 2 últimos
    // fotogramas (al abrir la mano el seguimiento frena y el último tramo subestima la velocidad).
    // Las manos seguidas por cámara pierden velocidad pico; se compensa con una ganancia moderada.
    static Vector3 ReleaseVelocity(HandFrame f, float gain = 1.35f, float max = 11f)
    {
        var pts = f.positions.ToArray(); var ts = f.times.ToArray();
        int end = pts.Length - 2; if (end < 3) end = pts.Length;
        if (end < 2) return Vector3.zero;
        float tEnd = ts[end - 1]; int start = end - 1;
        while (start > 0 && tEnd - ts[start - 1] <= .11f) start--;
        int n = end - start; if (n < 2) return Vector3.zero;
        float tMean = 0; Vector3 pMean = Vector3.zero;
        for (int i = start; i < end; i++) { tMean += ts[i]; pMean += pts[i]; }
        tMean /= n; pMean /= n;
        float den = 0; Vector3 num = Vector3.zero;
        for (int i = start; i < end; i++) { float dtv = ts[i] - tMean; den += dtv * dtv; num += dtv * (pts[i] - pMean); }
        if (den < 1e-6f) return Vector3.zero;
        return Vector3.ClampMagnitude(num / den * gain, max);
    }

    // ---------- Fusil con manos ----------
    // Basado en el patrón de Meta "First Steps" (armas a dos manos con hand tracking):
    //  · Apuntado por POSICIONES (vector mano dominante → mano de apoyo), no por rotaciones, que tiemblan más.
    //  · Posiciones filtradas con One Euro antes de calcular la dirección; sin giro lateral (arriba = vertical del mundo).
    //  · Agarre: puño de medio+anular+meñique (el índice queda libre); se suelta tras 75 ms abierto, nunca con
    //    el gatillo apretado ni al perder el seguimiento (se mantiene hasta 1 s).
    //  · Gatillo: flexión del índice respecto a la línea base tomada al empuñar, con histéresis y antirrebote;
    //    el disparo usa la dirección de ~70 ms antes para que apretar no desvíe el tiro.
    sealed class OneEuroVector
    {
        public float minCutoff = 1f, beta = .7f, dCutoff = 1f; Vector3 x, dx; bool init;
        static float Alpha(float cutoff, float dt) { float tau = 1f / (2f * Mathf.PI * cutoff); return 1f / (1f + tau / dt); }
        public Vector3 Filter(Vector3 value, float dt, float cutoffScale = 1f)
        {
            if (!init || dt <= 0) { x = value; dx = Vector3.zero; init = true; return value; }
            if ((value - x).sqrMagnitude < .002f * .002f) return x; // quietud: congela micro-temblor (< 2 mm)
            Vector3 rawDx = (value - x) / dt; dx = Vector3.Lerp(dx, rawDx, Alpha(dCutoff, dt));
            float cutoff = (minCutoff + beta * dx.magnitude) * cutoffScale; x = Vector3.Lerp(x, value, Alpha(cutoff, dt)); return x;
        }
        public void Reset() => init = false;
    }
    readonly OneEuroVector domGripFilter = new() { minCutoff = 1f, beta = .8f }, supGripFilter = new() { minCutoff = 1f, beta = .8f }, oneHandDirFilter = new() { minCutoff = .9f, beta = .6f };
    readonly Queue<(float time, Vector3 dir)> rifleDirHistory = new();
    static readonly Vector3 RifleGripLocal = new(0, -.082f, -.011f);
    Vector3 riflePos, lastTwoHandDir; Quaternion rifleRot = Quaternion.identity;
    bool twoHanded; float twoHandBlend, rifleOpenTime, rifleLostTime, rifleHeldSince, supportLostTime, triggerBaseline, triggerPressTime, lastShotTime, prevIndexCurl;
    bool triggerDown; float rifleGrabTime;

    void UpdateRifleHands(float dt, bool active)
    {
        var d = domHand; var s = supHand;
        float grip3 = (d.middleCurl + d.ringCurl + d.littleCurl) / 3f;
        bool nearHolster = d.tracked && weapon && !sim && Vector3.Distance(d.GripPoint, HolsterGripWorld()) < .22f;
        if (grenadeHand == domHand || (weaponMode != WeaponMode.Rifle && rifleHeld)) SetRifleHeld(false);
        else if (!rifleHeld)
        {
            rifleGrabTime = d.tracked && grip3 >= .75f && !d.pinch && !uiHover && nearHolster && !knifeInHand ? rifleGrabTime + dt : 0;
            if (rifleGrabTime >= .12f) { rifleGrabTime = 0; if (weaponMode != WeaponMode.Rifle) ToggleWeapon(); SetRifleHeld(true); }
        }
        else
        {
            // Pérdida de seguimiento: mantener el arma hasta 1 s en la última pose.
            if (!d.tracked) { rifleLostTime += dt; if (rifleLostTime > 1f) SetRifleHeld(false); }
            else
            {
                rifleLostTime = 0;
                rifleOpenTime = grip3 < .45f && !triggerDown ? rifleOpenTime + dt : 0;
                if (rifleOpenTime > .075f) SetRifleHeld(false);
            }
        }
        gripActive = rifleHeld;
        if (!rifleHeld)
        {
            UpdateHolster(dt);
            twoHanded = false; supportActive = false; return;
        }
        if (!d.tracked) return; // se queda en la última pose

        rifleHeldSince += dt;
        // ADS: más suavizado cuando la óptica está junto al ojo.
        float cutoffScale = adsActive ? .6f : 1f;
        // Si el índice se mueve deprisa (apretando el gatillo), filtro más pesado para que no arrastre el cañón.
        float indexSpeed = Mathf.Abs(d.indexCurl - prevIndexCurl) / Mathf.Max(dt, 1e-3f); prevIndexCurl = d.indexCurl;
        if (indexSpeed > 3f) cutoffScale *= .5f;
        Vector3 gripPoint = domGripFilter.Filter(d.palm.position + d.palm.rotation * new Vector3(0, -.02f, .03f), dt, cutoffScale);

        // Mano de apoyo: delante del agarre, a 0,18–0,60 m; se suelta por encima de 0,75 m (histéresis).
        Vector3 headFwd = eye.transform.forward;
        if (s.tracked && grenadeHand != supHand)
        {
            supportLostTime = 0;
            Vector3 supPoint = supGripFilter.Filter(s.palm.position, dt, cutoffScale);
            Vector3 between = supPoint - gripPoint; float dist = between.magnitude;
            bool inFront = dist > 1e-3f && Vector3.Dot(between / dist, headFwd) > .3f;
            bool want = twoHanded ? dist < .75f && inFront : dist > .18f && dist < .60f && inFront;
            if (want != twoHanded) { twoHanded = want; Log("support", want ? "engaged" : "released"); if (want) status = "Dos manos · apuntado estabilizado."; }
            if (twoHanded) lastTwoHandDir = between / dist;
        }
        else
        {
            // Apoyo perdido: conserva la última dirección 150 ms y luego pasa a una mano.
            supportLostTime += dt; if (supportLostTime > .15f && twoHanded) { twoHanded = false; Log("support", "lost"); }
            if (!s.tracked) supGripFilter.Reset();
        }
        supportActive = twoHanded;
        twoHandBlend = Mathf.MoveTowards(twoHandBlend, twoHanded ? 1 : 0, dt / .2f);

        // Una mano: dirección muñeca → nudillo del medio (no depende del índice/gatillo), filtrada.
        Vector3 oneHandDir = oneHandDirFilter.Filter((d.middleProximal - d.wrist.position).normalized, dt, cutoffScale).normalized;
        Vector3 dir = twoHandBlend > 0 && lastTwoHandDir != Vector3.zero ? Vector3.Slerp(oneHandDir, lastTwoHandDir, twoHandBlend).normalized : oneHandDir;
        Vector3 up = Vector3.ProjectOnPlane(Vector3.up, dir); if (up.sqrMagnitude < .01f) up = rifleRot * Vector3.up;
        rifleRot = Quaternion.LookRotation(dir, up.normalized);
        riflePos = gripPoint - rifleRot * RifleGripLocal;
        gripPosition = riflePos; gripUp = up.normalized;
        handAim = new Ray(riflePos + rifleRot * (muzzle ? muzzle.localPosition * .62f : new Vector3(0, .01f, .45f)), dir);
        rifleDirHistory.Enqueue((Time.time, dir)); while (rifleDirHistory.Count > 0 && Time.time - rifleDirHistory.Peek().time > .25f) rifleDirHistory.Dequeue();

        // Gatillo: índice respecto a la línea base al empuñar. Pulsado: +.35 y > .6 durante 40 ms. Suelto: < base+.2.
        float c = d.indexCurl;
        if (rifleHeldSince < .25f) { triggerBaseline = Mathf.Min(triggerBaseline, c); triggerDown = false; return; }
        bool pressedNow = c - triggerBaseline > .35f && c > .6f;
        bool releasedNow = c - triggerBaseline < .2f;
        if (!triggerDown && pressedNow) { triggerPressTime += dt; if (triggerPressTime >= .04f) { triggerDown = true; TryFireRifle(active); } }
        else if (!pressedNow) triggerPressTime = 0;
        if (triggerDown && releasedNow) triggerDown = false;
        if (!triggerDown && c < triggerBaseline) triggerBaseline = Mathf.Lerp(triggerBaseline, c, .2f); // re-calibra si el usuario estira más
    }

    void SetRifleHeld(bool held)
    {
        if (held == rifleHeld) return;
        rifleHeld = held; domGripFilter.Reset(); supGripFilter.Reset(); oneHandDirFilter.Reset(); rifleDirHistory.Clear();
        twoHanded = false; twoHandBlend = 0; rifleOpenTime = rifleLostTime = rifleHeldSince = triggerPressTime = 0; triggerDown = false;
        triggerBaseline = domHand.tracked ? domHand.indexCurl : 0f; prevIndexCurl = triggerBaseline;
        Log("rifle_grip", held ? "held" : "released");
        if (held) status = "Fusil empuñado · lleva la otra mano delante para apuntar a dos manos; flexiona el índice para disparar.";
    }

    void TryFireRifle(bool active)
    {
        if (!active || Time.time - lastShotTime < .12f) return;
        lastShotTime = Time.time;
        Vector3 shotDir = handAim.direction; foreach (var h in rifleDirHistory) if (Time.time - h.time >= .07f) shotDir = h.dir; // pose previa al gesto
        handAim = new Ray(handAim.origin, shotDir);
        FirePulse();
    }

    // =====================================================================================
    // Colocación de dianas por tipo de superficie (MRUK) + dianas libres en el aire
    // =====================================================================================
    // Cada punto guarda la posición del pivote de la diana ya "de pie" sobre su superficie:
    //  · Pared: placa a 1,15–1,5 m sobre el suelo, separada 7 cm y orientada a la sala.
    //  · Suelo: de pie sobre el suelo, en una rejilla de 0,7 m, con hueco libre alrededor.
    //  · Mueble: de pie sobre la cara superior real del volumen (no dentro).
    //  · Libre: flotando en el aire, en espacio vacío y a la vista (no depende de la malla).
    // La visibilidad se comprueba desde la cabeza en el momento de aparecer, no sólo al cargar.
    sealed class TargetPoint { public Family family; public Vector3 root, normal; }
    readonly List<TargetPoint> targetPoints = new();
    float floorY;
    const float TargetStandHeight = .54f; // pivote → base de la silueta

    void BuildTargetPoints(MRUKRoom room)
    {
        targetPoints.Clear(); furnitureBoxes.Clear();
        bool floorFound = false; floorY = eye.transform.position.y - 1.6f; ceilingY = 0;
        foreach (var a in room.Anchors)
            if (a && a.HasAnyLabel(MRUKAnchor.SceneLabels.CEILING)) ceilingY = Mathf.Max(ceilingY, a.transform.position.y);
        foreach (var a in room.Anchors)
            if (a && a.HasAnyLabel(MRUKAnchor.SceneLabels.FLOOR)) { float y = a.transform.position.y; floorY = floorFound ? Mathf.Min(floorY, y) : y; floorFound = true; }
        foreach (var a in room.Anchors)
        {
            if (!a) continue;
            bool wall = a.HasAnyLabel(MRUKAnchor.SceneLabels.WALL_FACE), floor = a.HasAnyLabel(MRUKAnchor.SceneLabels.FLOOR);
            if (a.VolumeBounds is Bounds b && b.size.sqrMagnitude > .001f && !wall && !floor)
            {
                Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 w = a.transform.TransformPoint(corner); min = Vector3.Min(min, w); max = Vector3.Max(max, w);
                }
                furnitureBoxes.Add(new Bounds((min + max) * .5f, max - min));
                float height = max.y - floorY;
                if (height < .3f || height > 1.4f || Mathf.Min(max.x - min.x, max.z - min.z) < .28f) continue;
                Vector3 top = new((min.x + max.x) * .5f, max.y, (min.z + max.z) * .5f);
                AddTargetPoint(Family.Furniture, top + Vector3.up * TargetStandHeight, Vector3.up);
            }
            else if (a.PlaneRect is Rect r)
            {
                Vector3 center = a.transform.TransformPoint(new Vector3(r.center.x, r.center.y, 0));
                float vertical = Mathf.Abs(Vector3.Dot(a.transform.forward, Vector3.up));
                if (wall || (!floor && vertical < .3f))
                {
                    Vector3 normal = a.transform.forward; if (Vector3.Dot(eye.transform.position - center, normal) < 0) normal = -normal;
                    float top = center.y + r.height * .5f, bottom = center.y - r.height * .5f;
                    for (float x = r.xMin + .35f; x <= r.xMax - .35f; x += .7f)
                        foreach (float h in new[] { 1.15f, 1.5f })
                        {
                            Vector3 p = a.transform.TransformPoint(new Vector3(x, r.center.y, 0)); p.y = floorY + h;
                            if (p.y > top - .3f || p.y < bottom + .3f) continue;
                            AddTargetPoint(Family.Wall, p + normal * .07f + Vector3.up * .08f, normal);
                        }
                }
                else if (floor)
                {
                    for (float x = r.xMin + .4f; x <= r.xMax - .4f; x += .7f)
                        for (float y = r.yMin + .4f; y <= r.yMax - .4f; y += .7f)
                        {
                            Vector3 w = a.transform.TransformPoint(new Vector3(x, y, 0));
                            AddTargetPoint(Family.Floor, new Vector3(w.x, floorY + TargetStandHeight, w.z), Vector3.up);
                        }
                }
            }
        }
        if (ceilingY <= floorY + 1.5f) ceilingY = 0;
        Log("target_points", $"boxes={furnitureBoxes.Count} ceiling={ceilingY:F2} wall={targetPoints.Count(p => p.family == Family.Wall)} floor={targetPoints.Count(p => p.family == Family.Floor)} furniture={targetPoints.Count(p => p.family == Family.Furniture)} floorY={floorY:F2}");
    }

    void AddTargetPoint(Family family, Vector3 root, Vector3 normal)
    {
        // Hueco libre: el volumen de la diana no puede cruzar la malla de la sala.
        int mask = 1 << OccluderLayer;
        bool blocked = family == Family.Wall
            ? Physics.CheckSphere(root + normal * .28f, .2f, mask, QueryTriggerInteraction.Ignore)
            // La esfera inferior queda ~6 cm por encima de la superficie de apoyo (pivote − 0,54 m),
            // para no "chocar" con la propia tapa del mueble o con el suelo sobre el que se apoya.
            : Physics.CheckCapsule(root + Vector3.down * .28f, root + Vector3.up * .32f, .2f, mask, QueryTriggerInteraction.Ignore);
        if (!blocked) targetPoints.Add(new TargetPoint { family = family, root = root, normal = normal });
    }

    // Visible desde la cabeza: al menos 4 de 5 muestras del cuerpo de la diana sin malla delante.
    bool TargetVisible(Vector3 root, Family family, Vector3 normal)
    {
        Vector3 e = eye.transform.position, face = root + Vector3.down * .08f, toEye = e - face;
        float dist = toEye.magnitude; if (dist < 1f || dist > 9f) return false;
        if (family == Family.Wall && Vector3.Dot(normal, toEye / dist) < .25f) return false; // pared vista de canto
        Vector3 right = Vector3.Cross(Vector3.up, toEye / dist).normalized;
        Vector3[] samples = { Vector3.zero, right * .15f, -right * .15f, Vector3.up * .3f, Vector3.down * .25f };
        int clear = 0; bool centerClear = false;
        for (int i = 0; i < samples.Length; i++)
        {
            Vector3 q = face + samples[i], ray = q - e; float len = ray.magnitude;
            if (!Physics.Raycast(e, ray / len, len - .04f, 1 << OccluderLayer, QueryTriggerInteraction.Ignore)) { clear++; if (i == 0) centerClear = true; }
        }
        return centerClear && clear >= 4;
    }

    bool TryFreePoint(System.Random rng, IList<Vector3> used, out Vector3 point)
    {
        Vector3 e = eye.transform.position, fwd = Vector3.ProjectOnPlane(eye.transform.forward, Vector3.up);
        if (fwd.sqrMagnitude < .01f) fwd = Vector3.forward; fwd.Normalize();
        for (int i = 0; i < 40; i++)
        {
            float yaw = ((float)rng.NextDouble() - .5f) * 150f, dist = 1.6f + (float)rng.NextDouble() * 2.8f;
            Vector3 p = e + Quaternion.Euler(0, yaw, 0) * fwd * dist; p.y = e.y - .1f + ((float)rng.NextDouble() - .5f) * .6f;
            if (p.y < floorY + .9f) continue;
            if (Physics.CheckSphere(p, .5f, 1 << OccluderLayer, QueryTriggerInteraction.Ignore)) continue; // dentro o pegada a la malla
            if (used.Any(u => Vector3.Distance(u, p) < .9f)) continue;
            if (!TargetVisible(p, Family.Free, Vector3.zero)) continue;
            point = p; return true;
        }
        point = default; return false;
    }

    TargetPoint PickVisiblePoint(System.Random rng, Family family, IList<Vector3> used)
    {
        var options = targetPoints.Where(p => p.family == family && !used.Any(u => Vector3.Distance(u, p.root) < .9f) && TargetVisible(p.root, p.family, p.normal)).ToList();
        return options.Count == 0 ? null : options[rng.Next(options.Count)];
    }

    bool BuildSequenceRoom(bool precision, bool timeAttack)
    {
        ClearTargets(); var rng = new System.Random(seed); var used = new List<Vector3>();
        int count = quickMode ? 6 : timeAttack ? 6 : precision ? 6 : 8;
        Family[] pattern = { Family.Wall, Family.Free, Family.Furniture, Family.Floor, Family.Free, Family.Wall, Family.Floor, Family.Free };
        var plan = pattern.Take(count).OrderBy(_ => rng.Next()).ToArray();
        TargetStyle[] drillStyles = { TargetStyle.PaperSilhouette, TargetStyle.MovingPlate, TargetStyle.SteelPopper, TargetStyle.ArmoredCore, TargetStyle.PopUp };
        int created = 0; var families = new List<string>();
        for (int i = 0; i < count; i++)
        {
            Family f = plan[i]; Vector3 root, normal = Vector3.up;
            TargetPoint tp = f == Family.Free ? null : PickVisiblePoint(rng, f, used);
            if (tp == null)
            {
                // Sin superficie visible de ese tipo: otra familia de la sala o, si no, libre.
                foreach (var alt in new[] { Family.Wall, Family.Furniture, Family.Floor }.OrderBy(_ => rng.Next())) { tp = PickVisiblePoint(rng, alt, used); if (tp != null) break; }
                if (f == Family.Free || tp == null) tp = null;
            }
            if (tp != null) { f = tp.family; root = tp.root; normal = tp.normal; }
            else if (TryFreePoint(rng, used, out root)) f = Family.Free;
            else continue;
            used.Add(root); families.Add(f.ToString());
            var style = drillStyles[i % drillStyles.Length];
            if (f == Family.Free && style == TargetStyle.PaperSilhouette) style = TargetStyle.MovingPlate; // una silueta flotando no tiene sentido
            var target = CreateTarget(f, root, precision && i == 3, style);
            target.normal = normal;
            target.home = root; target.revealFrom = RevealStart(root, f, normal);
            target.root.transform.rotation = TargetFacing(root, f, normal);
            if (quickMode) { target.visibleAt = Time.time + .4f + (created / 2) * 1.25f; target.hideAt = 1.9f; }
            else { target.visibleAt = Time.time + created * ((timeAttack ? 1.4f : precision ? 2.4f : 3.2f) + .3f); target.hideAt = timeAttack ? 3.4f : precision ? 2.6f : 4.6f; }
            target.active = false; if (target.collider) target.collider.enabled = false; target.root.transform.position = target.revealFrom; target.root.SetActive(false);
            created++;
        }
        if (created == 0) { status = "No hay sitio visible para dianas: mira hacia una zona abierta de la sala y vuelve a intentarlo."; ChangeMode(Mode.Menu); return false; }
        if (precision && TryFreePoint(rng, used, out var dp))
        {
            var decoy = CreateTarget(Family.Free, dp, true); decoy.normal = Vector3.up; decoy.home = dp; decoy.revealFrom = dp; decoy.root.transform.rotation = TargetFacing(dp, Family.Free, Vector3.up);
            decoy.visibleAt = Time.time; decoy.hideAt = 2.6f; decoy.active = false; if (decoy.collider) decoy.collider.enabled = false; decoy.root.SetActive(false);
        }
        Log("sequence", $"seed={seed} families={string.Join(",", families)} count={targets.Count}");
        return true;
    }

    Quaternion TargetFacing(Vector3 root, Family f, Vector3 normal)
    {
        if (f == Family.Wall) return Quaternion.LookRotation(normal, Vector3.up);
        Vector3 toEye = Vector3.ProjectOnPlane(eye.transform.position - root, Vector3.up);
        return Quaternion.LookRotation(toEye.sqrMagnitude > 1e-4f ? toEye.normalized : Vector3.forward, Vector3.up);
    }

    // Aparición coherente con la superficie: sale de la pared, sube del suelo o del mueble, o se materializa en el aire.
    static Vector3 RevealStart(Vector3 root, Family f, Vector3 normal) => f switch
    {
        Family.Wall => root - normal * .14f,
        Family.Floor => root + Vector3.down * .62f,
        Family.Furniture => root + Vector3.down * .5f,
        _ => root,
    };

    // Si al aparecer la diana ya no se ve (el jugador se movió), se reubica en un punto visible.
    void RevalidateTarget(TargetData t)
    {
        if (sim || TargetVisible(t.home, t.family, t.normal)) return;
        var rng = new System.Random(seed + spawnIndex * 31 + targets.IndexOf(t));
        var used = targets.Where(o => o != t && o.root).Select(o => o.home).ToList();
        TargetPoint tp = t.family == Family.Free ? null : PickVisiblePoint(rng, t.family, used);
        Vector3 root, normal = Vector3.up; Family f = t.family;
        if (tp != null) { root = tp.root; normal = tp.normal; }
        else if (TryFreePoint(rng, used, out root)) f = Family.Free;
        else return;
        Log("target_relocated", $"from={t.family} to={f}");
        t.family = f; t.normal = normal; t.home = root; t.revealFrom = RevealStart(root, f, normal);
        t.root.transform.rotation = TargetFacing(root, f, normal);
    }

    // =====================================================================================
    // Armero en la pared: coger fusil, cuchillo o granada cerrando el puño sobre el soporte
    // =====================================================================================
    Transform weaponRack; readonly List<(string kind, Transform anchor, Renderer pad)> rackSlots = new(); float rackCooldown;
    Material rackPadIdle, rackPadHover;

    void PlaceWeaponRack(MRUKRoom room)
    {
        if (weaponRack) Destroy(weaponRack.gameObject); rackSlots.Clear();
        Vector3 e = eye.transform.position; Vector3 bestPos = default, bestNormal = default; float bestScore = float.MaxValue;
        foreach (var a in room.Anchors)
        {
            if (!a || !a.HasAnyLabel(MRUKAnchor.SceneLabels.WALL_FACE) || !(a.PlaneRect is Rect r) || r.width < 1f) continue;
            Vector3 normal = a.transform.forward; Vector3 center = a.transform.TransformPoint(new Vector3(r.center.x, r.center.y, 0));
            if (Vector3.Dot(e - center, normal) < 0) normal = -normal;
            for (float x = r.xMin + .5f; x <= r.xMax - .5f; x += .25f)
            {
                Vector3 p = a.transform.TransformPoint(new Vector3(x, r.center.y, 0)); p.y = floorY + 1.1f; p += normal * .04f;
                float d = Vector3.Distance(new Vector3(e.x, p.y, e.z), p); if (d < .5f || d > 3.5f) continue;
                if (Physics.CheckSphere(p + normal * .3f, .25f, 1 << OccluderLayer, QueryTriggerInteraction.Ignore)) continue; // mueble delante
                Vector3 ray = p + normal * .05f - e; if (Physics.Raycast(e, ray.normalized, ray.magnitude - .05f, 1 << OccluderLayer, QueryTriggerInteraction.Ignore)) continue;
                float score = Mathf.Abs(d - 1f) + Vector3.Angle(Vector3.ProjectOnPlane(eye.transform.forward, Vector3.up), -normal) / 180f;
                if (score < bestScore) { bestScore = score; bestPos = p; bestNormal = normal; }
            }
        }
        if (bestScore == float.MaxValue) { Log("weapon_rack", "no_wall"); return; }
        BuildWeaponRack(bestPos, bestNormal);
        Log("weapon_rack", $"position={bestPos} normal={bestNormal}");
    }

    void BuildWeaponRack(Vector3 position, Vector3 normal)
    {
        weaponRack = new GameObject("Armero de pared · fusil, cuchillo y granada").transform;
        weaponRack.SetPositionAndRotation(position, Quaternion.LookRotation(-normal, Vector3.up));
        roomObjects.Add(weaponRack.gameObject);
        if (!rackPadIdle) { rackPadIdle = UnlitMat(new Color(.08f, .3f, .38f)); rackPadHover = UnlitMat(new Color(.3f, .95f, 1f)); }
        var board = GameObject.CreatePrimitive(PrimitiveType.Cube); board.name = "Tablero"; Destroy(board.GetComponent<Collider>());
        board.transform.SetParent(weaponRack, false); board.transform.localPosition = new Vector3(0, 0, .012f); board.transform.localScale = new Vector3(.8f, .52f, .02f);
        board.GetComponent<Renderer>().sharedMaterial = Mat(new Color(.09f, .1f, .1f));
        var frame = GameObject.CreatePrimitive(PrimitiveType.Cube); frame.name = "Marco"; Destroy(frame.GetComponent<Collider>());
        frame.transform.SetParent(weaponRack, false); frame.transform.localPosition = new Vector3(0, .27f, .0f); frame.transform.localScale = new Vector3(.82f, .02f, .03f);
        frame.GetComponent<Renderer>().sharedMaterial = UnlitMat(new Color(.22f, .88f, 1f));
        var title = new GameObject("Rótulo"); title.transform.SetParent(weaponRack, false); title.transform.localPosition = new Vector3(0, .31f, -.01f);
        NewText(title, "ARMERO · cierra el puño sobre un arma", new Color(.6f, .92f, 1f), .7f, .035f);

        // Fusil (fila superior, en horizontal).
        var rifleShow = Instantiate(weaponArtRoot.gameObject, weaponRack); rifleShow.name = "Fusil expuesto";
        StripToVisual(rifleShow); rifleShow.SetActive(true);
        rifleShow.transform.localPosition = new Vector3(0, .1f, -.06f); rifleShow.transform.localRotation = Quaternion.Euler(0, 90, 0); rifleShow.transform.localScale = Vector3.one * .62f;
        AddRackSlot("rifle", new Vector3(-.04f, .045f, -.08f), "FUSIL");
        // Cuchillo (abajo izquierda).
        EnsureKnife();
        var knifeShow = Instantiate(knife.gameObject, weaponRack); knifeShow.name = "Cuchillo expuesto"; StripToVisual(knifeShow); knifeShow.SetActive(true);
        knifeShow.transform.localPosition = new Vector3(-.2f, -.13f, -.04f); knifeShow.transform.localRotation = Quaternion.Euler(0, 90, 0); knifeShow.transform.localScale = Vector3.one;
        AddRackSlot("knife", new Vector3(-.27f, -.13f, -.06f), "CUCHILLO"); // el mango queda hacia la izquierda
        // Granada (abajo derecha).
        var g = new GameObject("Granada expuesta"); g.transform.SetParent(weaponRack, false); g.transform.localPosition = new Vector3(.22f, -.13f, -.06f);
        var shell = GameObject.CreatePrimitive(PrimitiveType.Capsule); Destroy(shell.GetComponent<Collider>()); shell.transform.SetParent(g.transform, false); shell.transform.localScale = new Vector3(.075f, .085f, .075f); shell.GetComponent<Renderer>().sharedMaterial = Mat(new Color(.12f, .19f, .15f));
        var cap = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(cap.GetComponent<Collider>()); cap.transform.SetParent(g.transform, false); cap.transform.localPosition = new Vector3(0, .081f, 0); cap.transform.localScale = new Vector3(.042f, .012f, .042f); cap.GetComponent<Renderer>().sharedMaterial = Mat(new Color(.28f, .31f, .25f), true);
        AddRackSlot("grenade", new Vector3(.22f, -.13f, -.06f), "GRANADA");
    }

    void AddRackSlot(string kind, Vector3 local, string label)
    {
        var pad = GameObject.CreatePrimitive(PrimitiveType.Quad); pad.name = "Soporte " + kind; Destroy(pad.GetComponent<Collider>());
        pad.transform.SetParent(weaponRack, false); pad.transform.localPosition = new Vector3(local.x, local.y, -.001f); pad.transform.localScale = kind == "rifle" ? new Vector3(.66f, .14f, 1) : new Vector3(.2f, .16f, 1);
        var r = pad.GetComponent<Renderer>(); r.sharedMaterial = rackPadIdle;
        var t = new GameObject("Etiqueta " + kind); t.transform.SetParent(weaponRack, false); t.transform.localPosition = new Vector3(local.x, local.y - (kind == "rifle" ? .085f : .1f), -.004f);
        NewText(t, label, new Color(.75f, .93f, 1f), .18f, .022f);
        var anchor = new GameObject("Punto de agarre " + kind).transform; anchor.SetParent(weaponRack, false); anchor.localPosition = local;
        rackSlots.Add((kind, anchor, r));
    }

    static void StripToVisual(GameObject go)
    {
        foreach (var c in go.GetComponentsInChildren<Component>(true))
            if (c is Camera || c is Rigidbody || c is Collider || c is MonoBehaviour || c is AudioSource || c is Light || c is LineRenderer || c is TrailRenderer) Destroy(c);
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) { t.gameObject.layer = 0; if (t.name.StartsWith("Cristal ocular") || t.name.StartsWith("Destello")) t.gameObject.SetActive(false); }
    }


    // Recolocar el armero: botón ARMERO del HUD → mira a una pared 0,8 s y el armero se mueve allí.
    bool rackPlacing; float rackPlacingSince, rackGazeStable; Vector3 rackGazePoint, rackGazeNormal; GameObject rackPreview;

    void BeginRackPlacement()
    {
        if (!rackPadIdle) { rackPadIdle = UnlitMat(new Color(.08f, .3f, .38f)); rackPadHover = UnlitMat(new Color(.3f, .95f, 1f)); }
        rackPlacing = true; rackPlacingSince = Time.time; rackGazeStable = 0;
        status = "ARMERO · mira a la pared donde lo quieres y mantén la mirada un momento.";
        Log("rack_place", "begin");
    }

    void UpdateRackPlacement(float dt)
    {
        if (!rackPlacing) { if (rackPreview && rackPreview.activeSelf) rackPreview.SetActive(false); return; }
        if (Time.time - rackPlacingSince > 12f) { rackPlacing = false; status = "Recolocación del armero cancelada."; Log("rack_place", "timeout"); return; }
        if (Time.time - rackPlacingSince < .5f) return; // deja tiempo para levantar la vista del HUD
        Vector3 e = eye.transform.position;
        bool ok = false; Vector3 p = default, n = default;
        if (Physics.Raycast(e, eye.transform.forward, out var hit, 6f, 1 << OccluderLayer, QueryTriggerInteraction.Ignore) && Mathf.Abs(hit.normal.y) < .35f)
        {
            n = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized;
            p = hit.point; p.y = floorY + 1.25f;
            // Vuelve a tocar la pared a la altura del armero (por si la mirada iba alta o baja).
            if (Physics.Raycast(p + n * .6f, -n, out var wallHit, 1.2f, 1 << OccluderLayer, QueryTriggerInteraction.Ignore) && Mathf.Abs(wallHit.normal.y) < .35f)
            { p = wallHit.point + n * .04f; ok = !Physics.CheckSphere(p + n * .3f, .22f, 1 << OccluderLayer, QueryTriggerInteraction.Ignore); }
        }
        if (!rackPreview)
        {
            rackPreview = GameObject.CreatePrimitive(PrimitiveType.Cube); rackPreview.name = "Vista previa del armero"; Destroy(rackPreview.GetComponent<Collider>());
            rackPreview.transform.localScale = new Vector3(.8f, .52f, .02f);
        }
        rackPreview.SetActive(ok);
        if (!ok) { rackGazeStable = 0; return; }
        rackPreview.transform.SetPositionAndRotation(p + n * .01f, Quaternion.LookRotation(-n, Vector3.up));
        var mat = rackGazeStable > 0 ? rackPadHover : rackPadIdle; if (mat && rackPreview.GetComponent<Renderer>().sharedMaterial != mat) rackPreview.GetComponent<Renderer>().sharedMaterial = mat;
        if (rackGazeStable > 0 && Vector3.Distance(p, rackGazePoint) > .25f) rackGazeStable = 0;
        if (rackGazeStable == 0) { rackGazePoint = p; rackGazeNormal = n; }
        rackGazeStable += dt;
        if (rackGazeStable >= .8f)
        {
            if (weaponRack) { roomObjects.Remove(weaponRack.gameObject); Destroy(weaponRack.gameObject); }
            rackSlots.Clear(); BuildWeaponRack(rackGazePoint, rackGazeNormal);
            rackPlacing = false; rackPreview.SetActive(false); Play(cueTone, options.effectsVolume * .6f);
            status = "Armero recolocado."; Log("rack_place", $"position={rackGazePoint} normal={rackGazeNormal}");
        }
    }

    void UpdateWeaponRack(float dt)
    {
        if (!weaponRack || rackSlots.Count == 0) return;
        if (rackCooldown > 0) rackCooldown -= dt;
        foreach (var slot in rackSlots)
        {
            bool near = (domHand.tracked && Vector3.Distance(domHand.GripPoint, slot.anchor.position) < .22f) || (supHand.tracked && Vector3.Distance(supHand.GripPoint, slot.anchor.position) < .22f);
            var mat = near ? rackPadHover : rackPadIdle; if (slot.pad.sharedMaterial != mat) slot.pad.sharedMaterial = mat;
        }
        if (rackCooldown > 0) return;
        foreach (var h in new[] { domHand, supHand })
        {
            bool fistWas = h == domHand ? domFistWas : supFistWas;
            if (!h.tracked || !h.fist || fistWas || (h == grenadeHand && grabbedGrenade)) continue;
            foreach (var slot in rackSlots)
            {
                if (Vector3.Distance(h.GripPoint, slot.anchor.position) > .22f) continue;
                TakeFromRack(slot.kind, h); rackCooldown = .6f; return;
            }
        }
    }

    void TakeFromRack(string kind, HandFrame h)
    {
        Play(cueTone, options.effectsVolume * .6f); Log("rack_take", $"kind={kind} hand={(h == domHand ? "dominant" : "support")}");
        if (kind == "rifle")
        {
            if (weaponMode != WeaponMode.Rifle) ToggleWeapon();
            if (h == domHand) SetRifleHeld(true);
            status = "Fusil del armero · empuñado. Lleva la otra mano delante para apuntar a dos manos.";
        }
        else if (kind == "knife")
        {
            EnsureKnife();
            knife.stuck = false; knife.thrown = false; knife.body.isKinematic = true; knife.bladeCollider.enabled = false; knife.gameObject.SetActive(true);
            if (weaponMode != WeaponMode.Knife) ToggleWeapon();
            status = "Cuchillo del armero · mantén el puño y ábrelo con impulso para lanzarlo.";
        }
        else if (kind == "grenade")
        {
            if (grabbedGrenade) return;
            int before = grenades.Count; SpawnGrenade(false);
            if (grenades.Count > before) { var g = grenades[grenades.Count - 1]; GrabGrenade(g); grenadeHand = h; h.positions.Clear(); h.times.Clear(); status = "Granada del armero · pellizca la anilla con la otra mano y tira; abre la mano para lanzar."; }
        }
    }

    // =====================================================================================
    // Quemaduras: la explosión carboniza las superficies reales cercanas (marcas virtuales)
    // =====================================================================================
    Texture2D scorchTexture, emberTexture; Material scorchMaterial; readonly List<GameObject> scorchMarks = new();
    readonly List<(GameObject go, Material mat, float born)> embers = new();
    const float BlastRadius = 1.5f;

    Texture2D CreateScorchGraphic(bool ember)
    {
        const int size = 128; var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true) { name = ember ? "Brasas" : "Quemadura", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[size * size]; float seedX = UnityEngine.Random.value * 50f, seedY = UnityEngine.Random.value * 50f;
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
        {
            float u = (x + .5f) / size * 2 - 1, v = (y + .5f) / size * 2 - 1, r = Mathf.Sqrt(u * u + v * v);
            float ang = Mathf.Atan2(v, u);
            float n = Mathf.PerlinNoise(seedX + u * 3.2f, seedY + v * 3.2f), n2 = Mathf.PerlinNoise(seedX + 20 + Mathf.Cos(ang) * 2.2f, seedY + 20 + Mathf.Sin(ang) * 2.2f);
            float edge = .62f + .3f * n2; // borde irregular
            float a = Mathf.Clamp01((edge - r) / .25f) * (.65f + .35f * n);
            Color c;
            if (ember) { float ring = Mathf.Clamp01(1 - Mathf.Abs(r - edge * .55f) / .18f) * n; c = new Color(1f, .42f + .3f * n, .08f, ring * a); }
            else { float soot = Mathf.Clamp01(1 - r / edge); c = Color.Lerp(new Color(.2f, .12f, .06f), new Color(.025f, .02f, .018f), soot * .8f + n * .3f); c.a = a * .92f; }
            px[y * size + x] = c;
        }
        tex.SetPixels32(px); tex.Apply(false, true); return tex;
    }

    void ScorchSurfaces(Vector3 center)
    {
        if (!scorchTexture) { scorchTexture = CreateScorchGraphic(false); emberTexture = CreateScorchGraphic(true); scorchMaterial = CreateGraphicMaterial("Quemadura de explosión", scorchTexture); }
        var placed = new List<Vector3>(); const int rays = 56;
        for (int i = 0; i < rays && placed.Count < 14; i++)
        {
            // Direcciones repartidas por la esfera (espiral de Fibonacci).
            float k = (i + .5f) / rays, phi = Mathf.Acos(1 - 2 * k), theta = Mathf.PI * (1 + Mathf.Sqrt(5)) * i;
            Vector3 dir = new(Mathf.Sin(phi) * Mathf.Cos(theta), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(theta));
            if (!Physics.Raycast(center, dir, out var hit, BlastRadius, 1 << OccluderLayer, QueryTriggerInteraction.Ignore)) continue;
            float intensity = 1 - hit.distance / BlastRadius; float size = .22f + .55f * intensity;
            if (placed.Any(p => Vector3.Distance(p, hit.point) < size * .45f)) continue;
            placed.Add(hit.point);
            Vector3 up = Mathf.Abs(Vector3.Dot(hit.normal, Vector3.up)) > .94f ? Vector3.forward : Vector3.up;
            Quaternion rot = Quaternion.LookRotation(-hit.normal, up) * Quaternion.Euler(0, 0, UnityEngine.Random.Range(0f, 360f));
            var mark = GameObject.CreatePrimitive(PrimitiveType.Quad); mark.name = "Quemadura · explosión"; Destroy(mark.GetComponent<Collider>());
            mark.transform.SetPositionAndRotation(hit.point + hit.normal * (.004f + .0015f * (scorchMarks.Count % 4)), rot); mark.transform.localScale = Vector3.one * size;
            var mr = mark.GetComponent<Renderer>(); mr.sharedMaterial = scorchMaterial; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mark.transform.SetParent(hit.collider.transform, true); scorchMarks.Add(mark); RecordDamage("scorch", mark.transform, hit.collider, size);
            if (intensity > .35f && !options.reduceEffects)
            {
                var em = GameObject.CreatePrimitive(PrimitiveType.Quad); em.name = "Brasas · se apagan"; Destroy(em.GetComponent<Collider>());
                em.transform.SetPositionAndRotation(mark.transform.position + hit.normal * .002f, rot); em.transform.localScale = Vector3.one * size * .9f;
                var mat = CreateGraphicMaterial("Brasas", emberTexture); em.GetComponent<Renderer>().sharedMaterial = mat; em.transform.SetParent(hit.collider.transform, true);
                embers.Add((em, mat, Time.time));
            }
        }
        while (scorchMarks.Count > 48) { var o = scorchMarks[0]; scorchMarks.RemoveAt(0); if (o) Destroy(o); }
        Log("blast_scorch", $"marks={placed.Count} center={center}");
    }

    void UpdateEmbers()
    {
        for (int i = embers.Count - 1; i >= 0; i--)
        {
            var (go, mat, born) = embers[i]; float t = (Time.time - born) / 3.2f;
            if (!go || t >= 1) { if (go) Destroy(go); if (mat) Destroy(mat); embers.RemoveAt(i); continue; }
            float flicker = .75f + .25f * Mathf.PerlinNoise(Time.time * 6f, i * 1.7f);
            var c = Color.white; c.a = (1 - t) * (1 - t) * flicker; mat.color = c; if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
        }
    }

    // La onda de la granada también abate dianas expuestas dentro del radio.
    void BlastTargets(Vector3 center)
    {
        foreach (var d in targets.ToArray())
        {
            if (d == null || !d.root || !d.active || !d.windowOpen || d.resolved) continue;
            Vector3 face = d.isRange && d.collider ? d.collider.bounds.center : d.root.transform.position + Vector3.down * .08f, ray = face - center; float dist = ray.magnitude;
            if (dist > BlastRadius * .8f) continue;
            if (Physics.Raycast(center, ray / dist, dist - .05f, 1 << OccluderLayer, QueryTriggerInteraction.Ignore)) continue; // cubierta
            if (d.isRange) { attempts++; RangeHit(d, face, ray / dist); continue; }
            attempts++; ReactToTarget(d); d.scored = true; d.resolved = true; spawnIndex++;
            if (d.decoy) { decoys++; misses++; streak = 0; } else { hits++; streak++; bestStreak = Mathf.Max(bestStreak, streak); Play(hitTone, options.effectsVolume); }
            Log("blast_hit", $"style={d.style} decoy={d.decoy} distance={dist:F2}");
        }
        if ((mode == Mode.Round || mode == Mode.Precision || mode == Mode.TimeAttack) && targets.Count > 0 && targets.Where(x => !x.decoy).All(x => x.resolved)) AdvanceSequenceOrFinish();
    }

    // =====================================================================================
    // Aumento de la mira con el índice de la mano de apoyo (sin HUD)
    // =====================================================================================
    // Con el fusil empuñado: estira el índice de la mano de apoyo (con medio/anular/meñique cerrados,
    // como accionando una palanca) y vuelve a recogerlo en menos de 0,9 s → 1× → 2× → 3× → 1×.
    bool zoomFlickArmed, zoomFlickReady; float zoomFlickTime;
    void UpdateZoomFlick()
    {
        var s = supHand;
        if (!rifleHeld || !s.tracked || grenadeHand == supHand) { zoomFlickArmed = false; zoomFlickReady = false; return; }
        float others = (s.middleCurl + s.ringCurl + s.littleCurl) / 3f;
        bool extended = s.indexCurl < .3f && others > .45f, curled = s.indexCurl > .55f;
        if (curled)
        {
            if (zoomFlickArmed && Time.time - zoomFlickTime < .9f)
            { SetLens(lens % 3 + 1, "index-flick"); Play(cueTone, options.effectsVolume * .45f); status = $"AUMENTO {lens}× · estira y recoge el índice de apoyo para cambiarlo."; }
            zoomFlickArmed = false; zoomFlickReady = true;
        }
        else if (extended && zoomFlickReady && !zoomFlickArmed) { zoomFlickArmed = true; zoomFlickTime = Time.time; }
        if (zoomFlickArmed && Time.time - zoomFlickTime > .9f) { zoomFlickArmed = false; zoomFlickReady = false; } // estirado demasiado tiempo: no es el gesto
    }

    // =====================================================================================
    // HUD de palma: aparece mientras miras la palma abierta de la mano de apoyo y se pulsa tocando
    // los botones con el índice de la otra mano (funciona aunque lleves el fusil).
    // =====================================================================================
    float palmHudShowTime, palmHudHideTime, pokeCooldown; bool palmHud; Vector3 palmHudPos; Quaternion palmHudRot = Quaternion.identity;

    void UpdatePalmHud(float dt)
    {
        var s = supHand;
        float others = s.tracked ? (s.middleCurl + s.ringCurl + s.littleCurl) / 3f : 1f;
        bool want = s.tracked && s.palmToHead && others < .4f && s.indexCurl < .5f && grenadeHand != supHand && !twoHanded;
        palmHudShowTime = want ? palmHudShowTime + dt : 0; palmHudHideTime = want ? 0 : palmHudHideTime + dt;
        if (!palmHud && palmHudShowTime > .18f) { palmHud = true; hudPlaced = false; Log("hud_palm", "show"); }
        if (palmHud && palmHudHideTime > .25f) { palmHud = false; Log("hud_palm", "hide"); }
        hudVisible = palmHud;
        if (!palmHud || !s.tracked) return;
        // 11 cm por encima de la palma (hacia la cara), mirando a la cabeza.
        Vector3 head = eye.transform.position;
        Vector3 target = s.palm.position + s.PalmNormal * .11f + Vector3.up * .03f;
        Quaternion rot = Quaternion.LookRotation(target - head, Vector3.up);
        float k = hudPlaced ? 1 - Mathf.Exp(-dt * 18f) : 1f; hudPlaced = true;
        palmHudPos = Vector3.Lerp(palmHudPos, target, k); palmHudRot = Quaternion.Slerp(palmHudRot, rot, k);

        // Pulsación táctil: punta del índice dominante contra un botón (flanco, con enfriamiento).
        if (pokeCooldown > 0) pokeCooldown -= dt;
        var d = domHand;
        if (d.tracked && pokeCooldown <= 0 && d.indexCurl < .45f)
            foreach (var kv in hudActions)
            {
                if (!kv.Key || !kv.Key.gameObject.activeInHierarchy) continue;
                if (Vector3.Distance(kv.Key.ClosestPoint(d.indexTip), d.indexTip) > .012f) continue;
                pokeCooldown = .45f; Play(cueTone, options.effectsVolume * .5f); Log("hud_poke", kv.Value);
                StartCoroutine(FlashButton(kv.Key.GetComponent<Renderer>()));
                InvokeMenuAction(kv.Value); break;
            }
    }

    System.Collections.IEnumerator FlashButton(Renderer r)
    {
        if (!r) yield break; var old = r.sharedMaterial; r.sharedMaterial = rackPadHover ? rackPadHover : old;
        yield return new WaitForSeconds(.15f); if (r) r.sharedMaterial = old;
    }

    // =====================================================================================
    // Funda del fusil: al soltarlo se queda a tu lado (cadera dominante) esperando.
    // Sólo se empuña cerrando el puño junto a la empuñadura enfundada o en el armero.
    // =====================================================================================
    Vector3 holsterYaw = Vector3.forward; bool holsterInit;

    Vector3 HolsterGripWorld() => weapon ? weapon.position + weapon.rotation * RifleGripLocal : Vector3.zero;

    void UpdateHolster(float dt)
    {
        if (!weapon || sim || rifleHeld) return;
        if (!weapon.gameObject.activeSelf) weapon.gameObject.SetActive(true); // visible enfundado aunque lleves el cuchillo
        Vector3 fwd = FlatForward();
        if (!holsterInit) { holsterYaw = fwd; holsterInit = true; }
        // El "torso" sigue a la cabeza con retraso: la funda no baila con cada mirada.
        if (Vector3.Angle(holsterYaw, fwd) > 35f) holsterYaw = Vector3.Slerp(holsterYaw, fwd, 1 - Mathf.Exp(-dt * 3f)).normalized;
        Vector3 right = Vector3.Cross(Vector3.up, holsterYaw) * (options.leftHanded ? -1 : 1);
        float drop = options.seated ? .4f : .55f;
        Vector3 grip = eye.transform.position + right * .26f + Vector3.down * drop + holsterYaw * .1f;
        Quaternion rot = Quaternion.LookRotation(Quaternion.AngleAxis(55f, right) * holsterYaw, Vector3.up); // cañón hacia abajo y delante
        Vector3 pos = grip - rot * RifleGripLocal;
        float k = 1 - Mathf.Exp(-dt * 10f);
        weapon.SetPositionAndRotation(Vector3.Lerp(weapon.position, pos, k), Quaternion.Slerp(weapon.rotation, rot, k));
    }

    // =====================================================================================
    // Armero más accesible: pared más cercana, a 1,1 m; recolocación instantánea hacia donde miras.
    // =====================================================================================
    bool TryRackSpotFacing(out Vector3 pos, out Vector3 normal)
    {
        pos = normal = default; float best = float.MaxValue;
        Vector3 origin = eye.transform.position; origin.y = floorY + 1.1f;
        Vector3 fwd = FlatForward();
        for (int a = -30; a <= 30; a += 10)
        {
            Vector3 dir = Quaternion.Euler(0, a, 0) * fwd;
            if (!Physics.Raycast(origin, dir, out var hit, 6f, 1 << OccluderLayer, QueryTriggerInteraction.Ignore) || Mathf.Abs(hit.normal.y) > .35f) continue;
            Vector3 n = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized; Vector3 p = hit.point + n * .04f;
            if (Physics.CheckSphere(p + n * .3f, .22f, 1 << OccluderLayer, QueryTriggerInteraction.Ignore)) continue;
            float score = hit.distance + Mathf.Abs(a) * .01f;
            if (score < best) { best = score; pos = p; normal = n; }
        }
        return best < float.MaxValue;
    }

    void RelocateRackNow()
    {
        if (!rackPadIdle) { rackPadIdle = UnlitMat(new Color(.08f, .3f, .38f)); rackPadHover = UnlitMat(new Color(.3f, .95f, 1f)); }
        if (!TryRackSpotFacing(out var p, out var n)) { status = "No veo una pared libre delante · gírate hacia otra pared y pulsa ARMERO de nuevo."; Log("rack_place", "no_wall"); return; }
        if (weaponRack) { roomObjects.Remove(weaponRack.gameObject); Destroy(weaponRack.gameObject); }
        rackSlots.Clear(); BuildWeaponRack(p, n); Play(cueTone, options.effectsVolume * .6f);
        status = "Armero recolocado en la pared que tienes delante."; Log("rack_place", $"position={p} normal={n}");
    }

    // =====================================================================================
    // Modo RÁPIDO: 30 s, dianas por parejas con exposición corta, oleadas continuas.
    // =====================================================================================
    bool quickMode;

    void StartQuick()
    {
        if (!scanValid) { status = "Valida una sala antes de empezar."; return; }
        attempts = hits = misses = blocked = decoys = omitted = streak = bestStreak = spawnIndex = 0; score = combo = 0; seed += 7919; precisionMode = false; lastTimeAttack = true; quickMode = true; optionsPage = false; frozenRevision = roomRevision; roundTime = 30;
        if (!BuildSequence(false, true)) return;
        weaponMode = WeaponMode.Rifle; if (knife && !knife.stuck) knife.gameObject.SetActive(false);
        ChangeMode(Mode.TimeAttack); status = "RÁPIDO · 30 s · dianas por parejas, dispara deprisa."; Log("quick_start", $"seed={seed} duration=30 revision={roomRevision}");
    }

    // =====================================================================================
    // Modelos de diana: soporte según la superficie y dron para las libres.
    // =====================================================================================
    void DecorateTarget(TargetData d)
    {
        var root = d.root.transform; Material metal = Mat(new Color(.2f, .22f, .23f)), dark = Mat(new Color(.07f, .08f, .085f));
        GameObject Part(PrimitiveType t, Vector3 lp, Vector3 ls, Vector3 le, Material m, string name)
        {
            var g = GameObject.CreatePrimitive(t); g.name = name; Destroy(g.GetComponent<Collider>()); g.transform.SetParent(root, false);
            g.transform.localPosition = lp; g.transform.localRotation = Quaternion.Euler(le); g.transform.localScale = ls;
            var r = g.GetComponent<Renderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; return g;
        }
        switch (d.family)
        {
            case Family.Floor:
                Part(PrimitiveType.Cylinder, new Vector3(0, -.53f, 0), new Vector3(.34f, .012f, .34f), Vector3.zero, dark, "Base lastrada");
                Part(PrimitiveType.Cylinder, new Vector3(0, -.42f, -.02f), new Vector3(.03f, .11f, .03f), Vector3.zero, metal, "Mástil");
                break;
            case Family.Furniture:
                for (int i = 0; i < 3; i++) { float a = i * 120f; Part(PrimitiveType.Cube, Quaternion.Euler(0, a, 0) * new Vector3(0, -.5f, .06f), new Vector3(.012f, .08f, .012f), new Vector3(25, a, 0), metal, "Pata de trípode"); }
                Part(PrimitiveType.Cylinder, new Vector3(0, -.4f, 0), new Vector3(.025f, .07f, .025f), Vector3.zero, metal, "Mástil corto");
                break;
            case Family.Wall:
                Part(PrimitiveType.Cylinder, new Vector3(0, -.08f, -.045f), new Vector3(.5f, .008f, .5f), new Vector3(90, 0, 0), dark, "Placa de anclaje");
                Part(PrimitiveType.Cube, new Vector3(.15f, -.08f, -.03f), new Vector3(.02f, .02f, .05f), Vector3.zero, metal, "Escuadra");
                Part(PrimitiveType.Cube, new Vector3(-.15f, -.08f, -.03f), new Vector3(.02f, .02f, .05f), Vector3.zero, metal, "Escuadra");
                break;
            case Family.Free:
                // Dron: cruz de brazos tras la placa, cuatro rotores girando y anillo de luz.
                Part(PrimitiveType.Cube, new Vector3(0, -.08f, -.06f), new Vector3(.62f, .018f, .03f), new Vector3(0, 0, 45), dark, "Brazo");
                Part(PrimitiveType.Cube, new Vector3(0, -.08f, -.06f), new Vector3(.62f, .018f, .03f), new Vector3(0, 0, -45), dark, "Brazo");
                var rotors = new List<Transform>();
                for (int i = 0; i < 4; i++)
                {
                    float a = 45 + i * 90; Vector3 tip = Quaternion.Euler(0, 0, a) * new Vector3(.3f, 0, 0) + new Vector3(0, -.08f, -.07f);
                    var hub = new GameObject("Rotor").transform; hub.SetParent(root, false); hub.localPosition = tip; hub.localRotation = Quaternion.Euler(90, 0, 0);
                    var blade = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(blade.GetComponent<Collider>()); blade.transform.SetParent(hub, false); blade.transform.localScale = new Vector3(.2f, .004f, .025f); blade.GetComponent<Renderer>().sharedMaterial = metal;
                    rotors.Add(hub);
                }
                d.rotors = rotors.ToArray();
                var ring = Part(PrimitiveType.Cylinder, new Vector3(0, -.08f, -.035f), new Vector3(.54f, .006f, .54f), new Vector3(90, 0, 0), Mat(new Color(.15f, .85f, 1f), true), "Anillo de luz");
                break;
        }
    }

    // =====================================================================================
    // Granada: explosión con destello, bola de fuego, humo, chispas y cascotes; boquetes y grietas
    // en las superficies reales cercanas; arco de trayectoria mientras la sujetas armada.
    // =====================================================================================
    public sealed class FadeFx : MonoBehaviour
    {
        public Material mat; public float born, life = 1f, startScale = .1f, endScale = 1f; public Color color = Color.white; public Vector3 drift;
        void Update()
        {
            float t = (Time.time - born) / life; if (t >= 1f) { if (mat) Destroy(mat); Destroy(gameObject); return; }
            float e = 1 - (1 - t) * (1 - t);
            transform.localScale = Vector3.one * Mathf.Lerp(startScale, endScale, e); transform.position += drift * Time.deltaTime;
            var c = color; c.a = color.a * (1 - t); if (mat) mat.color = c;
        }
    }
    Texture2D craterTexture; Material craterMaterial; LineRenderer grenadeArc;

    Material FxMaterial(Color c) { var m = new Material(Shader.Find("Sprites/Default")) { color = c }; return m; }

    void SpawnFx(Vector3 pos, Color color, float life, float s0, float s1, Vector3 drift)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Sphere); g.name = "Efecto de explosión"; Destroy(g.GetComponent<Collider>());
        g.transform.position = pos; g.transform.localScale = Vector3.one * s0;
        var r = g.GetComponent<Renderer>(); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var m = FxMaterial(color); r.sharedMaterial = m;
        var fx = g.AddComponent<FadeFx>(); fx.mat = m; fx.born = Time.time; fx.life = life; fx.startScale = s0; fx.endScale = s1; fx.color = color; fx.drift = drift;
    }

    void ExplosionFx(Vector3 center)
    {
        bool reduced = options.reduceEffects;
        SpawnFx(center, new Color(1f, .95f, .75f, .95f), .16f, .1f, 1.3f, Vector3.zero);            // destello
        SpawnFx(center, new Color(1f, .55f, .12f, .85f), .45f, .2f, .95f, Vector3.up * .3f);          // bola de fuego
        SpawnFx(center, new Color(1f, .3f, .05f, .7f), .6f, .15f, .7f, Vector3.up * .5f);
        int smoke = reduced ? 3 : 8;
        for (int i = 0; i < smoke; i++)
            SpawnFx(center + UnityEngine.Random.insideUnitSphere * .25f, new Color(.18f, .17f, .16f, .55f), UnityEngine.Random.Range(1.8f, 3f), .2f, UnityEngine.Random.Range(.6f, 1.1f), Vector3.up * UnityEngine.Random.Range(.15f, .35f) + UnityEngine.Random.insideUnitSphere * .1f);
        int sparks = reduced ? 8 : 26;
        var sparkMat = Mat(new Color(1f, .7f, .25f), true);
        for (int i = 0; i < sparks; i++)
        {
            var sp = GameObject.CreatePrimitive(PrimitiveType.Sphere); sp.name = "Chispa"; sp.transform.position = center; sp.transform.localScale = Vector3.one * .012f;
            sp.GetComponent<Renderer>().sharedMaterial = sparkMat; sp.GetComponent<Collider>().material = grenadePhysicsMaterial;
            var rb = sp.AddComponent<Rigidbody>(); rb.mass = .005f; rb.linearDamping = .4f; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearVelocity = UnityEngine.Random.onUnitSphere * UnityEngine.Random.Range(2.5f, 6f) + Vector3.up * 1.2f;
            var tr = sp.AddComponent<TrailRenderer>(); tr.time = .18f; tr.startWidth = .008f; tr.endWidth = 0; tr.sharedMaterial = sparkMat; tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Destroy(sp, UnityEngine.Random.Range(.8f, 1.6f));
        }
    }

    // Cascotes que salen de la superficie y rebotan en la sala real (malla de MRUK).
    void SpawnRubble(Vector3 point, Vector3 normal, int count, float maxSize)
    {
        var mat = Mat(new Color(.42f, .4f, .37f));
        for (int i = 0; i < count; i++)
        {
            var c = GameObject.CreatePrimitive(PrimitiveType.Cube); c.name = "Cascote"; c.layer = 0;
            c.transform.position = point + normal * .04f + UnityEngine.Random.insideUnitSphere * .05f; c.transform.rotation = UnityEngine.Random.rotation;
            c.transform.localScale = new Vector3(UnityEngine.Random.Range(.4f, 1f), UnityEngine.Random.Range(.3f, .8f), UnityEngine.Random.Range(.4f, 1f)) * maxSize;
            c.GetComponent<Renderer>().sharedMaterial = mat;
            var rb = c.AddComponent<Rigidbody>(); rb.mass = .05f; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearVelocity = (normal * UnityEngine.Random.Range(1f, 2.6f) + UnityEngine.Random.insideUnitSphere * .9f); rb.angularVelocity = UnityEngine.Random.insideUnitSphere * 8f;
            looseDebris.Add(c);
        }
        while (looseDebris.Count > 70) { var o = looseDebris[0]; looseDebris.RemoveAt(0); if (o) Destroy(o); }
    }

    Texture2D CreateCraterGraphic()
    {
        const int size = 192; var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true) { name = "Boquete con grietas", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[size * size]; float sx = UnityEngine.Random.value * 40f;
        // Grietas radiales: 9 rayos quebrados que salen del borde.
        var cracks = new List<(float ang, float len, float wob)>();
        for (int i = 0; i < 9; i++) cracks.Add((i / 9f * Mathf.PI * 2 + UnityEngine.Random.Range(-.25f, .25f), UnityEngine.Random.Range(.65f, .98f), UnityEngine.Random.Range(.5f, 2f)));
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
        {
            float u = (x + .5f) / size * 2 - 1, v = (y + .5f) / size * 2 - 1, r = Mathf.Sqrt(u * u + v * v), ang = Mathf.Atan2(v, u);
            float rim = .34f + .07f * Mathf.PerlinNoise(sx + Mathf.Cos(ang) * 2.5f, sx + Mathf.Sin(ang) * 2.5f);
            Color c = new(0, 0, 0, 0);
            if (r < rim)
            {
                // Hueco: casi negro en el centro, pardo hacia el borde (sensación de profundidad).
                float depth = r / rim; c = Color.Lerp(new Color(.01f, .01f, .01f), new Color(.16f, .13f, .1f), depth * depth); c.a = 1f;
            }
            else if (r < rim + .06f) { float t = (r - rim) / .06f; c = Color.Lerp(new Color(.55f, .52f, .48f), new Color(.3f, .28f, .26f), t); c.a = 1 - t * .3f; } // borde roto claro
            foreach (var (cAng, len, wob) in cracks)
            {
                if (r < rim || r > len) continue;
                float bend = cAng + Mathf.Sin(r * 9f * wob) * .05f;
                float dAng = Mathf.Abs(Mathf.DeltaAngle(ang * Mathf.Rad2Deg, bend * Mathf.Rad2Deg)) * Mathf.Deg2Rad * r;
                float w = Mathf.Lerp(.012f, .002f, (r - rim) / (len - rim));
                if (dAng < w) { float a = (1 - dAng / w) * (1 - (r - rim) / (len - rim)); c = Color.Lerp(c, new Color(.04f, .035f, .03f, 1), a); c.a = Mathf.Max(c.a, a); }
            }
            px[y * size + x] = c;
        }
        tex.SetPixels32(px); tex.Apply(false, true); return tex;
    }

    // Boquetes en las superficies muy cercanas a la explosión.
    void CraterSurfaces(Vector3 center)
    {
        if (!craterTexture) { craterTexture = CreateCraterGraphic(); craterMaterial = CreateGraphicMaterial("Boquete de explosión", craterTexture); }
        int made = 0; var placed = new List<Vector3>();
        for (int i = 0; i < 26 && made < 3; i++)
        {
            float k = (i + .5f) / 26, phi = Mathf.Acos(1 - 2 * k), theta = Mathf.PI * (1 + Mathf.Sqrt(5)) * i;
            Vector3 dir = new(Mathf.Sin(phi) * Mathf.Cos(theta), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(theta));
            if (!Physics.Raycast(center, dir, out var hit, .8f, 1 << OccluderLayer, QueryTriggerInteraction.Ignore)) continue;
            if (placed.Any(p => Vector3.Distance(p, hit.point) < .45f)) continue;
            placed.Add(hit.point); made++;
            float intensity = 1 - hit.distance / .8f, size = .35f + .45f * intensity;
            Vector3 up = Mathf.Abs(Vector3.Dot(hit.normal, Vector3.up)) > .94f ? Vector3.forward : Vector3.up;
            if (Mathf.Abs(hit.normal.y) < .4f && intensity > .35f)
            {
                var hole = CreatePortalHole(hit.point, hit.normal, size * .9f, hit.collider.transform);
                if (hole) { RecordDamage("hole", hole.transform, hit.collider, size * .9f); SpawnRubble(hit.point, hit.normal, options.reduceEffects ? 4 : 9, .05f + .04f * intensity); continue; }
            }
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = "Boquete · explosión"; Destroy(q.GetComponent<Collider>());
            q.transform.SetPositionAndRotation(hit.point + hit.normal * .009f, Quaternion.LookRotation(-hit.normal, up) * Quaternion.Euler(0, 0, UnityEngine.Random.Range(0f, 360f)));
            q.transform.localScale = Vector3.one * size; q.GetComponent<Renderer>().sharedMaterial = craterMaterial; q.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            q.transform.SetParent(hit.collider.transform, true); scorchMarks.Add(q); RecordDamage("crater", q.transform, hit.collider, size);
            SpawnRubble(hit.point, hit.normal, options.reduceEffects ? 3 : 7, .05f + .04f * intensity);
        }
        Log("blast_crater", $"craters={made}");
    }

    // Arco de trayectoria mientras sujetas una granada armada y la balanceas.
    void UpdateGrenadeArc()
    {
        bool show = !sim && grabbedGrenade && grabbedGrenade.pinRemoved && grenadeHand != null && grenadeHand.tracked;
        Vector3 v = show ? ReleaseVelocity(grenadeHand, 1.3f, 11f) : Vector3.zero;
        show &= v.magnitude > 1.2f;
        if (!grenadeArc)
        {
            var go = new GameObject("Arco de trayectoria de la granada"); grenadeArc = go.AddComponent<LineRenderer>();
            grenadeArc.widthMultiplier = .012f; grenadeArc.numCapVertices = 2; grenadeArc.sharedMaterial = FxMaterial(new Color(1f, .7f, .2f, .8f)); grenadeArc.useWorldSpace = true;
            grenadeArc.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        grenadeArc.enabled = show; if (!show) return;
        var pts = new List<Vector3>(); Vector3 p = grabbedGrenade.transform.position, vel = v; float step = .04f;
        pts.Add(p);
        for (int i = 0; i < 60; i++)
        {
            Vector3 next = p + vel * step + .5f * Physics.gravity * step * step; vel += Physics.gravity * step;
            if (Physics.Linecast(p, next, out var hit, 1 << OccluderLayer, QueryTriggerInteraction.Ignore)) { pts.Add(hit.point); break; }
            pts.Add(next); p = next;
        }
        grenadeArc.positionCount = pts.Count; grenadeArc.SetPositions(pts.ToArray());
    }

    // =====================================================================================
    // CAMPO DE TIRO "RANGE STEEL" (Quest)
    // =====================================================================================
    // Diseño basado en: Phanto (oculus-samples), guías MR de Meta (anclado, apoyado, con sombra),
    // First Encounters / RoboRaid (aviso espacial desde el punto de entrada) y reglas IPSC/Steel Challenge.
    //  · Un único lenguaje visual: acero blanco mate + filo cian = disparar; borde rojo + manos = NO disparar;
    //    ámbar = aviso de aparición. Todo objetivo tiene un soporte oscuro que toca la superficie real.
    //  · Tipos ligados a la sala: PLACA (popper sobre mesa/suelo, cae con física al suelo real),
    //    VOLTEO (panel IPSC que se abre con bisagra desde una trampilla en la pared),
    //    ASOMADO (se esconde detrás de un mueble real y se asoma), PÉNDULO (cuelga del techo y oscila).
    //  · Aviso 0,8 s antes: anillo ámbar en la superficie + sonido espacial desde ese punto + flecha si está fuera de vista.
    //  · Puntuación IPSC: A=5, C=3, D=1; acero=5; NO-SHOOT −10; objetivo sin batir −10; combo por zonas A seguidas.
    public enum RangeKind { Plate, Turner, Peeker, Dropper }
    readonly List<Bounds> furnitureBoxes = new(); float ceilingY;
    int score, combo; float stringStartAt, stringEndAt; bool stringBeeped; float parTime;
    Material steelMat, mountMat, rimMat, noShootMat, telegraphMat, shadowMat; Material turnerFaceMat, noShootFaceMat; Texture2D shadowTex;
    Transform offscreenArrow;
    const float TelegraphLead = .8f;

    sealed class RangeSpot { public RangeKind kind; public Vector3 root, normal, hidden, peek, activeCenter; public bool vertical; }

    void EnsureRangeMaterials()
    {
        if (steelMat) return;
        steelMat = Mat(new Color(.86f, .85f, .8f)); mountMat = Mat(new Color(.11f, .12f, .13f));
        rimMat = Mat(new Color(.15f, .85f, 1f), true); noShootMat = Mat(new Color(.95f, .16f, .12f), true);
        telegraphMat = FxMaterial(new Color(1f, .62f, .12f, .9f));
        shadowTex = new Texture2D(64, 64, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++) { float r = new Vector2(x - 31.5f, y - 31.5f).magnitude / 32f; shadowTex.SetPixel(x, y, new Color(0, 0, 0, Mathf.Clamp01(1 - r) * .55f)); }
        shadowTex.Apply();
        shadowMat = CreateGraphicMaterial("Sombra de contacto", shadowTex);
        turnerFaceMat = CreateGraphicMaterial("Panel IPSC", CreateIpscGraphic(false));
        noShootFaceMat = CreateGraphicMaterial("Panel NO-SHOOT", CreateIpscGraphic(true));
    }

    // Panel IPSC: cuerpo octogonal con zonas A (centro), C y D; la variante NO-SHOOT lleva borde rojo y manos abiertas.
    Texture2D CreateIpscGraphic(bool noShoot)
    {
        const int w = 256, h = 352; var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[w * h]; Color32 board = new(226, 222, 210, 255), line = new(70, 72, 74, 255), red = new(225, 40, 30, 255), clear = new(0, 0, 0, 0);
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            float u = x / (float)(w - 1) - .5f, v = y / (float)(h - 1) - .5f; // −.5..+.5
            bool head = Mathf.Abs(u) < .16f && v > .32f && v < .5f;
            bool body = Mathf.Abs(u) < .5f && v > -.5f && v <= .32f && Mathf.Abs(u) - (v - .12f) * .9f < .5f && Mathf.Abs(u) + (v + .5f) * -.9f < .38f;
            if (!head && !body) { px[y * w + x] = clear; continue; }
            Color32 c = board;
            float edge = head ? Mathf.Min(.16f - Mathf.Abs(u), Mathf.Min(v - .32f, .5f - v)) : Mathf.Min(.5f - Mathf.Abs(u), v + .5f);
            if (noShoot && edge < .045f) c = red;
            else if (edge < .012f) c = line;
            bool zoneA = (Mathf.Abs(u) < .14f && v > -.05f && v < .25f) || (Mathf.Abs(u) < .08f && v > .36f && v < .45f);
            bool zoneC = Mathf.Abs(u) < .3f && v > -.3f && v < .3f;
            if (!noShoot && (Mathf.Abs(Mathf.Abs(u) - .14f) < .006f && v > -.05f && v < .25f || Mathf.Abs(v - .25f) < .006f && Mathf.Abs(u) < .14f || Mathf.Abs(v + .05f) < .006f && Mathf.Abs(u) < .14f)) c = line; // marco A
            if (!noShoot && !zoneA && (Mathf.Abs(Mathf.Abs(u) - .3f) < .005f && v > -.3f && v < .3f || Mathf.Abs(Mathf.Abs(v) - .3f) < .005f && Mathf.Abs(u) < .3f)) c = line; // marco C
            if (noShoot)
            {
                // Dos manos abiertas (palma + dedos) en rojo.
                for (int s = -1; s <= 1; s += 2)
                {
                    float hx = u - s * .17f, hy = v - .02f;
                    if (hx * hx / (.07f * .07f) + hy * hy / (.085f * .085f) < 1) c = red;
                    for (int f = 0; f < 4; f++) { float fx = hx - (-.05f + f * .033f); if (Mathf.Abs(fx) < .011f && hy > .06f && hy < .17f - Mathf.Abs(f - 1.5f) * .02f) c = red; }
                    float tx = hx + s * .085f; if (Mathf.Abs(tx + s * (hy) * .5f) < .012f && hy > -.03f && hy < .07f) c = red;
                }
            }
            px[y * w + x] = c;
        }
        tex.SetPixels32(px); tex.Apply(false, true); return tex;
    }

    // Zona IPSC según el punto de impacto en el panel (coordenadas locales del panel, ancho .45, alto .62).
    static int IpscZonePoints(Vector2 local)
    {
        float u = local.x / .45f, v = local.y / .62f;
        if ((Mathf.Abs(u) < .14f && v > -.05f && v < .25f) || (Mathf.Abs(u) < .08f && v > .36f && v < .45f)) return 5;
        if (Mathf.Abs(u) < .3f && v > -.3f && v < .3f) return 3;
        return 1;
    }

    GameObject RPart(Transform parent, PrimitiveType t, Vector3 lp, Vector3 ls, Material m, string name, Vector3 euler = default, bool collider = false, int layer = 0)
    {
        var g = GameObject.CreatePrimitive(t); g.name = name; g.layer = layer; if (!collider) Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false); g.transform.localPosition = lp; g.transform.localRotation = Quaternion.Euler(euler); g.transform.localScale = ls;
        var r = g.GetComponent<Renderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; return g;
    }

    // Panel IPSC con grosor y filo (cian o rojo); devuelve el collider del panel.
    Collider BuildIpscPanel(Transform parent, bool noShoot)
    {
        var face = RPart(parent, PrimitiveType.Quad, new Vector3(0, 0, .004f), new Vector3(.45f, .62f, 1), noShoot ? noShootFaceMat : turnerFaceMat, "Cara del panel", new Vector3(0, 180, 0), false, TargetLayer);
        RPart(parent, PrimitiveType.Cube, new Vector3(0, -.03f, -.004f), new Vector3(.43f, .5f, .008f), mountMat, "Trasera del panel", default, false, TargetLayer);
        var rim = noShoot ? noShootMat : rimMat;
        RPart(parent, PrimitiveType.Cube, new Vector3(0, -.315f, .006f), new Vector3(.46f, .012f, .006f), rim, "Filo inferior");
        RPart(parent, PrimitiveType.Cube, new Vector3(-.232f, -.06f, .006f), new Vector3(.012f, .5f, .006f), rim, "Filo izquierdo");
        RPart(parent, PrimitiveType.Cube, new Vector3(.232f, -.06f, .006f), new Vector3(.012f, .5f, .006f), rim, "Filo derecho");
        var col = parent.gameObject.AddComponent<BoxCollider>(); col.size = new Vector3(.45f, .62f, .03f); col.center = Vector3.zero; parent.gameObject.layer = TargetLayer;
        return col;
    }

    void ContactShadow(Transform parent, Vector3 localPos, Vector3 localNormal, float size)
    {
        var s = RPart(parent, PrimitiveType.Quad, localPos + localNormal * .003f, new Vector3(size, size, 1), shadowMat, "Sombra de contacto");
        s.transform.localRotation = Quaternion.LookRotation(-localNormal, Mathf.Abs(localNormal.y) > .9f ? Vector3.forward : Vector3.up);
    }

    TargetData NewRangeData(RangeKind kind, Vector3 rootPos, Quaternion rot, bool noShoot)
    {
        var root = new GameObject((noShoot ? "NO-SHOOT · " : "Objetivo · ") + kind); root.transform.SetPositionAndRotation(rootPos, rot); roomObjects.Add(root);
        var d = new TargetData { root = root, family = Family.Wall, decoy = noShoot, home = rootPos, revealFrom = rootPos, style = TargetStyle.PaperSilhouette, isRange = true, kind = kind };
        var marker = root.AddComponent<TargetMarker>(); marker.data = d; targets.Add(d); return d;
    }

    TargetData CreateRangeTarget(RangeSpot spot, bool noShoot)
    {
        EnsureRangeMaterials();
        TargetData d;
        switch (spot.kind)
        {
            case RangeKind.Turner:
            {
                // Trampilla oscura enrasada en la pared + bisagra; el panel gira 90° hacia la sala.
                d = NewRangeData(RangeKind.Turner, spot.root, Quaternion.LookRotation(spot.normal, Vector3.up), noShoot);
                var t = d.root.transform;
                RPart(t, PrimitiveType.Cube, new Vector3(0, 0, .004f), new Vector3(.54f, .72f, .008f), mountMat, "Trampilla");
                d.telegraphRim = RPart(t, PrimitiveType.Cube, new Vector3(0, 0, .009f), new Vector3(.56f, .74f, .002f), telegraphMat, "Junta de aviso");
                var hinge = new GameObject("Bisagra").transform; hinge.SetParent(t, false); hinge.localPosition = new Vector3(-.25f, 0, .03f);
                RPart(hinge, PrimitiveType.Cylinder, Vector3.zero, new Vector3(.025f, .33f, .025f), mountMat, "Eje");
                var panel = new GameObject("Panel").transform; panel.SetParent(hinge, false); panel.localPosition = new Vector3(.24f, 0, .01f);
                d.collider = BuildIpscPanel(panel, noShoot); d.hinge = hinge; d.panel = panel;
                hinge.localRotation = Quaternion.Euler(0, -90, 0); // cerrado: de canto contra la pared
                break;
            }
            case RangeKind.Peeker:
            {
                // Detrás de un mueble real: carril oscuro en el suelo y panel sobre patines que se asoma.
                Vector3 fwd = Vector3.ProjectOnPlane(eye.transform.position - spot.hidden, Vector3.up).normalized;
                d = NewRangeData(RangeKind.Peeker, spot.hidden, Quaternion.LookRotation(fwd, Vector3.up), noShoot);
                var t = d.root.transform; d.hiddenPos = spot.hidden; d.peekPos = spot.peek; d.vertical = spot.vertical;
                var slider = new GameObject("Carro").transform; slider.SetParent(t, false);
                float panelY = spot.vertical ? .31f : 1.06f; // lateral: centro a 1,06 m; vertical: el carro sube desde detrás del mueble
                var panel = new GameObject("Panel").transform; panel.SetParent(slider, false); panel.localPosition = new Vector3(0, panelY, 0);
                d.collider = BuildIpscPanel(panel, noShoot); d.panel = panel; d.slider = slider;
                if (!spot.vertical)
                {
                    RPart(slider, PrimitiveType.Cube, new Vector3(0, (panelY - .31f) * .5f, 0), new Vector3(.03f, panelY - .31f, .03f), mountMat, "Mástil");
                    RPart(slider, PrimitiveType.Cube, new Vector3(0, .012f, 0), new Vector3(.26f, .024f, .18f), mountMat, "Patín");
                    ContactShadow(slider, Vector3.zero, Vector3.up, .42f);
                }
                // Carril visible en el suelo entre la posición oculta y la de asomarse (anclaje a la sala).
                Vector3 localPeek = t.InverseTransformPoint(spot.peek);
                if (!spot.vertical)
                {
                    Vector3 flat = new(localPeek.x, 0, localPeek.z);
                    if (flat.sqrMagnitude > 1e-4f)
                    {
                        var rail = RPart(t, PrimitiveType.Cube, flat * .5f + Vector3.up * .006f, new Vector3(.06f, .012f, flat.magnitude + .25f), mountMat, "Carril");
                        rail.transform.localRotation = Quaternion.LookRotation(flat.normalized, Vector3.up);
                    }
                }
                d.telegraphRing = TelegraphRing(spot.vertical ? spot.peek + Vector3.up * .05f : spot.peek + Vector3.up * .012f, Vector3.up, .28f);
                break;
            }
            case RangeKind.Dropper:
            {
                // Trampilla en el techo, cable y placa de acero que baja y oscila como un péndulo.
                Vector3 fwd = Vector3.ProjectOnPlane(eye.transform.position - spot.root, Vector3.up).normalized;
                d = NewRangeData(RangeKind.Dropper, spot.root, Quaternion.LookRotation(fwd, Vector3.up), noShoot);
                var t = d.root.transform;
                RPart(t, PrimitiveType.Cylinder, new Vector3(0, -.006f, 0), new Vector3(.22f, .006f, .22f), mountMat, "Trampilla de techo");
                var plate = new GameObject("Placa colgante").transform; plate.SetParent(t, false); plate.localPosition = Vector3.zero;
                RPart(plate, PrimitiveType.Cylinder, Vector3.zero, new Vector3(.3f, .012f, .3f), noShoot ? noShootMat : steelMat, "Placa", new Vector3(90, 0, 0), false, TargetLayer);
                RPart(plate, PrimitiveType.Cylinder, new Vector3(0, 0, .008f), new Vector3(.32f, .004f, .32f), noShoot ? noShootMat : rimMat, "Filo", new Vector3(90, 0, 0));
                var sc = plate.gameObject.AddComponent<SphereCollider>(); sc.radius = .16f; plate.gameObject.layer = TargetLayer; d.collider = sc; d.panel = plate;
                d.cable = new GameObject("Cable").AddComponent<LineRenderer>(); d.cable.transform.SetParent(t, false); d.cable.useWorldSpace = true; d.cable.positionCount = 2; d.cable.widthMultiplier = .006f; d.cable.sharedMaterial = mountMat;
                d.cableLength = spot.activeCenter.y < spot.root.y ? spot.root.y - spot.activeCenter.y : 1f;
                d.swingAxis = Vector3.Cross(Vector3.up, fwd).normalized; d.swingPhase = UnityEngine.Random.value * 6.28f;
                d.telegraphRing = TelegraphRing(spot.root - Vector3.up * .01f, Vector3.down, .2f);
                break;
            }
            default:
            {
                // Popper de acero sobre mesa o suelo: base lastrada + cuello + placa; cae con física al suelo real.
                Vector3 fwd = Vector3.ProjectOnPlane(eye.transform.position - spot.root, Vector3.up).normalized;
                d = NewRangeData(RangeKind.Plate, spot.root, Quaternion.LookRotation(fwd, Vector3.up), noShoot);
                var t = d.root.transform;
                RPart(t, PrimitiveType.Cube, new Vector3(0, .01f, -.02f), new Vector3(.22f, .02f, .14f), mountMat, "Base lastrada");
                ContactShadow(t, Vector3.zero, Vector3.up, .4f);
                var hinge = new GameObject("Bisagra del popper").transform; hinge.SetParent(t, false); hinge.localPosition = new Vector3(0, .025f, 0);
                var plate = new GameObject("Popper").transform; plate.SetParent(hinge, false);
                RPart(plate, PrimitiveType.Cube, new Vector3(0, .12f, 0), new Vector3(.05f, .2f, .012f), noShoot ? noShootMat : steelMat, "Cuello", default, false, TargetLayer);
                RPart(plate, PrimitiveType.Cylinder, new Vector3(0, .34f, 0), new Vector3(.26f, .012f, .26f), noShoot ? noShootMat : steelMat, "Cabeza", new Vector3(90, 0, 0), false, TargetLayer);
                RPart(plate, PrimitiveType.Cylinder, new Vector3(0, .34f, .007f), new Vector3(.275f, .004f, .275f), noShoot ? noShootMat : rimMat, "Filo", new Vector3(90, 0, 0));
                var col = plate.gameObject.AddComponent<BoxCollider>(); col.center = new Vector3(0, .25f, 0); col.size = new Vector3(.27f, .5f, .04f); plate.gameObject.layer = TargetLayer;
                d.collider = col; d.hinge = hinge; d.panel = plate; hinge.localRotation = Quaternion.Euler(-88, 0, 0); // tumbado hacia atrás hasta que se arma
                d.telegraphRing = TelegraphRing(spot.root + Vector3.up * .012f, Vector3.up, .2f);
                break;
            }
        }
        d.collider.enabled = false; d.active = false; d.root.SetActive(false);
        if (d.telegraphRing) d.telegraphRing.SetActive(false);
        if (d.telegraphRim) d.telegraphRim.SetActive(false);
        return d;
    }

    GameObject TelegraphRing(Vector3 pos, Vector3 normal, float radius)
    {
        var go = new GameObject("Aviso de aparición"); go.transform.position = pos; go.transform.rotation = Quaternion.LookRotation(normal, Mathf.Abs(normal.y) > .9f ? Vector3.forward : Vector3.up);
        var lr = go.AddComponent<LineRenderer>(); lr.useWorldSpace = false; lr.loop = true; lr.positionCount = 40; lr.widthMultiplier = .014f; lr.sharedMaterial = telegraphMat;
        for (int i = 0; i < 40; i++) { float a = i / 40f * Mathf.PI * 2; lr.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0)); }
        roomObjects.Add(go); return go;
    }

    // ---------- Puntos de aparición válidos para cada tipo ----------
    bool RangeVisible(Vector3 center)
    {
        Vector3 e = eye.transform.position, ray = center - e; float dist = ray.magnitude;
        if (dist < 1.5f || dist > 6.5f) return false;
        Vector3 right = Vector3.Cross(Vector3.up, ray / dist).normalized; int clear = 0;
        foreach (var o in new[] { Vector3.zero, right * .14f, -right * .14f, Vector3.up * .18f, Vector3.down * .18f })
        { Vector3 q = center + o, r = q - e; if (!Physics.Raycast(e, r.normalized, r.magnitude - .05f, 1 << OccluderLayer, QueryTriggerInteraction.Ignore)) clear++; }
        return clear >= 4;
    }

    bool LineBlocked(Vector3 a, Vector3 b) { Vector3 r = b - a; return Physics.Raycast(a, r.normalized, r.magnitude - .04f, 1 << OccluderLayer, QueryTriggerInteraction.Ignore); }

    List<RangeSpot> BuildRangeSpots()
    {
        var spots = new List<RangeSpot>(); Vector3 e = eye.transform.position;
        foreach (var tp in targetPoints)
        {
            if (tp.family == Family.Wall)
            {
                Vector3 onWall = tp.root - tp.normal * .07f; onWall.y = Mathf.Clamp(onWall.y, floorY + 1.05f, floorY + 1.55f);
                Vector3 center = onWall + tp.normal * .05f; // panel abierto, casi enrasado con la pared
                if (RangeVisible(center)) spots.Add(new RangeSpot { kind = RangeKind.Turner, root = onWall, normal = tp.normal, activeCenter = center });
            }
            else if (tp.family == Family.Furniture || tp.family == Family.Floor)
            {
                Vector3 surface = tp.root + Vector3.down * TargetStandHeight, center = surface + Vector3.up * .34f;
                if (RangeVisible(center)) spots.Add(new RangeSpot { kind = RangeKind.Plate, root = surface, normal = Vector3.up, activeCenter = center });
            }
        }
        // Asomados: detrás de cada mueble, en el lado opuesto al jugador; oculto desde la cabeza, visible al asomarse.
        foreach (var b in furnitureBoxes)
        {
            float height = b.max.y - floorY; if (height < .45f || height > 2.1f) continue;
            Vector3 c = new(b.center.x, floorY, b.center.z), away = Vector3.ProjectOnPlane(c - e, Vector3.up); if (away.sqrMagnitude < .01f) continue; away.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, away);
            float depth = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(away.x), 0, Mathf.Abs(away.z)))), width = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(side.x), 0, Mathf.Abs(side.z))));
            Vector3 behind = c + away * (depth + .28f);
            if (height >= 1.3f)
            {
                foreach (int s in new[] { 1, -1 })
                {
                    Vector3 hidden = behind + side * s * Mathf.Max(0, width - .3f), peek = behind + side * s * (width + .38f);
                    Vector3 hiddenCenter = hidden + Vector3.up * 1.06f, peekCenter = peek + Vector3.up * 1.06f;
                    if (!LineBlocked(e, hiddenCenter) || !RangeVisible(peekCenter)) continue;
                    if (Physics.CheckSphere(peek + Vector3.up * .8f, .2f, 1 << OccluderLayer, QueryTriggerInteraction.Ignore)) continue;
                    spots.Add(new RangeSpot { kind = RangeKind.Peeker, hidden = hidden, peek = peek, activeCenter = peekCenter, vertical = false }); break;
                }
            }
            else
            {
                // Mueble bajo: el panel sube por detrás y asoma por encima del borde superior.
                Vector3 hidden = new(behind.x, b.max.y - .72f, behind.z), peek = new(behind.x, b.max.y - .1f, behind.z);
                Vector3 hiddenCenter = hidden + Vector3.up * .31f, peekCenter = peek + Vector3.up * .31f;
                if (!LineBlocked(e, hiddenCenter) || !RangeVisible(peekCenter)) continue;
                spots.Add(new RangeSpot { kind = RangeKind.Peeker, hidden = hidden, peek = peek, activeCenter = peekCenter, vertical = true });
            }
        }
        // Péndulos: colgando del techo sobre zonas abiertas del suelo.
        if (ceilingY > floorY + 1.8f)
            foreach (var tp in targetPoints.Where(p => p.family == Family.Floor))
            {
                Vector3 top = new(tp.root.x, ceilingY, tp.root.z); float bottom = Mathf.Max(floorY + 1.15f, ceilingY - 1.15f);
                Vector3 center = new(top.x, bottom, top.z);
                if (Physics.CheckSphere(center, .25f, 1 << OccluderLayer, QueryTriggerInteraction.Ignore) || !RangeVisible(center)) continue;
                spots.Add(new RangeSpot { kind = RangeKind.Dropper, root = top, normal = Vector3.down, activeCenter = center });
            }
        return spots;
    }

    // ---------- Construcción de una cadena (string) ----------
    bool BuildRangeString(bool precision, bool timeAttack)
    {
        ClearTargets(); EnsureRangeMaterials(); var rng = new System.Random(seed);
        var spots = BuildRangeSpots();
        if (spots.Count == 0) { status = "No hay sitio visible para objetivos: mira hacia una zona abierta de la sala y vuelve a intentarlo."; ChangeMode(Mode.Menu); return false; }
        int count = quickMode ? 6 : timeAttack ? 6 : precision ? 6 : 8;
        // Mezcla deseada por tipo; se rellena con lo que la sala permita.
        var wanted = new List<RangeKind> { RangeKind.Turner, RangeKind.Plate, RangeKind.Peeker, RangeKind.Turner, RangeKind.Dropper, RangeKind.Plate, RangeKind.Peeker, RangeKind.Turner };
        Vector3 e = eye.transform.position, facing = FlatForward(); var chosen = new List<RangeSpot>();
        Vector3 lastDir = facing;
        for (int i = 0; i < count; i++)
        {
            RangeKind want = wanted[i % wanted.Count];
            RangeSpot best = null; float bestScore = float.MaxValue;
            foreach (var s in spots)
            {
                if (chosen.Contains(s) || chosen.Any(c => Vector3.Distance(c.activeCenter, s.activeCenter) < .8f)) continue;
                Vector3 dir = Vector3.ProjectOnPlane(s.activeCenter - e, Vector3.up).normalized;
                float off = Vector3.Angle(facing, dir); if (off > 100f) continue;           // nada a la espalda
                float trans = Vector3.Angle(lastDir, dir);                                     // transición fluida 30–70°
                float sc = (s.kind == want ? 0 : 3f) + (off > 60f ? 2f : 0) + Mathf.Abs(Mathf.Clamp(trans, 30, 70) - trans) * .02f + (float)rng.NextDouble() * 1.2f;
                if (sc < bestScore) { bestScore = sc; best = s; }
            }
            if (best == null) break;
            chosen.Add(best); lastDir = Vector3.ProjectOnPlane(best.activeCenter - e, Vector3.up).normalized;
        }
        if (chosen.Count == 0) { status = "No hay sitio visible para objetivos."; ChangeMode(Mode.Menu); return false; }
        // Un NO-SHOOT por cadena (no en el modo rápido) sobre un panel de volteo o asomado.
        int noShootIndex = quickMode ? -1 : chosen.FindIndex(s => s.kind == RangeKind.Turner || s.kind == RangeKind.Peeker);
        if (noShootIndex == 0 && chosen.Count > 2) noShootIndex = chosen.FindIndex(1, s => s.kind == RangeKind.Turner || s.kind == RangeKind.Peeker);
        float countdown = mode == Mode.TimeAttack && attempts + omitted > 0 ? 2f : 3f;
        stringStartAt = Time.time + countdown; stringBeeped = false; stringEndAt = 0;
        float t0 = stringStartAt + .9f; // el primer aviso llega después del «¡YA!»
        for (int i = 0; i < chosen.Count; i++)
        {
            var d = CreateRangeTarget(chosen[i], i == noShootIndex);
            float spacing = quickMode ? .9f : timeAttack ? 1.1f : precision ? 1.6f : 1.35f;
            float reveal = quickMode ? t0 + (i / 2) * 1.5f : t0 + i * spacing;
            d.revealAt = reveal; d.telegraphAt = reveal - TelegraphLead;
            float window = d.kind switch { RangeKind.Turner => quickMode ? 1.6f : 2.4f, RangeKind.Peeker => quickMode ? 3.2f : 5.4f, RangeKind.Dropper => 4.5f, _ => quickMode ? 2.4f : 4.5f };
            d.windowEnd = reveal + window; d.home = chosen[i].activeCenter; d.normal = chosen[i].normal;
        }
        parTime = chosen.Count * .9f + 1.5f;
        status = "Cuenta atrás · prepara el arma."; Log("range_string", $"count={chosen.Count} kinds={string.Join(",", chosen.Select(c => c.kind))} noShoot={noShootIndex} par={parTime:F1}");
        return true;
    }

    // ---------- Ciclo de vida: aviso → aparición → ventana → ocultación ----------
    void UpdateRangeTargets(float dt)
    {
        if (stringStartAt > 0 && !stringBeeped && Time.time >= stringStartAt) { stringBeeped = true; Play(cueTone, options.effectsVolume); Play(armTone, options.effectsVolume * .6f); status = "¡YA!"; }
        RangeTargetForArrow = null; float arrowUrgency = float.MaxValue;
        foreach (var d in targets)
        {
            if (!d.isRange || !d.root) continue;
            float now = Time.time;
            if (d.rangePhase == 0 && now >= d.telegraphAt)
            {
                d.rangePhase = 1; Vector3 cuePos = d.home;
                if (d.telegraphRing) d.telegraphRing.SetActive(true);
                if (d.telegraphRim) { d.root.SetActive(true); foreach (Transform c in d.root.transform) c.gameObject.SetActive(c.name == "Trampilla" || c.name == "Junta de aviso"); }
                AudioSource.PlayClipAtPoint(cueTone, cuePos, options.spatialVolume);
            }
            if (d.rangePhase == 1)
            {
                float pulse = .5f + .5f * Mathf.Sin(now * 22f);
                if (d.telegraphRing) d.telegraphRing.GetComponent<LineRenderer>().widthMultiplier = .01f + .012f * pulse;
                if (!d.clacked && now >= d.revealAt - .3f) { d.clacked = true; AudioSource.PlayClipAtPoint(blockedTone, d.home, options.spatialVolume * .7f); }
                if (now >= d.revealAt)
                {
                    d.rangePhase = 2; d.root.SetActive(true); foreach (Transform c in d.root.transform) c.gameObject.SetActive(true);
                    if (d.telegraphRing) d.telegraphRing.SetActive(false); if (d.telegraphRim) d.telegraphRim.SetActive(false);
                    Log("range_reveal", $"kind={d.kind} noShoot={d.decoy}");
                }
            }
            if (d.rangePhase == 1 || (d.rangePhase == 2 && !d.resolved))
            {
                float urgency = d.rangePhase == 1 ? d.revealAt - now : now - d.revealAt + 10f;
                if (!d.decoy && urgency < arrowUrgency) { arrowUrgency = urgency; RangeTargetForArrow = d; }
            }
            if (d.rangePhase != 2) continue;
            if (d.reacting) { AnimateRangeReaction(d, now); continue; }
            if (d.resolved) continue;
            AnimateRange(d, now);
            if (now >= d.windowEnd + .35f)
            {
                d.resolved = true; d.active = false; if (d.collider) d.collider.enabled = false; d.root.SetActive(false); d.rangePhase = 3;
                if (!d.decoy && mode != Mode.Practice) { score -= 10; omitted++; combo = 0; streak = 0; status = "Objetivo sin batir · −10"; Log("range_missed", $"kind={d.kind}"); }
            }
        }
        if (stringStartAt > 0 && stringEndAt == 0 && targets.Count > 0 && targets.Where(x => x.isRange && !x.decoy).All(x => x.resolved))
        {
            stringEndAt = Time.time; float tm = stringEndAt - stringStartAt;
            foreach (var ns in targets.Where(x => x.isRange && x.decoy && !x.resolved)) { ns.resolved = true; if (ns.root) ns.root.SetActive(false); }
            Log("range_string_end", $"time={tm:F2} par={parTime:F1} score={score}");
            status = $"Cadena: {tm:F1} s (par {parTime:F1}) · {score} puntos" + (tm <= parTime ? " · ¡BAJO PAR!" : "");
        }
        UpdateOffscreenArrow();
    }
    TargetData RangeTargetForArrow;

    // Animación de cada tipo durante su ventana.
    void AnimateRange(TargetData d, float now)
    {
        float a = now - d.revealAt, closeIn = d.windowEnd - now;
        switch (d.kind)
        {
            case RangeKind.Turner:
            {
                float open = Mathf.Clamp01(a / .22f);
                if (closeIn < .25f) open = Mathf.Min(open, Mathf.Clamp01(closeIn / .25f));
                float ease = open * open * (3 - 2 * open);
                d.hinge.localRotation = Quaternion.Euler(0, Mathf.Lerp(-90, 0, ease), 0);
                SetRangeActive(d, ease > .75f && !d.resolved);
                break;
            }
            case RangeKind.Peeker:
            {
                const float period = 2.1f; float c = Mathf.Repeat(a, period); float hold = .95f;
                float outF = c < .2f ? c / .2f : c < .2f + hold ? 1 : c < .4f + hold ? 1 - (c - .2f - hold) / .2f : 0;
                if (closeIn < 0) outF = 0;
                float ease = outF * outF * (3 - 2 * outF);
                d.slider.position = Vector3.Lerp(d.hiddenPos, d.peekPos, ease);
                SetRangeActive(d, ease > .6f && !d.resolved);
                break;
            }
            case RangeKind.Dropper:
            {
                float drop = Mathf.Clamp01(a / .4f); if (closeIn < .4f) drop = Mathf.Clamp01(closeIn / .4f);
                float ease = 1 - (1 - drop) * (1 - drop), len = d.cableLength * ease;
                float swing = 22f * Mathf.Sin(d.swingPhase + a * 2 * Mathf.PI / 1.9f) * Mathf.Clamp01(a / .6f);
                Vector3 hang = Quaternion.AngleAxis(swing, d.swingAxis) * Vector3.down * len;
                d.panel.position = d.root.transform.position + hang;
                d.panel.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(eye.transform.position - d.panel.position, Vector3.up).normalized, -hang.normalized);
                d.cable.SetPosition(0, d.root.transform.position); d.cable.SetPosition(1, d.panel.position + d.panel.up * .15f);
                SetRangeActive(d, drop > .9f && !d.resolved);
                break;
            }
            default:
            {
                float rise = Mathf.Clamp01(a / .28f); if (closeIn < .3f) rise = Mathf.Clamp01(closeIn / .3f);
                float ease = rise * rise * (3 - 2 * rise);
                d.hinge.localRotation = Quaternion.Euler(Mathf.Lerp(-88, 0, ease), 0, 0);
                SetRangeActive(d, ease > .8f && !d.resolved);
                break;
            }
        }
    }

    void SetRangeActive(TargetData d, bool on) { d.active = on; d.windowOpen = on; if (d.collider) d.collider.enabled = on; }

    // Impacto en un objetivo del campo: puntuación IPSC y reacción física.
    bool RangeHit(TargetData d, Vector3 point, Vector3 dir)
    {
        if (!d.active || d.resolved) return false;
        d.active = false; d.windowOpen = false; d.resolved = true; d.scored = true; d.reacting = true; d.reactionStarted = Time.time; spawnIndex++;
        if (d.collider) d.collider.enabled = false;
        if (d.decoy)
        {
            score -= 10; combo = 0; streak = 0; misses++; decoys++; Play(blockedTone, options.effectsVolume);
            status = "¡NO-SHOOT! · −10"; Log("range_noshoot", $"kind={d.kind}"); return true;
        }
        int pts = d.kind == RangeKind.Turner || d.kind == RangeKind.Peeker ? IpscZonePoints(d.panel.InverseTransformPoint(point)) : 5;
        combo = pts == 5 ? combo + 1 : 0; int bonus = combo >= 3 ? 2 : 0;
        score += pts + bonus; hits++; streak++; bestStreak = Mathf.Max(bestStreak, streak);
        Play(hitTone, options.effectsVolume);
        string zone = pts == 5 ? (d.kind == RangeKind.Turner || d.kind == RangeKind.Peeker ? "A" : "ACERO") : pts == 3 ? "C" : "D";
        status = $"{zone} · +{pts}" + (bonus > 0 ? $" · COMBO ×{combo} +{bonus}" : "");
        Log("range_hit", $"kind={d.kind} zone={zone} points={pts} combo={combo} score={score}");
        // Reacción física: la placa / el péndulo salen despedidos y caen sobre la sala real.
        if (d.kind == RangeKind.Plate || d.kind == RangeKind.Dropper)
        {
            Vector3 swingVel = Vector3.zero;
            if (d.kind == RangeKind.Dropper && d.cable) { d.cable.enabled = false; swingVel = d.swingAxis * 0f; }
            var body = d.panel; body.SetParent(null, true); roomObjects.Add(body.gameObject);
            foreach (var c in body.GetComponentsInChildren<Collider>()) Destroy(c);
            body.gameObject.layer = 0; foreach (Transform c in body) c.gameObject.layer = 0;
            var bc = body.gameObject.AddComponent<BoxCollider>(); bc.size = d.kind == RangeKind.Dropper ? new Vector3(.3f, .3f, .03f) : new Vector3(.27f, .5f, .04f); bc.center = d.kind == RangeKind.Dropper ? Vector3.zero : new Vector3(0, .25f, 0);
            bc.material = grenadePhysicsMaterial;
            var rb = body.gameObject.AddComponent<Rigidbody>(); rb.mass = .8f; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.AddForceAtPosition(dir.normalized * 3.2f + Vector3.up * .6f + swingVel, point, ForceMode.VelocityChange);
            Destroy(body.gameObject, 9f);
            SpawnFx(point, new Color(1f, .85f, .5f, .9f), .12f, .03f, .18f, Vector3.zero);
        }
        return true;
    }

    void AnimateRangeReaction(TargetData d, float now)
    {
        float t = now - d.reactionStarted;
        if (d.kind == RangeKind.Turner)
        {
            // Golpe: el panel bate hacia la pared con rebote y se cierra.
            float k = Mathf.Clamp01(t / .5f); float yaw = Mathf.Lerp(0, -90, k) + Mathf.Sin(t * 30f) * 12f * (1 - k);
            if (d.hinge) d.hinge.localRotation = Quaternion.Euler(0, yaw, 0);
            if (t > .6f) { d.reacting = false; d.root.SetActive(false); d.rangePhase = 3; }
        }
        else if (d.kind == RangeKind.Peeker)
        {
            float k = Mathf.Clamp01(t / .3f); if (d.panel) d.panel.localRotation = Quaternion.Euler(-80f * k, 0, 0);
            if (t > .35f && d.slider) d.slider.position = Vector3.Lerp(d.slider.position, d.hiddenPos, Mathf.Clamp01((t - .35f) / .3f));
            if (t > .9f) { d.reacting = false; d.root.SetActive(false); d.rangePhase = 3; }
        }
        else { d.reacting = false; if (d.root) { foreach (Transform c in d.root.transform) if (c.name.StartsWith("Bisagra") || c.name == "Cable") c.gameObject.SetActive(false); } d.rangePhase = 3; }
    }

    // Flecha ámbar en el borde de la vista hacia el objetivo más urgente si está a más de 50°.
    void UpdateOffscreenArrow()
    {
        if (!offscreenArrow)
        {
            var go = new GameObject("Indicador fuera de vista"); var mf = go.AddComponent<MeshFilter>(); var mr = go.AddComponent<MeshRenderer>();
            var m = new Mesh(); m.vertices = new[] { new Vector3(0, .028f, 0), new Vector3(-.02f, -.016f, 0), new Vector3(.02f, -.016f, 0) }; m.triangles = new[] { 0, 2, 1, 0, 1, 2 }; m.RecalculateNormals(); mf.sharedMesh = m;
            mr.sharedMaterial = FxMaterial(new Color(1f, .65f, .15f, .95f)); go.transform.SetParent(eye.transform, false); offscreenArrow = go.transform;
        }
        var d = RangeTargetForArrow; bool show = false;
        if (d != null && d.root && (mode == Mode.Round || mode == Mode.Precision || mode == Mode.TimeAttack))
        {
            Vector3 to = d.home - eye.transform.position; float ang = Vector3.Angle(eye.transform.forward, to);
            if (ang > 50f)
            {
                Vector3 local = eye.transform.InverseTransformDirection(to); Vector2 dir2 = new Vector2(local.x, local.y); if (dir2.sqrMagnitude < 1e-4f) dir2 = Vector2.right; dir2.Normalize();
                offscreenArrow.localPosition = new Vector3(dir2.x * .16f, dir2.y * .11f, .6f);
                offscreenArrow.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(dir2.y, dir2.x) * Mathf.Rad2Deg - 90f);
                show = true;
            }
        }
        if (offscreenArrow.gameObject.activeSelf != show) offscreenArrow.gameObject.SetActive(show);
    }

    // =====================================================================================
    // INTERFAZ ESPACIAL "ESPECTRO" — panel principal con pestañas y tarjetas + cuenta atrás
    // =====================================================================================
    // Estructura: cabecera (título + modo + sala) · pestañas JUGAR / ARMAS / SALA / AJUSTES · contenido · pie de estado.
    // JUGAR: tarjetas de modo con icono, descripción y duración; se elige una (borde ámbar) y el botón
    // EMPEZAR dice exactamente a qué modo se entra. Pausa, resultados y práctica tienen su propia página.
    // Los botones se resaltan al apuntarlos y el panel se abre con una animación corta.
    string menuTab = "play", selectedMode = "round";
    readonly Dictionary<Collider, (Renderer r, Material normal, Material hover, Transform t)> menuVisuals = new();
    Collider uiHoverCollider, lastHoverCollider; float panelOpenedAt;
    Material uiBg, uiHeader, uiCard, uiCardHover, uiAccent, uiAmber, uiGreen, uiGreenHover, uiRed, uiRedHover, uiTabOn, uiDisabled;
    readonly Dictionary<string, Material> uiIconMats = new();

    static readonly (string id, string title, string desc, string chip, string icon)[] ModeCards =
    {
        ("practice", "PRÁCTICA", "Aprende cada gesto sin prisa", "LIBRE", "target"),
        ("round", "RONDA", "8 objetivos repartidos por tu sala", "≈ 20 s", "crosshair"),
        ("precision", "PRECISIÓN", "Paneles y NO-SHOOT: busca la zona A", "6 OBJ.", "scope"),
        ("time_attack", "CONTRARRELOJ", "Oleadas sin parar hasta que acabe el tiempo", "45 s", "clock"),
        ("quick", "RÁPIDO", "Parejas fugaces: reflejos puros", "30 s", "bolt"),
    };

    void EnsureUiMaterials()
    {
        if (uiBg) return;
        uiBg = Mat(new Color(.025f, .045f, .07f)); uiHeader = Mat(new Color(.04f, .08f, .12f));
        uiCard = Mat(new Color(.07f, .12f, .17f)); uiCardHover = Mat(new Color(.12f, .26f, .34f), true);
        uiAccent = Mat(new Color(.18f, .85f, 1f), true); uiAmber = Mat(new Color(1f, .62f, .14f), true);
        uiGreen = Mat(new Color(.1f, .55f, .3f)); uiGreenHover = Mat(new Color(.2f, .85f, .45f), true);
        uiRed = Mat(new Color(.5f, .1f, .08f)); uiRedHover = Mat(new Color(.9f, .22f, .15f), true);
        uiTabOn = Mat(new Color(.1f, .22f, .3f)); uiDisabled = Mat(new Color(.12f, .13f, .14f));
    }

    // ---------- Iconos procedurales (trazos blancos sobre transparente, teñidos por material) ----------
    Material IconMat(string name, Color tint)
    {
        string key = name + tint.ToString();
        if (uiIconMats.TryGetValue(key, out var m) && m) return m;
        const int n = 64; var px = new Color32[n * n];
        void Dot(float x, float y, float th) { int x0 = Mathf.FloorToInt(x - th - 1), x1 = Mathf.CeilToInt(x + th + 1), y0 = Mathf.FloorToInt(y - th - 1), y1 = Mathf.CeilToInt(y + th + 1); for (int yy = Mathf.Max(0, y0); yy <= Mathf.Min(n - 1, y1); yy++) for (int xx = Mathf.Max(0, x0); xx <= Mathf.Min(n - 1, x1); xx++) { float d = Vector2.Distance(new Vector2(xx, yy), new Vector2(x, y)); float a = Mathf.Clamp01(th - d + .5f); if (a > 0) { var c = px[yy * n + xx]; byte al = (byte)Mathf.Max(c.a, a * 255); px[yy * n + xx] = new Color32(255, 255, 255, al); } } }
        void Line(float ax, float ay, float bx, float by, float th = 2.6f) { int steps = Mathf.CeilToInt(Vector2.Distance(new Vector2(ax, ay), new Vector2(bx, by)) * 2) + 1; for (int i = 0; i <= steps; i++) { float t = i / (float)steps; Dot(Mathf.Lerp(ax, bx, t) * n, Mathf.Lerp(ay, by, t) * n, th); } }
        void Ring(float cx, float cy, float r, float th = 2.6f, float a0 = 0, float a1 = 360) { int steps = 90; for (int i = 0; i <= steps; i++) { float a = Mathf.Lerp(a0, a1, i / (float)steps) * Mathf.Deg2Rad; Dot((cx + Mathf.Cos(a) * r) * n, (cy + Mathf.Sin(a) * r) * n, th); } }
        switch (name)
        {
            case "target": Ring(.5f, .5f, .4f); Ring(.5f, .5f, .25f); Dot(32, 32, 5); break;
            case "crosshair": Ring(.5f, .5f, .3f); Line(.5f, .05f, .5f, .3f); Line(.5f, .7f, .5f, .95f); Line(.05f, .5f, .3f, .5f); Line(.7f, .5f, .95f, .5f); Dot(32, 32, 3); break;
            case "scope": Ring(.5f, .5f, .4f, 3.2f); Line(.5f, .14f, .5f, .86f, 1.6f); Line(.14f, .5f, .86f, .5f, 1.6f); Ring(.5f, .5f, .08f, 1.8f); break;
            case "clock": Ring(.5f, .45f, .36f, 3f); Line(.5f, .45f, .5f, .7f); Line(.5f, .45f, .66f, .38f); Line(.42f, .92f, .58f, .92f, 3.4f); Line(.5f, .92f, .5f, .82f); break;
            case "bolt": Line(.6f, .95f, .32f, .5f, 3.4f); Line(.32f, .5f, .62f, .5f, 3.4f); Line(.62f, .5f, .38f, .05f, 3.4f); break;
            case "rifle": Line(.06f, .55f, .94f, .55f, 3.2f); Line(.06f, .5f, .2f, .4f, 3.2f); Line(.42f, .5f, .38f, .28f, 3.4f); Line(.55f, .55f, .58f, .7f, 2.2f); break;
            case "knife": Line(.2f, .2f, .75f, .75f, 4.2f); Line(.75f, .75f, .9f, .92f, 2f); Line(.12f, .32f, .32f, .12f, 3f); Line(.06f, .06f, .2f, .2f, 4.6f); break;
            case "grenade": Ring(.5f, .42f, .27f, 3.4f); Line(.42f, .72f, .58f, .72f, 3.4f); Line(.58f, .72f, .72f, .52f, 2.4f); Ring(.4f, .82f, .07f, 2f); break;
            case "reload": Ring(.5f, .5f, .32f, 3f, 40, 330); Line(.78f, .66f, .9f, .82f); Line(.78f, .66f, .62f, .78f); break;
            case "scan": Line(.1f, .1f, .32f, .1f); Line(.1f, .1f, .1f, .32f); Line(.9f, .1f, .68f, .1f); Line(.9f, .1f, .9f, .32f); Line(.1f, .9f, .32f, .9f); Line(.1f, .9f, .1f, .68f); Line(.9f, .9f, .68f, .9f); Line(.9f, .9f, .9f, .68f); Line(.2f, .5f, .8f, .5f, 1.6f); break;
            case "clear": Line(.25f, .25f, .75f, .75f, 3.6f); Line(.75f, .25f, .25f, .75f, 3.6f); break;
            case "rack": Line(.12f, .22f, .88f, .22f); Line(.12f, .22f, .12f, .85f); Line(.88f, .22f, .88f, .85f); Line(.12f, .85f, .88f, .85f); Line(.22f, .6f, .78f, .6f, 2f); Line(.3f, .4f, .45f, .4f, 2f); Ring(.66f, .4f, .06f, 2f); break;
            case "hand": Ring(.5f, .38f, .2f, 2.8f); for (int f = 0; f < 4; f++) Line(.36f + f * .095f, .55f, .36f + f * .095f, .82f - Mathf.Abs(f - 1.5f) * .05f, 2.4f); Line(.3f, .4f, .16f, .58f, 2.4f); break;
            case "gear": Ring(.5f, .5f, .22f, 3f); for (int s = 0; s < 8; s++) { float a = s * 45 * Mathf.Deg2Rad; Line(.5f + Mathf.Cos(a) * .28f, .5f + Mathf.Sin(a) * .28f, .5f + Mathf.Cos(a) * .4f, .5f + Mathf.Sin(a) * .4f, 3.4f); } break;
            case "home": Line(.15f, .5f, .5f, .85f); Line(.5f, .85f, .85f, .5f); Line(.25f, .55f, .25f, .15f); Line(.75f, .55f, .75f, .15f); Line(.25f, .15f, .75f, .15f); break;
            case "play": Line(.3f, .15f, .3f, .85f, 3.4f); Line(.3f, .85f, .8f, .5f, 3.4f); Line(.8f, .5f, .3f, .15f, 3.4f); break;
            case "pause": Line(.36f, .2f, .36f, .8f, 5f); Line(.64f, .2f, .64f, .8f, 5f); break;
            case "seat": Line(.3f, .2f, .3f, .55f); Line(.3f, .55f, .75f, .55f); Line(.3f, .55f, .3f, .9f); Line(.75f, .55f, .75f, .2f); break;
            case "fx": Ring(.5f, .5f, .14f, 3f); for (int s = 0; s < 8; s++) { float a = s * 45 * Mathf.Deg2Rad; Line(.5f + Mathf.Cos(a) * .24f, .5f + Mathf.Sin(a) * .24f, .5f + Mathf.Cos(a) * .4f, .5f + Mathf.Sin(a) * .4f, 2.2f); } break;
            default: Ring(.5f, .5f, .3f); break;
        }
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        tex.SetPixels32(px); tex.Apply(false, true);
        m = CreateGraphicMaterial("Icono " + name, tex); m.color = tint; uiIconMats[key] = m; return m;
    }

    // ---------- Primitivas de la interfaz (convención del panel: +Z hacia el jugador) ----------
    GameObject UiBox(Transform parent, Vector3 pos, Vector2 size, float depth, Material m, string name, bool collider = false)
    {
        var b = GameObject.CreatePrimitive(PrimitiveType.Cube); b.name = name; if (!collider) Destroy(b.GetComponent<Collider>());
        b.transform.SetParent(parent, false); b.transform.localPosition = pos; b.transform.localScale = new Vector3(size.x, size.y, depth);
        var r = b.GetComponent<Renderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; return b;
    }
    TextMesh UiText(Transform parent, Vector3 pos, string text, Color c, float width, float lineH, TextAnchor anchor = TextAnchor.MiddleCenter)
    {
        var go = new GameObject("Texto"); go.layer = MenuLayer; go.transform.SetParent(parent, false); go.transform.localPosition = pos; go.transform.localRotation = Quaternion.Euler(0, 180, 0);
        return NewText(go, text, c, width, lineH, anchor);
    }
    void UiIcon(Transform parent, Vector3 pos, float size, string icon, Color tint)
    {
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = "Icono " + icon; Destroy(q.GetComponent<Collider>());
        q.transform.SetParent(parent, false); q.transform.localPosition = pos; q.transform.localRotation = Quaternion.Euler(0, 180, 0); q.transform.localScale = new Vector3(size, size, 1);
        q.GetComponent<Renderer>().sharedMaterial = IconMat(icon, tint);
    }

    // Botón/tarjeta: caja con colisor (capa de menú), icono opcional, título, subtítulo y etiqueta lateral.
    Collider UiButton(Transform parent, Vector3 pos, Vector2 size, string action, string title, string sub = null, string icon = null, string chip = null,
                      bool selected = false, Material normal = null, Material hover = null, bool enabled = true)
    {
        normal ??= uiCard; hover ??= uiCardHover; if (!enabled) { normal = uiDisabled; hover = uiDisabled; }
        if (selected) UiBox(parent, pos + new Vector3(0, 0, .004f), size + new Vector2(.016f, .016f), .022f, uiAmber, "Selección");
        var b = UiBox(parent, pos + new Vector3(0, 0, .014f), size, .026f, normal, "Botón " + action, true); b.layer = MenuLayer;
        var col = b.GetComponent<Collider>();
        if (enabled) { menuActions[col] = action; menuVisuals[col] = (b.GetComponent<Renderer>(), normal, hover, b.transform); }
        float front = .03f, left = pos.x - size.x * .5f;
        float textLeft = left + .018f;
        Color titleColor = enabled ? Color.white : new Color(.5f, .52f, .55f);
        if (icon != null)
        {
            float isz = Mathf.Min(size.y * .62f, .07f);
            UiIcon(parent, new Vector3(left + .016f + isz * .5f, pos.y + (sub != null ? .004f : 0), front), isz, icon, enabled ? (selected ? new Color(1f, .75f, .3f) : new Color(.45f, .9f, 1f)) : new Color(.4f, .42f, .45f));
            textLeft = left + .03f + isz;
        }
        float textWidth = pos.x + size.x * .5f - textLeft - (chip != null ? .07f : .015f);
        bool centered = icon == null && sub == null && chip == null;
        if (centered) UiText(parent, new Vector3(pos.x, pos.y, front), title, titleColor, size.x - .03f, Mathf.Min(.034f, size.y * .42f));
        else
        {
            UiText(parent, new Vector3(textLeft, pos.y + (sub != null ? size.y * .17f : 0), front), title, titleColor, textWidth, Mathf.Min(.028f, size.y * .3f), TextAnchor.MiddleLeft);
            if (sub != null) UiText(parent, new Vector3(textLeft, pos.y - size.y * .2f, front), Wrap(sub, 34), new Color(.66f, .78f, .86f), textWidth, .014f, TextAnchor.MiddleLeft);
        }
        if (chip != null)
        {
            Vector3 cp = new(pos.x + size.x * .5f - .04f, pos.y + size.y * .5f - .022f, front - .002f);
            UiBox(parent, cp + new Vector3(0, 0, -.004f), new Vector2(.064f, .026f), .006f, selected ? uiAmber : uiHeader, "Etiqueta");
            UiText(parent, cp + new Vector3(0, 0, .002f), chip, selected ? new Color(.1f, .06f, 0) : new Color(.6f, .9f, 1f), .056f, .016f);
        }
        return col;
    }

    void RefreshSpatialMenu()
    {
        if (!SpatialUi || !eye) return;
        if (worldPanel) Destroy(worldPanel.gameObject); menuActions.Clear(); menuVisuals.Clear(); lastHoverCollider = null;
        bool show = mode == Mode.Menu || mode == Mode.Paused || mode == Mode.Results || mode == Mode.Practice;
        if (!show) return;
        EnsureUiMaterials();
        worldPanel = new GameObject("Panel espacial Espectro").transform;
        worldPanel.localScale = Vector3.one * .8f; PlaceMenuPanel(); menuOutOfViewTime = 0; panelOpenedAt = Time.time;
        var p = worldPanel;
        const float W = 1.04f, H = .74f;
        // Fondo con marco cian y barra de cabecera.
        UiBox(p, Vector3.zero, new Vector2(W, H), .02f, uiBg, "Fondo");
        UiBox(p, new Vector3(0, H * .5f, .002f), new Vector2(W + .01f, .008f), .024f, uiAccent, "Marco superior");
        UiBox(p, new Vector3(0, -H * .5f, .002f), new Vector2(W + .01f, .006f), .024f, uiAccent, "Marco inferior");
        UiBox(p, new Vector3(0, .31f, .006f), new Vector2(W - .02f, .095f), .016f, uiHeader, "Cabecera");
        UiIcon(p, new Vector3(-W * .5f + .055f, .31f, .016f), .06f, "crosshair", new Color(.3f, .92f, 1f));
        UiText(p, new Vector3(-W * .5f + .1f, .325f, .016f), "ESPECTRO DE SALA", new Color(.3f, .92f, 1f), .36f, .036f, TextAnchor.MiddleLeft);
        UiText(p, new Vector3(-W * .5f + .1f, .287f, .016f), scanValid ? $"Sala lista · {targetPoints.Count} puntos de objetivo" : "Sala sin cargar · ve a SALA", scanValid ? new Color(.55f, .85f, .6f) : new Color(1f, .6f, .3f), .36f, .014f, TextAnchor.MiddleLeft);
        string chipText = mode switch { Mode.Paused => "EN PAUSA", Mode.Results => "RESULTADOS", Mode.Practice => "PRÁCTICA", _ => "MENÚ" };
        UiBox(p, new Vector3(W * .5f - .1f, .31f, .014f), new Vector2(.16f, .045f), .008f, mode == Mode.Paused ? uiAmber : uiTabOn, "Modo actual");
        UiText(p, new Vector3(W * .5f - .1f, .31f, .02f), chipText, mode == Mode.Paused ? new Color(.12f, .07f, 0) : Color.white, .14f, .022f);

        if (mode == Mode.Practice) BuildPracticePage(p);
        else if (mode == Mode.Paused) BuildPausePage(p);
        else if (mode == Mode.Results) BuildResultsPage(p);
        else
        {
            string[] tabs = { "play", "weapons", "room", "settings" }; string[] names = { "JUGAR", "ARMAS", "SALA", "AJUSTES" }; string[] icons = { "play", "rifle", "scan", "gear" };
            for (int i = 0; i < 4; i++)
            {
                bool on = menuTab == tabs[i]; float x = -.39f + i * .26f;
                UiButton(p, new Vector3(x, .21f, 0), new Vector2(.24f, .065f), "tab:" + tabs[i], names[i], null, icons[i], null, false, on ? uiTabOn : uiBg, uiCardHover);
                if (on) UiBox(p, new Vector3(x, .174f, .03f), new Vector2(.2f, .007f), .004f, uiAmber, "Pestaña activa");
            }
            if (menuTab == "weapons") BuildWeaponsPage(p); else if (menuTab == "room") BuildRoomPage(p); else if (menuTab == "settings") BuildSettingsPage(p); else BuildPlayPage(p);
        }
        // Pie: estado actual en una línea.
        UiText(p, new Vector3(0, -.335f, .012f), Wrap(status, 90), new Color(.7f, .8f, .86f), W - .08f, .016f);
    }

    void BuildPlayPage(Transform p)
    {
        // 5 tarjetas (3 + 2) y el botón EMPEZAR que nombra el modo elegido.
        for (int i = 0; i < ModeCards.Length; i++)
        {
            var c = ModeCards[i]; int row = i / 3, col = i % 3;
            Vector3 pos = new(-.33f + col * .33f, .07f - row * .2f, 0);
            UiButton(p, pos, new Vector2(.31f, .18f), "pick:" + c.id, c.title, c.desc, c.icon, c.chip, selectedMode == c.id);
        }
        var sel = ModeCards.FirstOrDefault(c => c.id == selectedMode);
        bool can = scanValid || sim;
        UiButton(p, new Vector3(.33f, -.13f, 0), new Vector2(.31f, .18f), "start", can ? $"EMPEZAR »" : "CARGA LA SALA", can ? sel.title : "Pestaña SALA → Recargar mapa", "play", null, false, uiGreen, uiGreenHover, can);
    }

    void BuildWeaponsPage(Transform p)
    {
        UiButton(p, new Vector3(-.33f, .07f, 0), new Vector2(.31f, .18f), "equip:rifle", "FUSIL", "Puño en la empuñadura · índice = gatillo", "rifle", weaponMode == WeaponMode.Rifle ? "EQUIPADO" : null, weaponMode == WeaponMode.Rifle);
        UiButton(p, new Vector3(0, .07f, 0), new Vector2(.31f, .18f), "equip:knife", "CUCHILLO", "Puño para sujetar · abre la mano al lanzar", "knife", weaponMode == WeaponMode.Knife ? "EQUIPADO" : null, weaponMode == WeaponMode.Knife);
        UiButton(p, new Vector3(.33f, .07f, 0), new Vector2(.31f, .18f), "equip:grenade", "GRANADA", "Aparece delante de ti · pinza en la anilla", "grenade");
        UiButton(p, new Vector3(-.165f, -.13f, 0), new Vector2(.64f, .18f), "rack", "RECOLOCAR ARMERO", "Lo mueve a la pared que tienes delante", "rack");
        UiButton(p, new Vector3(.33f, -.13f, 0), new Vector2(.31f, .18f), "zoom", $"AUMENTO {lens}×", "También: estira y recoge el índice de apoyo", "scope");
    }

    void BuildRoomPage(Transform p)
    {
        UiButton(p, new Vector3(-.165f, .07f, 0), new Vector2(.64f, .18f), "reload", scanValid ? "ACTUALIZAR MAPA" : "RECARGAR MAPA", "Lee la sala guardada en las gafas", "reload");
        UiButton(p, new Vector3(.33f, .07f, 0), new Vector2(.31f, .18f), "capture", "CAPTURAR SALA", "Abre la configuración de espacio", "scan");
        UiButton(p, new Vector3(-.33f, -.13f, 0), new Vector2(.31f, .18f), "clear_marks", "LIMPIAR DAÑOS", "Impactos, quemaduras, boquetes y pintura (también los guardados)", "clear");
        UiButton(p, new Vector3(0, -.13f, 0), new Vector2(.31f, .18f), "rack", "ARMERO AQUÍ", "A la pared de delante", "rack");
        UiText(p, new Vector3(.33f, -.13f, .03f), $"Paredes · suelo · muebles\n{targetPoints.Count(t => t.family == Family.Wall)} · {targetPoints.Count(t => t.family == Family.Floor)} · {targetPoints.Count(t => t.family == Family.Furniture)}\n{furnitureBoxes.Count} coberturas" + (ceilingY > 0 ? " · techo" : ""), new Color(.6f, .85f, .95f), .28f, .02f);
    }

    void BuildSettingsPage(Transform p)
    {
        UiButton(p, new Vector3(-.33f, .07f, 0), new Vector2(.31f, .18f), "left", "MANO", options.leftHanded ? "Zurdo: la izquierda dispara" : "Diestro: la derecha dispara", "hand", options.leftHanded ? "ZURDO" : "DIESTRO");
        UiButton(p, new Vector3(0, .07f, 0), new Vector2(.31f, .18f), "seated", "MODO SENTADO", "Funda y HUD más bajos", "seat", options.seated ? "SÍ" : "NO", options.seated);
        UiButton(p, new Vector3(.33f, .07f, 0), new Vector2(.31f, .18f), "effects", "EFECTOS", options.reduceEffects ? "Reducidos: menos partículas" : "Completos", "fx", options.reduceEffects ? "MÍNIMOS" : "TODOS");
        UiButton(p, new Vector3(-.33f, -.13f, 0), new Vector2(.31f, .18f), "accessible", "ZOOM ACCESIBLE", "Aumento sin acercar la mira", "scope", options.accessibleZoom ? "SÍ" : "NO", options.accessibleZoom);
        UiButton(p, new Vector3(0, -.13f, 0), new Vector2(.31f, .18f), "spectral", "VISIÓN ESPECTRAL", "Tu sala en blanco y negro con bordes cian", "scan", spectralVision ? "ACTIVA" : "NO", spectralVision);
    }

    void BuildPausePage(Transform p)
    {
        UiButton(p, new Vector3(-.165f, .1f, 0), new Vector2(.64f, .22f), "resume", "REANUDAR", "El tiempo sigue donde lo dejaste", "play", null, false, uiGreen, uiGreenHover);
        UiButton(p, new Vector3(.33f, .1f, 0), new Vector2(.31f, .22f), "home", "SALIR AL MENÚ", "Abandona la prueba", "home", null, false, uiRed, uiRedHover);
        UiButton(p, new Vector3(-.33f, -.14f, 0), new Vector2(.31f, .16f), "weapon", "CAMBIAR ARMA", weaponMode == WeaponMode.Rifle ? "Ahora: fusil" : "Ahora: cuchillo", weaponMode == WeaponMode.Rifle ? "rifle" : "knife");
        UiButton(p, new Vector3(0, -.14f, 0), new Vector2(.31f, .16f), "breach", "ZONA DE GRANADA", "Reto de lanzamiento", "grenade");
        UiButton(p, new Vector3(.33f, -.14f, 0), new Vector2(.31f, .16f), "relay", "RELEVO", "Aros en orden + zona", "target");
    }

    void BuildResultsPage(Transform p)
    {
        int shots = Mathf.Max(1, attempts); float acc = hits * 100f / shots;
        UiBox(p, new Vector3(-.17f, .06f, .006f), new Vector2(.62f, .27f), .014f, uiCard, "Marcador");
        UiText(p, new Vector3(-.17f, .14f, .016f), $"{score}", new Color(1f, .75f, .3f), .3f, .1f);
        UiText(p, new Vector3(-.17f, .065f, .016f), "PUNTOS", new Color(.7f, .8f, .86f), .2f, .02f);
        UiText(p, new Vector3(-.17f, -.02f, .016f), $"Impactos {hits}/{attempts} · precisión {acc:F0}% · mejor racha {bestStreak}\nSin batir {omitted} · NO-SHOOT {decoys}", new Color(.75f, .88f, .95f), .58f, .02f);
        UiButton(p, new Vector3(.33f, .06f, 0), new Vector2(.31f, .27f), "repeat", "REPETIR", quickMode ? "Otra vez el modo rápido" : lastTimeAttack ? "Otra contrarreloj" : "Misma prueba", "reload", null, false, uiGreen, uiGreenHover);
        UiButton(p, new Vector3(-.33f, -.17f, 0), new Vector2(.31f, .14f), "new", "NUEVA RONDA", null, "crosshair");
        UiButton(p, new Vector3(0, -.17f, 0), new Vector2(.31f, .14f), "quick", "RÁPIDO", null, "bolt");
        UiButton(p, new Vector3(.33f, -.17f, 0), new Vector2(.31f, .14f), "home", "MENÚ", null, "home");
    }

    void BuildPracticePage(Transform p)
    {
        string[] steps = { "Agarre", "Apoyo", "Óptica", "Pulso", "Bloqueo", "Acierto y fallo" };
        for (int i = 0; i < steps.Length; i++)
        {
            int row = i / 3, col = i % 3;
            UiButton(p, new Vector3(-.33f + col * .33f, .14f - row * .13f, 0), new Vector2(.31f, .11f), "practice:" + steps[i], steps[i].ToUpperInvariant(), null, null, practiceDone.Contains(steps[i]) ? "HECHO" : null, practiceStep == steps[i]);
        }
        UiButton(p, new Vector3(-.33f, -.17f, 0), new Vector2(.31f, .13f), "breach", "GRANADA", null, "grenade");
        UiButton(p, new Vector3(0, -.17f, 0), new Vector2(.31f, .13f), "relay", "RELEVO", null, "target");
        UiButton(p, new Vector3(.33f, -.17f, 0), new Vector2(.31f, .13f), "home", "SALIR", null, "home", null, false, uiRed, uiRedHover);
    }

    // Resaltado al apuntar + animación de apertura del panel.
    void UpdateMenuHover()
    {
        if (worldPanel)
        {
            float k = Mathf.Clamp01((Time.time - panelOpenedAt) / .18f), e = 1 - (1 - k) * (1 - k);
            worldPanel.localScale = Vector3.one * .8f * Mathf.Lerp(.86f, 1f, e);
        }
        Collider hover = null;
        Ray r = sim ? GetAimRay() : menuRay;
        if ((sim ? questHudPreview : true) && Physics.Raycast(r, out var h, 2.2f, 1 << MenuLayer, QueryTriggerInteraction.Ignore) && menuVisuals.ContainsKey(h.collider)) hover = h.collider;
        uiHoverCollider = hover;
        if (hover == lastHoverCollider) return;
        if (lastHoverCollider && menuVisuals.TryGetValue(lastHoverCollider, out var old) && old.r) { old.r.sharedMaterial = old.normal; old.t.localPosition = new Vector3(old.t.localPosition.x, old.t.localPosition.y, .014f); }
        if (hover && menuVisuals.TryGetValue(hover, out var v) && v.r) { v.r.sharedMaterial = v.hover; v.t.localPosition = new Vector3(v.t.localPosition.x, v.t.localPosition.y, .022f); Play(cueTone, options.effectsVolume * .12f); }
        lastHoverCollider = hover;
    }

    // ---------- Cuenta atrás grande antes de cada cadena: 3 · 2 · 1 · ¡YA! ----------
    Transform countdownRoot; TextMesh countdownText, countdownSub; LineRenderer countdownRing; int lastCountShown = -1; float countPunchAt;
    void UpdateCountdown(float dt)
    {
        bool active = !sim && stringStartAt > 0 && (mode == Mode.Round || mode == Mode.Precision || mode == Mode.TimeAttack);
        float remain = stringStartAt - Time.time;
        bool show = active && remain > -.7f && (stringEndAt == 0);
        if (!show) { if (countdownRoot && countdownRoot.gameObject.activeSelf) countdownRoot.gameObject.SetActive(false); lastCountShown = -1; return; }
        if (!countdownRoot)
        {
            countdownRoot = new GameObject("Cuenta atrás").transform;
            var num = new GameObject("Número"); num.transform.SetParent(countdownRoot, false); countdownText = NewText(num, "3", Color.white, .5f, .26f);
            var sub = new GameObject("Indicación"); sub.transform.SetParent(countdownRoot, false); sub.transform.localPosition = new Vector3(0, -.2f, 0); countdownSub = NewText(sub, "EMPUÑA EL ARMA", new Color(.7f, .9f, 1f), .5f, .04f);
            var ring = new GameObject("Anillo"); ring.transform.SetParent(countdownRoot, false); countdownRing = ring.AddComponent<LineRenderer>(); countdownRing.useWorldSpace = false; countdownRing.loop = false; countdownRing.positionCount = 61; countdownRing.widthMultiplier = .012f; countdownRing.sharedMaterial = FxMaterial(new Color(.3f, .92f, 1f, .9f));
        }
        if (!countdownRoot.gameObject.activeSelf) { countdownRoot.gameObject.SetActive(true); countdownRoot.position = eye.transform.position + FlatForward() * 1.3f; }
        // Sigue a la mirada con suavidad, a 1,3 m y a la altura de los ojos.
        Vector3 target = eye.transform.position + FlatForward() * 1.3f; countdownRoot.position = Vector3.Lerp(countdownRoot.position, target, 1 - Mathf.Exp(-dt * 6f));
        countdownRoot.rotation = Quaternion.LookRotation(countdownRoot.position - eye.transform.position, Vector3.up);
        if (remain > 0)
        {
            int n = Mathf.CeilToInt(remain);
            if (n != lastCountShown) { lastCountShown = n; countPunchAt = Time.time; Play(cueTone, options.effectsVolume * .8f); }
            countdownText.text = n.ToString(); countdownText.color = n >= 3 ? new Color(.3f, .92f, 1f) : n == 2 ? new Color(1f, .8f, .3f) : new Color(1f, .5f, .2f);
            countdownSub.text = weaponMode == WeaponMode.Rifle ? (rifleHeld ? "APUNTA HACIA DELANTE" : "EMPUÑA EL FUSIL") : "PREPARA EL CUCHILLO";
            float frac = remain - Mathf.Floor(remain); if (frac == 0) frac = 1;
            int pts = Mathf.Max(2, Mathf.RoundToInt(60 * frac) + 1); countdownRing.positionCount = pts;
            for (int i = 0; i < pts; i++) { float a = (90 - i / 60f * 360f) * Mathf.Deg2Rad; countdownRing.SetPosition(i, new Vector3(Mathf.Cos(a) * .2f, Mathf.Sin(a) * .2f + .02f, .01f)); }
        }
        else
        {
            if (lastCountShown != 0) { lastCountShown = 0; countPunchAt = Time.time; }
            countdownText.text = "¡YA!"; countdownText.color = new Color(.3f, 1f, .5f); countdownSub.text = ""; countdownRing.positionCount = 0;
        }
        float punch = 1 + .35f * (1 - Mathf.Clamp01((Time.time - countPunchAt) / .25f));
        countdownText.transform.localScale = countdownText.transform.localScale.normalized * countdownText.transform.localScale.magnitude; // FitTexts fija la escala base
        countdownRoot.localScale = Vector3.one * punch;
    }

    // =====================================================================================
    // INTERACCIÓN CON LA SALA REAL
    // =====================================================================================

    // ---------- 1. Passthrough reactivo y «Visión espectral» ----------
    // La explosión deslumbra la imagen real (brillo arriba, saturación abajo) y se recupera.
    // La Visión espectral pasa la sala a blanco y negro con bordes cian (útil con el sonar).
    OVRPassthroughLayer passthroughLayer; float ptFlash, ptDesat; bool spectralVision; Vector3 ptLast = new(99, 99, 99);

    void PassthroughFlash(float strength) { ptFlash = Mathf.Max(ptFlash, strength); ptDesat = Mathf.Max(ptDesat, strength * .8f); }

    void UpdatePassthroughFx(float dt)
    {
        if (!passthroughLayer) return;
        ptFlash = Mathf.MoveTowards(ptFlash, 0, dt * 2.2f); ptDesat = Mathf.MoveTowards(ptDesat, 0, dt * .9f);
        float brightness = ptFlash * .55f, contrast = spectralVision ? .25f : 0f, saturation = spectralVision ? -1f : -ptDesat * .6f;
        var v = new Vector3(Mathf.Round(brightness * 100) / 100, Mathf.Round(contrast * 100) / 100, Mathf.Round(saturation * 100) / 100);
        if (v != ptLast) { ptLast = v; passthroughLayer.SetBrightnessContrastSaturation(v.x, v.y, v.z); }
        if (passthroughLayer.edgeRenderingEnabled != spectralVision) { passthroughLayer.edgeRenderingEnabled = spectralVision; passthroughLayer.edgeColor = new Color(.3f, .92f, 1f, .9f); }
    }

    // ---------- 2. Boquetes que atraviesan la pared (stencil + cavidad) ----------
    Material holeMaskMat, cavityMat, holeRimMat; Texture2D holeRimTex; readonly List<GameObject> portalHoles = new();

    bool EnsureHoleMaterials()
    {
        if (holeMaskMat) return true;
        var maskShader = Resources.Load<Shader>("HoleMask"); var cavShader = Resources.Load<Shader>("CavityUnlit");
        if (!maskShader || !cavShader) { Debug.LogWarning("Shaders de boquete no disponibles; se usan pegatinas."); return false; }
        holeRimTex = CreateHoleRimGraphic();
        holeMaskMat = new Material(maskShader) { name = "Máscara de boquete", mainTexture = holeRimTex }; holeMaskMat.SetFloat("_Cutoff", .5f);
        cavityMat = new Material(cavShader) { name = "Cavidad del boquete" };
        holeRimMat = CreateGraphicMaterial("Borde roto del boquete", holeRimTex);
        return true;
    }

    // Textura del agujero: alfa 1 dentro del contorno irregular (para la máscara); el anillo exterior es el
    // borde roto con grietas (para el decal). El decal usa la misma textura pero sólo pinta el borde.
    Texture2D CreateHoleRimGraphic()
    {
        const int size = 192; var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color32[size * size]; float sx = UnityEngine.Random.value * 30f;
        var cracks = new List<(float a, float len)>(); for (int i = 0; i < 8; i++) cracks.Add((i / 8f * Mathf.PI * 2 + UnityEngine.Random.Range(-.3f, .3f), UnityEngine.Random.Range(.7f, .98f)));
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
        {
            float u = (x + .5f) / size * 2 - 1, v = (y + .5f) / size * 2 - 1, r = Mathf.Sqrt(u * u + v * v), ang = Mathf.Atan2(v, u);
            float hole = .4f + .08f * Mathf.PerlinNoise(sx + Mathf.Cos(ang) * 3f, sx + Mathf.Sin(ang) * 3f);
            Color c = new(0, 0, 0, 0);
            if (r < hole) c = new Color(0, 0, 0, 1); // interior: la máscara recorta aquí; el decal lo ignora (color negro, ver material)
            else if (r < hole + .07f) { float t = (r - hole) / .07f; c = Color.Lerp(new Color(.62f, .6f, .56f, .98f), new Color(.32f, .3f, .28f, .7f), t); }
            else if (r < hole + .2f) { float t = (r - hole - .07f) / .13f; c = new Color(.12f, .1f, .09f, .45f * (1 - t)); } // polvo/hollín
            foreach (var (ca, len) in cracks)
            {
                if (r < hole || r > len) continue;
                float bend = ca + Mathf.Sin(r * 10f) * .06f; float d = Mathf.Abs(Mathf.DeltaAngle(ang * Mathf.Rad2Deg, bend * Mathf.Rad2Deg)) * Mathf.Deg2Rad * r;
                float w = Mathf.Lerp(.013f, .002f, (r - hole) / (len - hole)); if (d < w) { float a = (1 - d / w) * (1 - (r - hole) / (len - hole)); c = Color.Lerp(c, new Color(.05f, .04f, .035f, 1), a); c.a = Mathf.Max(c.a, a); }
            }
            px[y * size + x] = c;
        }
        tex.SetPixels32(px); tex.Apply(false, true); return tex;
    }

    // Cavidad: tubo irregular que se estrecha hacia dentro con fondo; borde claro (yeso) y fondo oscuro.
    Mesh BuildCavityMesh(float radius, float depth)
    {
        const int seg = 24, rings = 5; var verts = new List<Vector3>(); var cols = new List<Color>(); var tris = new List<int>();
        float seed = UnityEngine.Random.value * 10f;
        for (int k = 0; k <= rings; k++)
        {
            float t = k / (float)rings, z = -depth * t, rr = radius * Mathf.Lerp(1f, .55f, t);
            for (int i = 0; i < seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2, n = .82f + .3f * Mathf.PerlinNoise(seed + Mathf.Cos(a) * 2f + k * .7f, seed + Mathf.Sin(a) * 2f);
                verts.Add(new Vector3(Mathf.Cos(a) * rr * n, Mathf.Sin(a) * rr * n, z));
                float shade = Mathf.Lerp(.62f, .07f, Mathf.Pow(t, .7f)) * (k % 2 == 0 ? 1f : .86f); // bandas tipo ladrillo/capas
                cols.Add(new Color(shade, shade * .95f, shade * .88f, 1));
            }
        }
        for (int k = 0; k < rings; k++) for (int i = 0; i < seg; i++)
        {
            int a = k * seg + i, b = k * seg + (i + 1) % seg, c = (k + 1) * seg + i, d = (k + 1) * seg + (i + 1) % seg;
            tris.AddRange(new[] { a, c, b, b, c, d });
        }
        int center = verts.Count; verts.Add(new Vector3(0, 0, -depth)); cols.Add(new Color(.03f, .03f, .03f, 1));
        int last = rings * seg; for (int i = 0; i < seg; i++) tris.AddRange(new[] { last + i, center, last + (i + 1) % seg });
        var m = new Mesh { name = "Cavidad" }; m.SetVertices(verts); m.SetColors(cols); m.SetTriangles(tris, 0); m.RecalculateBounds(); return m;
    }

    GameObject CreatePortalHole(Vector3 point, Vector3 normal, float size, Transform parent)
    {
        if (!EnsureHoleMaterials()) return null;
        Vector3 up = Mathf.Abs(Vector3.Dot(normal, Vector3.up)) > .94f ? Vector3.forward : Vector3.up;
        var root = new GameObject("Boquete · atraviesa la pared");
        root.transform.SetPositionAndRotation(point, Quaternion.LookRotation(normal, up) * Quaternion.Euler(0, 0, UnityEngine.Random.Range(0f, 360f)));
        // Máscara (recorta la pared) un pelo por delante de la superficie.
        var mask = GameObject.CreatePrimitive(PrimitiveType.Quad); mask.name = "Máscara"; Destroy(mask.GetComponent<Collider>());
        mask.transform.SetParent(root.transform, false); mask.transform.localPosition = new Vector3(0, 0, .006f); mask.transform.localScale = new Vector3(size, size, 1);
        var mr = mask.GetComponent<MeshRenderer>(); mr.sharedMaterial = holeMaskMat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        // Cavidad detrás de la pared.
        var cav = new GameObject("Cavidad"); cav.transform.SetParent(root.transform, false); cav.transform.localPosition = new Vector3(0, 0, .004f);
        cav.AddComponent<MeshFilter>().sharedMesh = BuildCavityMesh(size * .42f, Mathf.Clamp(size * .55f, .12f, .3f));
        var cr = cav.AddComponent<MeshRenderer>(); cr.sharedMaterial = cavityMat; cr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        // Varillas de armadura cruzando el hueco.
        var rebar = Mat(new Color(.18f, .12f, .09f));
        for (int i = 0; i < 2; i++)
        {
            var bar = GameObject.CreatePrimitive(PrimitiveType.Cylinder); bar.name = "Varilla"; Destroy(bar.GetComponent<Collider>());
            bar.transform.SetParent(root.transform, false); bar.transform.localPosition = new Vector3(0, (i - .5f) * size * .22f, -.06f - i * .03f);
            bar.transform.localRotation = Quaternion.Euler(0, 0, 90 + UnityEngine.Random.Range(-15f, 15f)); bar.transform.localScale = new Vector3(.008f, size * .5f, .008f);
            bar.GetComponent<Renderer>().sharedMaterial = rebar;
        }
        // Borde roto + grietas por delante (decal transparente).
        var rim = GameObject.CreatePrimitive(PrimitiveType.Quad); rim.name = "Borde roto"; Destroy(rim.GetComponent<Collider>());
        rim.transform.SetParent(root.transform, false); rim.transform.localPosition = new Vector3(0, 0, .009f); rim.transform.localRotation = Quaternion.Euler(0, 180, 0); rim.transform.localScale = new Vector3(size, size, 1);
        rim.GetComponent<Renderer>().sharedMaterial = holeRimMat;
        if (parent) root.transform.SetParent(parent, true);
        portalHoles.Add(root); while (portalHoles.Count > 6) { var o = portalHoles[0]; portalHoles.RemoveAt(0); if (o) Destroy(o); }
        return root;
    }

    // ---------- 3. Daños persistentes anclados a la sala (UUID de las anclas MRUK) ----------
    [Serializable] public sealed class DamageRecord { public string uuid, type; public Vector3 p; public Quaternion r; public float s; }
    [Serializable] public sealed class DamageFile { public List<DamageRecord> items = new(); }
    DamageFile damageFile = new(); bool damageDirty; float damageSaveAt;
    string DamagePath => Path.Combine(Application.persistentDataPath, "espectro-damage.json");

    MRUKAnchor AnchorFor(Collider c, Vector3 point)
    {
        var a = c ? c.GetComponentInParent<MRUKAnchor>() : null; if (a) return a;
        var room = mruk ? mruk.GetCurrentRoom() : null; if (!room) return null;
        MRUKAnchor best = null; float bd = float.MaxValue;
        foreach (var x in room.Anchors) { if (!x) continue; float d = Vector3.Distance(x.transform.position, point); if (d < bd) { bd = d; best = x; } }
        return best;
    }

    void RecordDamage(string type, Transform mark, Collider surface, float size)
    {
        if (sim || !mark) return;
        var a = AnchorFor(surface, mark.position); if (!a || a.Anchor.Uuid == Guid.Empty) return;
        damageFile.items.Add(new DamageRecord { uuid = a.Anchor.Uuid.ToString(), type = type, p = a.transform.InverseTransformPoint(mark.position), r = Quaternion.Inverse(a.transform.rotation) * mark.rotation, s = size });
        while (damageFile.items.Count > 80) damageFile.items.RemoveAt(0);
        damageDirty = true; damageSaveAt = Time.time + 2f;
    }

    void UpdateDamageSave()
    {
        if (!damageDirty || Time.time < damageSaveAt) return; damageDirty = false;
        try { File.WriteAllText(DamagePath, JsonUtility.ToJson(damageFile)); } catch (Exception e) { Debug.LogWarning("No se pudo guardar el daño: " + e.Message); }
    }

    void RestoreDamage(MRUKRoom room)
    {
        foreach (var m in scorchMarks) if (m) Destroy(m); scorchMarks.Clear();
        foreach (var h in portalHoles) if (h) Destroy(h); portalHoles.Clear();
        try { damageFile = File.Exists(DamagePath) ? JsonUtility.FromJson<DamageFile>(File.ReadAllText(DamagePath)) ?? new DamageFile() : new DamageFile(); }
        catch { damageFile = new DamageFile(); }
        if (!scorchTexture) { scorchTexture = CreateScorchGraphic(false); emberTexture = CreateScorchGraphic(true); scorchMaterial = CreateGraphicMaterial("Quemadura de explosión", scorchTexture); }
        int restored = 0;
        foreach (var rec in damageFile.items)
        {
            var a = room.Anchors.FirstOrDefault(x => x && x.Anchor.Uuid != Guid.Empty && x.Anchor.Uuid.ToString() == rec.uuid); if (!a) continue;
            Vector3 pos = a.transform.TransformPoint(rec.p); Quaternion rot = a.transform.rotation * rec.r;
            if (rec.type == "hole") { var h = CreatePortalHole(pos, rot * Vector3.forward, rec.s, a.transform); if (h) h.transform.rotation = rot; }
            else
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = "Daño restaurado · " + rec.type; Destroy(q.GetComponent<Collider>());
                q.transform.SetPositionAndRotation(pos, rot); q.transform.localScale = Vector3.one * rec.s; q.transform.SetParent(a.transform, true);
                if (rec.type == "crater" && !craterTexture) { craterTexture = CreateCraterGraphic(); craterMaterial = CreateGraphicMaterial("Boquete de explosión", craterTexture); }
                q.GetComponent<Renderer>().sharedMaterial = rec.type == "crater" ? craterMaterial : scorchMaterial; scorchMarks.Add(q);
            }
            restored++;
        }
        Log("damage_restore", $"records={damageFile.items.Count} restored={restored}");
        if (restored > 0) status = $"Tu sala recuerda {restored} daños de la última sesión.";
    }

    void ClearAllDamage()
    {
        foreach (var m in scorchMarks) if (m) Destroy(m); scorchMarks.Clear();
        foreach (var h in portalHoles) if (h) Destroy(h); portalHoles.Clear();
        foreach (var s in paintStrokes) if (s) Destroy(s.gameObject); paintStrokes.Clear();
        damageFile.items.Clear(); damageDirty = true; damageSaveAt = Time.time;
    }

    // ---------- 4a. Pintar en la sala con el dedo índice ----------
    // Pose «apuntar» (índice estirado, resto cerrados) sin arma en esa mano; la yema toca la superficie → trazo luminoso.
    readonly List<LineRenderer> paintStrokes = new(); LineRenderer currentStroke; float strokeLiftTime; Material paintMat;
    void UpdateFingerPaint(float dt)
    {
        var h = domHand;
        bool pose = h.tracked && h.indexCurl < .3f && (h.middleCurl + h.ringCurl + h.littleCurl) / 3f > .55f && !rifleHeld && !knifeInHand && grenadeHand != domHand && !uiHover;
        bool touching = false; RaycastHit hit = default;
        if (pose)
        {
            Vector3 dir = (h.indexTip - h.indexProximal).normalized;
            touching = Physics.Raycast(h.indexTip - dir * .02f, dir, out hit, .045f, 1 << OccluderLayer, QueryTriggerInteraction.Ignore);
        }
        if (!touching) { strokeLiftTime += dt; if (strokeLiftTime > .2f) currentStroke = null; return; }
        strokeLiftTime = 0;
        Vector3 p = hit.point + hit.normal * .004f;
        if (currentStroke && currentStroke.positionCount > 0 && Vector3.Distance(currentStroke.GetPosition(currentStroke.positionCount - 1), p) > .08f) currentStroke = null; // salto: trazo nuevo
        if (!currentStroke)
        {
            if (!paintMat) paintMat = FxMaterial(new Color(.3f, .95f, 1f, .95f));
            var go = new GameObject("Trazo espectral"); currentStroke = go.AddComponent<LineRenderer>(); currentStroke.useWorldSpace = true; currentStroke.positionCount = 0;
            currentStroke.widthMultiplier = .012f; currentStroke.numCapVertices = 4; currentStroke.numCornerVertices = 2; currentStroke.sharedMaterial = paintMat;
            currentStroke.alignment = LineAlignment.TransformZ; go.transform.rotation = Quaternion.LookRotation(-hit.normal);
            currentStroke.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            paintStrokes.Add(currentStroke); while (paintStrokes.Count > 40) { var o = paintStrokes[0]; paintStrokes.RemoveAt(0); if (o) Destroy(o.gameObject); }
            Play(cueTone, options.effectsVolume * .15f);
        }
        int n = currentStroke.positionCount;
        if (n == 0 || Vector3.Distance(currentStroke.GetPosition(n - 1), p) > .006f) { if (n < 400) { currentStroke.positionCount = n + 1; currentStroke.SetPosition(n, p); } }
    }

    // ---------- 4b. Golpe de sonar: palma abierta contra una superficie real ----------
    // Una onda recorre la malla de la sala desde el punto del golpe y revela por dónde saldrán los próximos objetivos.
    float sonarCooldown; readonly List<(Vector3 p, Vector3 n, float d)> sonarHits = new(); float sonarStart = -99; Vector3 sonarOrigin; readonly List<GameObject> sonarDots = new(); Material sonarMat;
    void UpdateSonar(float dt)
    {
        if (sonarCooldown > 0) sonarCooldown -= dt;
        foreach (var h in new[] { supHand, domHand })
        {
            if (sonarCooldown > 0 || !h.tracked || !h.open || (h == domHand && (rifleHeld || knifeInHand)) || h == grenadeHand) continue;
            Vector3 v = ReleaseVelocity(h, 1f, 8f); float into = Vector3.Dot(v, -h.PalmNormal);
            if (into < .9f) continue;
            if (!Physics.Raycast(h.palm.position + h.PalmNormal * .03f, -h.PalmNormal, out var hit, .09f, 1 << OccluderLayer, QueryTriggerInteraction.Ignore)) continue;
            StartSonar(hit.point, hit.normal); sonarCooldown = 3f; break;
        }
        if (Time.time - sonarStart > 2.4f) { if (sonarDots.Count > 0) { foreach (var d in sonarDots) if (d) Destroy(d); sonarDots.Clear(); } return; }
        float radius = (Time.time - sonarStart) * 3.2f;
        for (int i = 0; i < sonarHits.Count; i++)
        {
            var (p, n, d) = sonarHits[i]; var dot = sonarDots[i];
            float age = radius - d; bool on = age > 0 && age < 1.1f; if (dot.activeSelf != on) dot.SetActive(on);
            if (on) dot.transform.localScale = Vector3.one * (.05f + .14f * Mathf.Clamp01(age / .4f)) * (1 - Mathf.Clamp01((age - .5f) / .6f));
        }
    }

    void StartSonar(Vector3 point, Vector3 normal)
    {
        foreach (var d in sonarDots) if (d) Destroy(d); sonarDots.Clear(); sonarHits.Clear();
        if (!sonarMat) sonarMat = IconMat("target", new Color(.3f, .95f, 1f, .9f));
        sonarStart = Time.time; sonarOrigin = point;
        const int rays = 160;
        for (int i = 0; i < rays; i++)
        {
            float k = (i + .5f) / rays, phi = Mathf.Acos(1 - 2 * k), theta = Mathf.PI * (1 + Mathf.Sqrt(5)) * i;
            Vector3 dir = new(Mathf.Sin(phi) * Mathf.Cos(theta), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(theta));
            if (Vector3.Dot(dir, normal) < -.2f) continue;
            if (!Physics.Raycast(point + normal * .05f, dir, out var hit, 7f, 1 << OccluderLayer, QueryTriggerInteraction.Ignore)) continue;
            sonarHits.Add((hit.point, hit.normal, hit.distance));
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = "Eco de sonar"; Destroy(q.GetComponent<Collider>());
            Vector3 up = Mathf.Abs(Vector3.Dot(hit.normal, Vector3.up)) > .94f ? Vector3.forward : Vector3.up;
            q.transform.SetPositionAndRotation(hit.point + hit.normal * .006f, Quaternion.LookRotation(-hit.normal, up)); q.GetComponent<Renderer>().sharedMaterial = sonarMat; q.SetActive(false);
            sonarDots.Add(q);
        }
        CreatePulseBurst(point + normal * .01f, new Color(.3f, .95f, 1f), normal);
        AudioSource.PlayClipAtPoint(blockedTone, point, options.spatialVolume); Play(cueTone, options.effectsVolume * .5f);
        // Revela durante 1,5 s los próximos objetivos que aún no han avisado.
        foreach (var t in targets) if (t.isRange && t.rangePhase == 0 && t.telegraphRing) { t.telegraphRing.SetActive(true); StartCoroutine(HideLater(t)); }
        Log("sonar", $"point={point} echoes={sonarHits.Count}");
        status = "Sonar · la onda recorre tu sala y marca los próximos objetivos.";
    }
    System.Collections.IEnumerator HideLater(TargetData t) { yield return new WaitForSeconds(1.5f); if (t != null && t.rangePhase == 0 && t.telegraphRing) t.telegraphRing.SetActive(false); }

    // ---------- 4c. Coger cascotes del suelo y lanzarlos contra los objetivos ----------
    public sealed class RubbleBehaviour : MonoBehaviour
    {
        public EspectroGame owner; public Rigidbody body; public bool thrown;
        void OnCollisionEnter(Collision c) { if (!owner || !thrown) return; var m = c.collider.GetComponentInParent<TargetMarker>(); if (m != null && m.data != null) { thrown = false; owner.OnRubbleHit(m.data, c.contactCount > 0 ? c.GetContact(0).point : transform.position, body ? body.linearVelocity : Vector3.zero); } }
    }
    RubbleBehaviour heldRubble; HandFrame rubbleHand;

    void UpdateRubbleGrab()
    {
        if (heldRubble)
        {
            var h = rubbleHand;
            if (!heldRubble || h == null || !h.tracked) { DropRubble(Vector3.zero); return; }
            heldRubble.transform.position = h.GripPoint; heldRubble.transform.rotation = h.palm.rotation;
            if (!h.fist) { Vector3 v = ReleaseVelocity(h, 1.35f, 12f); DropRubble(v); }
            return;
        }
        foreach (var h in new[] { domHand, supHand })
        {
            bool fistWas = h == domHand ? domFistWas : supFistWas;
            if (!h.tracked || !h.fist || fistWas || h == grenadeHand || (h == domHand && (rifleHeld || knifeInHand))) continue;
            GameObject best = null; float bd = .12f;
            foreach (var d in looseDebris) { if (!d || d.name != "Cascote") continue; float dist = Vector3.Distance(d.transform.position, h.GripPoint); if (dist < bd) { bd = dist; best = d; } }
            if (!best) continue;
            var rb = best.GetComponent<Rigidbody>(); var beh = best.GetComponent<RubbleBehaviour>(); if (!beh) beh = best.AddComponent<RubbleBehaviour>();
            beh.owner = this; beh.body = rb; heldRubble = beh; rubbleHand = h; if (rb) rb.isKinematic = true;
            looseDebris.Remove(best); Play(cueTone, options.effectsVolume * .3f);
            status = "Cascote en la mano · lánzalo contra un objetivo."; Log("rubble_grab", h == domHand ? "dominant" : "support");
            break;
        }
    }

    void DropRubble(Vector3 velocity)
    {
        if (!heldRubble) { rubbleHand = null; return; }
        var r = heldRubble; heldRubble = null; rubbleHand = null;
        if (r.body) { r.body.isKinematic = false; r.body.linearVelocity = velocity; r.body.angularVelocity = UnityEngine.Random.insideUnitSphere * 6f; }
        r.thrown = velocity.magnitude > 1.2f; looseDebris.Add(r.gameObject); Destroy(r.gameObject, 12f);
        if (r.thrown) Log("rubble_throw", $"speed={velocity.magnitude:F2}");
    }

    public void OnRubbleHit(TargetData d, Vector3 point, Vector3 velocity)
    {
        if (d.isRange) { attempts++; if (RangeHit(d, point, velocity.normalized)) status = "¡Cascotazo! " + status; }
    }

    void UpdateWeapon(float dt)
    {
        if (!eye) return;
        dt=Mathf.Min(dt,.05f);
        recoilVelocity+=(-recoilPosition*150f-recoilVelocity*23f)*dt;recoilPosition+=recoilVelocity*dt;
        recoilAngularVelocity+=(-recoilRotation*185f-recoilAngularVelocity*25f)*dt;recoilRotation+=recoilAngularVelocity*dt;
        weaponArtRoot.localPosition=recoilPosition;weaponArtRoot.localRotation=Quaternion.Euler(recoilRotation);
        if(knifePickupCooldown>0)knifePickupCooldown-=dt;
        if(sim&&weaponMode==WeaponMode.Knife&&knife&&!knife.thrown&&!knife.stuck)HoldKnife(eye.transform.position+eye.transform.forward*.34f-eye.transform.up*.22f,eye.transform.rotation);
        if (sim)
        {
            weapon.localPosition=Vector3.Lerp(weapon.localPosition,new Vector3(options.leftHanded?-.22f:.22f,-.33f,.6f),1-Mathf.Exp(-dt*12));
            var desktopRay=GetAimRay();weapon.rotation=Quaternion.Slerp(weapon.rotation,Quaternion.LookRotation(desktopRay.direction,eye.transform.up),1-Mathf.Exp(-dt*14));
        }
        else if (rifleHeld) weapon.SetPositionAndRotation(riflePos, rifleRot);
        bool activeMode=(mode==Mode.Round||mode==Mode.Precision||mode==Mode.TimeAttack||mode==Mode.Practice)&&weaponMode==WeaponMode.Rifle;
        Vector3 opticWorld=weaponArtRoot.TransformPoint(new Vector3(0,.132f,-.025f));
        bool aligned=gripActive&&activeMode&&Vector3.Distance(eye.transform.position,opticWorld)<.24f&&Vector3.Dot((eye.transform.position-opticWorld).normalized,-weaponArtRoot.forward)>.78f&&Vector3.Angle(eye.transform.forward,weaponArtRoot.forward)<31f;
        bool nextAds=sim?desktopAds&&activeMode:aligned;
        if(nextAds!=adsActive){adsActive=nextAds;status=adsActive?$"MIRA ACTIVA · {lens}× · pellizca junto a la torreta para cambiar aumento.":"Mira guardada · acerca la óptica al ojo para alinear.";Log("ads",$"active={adsActive} lens={lens}");}
        adsBlend=Mathf.MoveTowards(adsBlend,adsActive?1:0,dt*5.5f);
        if(sim){var normalPosition=new Vector3(options.leftHanded?-.22f:.22f,-.33f,.6f);var adsPosition=new Vector3(0,-.082f,.135f);weapon.localPosition=Vector3.Lerp(normalPosition,adsPosition,adsBlend);}
        weapon.localScale=Vector3.Lerp(Vector3.one,Vector3.one*(1f+.045f*adsBlend),1-Mathf.Exp(-dt*8));
        bool scopeOn=adsBlend>.015f;
        scopeCamera.enabled=scopeOn;scopeOverlay.SetActive(scopeOn);
        if(scopeOn)
        {
            scopeOverlay.transform.localScale=new Vector3(.052f*adsBlend,.052f*adsBlend,1);
            float apertureHalfAngle=Mathf.Atan(.052f*.5f/.12f);
            scopeCamera.fieldOfView=2f*Mathf.Atan(Mathf.Tan(apertureHalfAngle)/Mathf.Max(1,lens))*Mathf.Rad2Deg;
            scopeOverlay.transform.localPosition=new Vector3(0,.132f,-.025f);scopeOverlay.transform.localRotation=Quaternion.identity;
            scopeCamera.transform.SetPositionAndRotation(scopeOverlay.transform.position,weaponArtRoot.rotation);
            if(scopeDial)scopeDial.localRotation=Quaternion.Euler(0,0,90+(lens-1)*120f);
        }
        var ray=GetAimRay();
        int mask=(1<<OccluderLayer)|(1<<TargetLayer);if(SpatialUi)mask|=1<<MenuLayer;
        bool has=Physics.Raycast(ray,out var hit,12, mask,QueryTriggerInteraction.Ignore);
        Vector3 end=has?hit.point:ray.GetPoint(8); pointer.SetPosition(0,ray.origin); pointer.SetPosition(1,end); reticle.transform.position=end;
        var target=has&&hit.collider.gameObject.layer==TargetLayer?hit.collider.GetComponentInParent<TargetMarker>():null;
        bool blocked=has&&hit.collider.gameObject.layer==OccluderLayer;
        bool menu=has&&hit.collider.gameObject.layer==MenuLayer;
        Color c=menu?new Color(1,.72f,.22f):blocked?new Color(1,.62f,.16f):target&&target.data.active&&target.data.windowOpen?new Color(.2f,.95f,1):new Color(.55f,.65f,.73f);
        reticle.GetComponent<Renderer>().sharedMaterial.color=c; reticle.transform.localScale=Vector3.one*(has?Mathf.Clamp(hit.distance*.007f,.012f,.04f):.035f);
    }

    void TriggerWeaponRecoil()
    {
        float strength=options.reduceEffects?.35f:1f;
        recoilVelocity+=new Vector3(0,.035f,-1.25f)*strength;
        recoilAngularVelocity+=new Vector3(-150f,UnityEngine.Random.Range(-10f,10f),UnityEngine.Random.Range(-12f,12f))*strength;
    }

    void SetLens(int magnification,string source)
    {
        lens=Mathf.Clamp(magnification,1,3);
        Log("lens",$"magnification={lens}x source={source}");
    }

    Ray GetAimRay()
    {
        if(sim) return eye.ScreenPointToRay(Mouse.current!=null?Mouse.current.position.ReadValue():new Vector2(Screen.width*.5f,Screen.height*.5f));
        if(rifleHeld) return handAim;
        return menuRay;
    }

    void UpdateTargets(float dt)
    {
        if(mode!=Mode.Round&&mode!=Mode.Precision&&mode!=Mode.TimeAttack&&mode!=Mode.Practice){if(offscreenArrow&&offscreenArrow.gameObject.activeSelf)offscreenArrow.gameObject.SetActive(false);return;}
        if(!sim)UpdateRangeTargets(dt);
        foreach(var t in targets)
        {
            if(t.isRange)continue;
            if(!t.root)continue;float age=Time.time-t.visibleAt;
            if(t.rotors!=null&&t.root.activeSelf)foreach(var rotor in t.rotors)if(rotor)rotor.Rotate(0,1800f*Time.deltaTime,0,Space.Self);
            if(!t.active&&!t.revealing&&!t.resolved&&age>=0&&age<t.hideAt)
            {
                if(!sim)RevalidateTarget(t);
                t.root.SetActive(true);t.root.transform.position=t.revealFrom;t.revealing=true;t.revealStarted=Time.time;if(t.collider)t.collider.enabled=false;
                Play(cueTone,options.spatialVolume);Log("target_reveal_start",$"family={t.family} style={t.style} index={spawnIndex}");
            }
            if(t.revealing)
            {
                float u=Mathf.Clamp01((Time.time-t.revealStarted)/.42f);float eased=u*u*(3-2*u);t.root.transform.position=Vector3.Lerp(t.revealFrom,t.home,eased);
                if(t.family==Family.Free&&t.visualRoot)t.visualRoot.localScale=Vector3.one*Mathf.Max(.05f,u>=1?1f:eased);
                if(u>=1){t.revealing=false;t.active=true;if(t.collider)t.collider.enabled=true;Log("target_visible",$"family={t.family} style={t.style} index={spawnIndex}");}
            }
            if(t.active&&!t.reacting)
            {
                if(t.style==TargetStyle.MovingPlate)t.root.transform.position=t.home+t.root.transform.right*(Mathf.Sin((Time.time-t.visibleAt)*2.1f)*.19f);
                if(t.family==Family.Free)t.root.transform.position+=Vector3.up*(Mathf.Sin((Time.time-t.visibleAt)*1.4f)*.004f);
                if(t.style==TargetStyle.PopUp)
                {
                    float cycle=Mathf.Repeat(Time.time-t.revealStarted,1.55f);bool open=cycle<.82f;t.windowOpen=open;
                    t.visualRoot.localPosition=new Vector3(0,-.62f+(open?0:-.34f),0);
                    if(t.collider)t.collider.enabled=open;
                }
            }
            if(t.reacting)UpdateTargetReaction(t);
            if(mode==Mode.Practice&&t.practiceResetPending&&!t.reacting&&Time.time>=t.practiceResetAt)
            {
                t.practiceResetPending=false;t.active=true;t.resolved=false;t.scored=false;t.debrisSpawned=false;t.armorOpened=false;t.windowOpen=true;
                if(t.armorShell)t.armorShell.SetActive(true);
                t.root.transform.position=t.home;t.visualRoot.localRotation=Quaternion.identity;t.visualRoot.localScale=Vector3.one;
                t.root.SetActive(true);if(t.collider)t.collider.enabled=true;
                Log("practice_target_reset",$"style={t.style}");
            }
            if(t.active&&!t.scored&&age>t.hideAt){t.active=false;t.resolved=true;t.root.SetActive(false);omitted++;Log("omitted",t.family.ToString());}
        }
        if(mode!=Mode.Practice&&targets.Where(t=>!t.decoy).All(t=>t.resolved))AdvanceSequenceOrFinish();
    }

    void AdvanceSequenceOrFinish()
    {
        if(mode==Mode.TimeAttack&&roundTime>0)
        {
            seed+=7919;
            if(BuildSequence(false,true)){status=$"Oleada superada · {Mathf.CeilToInt(roundTime)} s · sigue sumando.";Log("time_attack_wave",$"seed={seed} hits={hits} remaining={roundTime:F1}");}
        }
        else FinishRound();
    }

    Vector3 ResolveVisibleTargetPosition(SpawnPoint candidate)
    {
        Vector3 toEye=eye.transform.position-candidate.position;float distance=toEye.magnitude;if(distance<.8f||distance>12f)return candidate.position;
        Quaternion orientation=candidate.rotation==Quaternion.identity?Quaternion.LookRotation(toEye.normalized,Vector3.up):candidate.rotation;Vector3 right=orientation*Vector3.right,up=orientation*Vector3.up;
        Vector3[] offsets={Vector3.zero,right*.2f,-right*.2f,right*.42f,-right*.42f,up*.2f,up*.4f,up*.62f,-up*.2f};
        foreach(var offset in offsets)
        {
            Vector3 p=candidate.position+offset;Vector3 ray=p-eye.transform.position;float length=ray.magnitude;if(length<.1f||Physics.Raycast(eye.transform.position,ray/length,out _,length-.025f,1<<OccluderLayer,QueryTriggerInteraction.Ignore))continue;
            Vector3 pRight=orientation*Vector3.right,pUp=orientation*Vector3.up;int clear=0;Vector2[] samples={Vector2.zero,Vector2.right*.13f,Vector2.left*.13f,Vector2.up*.13f,Vector2.down*.13f};
            foreach(var s in samples){Vector3 q=p+pRight*s.x+pUp*s.y;Vector3 qRay=q-eye.transform.position;float qLength=qRay.magnitude;if(qLength>.1f&&!Physics.Raycast(eye.transform.position,qRay/qLength,out _,qLength-.025f,1<<OccluderLayer,QueryTriggerInteraction.Ignore))clear++;}
            if(clear>=3)return p;
        }
        return candidate.position;
    }

    void UpdateTargetReaction(TargetData d)
    {
        if(!d.visualRoot)return;float t=Time.time-d.reactionStarted;
        if(d.style==TargetStyle.PaperSilhouette)
        {
            float u=Mathf.Clamp01(t/.34f);d.visualRoot.localRotation=Quaternion.Euler(72f*u,0,0);
            if(!d.debrisSpawned&&t>.08f){d.debrisSpawned=true;SpawnTargetDebris(d,options.reduceEffects?3:7,Color32ToColor(new Color32(226,220,203,255)),4.2f);}
            if(t>3.7f){d.reacting=false;d.root.SetActive(false);}
        }
        else if(d.style==TargetStyle.SteelPopper||d.style==TargetStyle.ArmoredCore)
        {
            float fold=Mathf.Clamp01(t/.22f);float settle=t<.22f?Mathf.Lerp(0,83,fold):Mathf.Lerp(83,58,Mathf.Clamp01((t-.22f)/.46f));d.visualRoot.localRotation=Quaternion.Euler(settle,0,0);
            if(t>1.4f)d.reacting=false;
        }
        else if(d.style==TargetStyle.MovingPlate)
        {
            float u=Mathf.Clamp01(t/.38f);d.visualRoot.localRotation=Quaternion.Euler(72f*u,0,Mathf.Sin(t*24f)*13f*(1-u));
            if(t>1.2f){d.reacting=false;d.root.SetActive(false);}
        }
        else if(d.style==TargetStyle.PopUp)
        {
            d.visualRoot.localPosition=Vector3.Lerp(new Vector3(0,-.62f,0),new Vector3(0,-1.02f,0),Mathf.Clamp01(t/.2f));
            if(t>.28f){d.reacting=false;d.root.SetActive(false);}
        }
        else
        {
            float u=Mathf.Clamp01(t/.48f);d.visualRoot.localScale=Vector3.one*(1+u*.85f);
            if(!d.debrisSpawned&&t>.05f){d.debrisSpawned=true;SpawnTargetDebris(d,options.reduceEffects?4:10,new Color(.1f,.88f,1f),2.1f,true);}
            if(t>.55f){d.reacting=false;d.root.SetActive(false);}
        }
    }

    static Color Color32ToColor(Color32 c)=>new Color(c.r/255f,c.g/255f,c.b/255f,c.a/255f);

    void SpawnTargetDebris(TargetData d,int count,Color color,float lifetime,bool spherical=false)
    {
        Vector3 center=d.root.transform.position+Vector3.up*.48f;var toward=(eye.transform.position-center).normalized;
        for(int i=0;i<count;i++)
        {
            GameObject piece=GameObject.CreatePrimitive(spherical?PrimitiveType.Sphere:PrimitiveType.Cube);piece.name=spherical?"Fragmento luminoso": "Fragmento de la diana";piece.layer=0;piece.transform.position=center+UnityEngine.Random.insideUnitSphere*.16f;
            float size=spherical?UnityEngine.Random.Range(.018f,.035f):UnityEngine.Random.Range(.025f,.075f);piece.transform.localScale=Vector3.one*size;piece.GetComponent<Renderer>().sharedMaterial=Mat(color,spherical);
            var body=piece.AddComponent<Rigidbody>();body.mass=spherical?.025f:.045f;body.linearDamping=spherical?.7f:.05f;body.angularDamping=.08f;body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
            Vector3 impulse=toward*.8f+UnityEngine.Random.onUnitSphere*UnityEngine.Random.Range(.35f,1.35f)+Vector3.up*.8f;body.AddForce(impulse,ForceMode.Impulse);body.AddTorque(UnityEngine.Random.insideUnitSphere*2f,ForceMode.Impulse);Destroy(piece,lifetime);looseDebris.Add(piece);
        }
        while(looseDebris.Count>32){var oldest=looseDebris[0];looseDebris.RemoveAt(0);if(oldest)Destroy(oldest);}
    }

    void SetRoom(RoomKind kind)
    {
        roomKind=kind; scanValid=true; roomRevision++; ClearTargets(); ClearRoom(); spawnPoints.Clear();
        if(kind==RoomKind.Clear)
        {
            spawnPoints.Add(new SpawnPoint{family=Family.Wall,position=new Vector3(-1.6f,1.3f,4.35f)});
            spawnPoints.Add(new SpawnPoint{family=Family.Wall,position=new Vector3(0,1.3f,4.35f)});
            spawnPoints.Add(new SpawnPoint{family=Family.Wall,position=new Vector3(1.6f,1.3f,4.35f)});
            spawnPoints.Add(new SpawnPoint{family=Family.Floor,position=new Vector3(-1,.16f,1.9f)});
            spawnPoints.Add(new SpawnPoint{family=Family.Floor,position=new Vector3(1,.16f,2.4f)});
            Primitive("Suelo de diagnóstico",PrimitiveType.Cube,new Vector3(0,-.08f,2),new Vector3(6,.16f,7),new Color(.12f,.18f,.22f),OccluderLayer);
            for(int i=0;i<3;i++) Primitive("Pared de galería",PrimitiveType.Cube,new Vector3((i-1)*1.7f,1.35f,4.6f),new Vector3(1.5f,2.7f,.12f),new Color(.16f,.21f,.27f),OccluderLayer);
        }
        else
        {
            spawnPoints.Add(new SpawnPoint{family=Family.Wall,position=new Vector3(0,1.35f,4.35f)});
            spawnPoints.Add(new SpawnPoint{family=Family.Floor,position=new Vector3(1.5f,.16f,1.7f)});
            spawnPoints.Add(new SpawnPoint{family=Family.Furniture,position=new Vector3(-.05f,1.12f,1.52f)});
            spawnPoints.Add(new SpawnPoint{family=Family.Furniture,position=new Vector3(1.1f,2.25f,2.73f)});
            spawnPoints.Add(new SpawnPoint{family=Family.Furniture,position=new Vector3(.2f,1.32f,2.35f)});
            spawnPoints.Add(new SpawnPoint{family=Family.Furniture,position=new Vector3(1.1f,1.15f,3.05f)});
            spawnPoints.Add(new SpawnPoint{family=Family.Furniture,position=new Vector3(.2f,.78f,2.35f)});
            Primitive("Suelo de diagnóstico",PrimitiveType.Cube,new Vector3(0,-.08f,2),new Vector3(6,.16f,7),new Color(.12f,.18f,.22f),OccluderLayer);
            Primitive("Pared de fondo",PrimitiveType.Cube,new Vector3(0,1.4f,4.5f),new Vector3(5,2.8f,.14f),new Color(.16f,.21f,.27f),OccluderLayer);
            Primitive("Aparador",PrimitiveType.Cube,new Vector3(-.72f,.55f,1.9f),new Vector3(1.28f,1.1f,.65f),new Color(.27f,.3f,.33f),OccluderLayer);
            Primitive("Estantería asimétrica",PrimitiveType.Cube,new Vector3(1.1f,1.15f,3.05f),new Vector3(.75f,2.3f,.55f),new Color(.23f,.27f,.31f),OccluderLayer);
            Primitive("Mesa",PrimitiveType.Cube,new Vector3(.2f,.78f,2.35f),new Vector3(1.6f,.12f,.8f),new Color(.3f,.31f,.29f),OccluderLayer);
            Primitive("Pata mesa",PrimitiveType.Cube,new Vector3(.2f,.38f,2.35f),new Vector3(.1f,.75f,.1f),new Color(.23f,.23f,.22f),OccluderLayer);
        }
        status=kind==RoomKind.Clear?"Simulación · sala despejada · familias de pared y suelo.":"Simulación · sala asimétrica · oclusión de muebles activa.";
        Log("simulation_room",$"kind={kind} revision={roomRevision}");
    }

    void OnMRUKLoaded()
    {
        if (!mruk) return;
        var room=mruk.GetCurrentRoom(); if(!room && mruk.Rooms.Count>0)room=mruk.Rooms[0];
        if(!room){scanValid=false;status="Sala sin localizar. Pulsa Recargar o Capturar sala.";Log("room_missing","no_current_room");return;}
        ClearRoom(); spawnPoints.Clear(); int planes=0,volumes=0,walls=0,floors=0,furniture=0;
        var globalMeshAnchor=room.GlobalMeshAnchor;Mesh globalMesh=null;try{if(globalMeshAnchor)globalMesh=globalMeshAnchor.GlobalMesh;}catch(Exception e){Debug.LogWarning("MRUK Scene Mesh no disponible; usaré anclajes: "+e.GetType().Name);}bool useGlobalMesh=globalMesh&&globalMesh.vertexCount>0;
        if(useGlobalMesh)
        {
            var meshObject=new GameObject("Malla MRUK · colisión real y oclusión");meshObject.layer=OccluderLayer;meshObject.transform.SetParent(globalMeshAnchor.transform,false);
            meshObject.AddComponent<MeshFilter>().sharedMesh=globalMesh;var meshRenderer=meshObject.AddComponent<MeshRenderer>();if(roomOcclusionMaterial)meshRenderer.sharedMaterial=roomOcclusionMaterial;
            meshObject.AddComponent<MeshCollider>().sharedMesh=globalMesh;roomObjects.Add(meshObject);
        }
        foreach(var a in room.Anchors)
        {
            if(!a)continue; var labels=a.Label;
            bool wall=a.HasAnyLabel(MRUKAnchor.SceneLabels.WALL_FACE), floor=a.HasAnyLabel(MRUKAnchor.SceneLabels.FLOOR), furnitureLabel=a.HasAnyLabel(MRUKAnchor.SceneLabels.TABLE|MRUKAnchor.SceneLabels.COUCH|MRUKAnchor.SceneLabels.BED|MRUKAnchor.SceneLabels.STORAGE|MRUKAnchor.SceneLabels.OTHER);
            if(a.PlaneRect.HasValue)planes++; if(a.VolumeBounds.HasValue)volumes++;
            if(floor)floors++; if(wall)walls++; if(furnitureLabel)furniture++;
            bool hasVolume=a.VolumeBounds.HasValue,hasPlane=a.PlaneRect.HasValue;
            if(!wall&&!floor&&!furnitureLabel&&!hasVolume&&!hasPlane)continue;
            if(a.VolumeBounds is Bounds b && b.size.sqrMagnitude>.001f)
            {
                if(!useGlobalMesh){var proxy=GameObject.CreatePrimitive(PrimitiveType.Cube);proxy.name="Volumen MRUK · fallback";proxy.layer=OccluderLayer;proxy.transform.SetParent(a.transform,false);proxy.transform.localPosition=b.center;proxy.transform.localScale=b.size;SetRoomOcclusionMaterial(proxy);roomObjects.Add(proxy);}
                if(furnitureLabel||(!wall&&!floor))
                {
                    var inside=a.transform.TransformPoint(b.center);if(Vector3.Distance(eye.transform.position,inside)<7f)spawnPoints.Add(new SpawnPoint{family=Family.Furniture,position=inside});
                    var top=a.transform.TransformPoint(b.center+Vector3.up*(b.extents.y+.48f));var towardEye=eye.transform.position-top;towardEye.y=0;if(towardEye.sqrMagnitude>.001f)top+=towardEye.normalized*.08f;if(Vector3.Distance(eye.transform.position,top)<5f)spawnPoints.Add(new SpawnPoint{family=Family.Furniture,position=top});
                }
            }
            else if(a.PlaneRect is Rect r)
            {
                if(!useGlobalMesh){var proxy=GameObject.CreatePrimitive(PrimitiveType.Cube);proxy.name=wall?"Plano MRUK pared · fallback":"Plano MRUK suelo · fallback";proxy.layer=OccluderLayer;
                    proxy.transform.SetPositionAndRotation(a.transform.TransformPoint(new Vector3(r.center.x,r.center.y,0)),a.transform.rotation);
                    proxy.transform.localScale=new Vector3(r.width,r.height,.03f);SetRoomOcclusionMaterial(proxy);roomObjects.Add(proxy);}
                var center=a.transform.TransformPoint(new Vector3(r.center.x,r.center.y,0));
                float verticalAlignment=Mathf.Abs(Vector3.Dot(a.transform.forward,Vector3.up));bool wallLike=wall||(!floor&&!furnitureLabel&&verticalAlignment<.55f);bool floorLike=floor||(!wall&&!furnitureLabel&&Vector3.Dot(a.transform.forward,Vector3.up)>.72f);
                if(wallLike){var normal=a.transform.forward;if(Vector3.Dot(eye.transform.position-center,normal)<0)normal=-normal;var p=center+normal*.08f;if(Vector3.Distance(eye.transform.position,p)>1f&&Vector3.Distance(eye.transform.position,p)<8f)spawnPoints.Add(new SpawnPoint{family=Family.Wall,position=p});}
                if(floorLike){var p=center+Vector3.up*.64f;if(Vector3.Distance(eye.transform.position,p)>1f&&Vector3.Distance(eye.transform.position,p)<8f)spawnPoints.Add(new SpawnPoint{family=Family.Floor,position=p});}
            }
        }
        BuildTargetPoints(room);PlaceWeaponRack(room);RestoreDamage(room);
        roomRevision++;var visibleFamilies=spawnPoints.Where(HasUsefulExposure).Select(p=>p.family).Distinct().ToArray();scanValid=visibleFamilies.Length>=1||targetPoints.Count>0;status=scanValid?$"Sala MRUK localizada · {walls} paredes · {floors} suelos · {furniture} objetos · malla {(useGlobalMesh?"de alta fidelidad":"de anclajes")}, {spawnPoints.Count(HasUsefulExposure)} zonas expuestas.":"Sala insuficiente: MRUK no encontró una superficie visible apta.";
        Log("room_loaded",$"revision={roomRevision} walls={walls} floors={floors} furniture={furniture} planes={planes} volumes={volumes} valid={scanValid}");
    }

    void SetRoomOcclusionMaterial(GameObject proxy)
    {
        var renderer=proxy.GetComponent<Renderer>();
        if(roomOcclusionMaterial)renderer.sharedMaterial=roomOcclusionMaterial;
        else renderer.enabled=false;
    }

    void ClearRoom(){ClearRelayGates();ClearBreachChallenge();foreach(var o in roomObjects)if(o)Destroy(o);roomObjects.Clear();foreach(var m in impactMarks)if(m)Destroy(m);impactMarks.Clear();foreach(var grenade in grenades)if(grenade)Destroy(grenade.gameObject);grenades.Clear();grabbedGrenade=null;throwPositions.Clear();throwTimes.Clear();foreach(var effect in pulseBursts)if(effect)Destroy(effect.gameObject);pulseBursts.Clear();foreach(var d in looseDebris)if(d)Destroy(d);looseDebris.Clear();}
    public async void ReloadRoom(bool capture)
    {
        if(sim){SetRoom(roomKind);return;}
        if(!mruk){status="MRUK no está disponible.";return;}
        try
        {
            if(capture){status="Abriendo configuración de espacio de Quest…";bool saved=await OVRScene.RequestSpaceSetup();if(!saved){status="Captura cancelada o no guardada.";Log("capture","cancelled");return;}}
            var result=await mruk.LoadSceneFromDevice(requestSceneCaptureIfNoDataFound:false);
            if(result!=MRUK.LoadDeviceResult.Success){scanValid=false;status=result switch{MRUK.LoadDeviceResult.NoScenePermission=>"Permiso espacial denegado.",MRUK.LoadDeviceResult.NoRoomsFound=>"No hay mapa guardado. Captura una sala.",MRUK.LoadDeviceResult.DiscoveryOngoing=>"La lectura espacial ya está en curso.",_=>$"No se pudo leer MRUK ({result})."};Log("room_error",result.ToString());return;}
            OnMRUKLoaded();
        }
        catch(Exception e){scanValid=false;status="Error espacial: "+e.GetType().Name;Log("room_exception",e.ToString());}
    }

    void StartRound(bool precision)
    {
        if(!scanValid){status="Valida una sala antes de empezar.";return;}
        ClearTargets(); attempts=hits=misses=blocked=decoys=omitted=streak=bestStreak=spawnIndex=0;score=combo=0;seed=precision?seed+1:seed; precisionMode=precision;lastTimeAttack=false;quickMode=false;optionsPage=false; frozenRevision=roomRevision; roundTime=precision?34:55;
        if(!BuildSequence(precision))return; ChangeMode(precision?Mode.Precision:Mode.Round); status=precision?"Reto de precisión · identifica las dianas mecánicas.":"Ronda · cinco apariciones. Mantén el puesto fijo."; Log("round_start",$"seed={seed} precision={precision} revision={roomRevision}");
    }

    void StartTimeAttack()
    {
        if(!scanValid){status="Valida una sala antes de empezar.";return;}
        attempts=hits=misses=blocked=decoys=omitted=streak=bestStreak=spawnIndex=0;score=combo=0;seed+=7919;precisionMode=false;lastTimeAttack=true;quickMode=false;optionsPage=false;frozenRevision=roomRevision;roundTime=45;
        if(!BuildSequence(false,true))return;
        weaponMode=WeaponMode.Rifle;if(weapon)weapon.gameObject.SetActive(true);if(knife&&!knife.stuck)knife.gameObject.SetActive(false);
        ChangeMode(Mode.TimeAttack);status="CONTRARRELOJ · 45 s · limpia oleadas para sumar puntos.";Log("time_attack_start",$"seed={seed} duration=45 revision={roomRevision}");
    }

    bool BuildSequence(bool precision,bool timeAttack=false)
    {
        if(!sim)return BuildRangeString(precision,timeAttack);
        ClearTargets(); var rng=new System.Random(seed);var exposed=spawnPoints.Where(HasUsefulExposure).ToArray();var available=exposed.Select(p=>p.family).Distinct().ToList();
        if(available.Count<1||exposed.Length<1){status="Cobertura insuficiente: MRUK no encontró una superficie visible apta.";scanValid=false;ChangeMode(Mode.Menu);return false;}
        var chosen=Enumerable.Range(0,5).Select(i=>available[i%available.Count]).OrderBy(_=>rng.Next()).ToArray();
        for(int i=0;i<5;i++)
        {
            var f=chosen[i];var candidates=exposed.Where(p=>p.family==f).ToArray();var source=candidates[rng.Next(candidates.Length)];var candidate=new SpawnPoint{family=source.family,position=source.position,rotation=source.rotation};
            if(sim){if(f==Family.Floor)candidate.position.y+=.48f;candidate.position.x+=((float)rng.NextDouble()-.5f)*.16f;if(f==Family.Wall)candidate.position.y+=((float)rng.NextDouble()-.5f)*.24f;}
            Vector3 position=ResolveVisibleTargetPosition(candidate);
            TargetStyle[] drillStyles={TargetStyle.PaperSilhouette,TargetStyle.MovingPlate,TargetStyle.SteelPopper,TargetStyle.ArmoredCore,TargetStyle.PopUp};
            var target=CreateTarget(f,position,precision&&i==3,drillStyles[i]);target.root.transform.rotation=candidate.rotation==Quaternion.identity?Quaternion.LookRotation(eye.transform.position-position,Vector3.up):candidate.rotation;
            target.home=position;target.revealFrom=GetStowedTargetPosition(position,f);
            target.visibleAt=Time.time+i*((timeAttack?1.55f:precision?2.6f:5.4f)+.35f);target.hideAt=timeAttack?3.7f:precision?2.6f:5.4f;
            target.active=false;if(target.collider)target.collider.enabled=false;target.root.transform.position=target.revealFrom;target.root.SetActive(false);
        }
        if(precision){var f=available[rng.Next(available.Count)];var source=exposed.First(x=>x.family==f);var candidate=new SpawnPoint{family=f,position=source.position+new Vector3(.22f,f==Family.Floor&&sim?.48f:0,.03f)};var p=ResolveVisibleTargetPosition(candidate);var decoy=CreateTarget(f,p,true);decoy.root.transform.rotation=Quaternion.LookRotation(eye.transform.position-p,Vector3.up);decoy.visibleAt=Time.time;decoy.hideAt=2.6f;decoy.home=p;decoy.revealFrom=GetStowedTargetPosition(p,f);decoy.active=false;if(decoy.collider)decoy.collider.enabled=false;decoy.root.transform.position=decoy.revealFrom;decoy.root.SetActive(false);}
        Log("sequence",$"seed={seed} families={string.Join(",",chosen)} count={targets.Count}");
        return true;
    }

    bool HasUsefulExposure(SpawnPoint candidate)
    {
        Vector3 p=ResolveVisibleTargetPosition(candidate),ray=p-eye.transform.position;float distance=ray.magnitude;
        return distance>.8f&&distance<12f&&!Physics.Raycast(eye.transform.position,ray/distance,out _,distance-.025f,1<<OccluderLayer,QueryTriggerInteraction.Ignore);
    }

    Vector3 GetStowedTargetPosition(Vector3 position,Family family)
    {
        Vector3 away=(position-eye.transform.position).normalized;
        return family==Family.Floor?position+Vector3.down*.36f:position+away*(family==Family.Wall?.24f:.3f)+Vector3.down*(family==Family.Furniture?.08f:0);
    }

    TargetData CreateTarget(Family family,Vector3 position,bool decoy,TargetStyle requestedStyle=TargetStyle.PaperSilhouette)
    {
        var root=new GameObject(decoy?"Señuelo mecánico":"Diana mecánica "+family);root.transform.position=position;root.layer=TargetLayer;roomObjects.Add(root);
        var visualRoot=new GameObject("Pivote articulado de presentación").transform;visualRoot.SetParent(root.transform,false);visualRoot.localPosition=new Vector3(0,-.62f,0);
        var style=decoy?TargetStyle.HolographicOrb:requestedStyle;
        Collider c;
        if(style==TargetStyle.PaperSilhouette)
        {
            var body=root.AddComponent<CapsuleCollider>();body.direction=1;body.height=.88f;body.radius=.18f;body.center=new Vector3(0,-.08f,0);c=body;
        }
        else
        {
            var body=root.AddComponent<SphereCollider>();body.radius=.25f;body.center=new Vector3(0,-.08f,0);c=body;
            var plate=GameObject.CreatePrimitive(PrimitiveType.Cylinder);plate.name="Placa circular sin soporte rectangular";Destroy(plate.GetComponent<Collider>());plate.transform.SetParent(visualRoot,false);plate.transform.localPosition=new Vector3(0,.54f,-.018f);plate.transform.localRotation=Quaternion.Euler(90,0,0);plate.transform.localScale=new Vector3(.48f,.035f,.48f);plate.GetComponent<Renderer>().sharedMaterial=Mat(style==TargetStyle.ArmoredCore?new Color(.22f,.25f,.28f):new Color(.16f,.22f,.25f),false);plate.layer=TargetLayer;
        }
        var face=GameObject.CreatePrimitive(PrimitiveType.Quad);face.name=style==TargetStyle.PaperSilhouette?"Silueta alpha sin marco":"Anillos de puntuación alpha";Destroy(face.GetComponent<Collider>());face.transform.SetParent(visualRoot,false);face.transform.localPosition=new Vector3(0,.54f,.006f);face.transform.localRotation=Quaternion.identity;face.transform.localScale=style==TargetStyle.PaperSilhouette?new Vector3(.58f,.91f,1):new Vector3(.57f,.82f,1);face.GetComponent<Renderer>().sharedMaterial=decoy?decoyMaterials[style]:targetMaterials[style];face.layer=TargetLayer;
        GameObject shell=null;
        if(style==TargetStyle.ArmoredCore)
        {
            shell=GameObject.CreatePrimitive(PrimitiveType.Cylinder);shell.name="Blindaje abatible · primer impacto";Destroy(shell.GetComponent<Collider>());shell.transform.SetParent(visualRoot,false);shell.transform.localPosition=new Vector3(0,.54f,.035f);shell.transform.localRotation=Quaternion.Euler(90,0,0);shell.transform.localScale=new Vector3(.53f,.026f,.53f);shell.GetComponent<Renderer>().sharedMaterial=Mat(new Color(.34f,.39f,.42f),false);shell.layer=TargetLayer;
        }
        var data=new TargetData{root=root,collider=c,family=family,decoy=decoy,home=position,visualRoot=visualRoot,faceRenderer=face.GetComponent<Renderer>(),style=style,armorShell=shell};
        var marker=root.AddComponent<TargetMarker>();marker.data=data;targets.Add(data);if(!sim)DecorateTarget(data);return data;
    }
    void ClearTargets(){foreach(var t in targets){if(t.root)Destroy(t.root);if(t.telegraphRing)Destroy(t.telegraphRing);}targets.Clear();stringStartAt=0;}

    void FirePulse()
    {
        if((mode!=Mode.Round&&mode!=Mode.Precision&&mode!=Mode.TimeAttack&&mode!=Mode.Practice)||weaponMode!=WeaponMode.Rifle||shotCooldown>0)return;
        if(!sim&&(!scanValid||roomRevision!=frozenRevision)){Log("input_discarded","room_revision");return;}
        shotCooldown=.25f;TriggerWeaponRecoil();var ray=GetAimRay();
        bool found=Physics.Raycast(ray,out var hit,12,(1<<OccluderLayer)|(1<<TargetLayer),QueryTriggerInteraction.Ignore);
        var marker=found&&hit.collider.gameObject.layer==TargetLayer?hit.collider.GetComponentInParent<TargetMarker>():null;
        Play(shotTone,options.effectsVolume);
        DrawPulse(ray,found?hit.point:ray.GetPoint(8f));
        if(marker&&marker.data.isRange)
        {
            if(mode!=Mode.Practice)attempts++;
            if(!RangeHit(marker.data,hit.point,ray.direction)){misses++;streak=0;}
            if(found)SpawnFx(hit.point,new Color(1f,.9f,.6f,.9f),.08f,.02f,.1f,Vector3.zero);
            return;
        }
        if(marker&&marker.data.active&&marker.data.windowOpen&&marker.data.style==TargetStyle.ArmoredCore)
        {
            var armored=marker.data;
            if(!armored.armorOpened){armored.armorOpened=true;if(armored.armorShell)armored.armorShell.SetActive(false);status="Blindaje abatido · apunta al núcleo central.";if(mode!=Mode.Practice)attempts++;Play(blockedTone,options.effectsVolume*.55f);Log("armor_opened","core exposed");return;}
            Vector3 local=armored.root.transform.InverseTransformPoint(hit.point);
            if(Vector2.Distance(new Vector2(local.x,local.y),new Vector2(0,-.08f))>.085f)
            {
                status="Blindaje abierto · el núcleo central es la única zona puntuable.";
                if(mode!=Mode.Practice){attempts++;misses++;streak=0;Log("armor_miss",$"point={local}");}
                return;
            }
        }
        if(mode==Mode.Practice)
        {
            if(found&&hit.collider.gameObject.layer==OccluderLayer){SpawnImpactMark(hit.collider,hit.point,hit.normal,.13f);CreatePulseBurst(hit.point+hit.normal*.012f,new Color(.18f,.84f,1f),hit.normal);status="Pulso bloqueado · marca añadida y eco propagado por la superficie.";Play(blockedTone,options.effectsVolume);}
            else if(marker&&marker.data.active&&marker.data.windowOpen){ReactToTarget(marker.data);marker.data.practiceResetPending=true;marker.data.practiceResetAt=Time.time+(marker.data.style==TargetStyle.PaperSilhouette?4.05f:marker.data.style==TargetStyle.SteelPopper||marker.data.style==TargetStyle.ArmoredCore?1.55f:.75f);status="Impacto confirmado · reacción de la diana; lista para repetir.";}
            else status=found?"Pulso sin impacto puntuable.":"Fallo · el pulso no alcanzó una diana.";
            Log("practice_pulse",$"{status} hit={(found?hit.collider.name:"none")} point={(found?hit.point.ToString():"none")} aim={ray.direction}");return;
        }
        attempts++;
        if(found&&hit.collider.gameObject.layer==OccluderLayer){blocked++;streak=0;status="Pulso bloqueado · marca añadida y eco propagado por la superficie.";Play(blockedTone,options.effectsVolume);SpawnImpactMark(hit.collider,hit.point,hit.normal,.13f);if(!sim)SpawnRubble(hit.point,hit.normal,options.reduceEffects?1:3,.022f);CreatePulseBurst(hit.point+hit.normal*.012f,new Color(.18f,.84f,1f),hit.normal);Log("pulse_blocked",$"object={hit.collider.name} attempts={attempts} mark=created echo=created");return;}
        if(marker&&marker.data.active&&marker.data.windowOpen)
        {
            var d=marker.data;ReactToTarget(d);d.scored=true;d.resolved=true;spawnIndex++;streak++;hits++;bestStreak=Mathf.Max(bestStreak,streak);
            if(d.decoy){decoys++;hits--;misses++;status="Señuelo marcado · sin acierto.";streak=0;Log("decoy",$"attempt={attempts} reaction={d.style}");}
            else {status="Diana marcada.";Play(hitTone,options.effectsVolume);Log("hit",$"family={d.family} style={d.style} attempt={attempts} streak={streak}");}
            if(targets.Where(x=>!x.decoy).All(x=>x.resolved)){AdvanceSequenceOrFinish();}
            return;
        }
        misses++;streak=0;status="Fallo · conserva la referencia de la retícula.";Log("miss",$"attempt={attempts} occluded={found}");
    }

    void ReactToTarget(TargetData d)
    {
        d.active=false;d.reacting=true;d.reactionStarted=Time.time;d.debrisSpawned=false;
        if(d.collider)d.collider.enabled=false;
    }

    void DrawPulse(Ray ray,Vector3 endpoint)
    {
        pulseTrace.SetPosition(0,ray.origin);pulseTrace.SetPosition(1,endpoint);pulseTrace.enabled=true;pulseTraceUntil=Time.time+.075f;
        if(muzzleFlash){muzzleFlash.transform.localScale=Vector3.one*(options.reduceEffects?.022f:UnityEngine.Random.Range(.034f,.052f));muzzleFlash.SetActive(true);muzzleFlashUntil=Time.time+(options.reduceEffects?.03f:.055f);}
    }

    void SpawnImpactMark(Collider surface,Vector3 point,Vector3 normal,float size)
    {
        if(!surface||!impactMaterial)return;var mark=GameObject.CreatePrimitive(PrimitiveType.Quad);mark.name="Marca ficticia de pulso · sesión";Destroy(mark.GetComponent<Collider>());mark.layer=0;
        mark.transform.position=point+normal*.006f;Vector3 up=Mathf.Abs(Vector3.Dot(normal,Vector3.up))>.94f?Vector3.forward:Vector3.up;mark.transform.rotation=Quaternion.LookRotation(-normal,up);mark.transform.localScale=Vector3.one*size;mark.GetComponent<Renderer>().sharedMaterial=impactMaterial;
        mark.transform.SetParent(surface.transform,true);impactMarks.Add(mark);while(impactMarks.Count>18){var oldest=impactMarks[0];impactMarks.RemoveAt(0);if(oldest)Destroy(oldest);}
    }

    void ClearImpactMarks(){foreach(var mark in impactMarks)if(mark)Destroy(mark);impactMarks.Clear();ClearAllDamage();Log("impact_marks_cleared","count=0");}

    void StartRoomRelay()
    {
        ClearRelayGates();
        var candidates=spawnPoints.Where(HasUsefulExposure).OrderBy(p=>Vector3.Distance(eye.transform.position,p.position)).ToList();
        if(candidates.Count<2){status="El relevo necesita dos o más superficies visibles en el mapa de la sala.";return;}
        var chosen=new List<SpawnPoint>();
        foreach(var family in candidates.Select(p=>p.family).Distinct())
        {var pick=candidates.FirstOrDefault(p=>p.family==family);if(pick!=null&&chosen.Count<3)chosen.Add(pick);}
        foreach(var p in candidates)if(chosen.Count<3&&!chosen.Contains(p))chosen.Add(p);
        if(chosen.Count==2)chosen.Add(chosen[0]);
        chosen=chosen.OrderBy(p=>Vector3.Distance(eye.transform.position,p.position)).ToList();
        for(int i=0;i<3;i++)
        {
            var source=chosen[i%chosen.Count];Vector3 p=ResolveVisibleTargetPosition(source);
            Vector3 toward=(eye.transform.position-p).normalized;p+=toward*.34f;
            int repeated=chosen.Take(i).Count(previous=>ReferenceEquals(previous,source));
            if(repeated>0){var lateral=Vector3.Cross(Vector3.up,toward);if(lateral.sqrMagnitude<.01f)lateral=Vector3.right;p+=lateral.normalized*(.48f*repeated);}
            if(source.family==Family.Floor)p.y=Mathf.Max(p.y,eye.transform.position.y-.75f);
            var gate=new GameObject("Aro de relevo espacial "+(i+1));gate.transform.SetPositionAndRotation(p,Quaternion.LookRotation(toward,Vector3.up));
            var trigger=gate.AddComponent<SphereCollider>();trigger.isTrigger=true;trigger.radius=.38f;
            var behavior=gate.AddComponent<RoomRelayGate>();behavior.owner=this;behavior.index=i;
            var line=gate.AddComponent<LineRenderer>();line.useWorldSpace=false;line.loop=true;line.positionCount=48;line.widthMultiplier=.018f;line.numCapVertices=3;line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;line.receiveShadows=false;
            for(int n=0;n<48;n++){float a=n*Mathf.PI*2/48;line.SetPosition(n,new Vector3(Mathf.Cos(a)*.34f,Mathf.Sin(a)*.34f,0));}
            var mat=Mat(i==0?new Color(.12f,.88f,1):new Color(.12f,.34f,.42f),true);line.sharedMaterial=mat;relayGateMaterials.Add(mat);relayGates.Add(gate);
            var labelObject=new GameObject("Identificador del aro");labelObject.transform.SetParent(gate.transform,false);labelObject.transform.localPosition=new Vector3(0,.43f,-.008f);labelObject.transform.localRotation=Quaternion.Euler(0,180,0);labelObject.transform.localScale=Vector3.one;
            var label=NewText(labelObject,$"ARO {i+1}",new Color(.68f,.95f,1f),.5f,.09f);
            var subObject=new GameObject("Familia de superficie");subObject.transform.SetParent(gate.transform,false);subObject.transform.localPosition=new Vector3(0,-.43f,-.008f);subObject.transform.localRotation=Quaternion.Euler(0,180,0);subObject.transform.localScale=Vector3.one;
            var sub=NewText(subObject,source.family.ToString().ToUpperInvariant(),new Color(.63f,.78f,.84f),.5f,.05f);
        }
        relayProgress=0;relayExpires=Time.time+35f;status="Relevo de sala · sigue los aros numerados por distancia y lanza en orden.";Log("room_relay_start",$"gates={relayGates.Count} room={roomKind}");
    }

    void OnRelayGate(int index,PulseGrenadeBehaviour grenade)
    {
        if(!grenade||!grenade.pinRemoved||Time.time>relayExpires||relayGates.Count==0)return;
        if(index!=relayProgress){status=$"Aro fuera de orden · busca el aro {relayProgress+1}.";Log("room_relay_order_error",$"expected={relayProgress} actual={index}");return;}
        if(index<relayGateMaterials.Count)relayGateMaterials[index].color=new Color(.18f,1,.42f);
        relayProgress++;Play(hitTone,options.spatialVolume);Log("room_relay_gate",$"passed={relayProgress} grenade_bounces={grenade.bounces}");
        if(relayProgress>=relayGates.Count){status=$"Ruta espacial completada · {grenade.bounces} rebotes. ¡Busca la zona y detona!";Log("room_relay_complete",$"bounces={grenade.bounces}");ClearRelayGates();return;}
        if(relayProgress<relayGateMaterials.Count)relayGateMaterials[relayProgress].color=new Color(.12f,.88f,1);
        status=$"RELEVO {relayProgress}/{relayGates.Count} · pasa el siguiente aro y remata en la zona.";
    }

    void ClearRelayGates()
    {
        foreach(var gate in relayGates)if(gate)Destroy(gate);relayGates.Clear();
        foreach(var material in relayGateMaterials)if(material)Destroy(material);relayGateMaterials.Clear();relayProgress=0;relayExpires=0;
    }

    void StartBreachChallenge()
    {
        ClearBreachChallenge();
        var candidates=spawnPoints.Where(HasUsefulExposure).Where(p=>Vector3.Distance(eye.transform.position,p.position)>1.05f&&Vector3.Distance(eye.transform.position,p.position)<5.5f).ToArray();
        if(candidates.Length==0){status="No hay una superficie segura y visible para la zona. Recarga el mapa de sala.";return;}
        var source=candidates[UnityEngine.Random.Range(0,candidates.Length)];breachZonePosition=ResolveVisibleTargetPosition(source);
        Vector3 toward=(eye.transform.position-breachZonePosition).normalized;Vector3 normal=toward;
        if(source.family==Family.Floor){breachZonePosition.y=source.position.y-(sim?.16f:.64f);normal=Vector3.up;}
        breachZonePosition+=normal*.014f;
        Quaternion zoneRotation=source.family==Family.Floor?Quaternion.LookRotation(Vector3.up,Vector3.forward):Quaternion.LookRotation(toward,Vector3.up);
        breachZone=new GameObject("Zona de detonación · anclaje de sala");breachZone.transform.SetPositionAndRotation(breachZonePosition,zoneRotation);roomObjects.Add(breachZone);
        breachZoneMaterial=Mat(new Color(1,.48f,.08f),true);
        for(int ring=0;ring<2;ring++){var go=new GameObject("Perímetro de detonación");go.transform.SetParent(breachZone.transform,false);go.transform.localPosition=new Vector3(0,0,-.006f*ring);var line=go.AddComponent<LineRenderer>();line.useWorldSpace=false;line.loop=true;line.positionCount=48;line.widthMultiplier=ring==0?.018f:.008f;line.sharedMaterial=breachZoneMaterial;line.startColor=line.endColor=new Color(1,.48f,.08f,1);line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;line.receiveShadows=false;float r=ring==0?.52f:.62f;for(int n=0;n<48;n++){float a=n*Mathf.PI*2/48;line.SetPosition(n,new Vector3(Mathf.Cos(a)*r,Mathf.Sin(a)*r,0));}}
        var labelGo=new GameObject("Confirmación de zona");labelGo.transform.SetParent(breachZone.transform,false);labelGo.transform.SetPositionAndRotation(breachZonePosition+Vector3.up*.70f,Quaternion.LookRotation(-toward,Vector3.up));breachZoneLabel=NewText(labelGo,"ZONA DE PULSO",new Color(1,.73f,.3f),.8f,.07f);
        breachExpires=Time.time+40f;Log("breach_zone_start",$"family={source.family} position={breachZonePosition} room_revision={roomRevision}");
        status="ZONA MARCADA · anilla con pellizco cerca de la granada, tira y lánzala al perímetro.";
    }

    void ClearBreachChallenge(){if(breachZone)Destroy(breachZone);breachZone=null;breachZoneLabel=null;if(breachZoneMaterial)Destroy(breachZoneMaterial);breachZoneMaterial=null;breachExpires=0;}

    void ToggleWeapon()
    {
        weaponMode=weaponMode==WeaponMode.Rifle?WeaponMode.Knife:WeaponMode.Rifle;
        if(weapon)weapon.gameObject.SetActive(weaponMode==WeaponMode.Rifle);
        if(weaponMode==WeaponMode.Knife)
        {
            EnsureKnife();
            if(knife&&!knife.stuck&&!knife.thrown){knife.gameObject.SetActive(true);if(sim)HoldKnife(eye.transform.position+eye.transform.forward*.34f-eye.transform.up*.22f,eye.transform.rotation);}
            status=knife&&knife.stuck?"CUCHILLO · clavado en la sala; acércate y cierra el puño sobre el mango.":knife&&knife.thrown?"CUCHILLO · lanzado; recupera el mango para volver a usarlo.":"CUCHILLO · cierra el puño para sujetarlo y ábrelo con impulso para lanzarlo.";
        }
        else status=knife&&knife.stuck?"FUSIL · el cuchillo sigue clavado; vuelve a seleccionarlo para recogerlo.":"FUSIL · listo.";
        Log("weapon_switch",weaponMode.ToString());
    }

    void EnsureKnife()
    {
        if(knife)return;
        var root=new GameObject("Cuchillo arrojadizo · recuperable");root.layer=0;
        var blade=GameObject.CreatePrimitive(PrimitiveType.Cube);blade.name="Hoja de acero satinado";Destroy(blade.GetComponent<Collider>());blade.transform.SetParent(root.transform,false);blade.transform.localPosition=new Vector3(0,0,.12f);blade.transform.localScale=new Vector3(.038f,.012f,.28f);blade.GetComponent<Renderer>().sharedMaterial=Mat(new Color(.48f,.57f,.6f),false);
        var bevel=GameObject.CreatePrimitive(PrimitiveType.Cube);bevel.name="Filo biselado";Destroy(bevel.GetComponent<Collider>());bevel.transform.SetParent(root.transform,false);bevel.transform.localPosition=new Vector3(0,-.008f,.14f);bevel.transform.localScale=new Vector3(.032f,.004f,.2f);bevel.GetComponent<Renderer>().sharedMaterial=Mat(new Color(.72f,.79f,.8f),false);
        var guard=GameObject.CreatePrimitive(PrimitiveType.Cube);guard.name="Guarda transversal";Destroy(guard.GetComponent<Collider>());guard.transform.SetParent(root.transform,false);guard.transform.localPosition=new Vector3(0,0,-.025f);guard.transform.localScale=new Vector3(.075f,.018f,.027f);guard.GetComponent<Renderer>().sharedMaterial=Mat(new Color(.18f,.21f,.22f),false);
        var grip=GameObject.CreatePrimitive(PrimitiveType.Cube);grip.name="Empuñadura antideslizante";Destroy(grip.GetComponent<Collider>());grip.transform.SetParent(root.transform,false);grip.transform.localPosition=new Vector3(0,0,-.105f);grip.transform.localScale=new Vector3(.038f,.032f,.14f);grip.GetComponent<Renderer>().sharedMaterial=Mat(new Color(.055f,.07f,.075f),false);
        for(int i=0;i<4;i++){var ring=GameObject.CreatePrimitive(PrimitiveType.Cylinder);ring.name="Acanalado de agarre";Destroy(ring.GetComponent<Collider>());ring.transform.SetParent(root.transform,false);ring.transform.localPosition=new Vector3(0,0,-.15f+i*.03f);ring.transform.localRotation=Quaternion.Euler(90,0,0);ring.transform.localScale=new Vector3(.04f,.008f,.04f);ring.GetComponent<Renderer>().sharedMaterial=Mat(new Color(.22f,.26f,.27f),false);}
        var collider=root.AddComponent<CapsuleCollider>();collider.direction=2;collider.center=new Vector3(0,0,.015f);collider.height=.38f;collider.radius=.025f;
        var body=root.AddComponent<Rigidbody>();body.mass=.34f;body.linearDamping=.025f;body.angularDamping=.08f;body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;body.interpolation=RigidbodyInterpolation.Interpolate;
        knife=root.AddComponent<ThrowableKnifeBehaviour>();knife.owner=this;knife.body=body;knife.bladeCollider=collider;knife.gameObject.SetActive(false);
    }

    void HoldKnife(Vector3 position,Quaternion rotation)
    {
        if(!knife)return;
        knife.gameObject.SetActive(true);knife.thrown=false;knife.stuck=false;knife.body.isKinematic=true;knife.bladeCollider.enabled=false;
        knife.transform.SetParent(null);knife.transform.SetPositionAndRotation(position+rotation*new Vector3(0,-.035f,.055f),rotation*Quaternion.Euler(0,0,0));
    }

    void SampleKnifePose(Vector3 position)
    {
        knifePositions.Enqueue(position);knifeTimes.Enqueue(Time.time);
        while(knifeTimes.Count>0&&Time.time-knifeTimes.Peek()>.14f){knifeTimes.Dequeue();knifePositions.Dequeue();}
    }

    void ThrowKnife(Ray aim)
    {
        EnsureKnife();
        if(knife.stuck){status="El cuchillo está clavado · acércate y pellizca su mango para recuperarlo.";return;}
        if(knife.thrown){status="Cuchillo en vuelo · recupera el mango antes de volver a lanzarlo.";return;}
        if(sim)HoldKnife(eye.transform.position+eye.transform.forward*.34f-eye.transform.up*.22f,eye.transform.rotation);
        knife.thrown=true;knife.stuck=false;knifePickupCooldown=.42f;knife.transform.SetParent(null);knife.bladeCollider.enabled=true;knife.body.isKinematic=false;
        Vector3 velocity=aim.direction*4.4f;
        if(!sim&&knifePositions.Count>1){Vector3[] points=knifePositions.ToArray();float[] times=knifeTimes.ToArray();float elapsed=times[times.Length-1]-times[0];if(elapsed>.025f){Vector3 handVelocity=(points[points.Length-1]-points[0])/elapsed;velocity=Vector3.ClampMagnitude(handVelocity,10.5f);if(velocity.magnitude<2.8f)velocity=aim.direction*3.2f;else velocity=Vector3.Lerp(velocity,aim.direction*velocity.magnitude,.24f);}}
        knife.body.linearVelocity=velocity;knife.body.angularVelocity=knife.transform.up*24f;Play(shotTone,options.effectsVolume*.7f);status="CUCHILLO LANZADO · sigue su trayectoria y recupera el mango.";Log("knife_throw",$"velocity={velocity} aim={aim.direction}");knifePositions.Clear();knifeTimes.Clear();
    }

    void OnKnifeCollision(ThrowableKnifeBehaviour thrown,Collision collision)
    {
        if(!thrown||!thrown.thrown||thrown.stuck)return;
        ContactPoint contact=collision.contactCount>0?collision.GetContact(0):default;Vector3 point=collision.contactCount>0?contact.point:thrown.transform.position;Vector3 normal=collision.contactCount>0?contact.normal:-thrown.body.linearVelocity.normalized;
        var marker=collision.collider.gameObject.layer==TargetLayer?collision.collider.GetComponentInParent<TargetMarker>():null;
        if(marker&&marker.data!=null)ScoreKnifeTarget(marker.data,point);
        else if(mode==Mode.Round||mode==Mode.Precision||mode==Mode.TimeAttack){attempts++;misses++;streak=0;status="Cuchillo clavado en la sala · fallo. Acércate al mango para recuperarlo.";Log("knife_miss",$"surface={collision.collider.name} point={point}");}
        thrown.stuck=true;thrown.thrown=false;thrown.body.linearVelocity=Vector3.zero;thrown.body.angularVelocity=Vector3.zero;thrown.body.isKinematic=true;thrown.transform.SetParent(null);thrown.transform.SetPositionAndRotation(point+normal*.012f,Quaternion.LookRotation(-normal,thrown.transform.up));thrown.bladeCollider.enabled=false;knifePickupCooldown=.35f;
    }

    void ScoreKnifeTarget(TargetData d,Vector3 point)
    {
        if(d.isRange){attempts++;if(!RangeHit(d,point,(point-eye.transform.position).normalized)){misses++;streak=0;}return;}
        if(!d.active||!d.windowOpen||d.resolved){if(mode!=Mode.Practice){attempts++;misses++;streak=0;}status="El cuchillo golpeó una placa fuera de ventana · queda clavado.";return;}
        attempts++;
        if(d.style==TargetStyle.ArmoredCore&&!d.armorOpened){d.armorOpened=true;if(d.armorShell)d.armorShell.SetActive(false);status="Blindaje abatido por el cuchillo · núcleo expuesto; cuchillo clavado.";Play(blockedTone,options.effectsVolume*.55f);Log("knife_armor_opened","core exposed");return;}
        if(d.style==TargetStyle.ArmoredCore){Vector3 local=d.root.transform.InverseTransformPoint(point);if(Vector2.Distance(new Vector2(local.x,local.y),new Vector2(0,-.08f))>.085f){misses++;streak=0;status="Impacto fuera del núcleo · cuchillo clavado.";return;}}
        ReactToTarget(d);d.scored=true;d.resolved=true;spawnIndex++;streak++;hits++;bestStreak=Mathf.Max(bestStreak,streak);
        if(d.decoy){decoys++;hits--;misses++;streak=0;status="Señuelo golpeado · sin acierto. Recupera el cuchillo.";}else{status="¡Impacto con cuchillo! · recupera el mango para continuar.";Play(hitTone,options.effectsVolume);}
        Log("knife_hit",$"style={d.style} attempt={attempts} streak={streak}");
        if(mode!=Mode.Practice&&targets.Where(x=>!x.decoy).All(x=>x.resolved))AdvanceSequenceOrFinish();
    }

    void PickupKnife(Vector3 position,Quaternion rotation)
    {
        if(!knife||!knife.stuck)return;
        knifePickupCooldown=.35f;knife.stuck=false;knife.thrown=false;knife.gameObject.SetActive(true);weaponMode=WeaponMode.Knife;if(weapon)weapon.gameObject.SetActive(false);HoldKnife(position,rotation);status="Cuchillo recuperado · pellizca para lanzarlo otra vez.";Log("knife_recovered",$"position={position}");
    }

    void SpawnGrenade(bool throwImmediately)
    {
        if(!eye||grenades.Count(g=>g&&!g.detonated)>=2){status="Ya hay dos granadas activas en la sala.";return;}
        if(!breachZone)StartBreachChallenge();if(!breachZone)return;
        if(breachZoneLabel){breachZoneLabel.text="ZONA DE PULSO";breachZoneLabel.color=new Color(1,.73f,.3f);}if(breachZoneMaterial){breachZoneMaterial.color=new Color(1,.48f,.08f);if(breachZoneMaterial.HasProperty("_EmissionColor"))breachZoneMaterial.SetColor("_EmissionColor",new Color(1,.48f,.08f)*1.5f);}
        Vector3 position=eye.transform.position+eye.transform.forward*.46f+eye.transform.up*-.14f;
        if(Physics.Raycast(eye.transform.position,eye.transform.forward,out var obstruction,.58f,1<<OccluderLayer,QueryTriggerInteraction.Ignore))position=obstruction.point+obstruction.normal*.12f;
        var root=new GameObject("Granada de pulso · entrenamiento MR");root.layer=0;root.transform.SetPositionAndRotation(position,Quaternion.LookRotation(eye.transform.forward,eye.transform.up));
        var shell=GameObject.CreatePrimitive(PrimitiveType.Capsule);shell.name="Cuerpo estriado de polímero";Destroy(shell.GetComponent<Collider>());shell.transform.SetParent(root.transform,false);shell.transform.localScale=new Vector3(.075f,.085f,.075f);shell.GetComponent<Renderer>().sharedMaterial=Mat(new Color(.12f,.19f,.15f));
        var cap=GameObject.CreatePrimitive(PrimitiveType.Cylinder);cap.name="Tapón de ignición";Destroy(cap.GetComponent<Collider>());cap.transform.SetParent(root.transform,false);cap.transform.localPosition=new Vector3(0,.081f,0);cap.transform.localScale=new Vector3(.042f,.012f,.042f);cap.GetComponent<Renderer>().sharedMaterial=Mat(new Color(.28f,.31f,.25f),true);
        for(int i=0;i<5;i++){var rib=GameObject.CreatePrimitive(PrimitiveType.Cylinder);rib.name="Aleta antideslizante";Destroy(rib.GetComponent<Collider>());rib.transform.SetParent(root.transform,false);rib.transform.localPosition=new Vector3(0,-.055f+i*.027f,0);rib.transform.localScale=new Vector3(.082f,.006f,.082f);rib.GetComponent<Renderer>().sharedMaterial=Mat(new Color(.20f,.27f,.20f));}
        var lever=GameObject.CreatePrimitive(PrimitiveType.Cube);lever.name="Palanca de seguridad";Destroy(lever.GetComponent<Collider>());lever.transform.SetParent(root.transform,false);lever.transform.localPosition=new Vector3(.043f,.025f,0);lever.transform.localScale=new Vector3(.012f,.13f,.016f);lever.GetComponent<Renderer>().sharedMaterial=Mat(new Color(.34f,.37f,.32f),true);
        var ringGo=new GameObject("Anilla de extracción · pellizcar y tirar");ringGo.transform.SetParent(root.transform,false);ringGo.transform.localPosition=new Vector3(.064f,.064f,0);var ring=ringGo.AddComponent<LineRenderer>();ring.useWorldSpace=false;ring.loop=true;ring.positionCount=28;ring.widthMultiplier=.006f;ring.sharedMaterial=Mat(new Color(.86f,.78f,.52f),true);ring.startColor=ring.endColor=new Color(.95f,.84f,.55f);for(int i=0;i<28;i++){float a=i*Mathf.PI*2/28;ring.SetPosition(i,new Vector3(Mathf.Cos(a)*.022f,Mathf.Sin(a)*.022f,0));}
        var led=GameObject.CreatePrimitive(PrimitiveType.Sphere);led.name="Indicador de espoleta";Destroy(led.GetComponent<Collider>());led.transform.SetParent(root.transform,false);led.transform.localPosition=new Vector3(0,.105f,0);led.transform.localScale=Vector3.one*.014f;led.GetComponent<Renderer>().sharedMaterial=Mat(new Color(.14f,.45f,.13f),true);
        var collider=root.AddComponent<CapsuleCollider>();collider.direction=1;collider.radius=.04f;collider.height=.18f;
        if(!grenadePhysicsMaterial)grenadePhysicsMaterial=new PhysicsMaterial("Carcasa amortiguada de entrenamiento"){dynamicFriction=.34f,staticFriction=.48f,bounciness=.38f,bounceCombine=PhysicsMaterialCombine.Average,frictionCombine=PhysicsMaterialCombine.Average};collider.material=grenadePhysicsMaterial;
        var body=root.AddComponent<Rigidbody>();body.mass=.42f;body.linearDamping=.08f;body.angularDamping=.16f;body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;body.interpolation=RigidbodyInterpolation.Interpolate;
        var trail=root.AddComponent<TrailRenderer>();trail.name="Estela de pulso";trail.time=.42f;trail.startWidth=.027f;trail.endWidth=.002f;trail.minVertexDistance=.018f;trail.numCapVertices=4;trail.sharedMaterial=Mat(new Color(.2f,.78f,.66f),true);trail.startColor=new Color(.3f,1,.73f,.75f);trail.endColor=new Color(.3f,1,.73f,0);trail.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;trail.receiveShadows=false;
        var behaviour=root.AddComponent<PulseGrenadeBehaviour>();behaviour.owner=this;behaviour.body=body;behaviour.pinRing=ringGo.transform;behaviour.lever=lever.transform;behaviour.bornAt=Time.time;grenades.Add(behaviour);
        if(throwImmediately){PullGrenadePin(behaviour);body.linearVelocity=eye.transform.forward*5.8f+eye.transform.up*1.5f;body.angularVelocity=UnityEngine.Random.insideUnitSphere*7f;status="ANILLA FUERA · pulso lanzado · detona en 3,2 s.";Log("grenade_direct_launch","desktop_simulation");}
        else status="Granada lista · mano secundaria pellizca para sujetar; mano dominante pellizca junto al aro y tira.";
        Log("grenade_spawn",$"room_revision={roomRevision} zone={breachZonePosition} immediate={throwImmediately}");
    }

    PulseGrenadeBehaviour FindNearbyGrenade(Vector3 position,float radius)=>grenades.Where(g=>g&&g.body&&!g.held&&!g.detonated).OrderBy(g=>Vector3.Distance(g.transform.position,position)).FirstOrDefault(g=>Vector3.Distance(g.transform.position,position)<=radius);

    void GrabGrenade(PulseGrenadeBehaviour grenade){if(!grenade||!grenade.body)return;grabbedGrenade=grenade;grenade.held=true;grenade.body.isKinematic=true;grenade.body.linearVelocity=Vector3.zero;grenade.body.angularVelocity=Vector3.zero;throwPositions.Clear();throwTimes.Clear();Log("grenade_grab","support_hand");}

    void FollowHeldGrenade(Pose wrist){if(!grabbedGrenade||!grabbedGrenade.body)return;Vector3 p=wrist.position+wrist.rotation*Vector3.forward*.09f;grabbedGrenade.body.position=p;grabbedGrenade.body.rotation=wrist.rotation;grabbedGrenade.transform.SetPositionAndRotation(p,wrist.rotation);}

    void UpdatePinPull(bool pinching,Pose wrist,float dt)
    {
        if(!grabbedGrenade||grabbedGrenade.pinRemoved)return;
        if(pinching&&Vector3.Distance(wrist.position,grabbedGrenade.transform.position)<.31f)
        {
            if(!grenadePinPulling){grenadePinPulling=true;pinPullStart=wrist.position;pinPullDirection=(wrist.position-grabbedGrenade.transform.position).normalized;grenadePinSince=Time.time;status="Anilla agarrada · tira hacia fuera para armar.";}
            else if(Time.time-grenadePinSince>.12f&&Vector3.Dot(wrist.position-pinPullStart,pinPullDirection)>.085f&&Vector3.Distance(wrist.position,pinPullStart)>.105f)PullGrenadePin(grabbedGrenade);
        }
        else if(!pinching)grenadePinPulling=false;
    }

    void PullGrenadePin(PulseGrenadeBehaviour grenade)
    {
        if(!grenade||grenade.pinRemoved)return;grenade.pinRemoved=true;grenade.armedAt=Time.time;grenadePinPulling=false;
        if(grenade.pinRing){Vector3 p=grenade.pinRing.position;var pin=GameObject.CreatePrimitive(PrimitiveType.Cylinder);pin.name="Anilla extraída";Destroy(pin.GetComponent<Collider>());pin.transform.position=p;pin.transform.localScale=new Vector3(.006f,.002f,.006f);pin.GetComponent<Renderer>().sharedMaterial=Mat(new Color(.86f,.78f,.52f),true);var rb=pin.AddComponent<Rigidbody>();rb.mass=.008f;rb.linearVelocity=UnityEngine.Random.onUnitSphere*.5f;Destroy(pin,3f);Destroy(grenade.pinRing.gameObject);grenade.pinRing=null;}
        Play(pinTone,options.effectsVolume);Play(armTone,options.spatialVolume);status="ANILLA EXTRAÍDA · lánzala a la zona marcada antes de que acabe la espoleta.";Log("grenade_armed","pin_pulled fuse=3.2");
    }

    void SampleThrowPose(Vector3 position)
    {
        throwPositions.Enqueue(position);throwTimes.Enqueue(Time.time);while(throwTimes.Count>12){throwPositions.Dequeue();throwTimes.Dequeue();}
        while(throwTimes.Count>2&&Time.time-throwTimes.Peek()>.18f){throwPositions.Dequeue();throwTimes.Dequeue();}
    }

    void ReleaseHeldGrenade(bool throwIt)
    {
        if(!grabbedGrenade)return;var grenade=grabbedGrenade;grabbedGrenade=null;grenade.held=false;grenade.body.isKinematic=false;
        Vector3 velocity=Vector3.zero;
        if(throwIt&&throwTimes.Count>=2)
        {
            float duration=Mathf.Max(.035f,throwTimes.Last()-throwTimes.Peek());velocity=(throwPositions.Last()-throwPositions.Peek())/duration;
            velocity=Vector3.ClampMagnitude(velocity,10f);
        }
        if(throwIt&&grenade.pinRemoved&&velocity.sqrMagnitude<.3f)velocity=handAim.direction*3.2f;
        grenade.body.linearVelocity=velocity;grenade.body.angularVelocity=throwIt?UnityEngine.Random.insideUnitSphere*7f:Vector3.zero;
        if(throwIt&&grenade.pinRemoved&&grenade.lever)grenade.lever.localRotation=Quaternion.Euler(0,0,78);
        status=grenade.pinRemoved?"Granada lanzada · sigue la espoleta y confirma la zona con el destello.":"Granada segura · vuelve a pellizcarla para seguir manipulándola.";
        Log(throwIt?"grenade_throw":"grenade_drop",$"velocity={velocity} samples={throwTimes.Count} armed={grenade.pinRemoved}");throwPositions.Clear();throwTimes.Clear();
    }

    void OnGrenadeCollision(PulseGrenadeBehaviour grenade,Collision collision)
    {
        if(!grenade||grenade.held||collision.contactCount==0)return;grenade.bounces++;var contact=collision.GetContact(0);
        if(collision.collider.gameObject.layer==OccluderLayer)SpawnImpactMark(collision.collider,contact.point,contact.normal,.14f);
        if(grenade.bounces<=5){Play(blockedTone,options.effectsVolume*.38f);Log("grenade_bounce",$"count={grenade.bounces} surface={collision.collider.name} speed={collision.relativeVelocity.magnitude:F2}");}
    }

    void DetonateGrenade(PulseGrenadeBehaviour grenade)
    {
        if(!grenade||grenade.detonated)return;grenade.detonated=true;Vector3 point=grenade.transform.position;float distance=breachZone?Vector3.Distance(point,breachZonePosition):99f;bool success=distance<=.64f;
        var color=success?new Color(.2f,1,.62f):new Color(1,.22f,.08f);CreatePulseBurst(point,color);
        if(breachZoneMaterial){var feedback=success?new Color(.15f,1,.38f):new Color(1,.18f,.06f);breachZoneMaterial.color=feedback;if(breachZoneMaterial.HasProperty("_EmissionColor"))breachZoneMaterial.SetColor("_EmissionColor",feedback*1.5f);}
        if(breachZoneLabel){breachZoneLabel.text=success?"ZONA CONFIRMADA":"FUERA DE ZONA";breachZoneLabel.color=success?new Color(.22f,1,.48f):new Color(1,.26f,.12f);}
        Play(success?detonateTone:blockedTone,options.spatialVolume);status=success?$"ZONA CONFIRMADA · pulso dentro del área · {distance:F1} m.":$"FUERA DE ZONA · {distance:F1} m del perímetro · prueba otra trayectoria.";
        Log("grenade_detonate",$"result={(success?"zone_hit":"zone_miss")} distance={distance:F2} bounces={grenade.bounces} room_revision={roomRevision}");
        ExplosionFx(point);ScorchSurfaces(point);CraterSurfaces(point);BlastTargets(point);PassthroughFlash(Mathf.Clamp01(1.3f-Vector3.Distance(point,eye.transform.position)/4f));
        if(grabbedGrenade==grenade)grabbedGrenade=null;grenades.Remove(grenade);Destroy(grenade.gameObject,.12f);
    }

    void CreatePulseBurst(Vector3 position,Color color,Vector3? surfaceNormal=null)
    {
        var root=new GameObject(surfaceNormal.HasValue?"Eco de impacto · onda sobre superficie":"Anillo de pulso · feedback de detonación");root.transform.position=position;Vector3 facing=surfaceNormal.HasValue?surfaceNormal.Value.normalized:(eye.transform.position-position).normalized;Vector3 up=Mathf.Abs(Vector3.Dot(facing,Vector3.up))>.92f?Vector3.forward:Vector3.up;root.transform.rotation=Quaternion.LookRotation(facing,up);
        var mat=new Material(Shader.Find("Sprites/Default")){color=color};var effect=root.AddComponent<PulseBurstBehaviour>();effect.owner=this;effect.color=color;effect.material=mat;effect.startedAt=Time.time;effect.rings=new LineRenderer[3];
        for(int r=0;r<3;r++){var ring=new GameObject("Onda de confirmación");ring.transform.SetParent(root.transform,false);ring.transform.localPosition=new Vector3(0,0,-r*.006f);var line=ring.AddComponent<LineRenderer>();line.useWorldSpace=false;line.loop=true;line.positionCount=48;line.widthMultiplier=.016f;line.sharedMaterial=mat;line.startColor=line.endColor=color;line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;line.receiveShadows=false;effect.rings[r]=line;}
        pulseBursts.Add(effect);
    }

    void UpdateRoomInteractions()
    {
        if(relayGates.Count>0&&Time.time>relayExpires){ClearRelayGates();status="El relevo de granada se ha cerrado.";Log("room_relay_timeout","expired");}
        if(breachZone&&Time.time>breachExpires){ClearBreachChallenge();if(grenades.Count==0)status="La zona de pulso ha caducado.";Log("breach_zone_timeout","expired");}
        for(int i=grenades.Count-1;i>=0;i--){var grenade=grenades[i];if(!grenade){grenades.RemoveAt(i);continue;}if(grenade.pinRemoved&&!grenade.detonated&&Time.time-grenade.armedAt>=3.2f)DetonateGrenade(grenade);else if(grenade.pinRemoved&&grenade.transform.childCount>0){var led=grenade.transform.Find("Indicador de espoleta");if(led){float phase=Mathf.PingPong(Time.time*5.5f,1);var renderer=led.GetComponent<Renderer>();if(renderer)renderer.sharedMaterial.color=Color.Lerp(new Color(.22f,.8f,.14f),new Color(1,.08f,.015f),phase);}}}
        looseDebris.RemoveAll(x=>!x);impactMarks.RemoveAll(x=>!x);pulseBursts.RemoveAll(x=>!x);scorchMarks.RemoveAll(x=>!x);UpdateEmbers();
    }

    void FinishRound(){if(mode==Mode.Results)return;ChangeMode(Mode.Results);status=$"Ronda terminada · {score} puntos · {hits} impactos de {attempts} disparos · sin batir {omitted}";Log("round_end",$"attempts={attempts} hits={hits} misses={misses} blocked={blocked} omitted={omitted} decoys={decoys} bestStreak={bestStreak}");}
    void PracticeAction()
    {
        string[] steps={"Agarre","Apoyo","Óptica","Pulso","Bloqueo","Acierto y fallo"};int i=Array.IndexOf(steps,practiceStep);practiceDone.Add(practiceStep);practiceStep=steps[(i+1)%steps.Length];status=$"Práctica: {practiceStep}. Pulsa Enter para practicar este paso.";Log("practice_step",practiceStep);
        if(practiceDone.Count==steps.Length)status="Práctica completada · repite cualquier paso desde el menú.";
    }
    void SelectPracticeStep(string step){practiceStep=step;status=$"Práctica independiente: {step}. Realiza el gesto y confirma con Enter.";Log("practice_step_selected",step);}

    void StartPractice()
    {
        practiceStep="Agarre";practiceDone.Clear();ClearTargets();
        Vector3 p=sim?new Vector3(0,1.1f,3.05f):(spawnPoints.Count>0?ResolveVisibleTargetPosition(spawnPoints.Where(HasUsefulExposure).OrderBy(x=>Vector3.Distance(x.position,eye.transform.position)).FirstOrDefault()??spawnPoints[0]):eye.transform.position+eye.transform.forward*2f);
        var d=CreateTarget(Family.Wall,p,false);d.root.transform.rotation=Quaternion.LookRotation(eye.transform.position-d.root.transform.position,Vector3.up);d.home=d.revealFrom=p;d.active=true;d.visibleAt=Time.time;d.hideAt=500f;d.root.SetActive(true);
        ChangeMode(Mode.Practice);status="Práctica: elige un paso y pruébalo. Enter confirma cada paso.";
    }

    void SelectSpatialMenu(Ray ray)
    {
        if(Physics.Raycast(ray,out var hit,2f,1<<MenuLayer,QueryTriggerInteraction.Ignore)&&menuActions.TryGetValue(hit.collider,out var action))
        {Log("menu_select",action);InvokeMenuAction(action);}
        else status="Apunta al panel espacial y pellizca pulgar con índice para seleccionar.";
    }

    void InvokeMenuAction(string action)
    {
        if(action.StartsWith("tab:")){menuTab=action.Substring(4);RefreshSpatialMenu();return;}
        if(action.StartsWith("pick:")){selectedMode=action.Substring(5);RefreshSpatialMenu();return;}
        if(action=="start"){InvokeMenuAction(selectedMode);return;}
        if(action.StartsWith("equip:")){var w=action.Substring(6);if(w=="grenade")SpawnGrenade(sim);else if((w=="rifle")!=(weaponMode==WeaponMode.Rifle))ToggleWeapon();RefreshSpatialMenu();return;}
        if(action.StartsWith("practice:")){SelectPracticeStep(action.Substring("practice:".Length));RefreshSpatialMenu();return;}
        if(action=="options"){menuTab="settings";RefreshSpatialMenu();return;}
        if(action=="back"){optionsPage=false;RefreshSpatialMenu();return;}
        optionsPage=false;
        switch(action)
        {
            case "reload":ReloadRoom(false);break; case "capture":ReloadRoom(true);break; case "practice":StartPractice();break;
            case "round":StartRound(false);break;case "precision":StartRound(true);break;case "time_attack":StartTimeAttack();break;case "quick":StartQuick();break;case "weapon":ToggleWeapon();RefreshSpatialMenu();break;
            case "pause":if(mode!=Mode.Round&&mode!=Mode.Precision&&mode!=Mode.TimeAttack&&mode!=Mode.Practice)break;triggerArmed=false;ChangeMode(Mode.Paused);status="Pausa · elige una opción en el panel.";break;case "lens":SetLens(lens%3+1,"hud");break;case "spectral":spectralVision=!spectralVision;Log("spectral_vision",spectralVision.ToString());RefreshSpatialMenu();break;case "grenade":SpawnGrenade(sim);break;case "rack":RelocateRackNow();break;
            case "resume":ChangeMode(pausedFrom);break;case "home":ClearTargets();ChangeMode(Mode.Menu);status="Elige una actividad y confirma que tu sala sigue localizada.";break;
            case "repeat":if(quickMode)StartQuick();else if(lastTimeAttack)StartTimeAttack();else StartRound(precisionMode);break;case "new":seed+=7919;StartRound(false);break;
            case "breach":StartBreachChallenge();SpawnGrenade(sim);RefreshSpatialMenu();break;case "relay":StartRoomRelay();SpawnGrenade(sim);RefreshSpatialMenu();break;case "clear_marks":ClearImpactMarks();RefreshSpatialMenu();break;
            case "left":options.leftHanded=!options.leftHanded;SaveOptions();RefreshSpatialMenu();break;
            case "seated":options.seated=!options.seated;SaveOptions();RefreshSpatialMenu();break;
            case "effects":options.reduceEffects=!options.reduceEffects;SaveOptions();RefreshSpatialMenu();break;
            case "zoom":SetLens(lens%3+1,"spatial-menu");options.accessibleZoom=true;SaveOptions();RefreshSpatialMenu();break;
            case "accessible":options.accessibleZoom=!options.accessibleZoom;SaveOptions();RefreshSpatialMenu();break;
        }
    }
    float pauseStartedAt;
    void ChangeMode(Mode next){if(mode==next)return;var old=mode;if(next==Mode.Paused){pausedFrom=mode;pauseStartedAt=Time.time;}
        if(old==Mode.Paused&&next!=Mode.Menu&&next!=Mode.Results){float shift=Time.time-pauseStartedAt;foreach(var t in targets){t.telegraphAt+=shift;t.revealAt+=shift;t.windowEnd+=shift;t.visibleAt+=shift;}if(stringStartAt>0)stringStartAt+=shift;}
        mode=next;Log("mode",$"{old}->{next}");RefreshSpatialMenu();}
    void Play(AudioClip clip,float volume){if(audioOut&&clip&&volume>0)audioOut.PlayOneShot(clip,volume*(options.reduceEffects?.5f:1));}
    void Log(string kind,string detail){var e=new EventRecord{time=Time.realtimeSinceStartup,eventName=kind,detail=detail,index=events.Count};events.Add(e);pendingLogs.Enqueue($"t={e.time:F3} event={kind} detail={detail}");}

    void ReadOptions(){try{var p=Path.Combine(Application.persistentDataPath,"espectro-options.json");if(File.Exists(p))JsonUtility.FromJsonOverwrite(File.ReadAllText(p),options);}catch(Exception e){Debug.LogWarning(e.Message);}}
    void SaveOptions(){try{File.WriteAllText(Path.Combine(Application.persistentDataPath,"espectro-options.json"),JsonUtility.ToJson(options,true));}catch(Exception e){Debug.LogWarning(e.Message);}}

    void OnGUI()
    {
        if (Application.isMobilePlatform || questHudPreview) return;
        if(mode==Mode.Round||mode==Mode.Precision||mode==Mode.TimeAttack||mode==Mode.Practice){DrawHud();return;}
        float w=Mathf.Min(760,Screen.width-24),h=Mathf.Min(Screen.height-24,mode==Mode.Menu?760:640);
        var rect=new Rect((Screen.width-w)*.5f,(Screen.height-h)*.5f,w,h);GUI.color=new Color(.025f,.045f,.065f,.95f);GUI.Box(rect,GUIContent.none);GUI.color=Color.white;
        GUILayout.BeginArea(new Rect(rect.x+Mathf.Min(24,w*.04f),rect.y+14,rect.width-Mathf.Min(48,w*.08f),rect.height-28));
        scroll=GUILayout.BeginScrollView(scroll);
        GUILayout.Label("ESPECTRO DE SALA",Title());GUILayout.Label(sim?"SIMULACIÓN · NO REPRESENTA LA CAPTURA DEL QUEST":"QUEST · MRUK / DEVICE",Muted());GUILayout.Space(8);GUILayout.Label(status,Body());
        if(mode==Mode.Menu||mode==Mode.Results)
        {
            if(sim){GUILayout.Label("SALA SIMULADA",Small());GUILayout.BeginHorizontal();if(Button("1 · Despejada"))SetRoom(RoomKind.Clear);if(Button("2 · Mobiliario asimétrico"))SetRoom(RoomKind.Asymmetric);GUILayout.EndHorizontal();}
            else {GUILayout.BeginHorizontal();if(Button("Actualizar mapa"))ReloadRoom(false);if(Button("Capturar sala"))ReloadRoom(true);GUILayout.EndHorizontal();}
            GUILayout.Label($"Estado: {(scanValid?"válida":"insuficiente")} · revisión {roomRevision}",Small());
            GUILayout.Space(5);GUILayout.Label("ACTIVIDADES",Small());GUILayout.BeginHorizontal();if(Button("Práctica guiada"))StartPractice();if(Button("Ronda · 5 apariciones"))StartRound(false);GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();if(Button("Reto de precisión"))StartRound(true);if(Button("CONTRARRELOJ · 45 s"))StartTimeAttack();GUILayout.EndHorizontal();
            if(mode==Mode.Results){GUILayout.Label($"RESULTADOS · {hits} aciertos · {attempts} intentos · racha {bestStreak} · fallos {misses} · bloqueos {blocked}",Body());GUILayout.BeginHorizontal();if(Button(lastTimeAttack?"Otra contrarreloj":"Repetir misma semilla")){if(lastTimeAttack)StartTimeAttack();else StartRound(precisionMode);}if(Button("Secuencia nueva")){seed+=7919;StartRound(false);}GUILayout.EndHorizontal();}
        }
        if(mode==Mode.Paused){GUILayout.Label("SESIÓN EN PAUSA · el temporizador está detenido.",Body());GUILayout.BeginHorizontal();if(Button("Reanudar"))ChangeMode(pausedFrom);if(Button("Volver al inicio")){ClearTargets();optionsPage=false;status="Elige una actividad y confirma que tu sala sigue localizada.";ChangeMode(Mode.Menu);}GUILayout.EndHorizontal();}
        GUILayout.Space(8);GUILayout.Label("AJUSTES",Small());GUILayout.BeginHorizontal();Toggle(ref options.leftHanded,"Zurdo");Toggle(ref options.seated,"Modo sentado");Toggle(ref options.reduceEffects,"Reducir efectos");GUILayout.EndHorizontal();GUILayout.BeginHorizontal();Toggle(ref options.accessibleZoom,"Zoom accesible");GUILayout.Label("Efectos",GUILayout.Width(52));options.effectsVolume=GUILayout.HorizontalSlider(options.effectsVolume,0,1);GUILayout.Label("Audio",GUILayout.Width(42));options.spatialVolume=GUILayout.HorizontalSlider(options.spatialVolume,0,1);GUILayout.EndHorizontal();if(GUI.changed)SaveOptions();
        GUILayout.Space(7);GUILayout.Label(sim?"Ratón apunta · clic dispara/lanzar · Q cambia fusil/cuchillo · E recoge el cuchillo · WASD mueve en la sala asimétrica · G granada · V mira · 1/2/3 aumento · Esc pausa":"Pellizco secundario cerca del receptor: fusil/cuchillo · pellizco dominante lanza · acércate al cuchillo y pellizca para recoger · dos pellizcos pausan.",Small());
        GUILayout.EndScrollView();GUILayout.EndArea();
    }
    bool HudOwnsPointer(Vector2 p)
    {
        Vector2 guiPoint=new Vector2(p.x,Screen.height-p.y);return hudRect.Contains(guiPoint);
    }
    Rect hudRect;
    Vector2 scroll;
    bool lastTimeAttack;
    void DrawHud()
    {
        float margin=Mathf.Clamp(Screen.width*.018f,8,18),w=Mathf.Min(660,Screen.width-margin*2),scale=Mathf.Clamp(Screen.height/760f,.72f,1.08f);
        float h=(mode==Mode.Practice?222:178)*scale;hudRect=new Rect(margin,margin,w,h);GUI.color=new Color(.018f,.035f,.052f,.9f);GUI.Box(hudRect,GUIContent.none);GUI.color=Color.white;
        GUILayout.BeginArea(new Rect(hudRect.x+12,hudRect.y+8,w-24,h-16));
        GUILayout.BeginHorizontal();GUIStyle head=new GUIStyle(GUI.skin.label){fontSize=Mathf.RoundToInt(15*scale),fontStyle=FontStyle.Bold,normal={textColor=new Color(.3f,.92f,1)}};
        GUILayout.Label($"ESPECTRO  ·  {ModeLabel()}  ·  LENTE {lens}×",head,GUILayout.ExpandWidth(true));GUIStyle timer=new GUIStyle(head){fontSize=Mathf.RoundToInt((mode==Mode.TimeAttack?24:17)*scale),alignment=TextAnchor.MiddleRight};GUILayout.Label(mode==Mode.Practice?"PRÁCTICA":$"{Mathf.CeilToInt(roundTime):00} s",timer,GUILayout.Width(92*scale));if(GUILayout.Button("PAUSA",GUILayout.Width(65*scale),GUILayout.Height(30*scale)))ChangeMode(Mode.Paused);GUILayout.EndHorizontal();
        GUIStyle statusStyle=new GUIStyle(GUI.skin.label){fontSize=Mathf.RoundToInt(13*scale),wordWrap=true,normal={textColor=Color.white}};GUILayout.Label(status,statusStyle,GUILayout.MinHeight(32*scale));
        GUIStyle statStyle=new GUIStyle(GUI.skin.label){fontSize=Mathf.RoundToInt(12*scale),fontStyle=FontStyle.Bold,normal={textColor=new Color(.72f,.88f,.92f)}};GUILayout.Label($"ACIERTOS  {hits}    INTENTOS  {attempts}    RACHA  {bestStreak}    BLOQUEADOS  {blocked}    OMISIONES  {omitted}",statStyle);
        GUILayout.BeginHorizontal();if(GUILayout.Button(weaponMode==WeaponMode.Rifle?"ARMA · FUSIL (Q)":"ARMA · CUCHILLO (Q)",GUILayout.Height(28*scale)))ToggleWeapon();if(GUILayout.Button(sim?"GRANADA · G":"PREPARAR GRANADA",GUILayout.Height(28*scale)))SpawnGrenade(sim);if(sim&&GUILayout.Button(desktopAds?"GUARDAR MIRA · V":"MIRA · V",GUILayout.Height(28*scale))){desktopAds=!desktopAds;status=desktopAds?$"Mira alineada · {lens}×":"Vista normal · acerca el visor para apuntar.";}GUILayout.EndHorizontal();
        if(mode==Mode.Practice)
        {
            string[] steps={"Agarre","Apoyo","Óptica","Pulso","Bloqueo","Acierto y fallo"};GUILayout.BeginHorizontal();for(int i=0;i<3;i++){string step=steps[i];if(GUILayout.Button(step,GUILayout.Height(27*scale)))SelectPracticeStep(step);}GUILayout.EndHorizontal();GUILayout.BeginHorizontal();for(int i=3;i<6;i++){string step=steps[i];if(GUILayout.Button(step,GUILayout.Height(27*scale)))SelectPracticeStep(step);}GUILayout.EndHorizontal();
        }
        if(adsActive&&!sim||sim&&desktopAds){GUILayout.BeginHorizontal();for(int i=1;i<=3;i++){int zoom=i;if(GUILayout.Button(zoom+"×",GUILayout.Height(27*scale)))SetLens(zoom,"hud");}GUILayout.EndHorizontal();}
        GUILayout.EndArea();
    }
    string ModeLabel()=>mode==Mode.TimeAttack?(quickMode?"RÁPIDO":"CONTRARRELOJ"):mode==Mode.Precision?"PRECISIÓN":mode==Mode.Practice?"PRÁCTICA":"RONDA";
    GUIStyle Title()=>new GUIStyle(GUI.skin.label){fontSize=27,fontStyle=FontStyle.Bold,normal={textColor=new Color(.3f,.92f,1)}};
    GUIStyle Body()=>new GUIStyle(GUI.skin.label){fontSize=15,wordWrap=true,normal={textColor=Color.white}};
    GUIStyle Muted()=>new GUIStyle(GUI.skin.label){fontSize=11,normal={textColor=new Color(.75f,.81f,.86f)}};
    GUIStyle Small()=>new GUIStyle(GUI.skin.label){fontSize=11,wordWrap=true,normal={textColor=new Color(.72f,.8f,.87f)}};
    bool Button(string s){return GUILayout.Button(s,GUILayout.Height(38));}
    void Toggle(ref bool value,string label){bool v=GUILayout.Toggle(value,label);if(v!=value){value=v;SaveOptions();}}
    void OnDestroy(){if(mruk)mruk.SceneLoadedEvent.RemoveListener(OnMRUKLoaded);ClearRoom();ClearTargets();if(scopeTexture)scopeTexture.Release();}

    sealed class TargetMarker:MonoBehaviour { [NonSerialized] public TargetData data; }
}
