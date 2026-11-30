using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Meta;
#endif

public sealed class ReboteRoom
{
    const string ScenePermission = "com.oculus.permission.USE_SCENE";
    public const int FurnitureLayer = 30;
    readonly ARSession session;
    readonly ARPlaneManager planes;
    readonly ARBoundingBoxManager boxes;
    readonly Material depth;
    readonly Material outline;
    readonly Transform root;
    readonly List<GameObject> proxies = new();
    readonly List<Mesh> planeMeshes = new();
    string lastScan;
    float restartAt = -1, readAt;
    bool returnedFromCapture;
    public bool WaitingForCapture { get; private set; }
    public readonly List<Support> Supports = new();
    public string Status { get; private set; }
    public bool DebugBounds { get; private set; }
    public bool Simulation { get; }

    public sealed class Support
    {
        public Pose Surface;
        public float Length, Width;
        public bool Table;
        public ARBoundingBox Box;
        public Collider Body;
        public ARPlane Plane;
        public Pose AnchorPose;
        public bool Simulated;
        public Vector3 World(Vector3 local) => Surface.position + Surface.rotation * local;
        public Vector3 Local(Vector3 world) => Quaternion.Inverse(Surface.rotation) * (world - Surface.position);
        public bool Stable
        {
            get
            {
                if (Simulated) return true;
                Transform anchor;
                if (Box && Box.trackingState == TrackingState.Tracking) anchor = Box.transform;
                else if (Plane && !Plane.subsumedBy && Plane.trackingState == TrackingState.Tracking) anchor = Plane.transform;
                else return false;
                return Vector3.Distance(anchor.position, AnchorPose.position) < .05f &&
                       Quaternion.Angle(anchor.rotation, AnchorPose.rotation) < 4f;
            }
        }

        public bool Contains(Vector3 local, float margin)
        {
            if (Mathf.Abs(local.x) + margin > Length / 2 || Mathf.Abs(local.z) + margin > Width / 2)
                return false;
            if (!Plane) return true;
            var boundary = Plane.boundary;
            if (!boundary.IsCreated || boundary.Length < 3) return false;
            var point = Plane.transform.InverseTransformPoint(World(local));
            Vector2 p = new(point.x, point.z);
            bool inside = false;
            for (int i = 0, j = boundary.Length - 1; i < boundary.Length; j = i++)
            {
                Vector2 a = boundary[j], b = boundary[i], edge = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, edge) / Mathf.Max(edge.sqrMagnitude, .000001f));
                if ((p - (a + t * edge)).sqrMagnitude < margin * margin) return false;
                if ((a.y > p.y) != (b.y > p.y) &&
                    p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }
    }

    public ReboteRoom(Transform origin, Camera eye, Material depth, Material outline, bool simulation)
    {
        this.depth = depth;
        this.outline = outline;
        Simulation = simulation;
        root = new GameObject("Geometría reconocida").transform;
        if (simulation)
        {
            Scan(false);
            return;
        }

        session = new GameObject("AR Session").AddComponent<ARSession>();
        session.matchFrameRateRequested = false;
        eye.gameObject.AddComponent<ARCameraManager>();
        planes = origin.gameObject.AddComponent<ARPlaneManager>();
        planes.requestedDetectionMode = PlaneDetectionMode.Horizontal | PlaneDetectionMode.Vertical;
        boxes = origin.gameObject.AddComponent<ARBoundingBoxManager>();
        Scan(true);
    }

    bool PermissionGranted()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        return Permission.HasUserAuthorizedPermission(ScenePermission);
#else
        return Simulation;
#endif
    }

    public bool CanPlay(Support support) => support != null && support.Stable &&
        (Simulation || PermissionGranted() && ARSession.state == ARSessionState.SessionTracking);

    public void Capture()
    {
        if (Simulation || !PermissionGranted()) { Scan(true); return; }
#if UNITY_ANDROID && !UNITY_EDITOR
        bool extension = OpenXRRuntime.IsExtensionEnabled("XR_FB_scene_capture");
        bool accepted = session.subsystem is MetaOpenXRSessionSubsystem meta && meta.TryRequestSceneCapture();
        Debug.Log($"REBOTE_CAPTURE accepted={accepted} extension={extension} session={ARSession.state}");
        if (accepted)
        {
            Clear();
            WaitingForCapture = true;
            Status = "Completa y guarda la captura en el visor.";
            return;
        }
#endif
        Status = "Abre Configuración del espacio en Quest y pulsa Recargar al volver.";
    }

    public void FinishCapture()
    {
        WaitingForCapture = false;
        returnedFromCapture = true;
        RestartProviders();
        Debug.Log("REBOTE_CAPTURE resumed=true");
    }

    public void Reload()
    {
        if (Simulation || !PermissionGranted()) { Scan(true); return; }
        RestartProviders();
    }

    void RestartProviders()
    {
        WaitingForCapture = false;
        Clear();
        planes.enabled = false;
        boxes.enabled = false;
        restartAt = Time.unscaledTime + .25f;
        Status = "Volviendo a leer la sala…";
        ReportScan("providers=restarting");
    }

    public void Scan(bool request)
    {
        WaitingForCapture = false;
        Clear();
        if (Simulation)
        {
            AddSimulated(new Vector3(0, .82f, 1.75f), 1.35f, .62f, -12);
            AddSimulated(new Vector3(.95f, .99f, 2.28f), .70f, .48f, 24);
            Status = "SIMULACIÓN · elige un tablero";
            return;
        }
        bool allowed = PermissionGranted();
        if (restartAt >= 0)
        {
            if (Time.unscaledTime < restartAt) return;
            restartAt = -1;
            readAt = Time.unscaledTime + 2f;
        }
        planes.enabled = boxes.enabled = allowed;
        if (!allowed)
        {
            ReportScan("permission=false");
            Status = "Permite el acceso al espacio y pulsa Recargar.";
#if UNITY_ANDROID && !UNITY_EDITOR
            if (request) Permission.RequestUserPermission(ScenePermission);
#endif
            return;
        }

        if (Time.unscaledTime < readAt)
        {
            Status = "Volviendo a leer la sala…";
            return;
        }

        if (ARSession.state != ARSessionState.SessionTracking)
        {
            ReportScan($"permission=true session={ARSession.state}");
            Status = "Esperando seguimiento del visor…";
            return;
        }

        int trackedBoxes = 0, trackedPlanes = 0;
        foreach (var box in boxes.trackables)
        {
            if (box.trackingState != TrackingState.Tracking) continue;
            trackedBoxes++;
            var size = box.size;
            if (Mathf.Min(size.x, size.y, size.z) < .01f) continue;
            var pose = new Pose(box.transform.position, box.transform.rotation);
            var body = AddBox(pose, size);
            if (Vector3.Angle(box.transform.up, Vector3.up) > 10) continue;
            var top = pose.position + box.transform.up * size.y / 2;
            var support = MakeSupport(top, pose.rotation, size.x, size.z);
            if (support == null) continue;
            support.Box = box;
            support.Body = body;
            support.AnchorPose = pose;
            support.Table = (box.classifications & BoundingBoxClassifications.Table) != 0;
            Supports.Add(support);
        }

        foreach (var plane in planes.trackables)
        {
            if (plane.trackingState == TrackingState.Tracking) trackedPlanes++;
            if (plane.trackingState != TrackingState.Tracking || plane.subsumedBy ||
                plane.alignment != PlaneAlignment.HorizontalUp ||
                (plane.classifications & PlaneClassifications.Floor) != 0) continue;
            if (Supports.Exists(s => s.Box && Mathf.Abs(s.Local(plane.center).y) < .10f &&
                s.Contains(s.Local(plane.center), 0))) continue;
            var support = MakeSupport(plane.center, plane.transform.rotation, plane.size.x, plane.size.y);
            if (support == null) continue;
            support.Plane = plane;
            support.Body = AddPlane(plane);
            support.AnchorPose = new Pose(plane.transform.position, plane.transform.rotation);
            support.Table = (plane.classifications & PlaneClassifications.Table) != 0;
            Supports.Add(support);
        }
        Supports.Sort((a, b) => Score(b).CompareTo(Score(a)));
        Physics.SyncTransforms();
        ReportScan($"permission=true session={ARSession.state} " +
            $"planeProvider={planes.subsystem?.running == true} boxProvider={boxes.subsystem?.running == true} " +
            $"planes={trackedPlanes}/{planes.trackables.count} boxes={trackedBoxes}/{boxes.trackables.count} supports={Supports.Count}");
        if (Supports.Count > 0) Status = "Apunta al marcador del tablero y haz una pinza.";
        else if (trackedPlanes + trackedBoxes == 0)
            Status = returnedFromCapture ? "Quest no ha devuelto superficies de la sala." :
                "La sala guardada aún no está disponible.";
        else Status = "Captura una mesa de al menos 60 × 40 cm.";
    }

    void ReportScan(string scan)
    {
        if (scan == lastScan) return;
        Debug.Log($"REBOTE_ROOM {scan}");
        lastScan = scan;
    }

    static int Score(Support s) => (s.Table ? 2 : 0) + (s.Box ? 1 : 0);

    static Support MakeSupport(Vector3 top, Quaternion rotation, float x, float z)
    {
        if (Mathf.Max(x, z) < .60f || Mathf.Min(x, z) < .40f ||
            Vector3.Angle(rotation * Vector3.up, Vector3.up) > 10) return null;
        if (z > x) rotation *= Quaternion.Euler(0, 90, 0);
        return new Support { Surface = new Pose(top, rotation), Length = Mathf.Max(x,z), Width = Mathf.Min(x,z) };
    }

    void AddSimulated(Vector3 top, float length, float width, float angle)
    {
        var rotation = Quaternion.Euler(0, angle, 0);
        var support = MakeSupport(top, rotation, length, width);
        support.Simulated = true;
        Supports.Add(support);
        support.Body = AddBox(new Pose(top - Vector3.up * .06f, rotation), new Vector3(length, .12f, width));
        foreach (float side in new[] { -.42f, .42f })
            AddBox(new Pose(support.World(new Vector3(side * length, -top.y / 2, 0)), rotation),
                new Vector3(.07f, top.y, width * .78f));
        Physics.SyncTransforms();
    }

    Collider AddBox(Pose pose, Vector3 size)
    {
        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = "Volumen de mobiliario";
        cube.layer = FurnitureLayer;
        cube.transform.SetParent(root);
        cube.transform.SetPositionAndRotation(pose.position, pose.rotation);
        cube.transform.localScale = size;
        cube.GetComponent<Renderer>().sharedMaterial = Simulation ? outline : depth;
        proxies.Add(cube);

        var edges = new GameObject("Contorno del volumen");
        edges.transform.SetParent(cube.transform, false);
        for (int axis = 0; axis < 3; axis++)
        for (int a = -1; a <= 1; a += 2)
        for (int b = -1; b <= 1; b += 2)
        {
            var line = new GameObject("Arista").AddComponent<LineRenderer>();
            line.transform.SetParent(edges.transform, false);
            line.useWorldSpace = false;
            line.sharedMaterial = outline;
            line.startWidth = line.endWidth = .004f;
            Vector3 start = Vector3.zero, end = Vector3.zero;
            start[axis] = -.5f;
            end[axis] = .5f;
            start[(axis + 1) % 3] = end[(axis + 1) % 3] = a * .5f;
            start[(axis + 2) % 3] = end[(axis + 2) % 3] = b * .5f;
            line.SetPosition(0, start);
            line.SetPosition(1, end);
        }
        edges.SetActive(DebugBounds);
        return cube.GetComponent<Collider>();
    }

    Collider AddPlane(ARPlane plane)
    {
        if (!plane.boundary.IsCreated) return null;
        var mesh = new Mesh { name = "Contorno del soporte" };
        if (!ARPlaneMeshGenerator.TryGenerateMesh(mesh, plane.boundary))
        {
            Object.Destroy(mesh);
            return null;
        }
        planeMeshes.Add(mesh);
        var proxy = new GameObject("Plano de oclusión") { layer = FurnitureLayer };
        proxy.transform.SetParent(root);
        proxy.transform.SetPositionAndRotation(plane.transform.position, plane.transform.rotation);
        proxy.AddComponent<MeshFilter>().sharedMesh = mesh;
        proxy.AddComponent<MeshRenderer>().sharedMaterial = depth;
        var collider = proxy.AddComponent<MeshCollider>();
        collider.sharedMesh = mesh;
        new GameObject("Contorno").transform.SetParent(proxy.transform);
        proxies.Add(proxy);
        return collider;
    }

    public void ToggleBounds()
    {
        DebugBounds = !DebugBounds;
        foreach (var proxy in proxies) proxy.transform.GetChild(0).gameObject.SetActive(DebugBounds);
    }

    void Clear()
    {
        Supports.Clear();
        foreach (var proxy in proxies)
        {
            proxy.SetActive(false);
            Object.Destroy(proxy);
        }
        proxies.Clear();
        foreach (var mesh in planeMeshes) Object.Destroy(mesh);
        planeMeshes.Clear();
    }
}
