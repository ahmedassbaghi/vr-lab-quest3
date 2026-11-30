using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.XR.OpenXR.Features.Meta;
#endif

public sealed class RastroRoom
{
    const int SolidLayer = 30;
    const int Solid = 1 << SolidLayer;
    const string ScenePermission = "com.oculus.permission.USE_SCENE";
    readonly Transform geometry;
    readonly Material depth;
    readonly ARPlaneManager planes;
    readonly ARBoundingBoxManager boxes;
    readonly Camera eye;
    AROcclusionManager occlusion;
    readonly ARSession session;
    readonly List<Transform> trackables = new();
    readonly List<Pose> baseline = new();
    readonly Collider[] overlap = new Collider[1];
    const PlaneClassifications Furniture = PlaneClassifications.Table | PlaneClassifications.SeatOfAnyType;
    float captureRequestedAt = -1f;
    string lastReport;
    public string Status { get; private set; } = "";
    public bool Ready { get; private set; }
    public bool Simulation { get; }

    public RastroRoom(Transform origin, Camera camera, Material depth, bool simulation)
    {
        this.depth = depth;
        eye = camera;
        Simulation = simulation;
        geometry = new GameObject("Geometría de colisión").transform;
        if (simulation) return;
        session = new GameObject("AR Session").AddComponent<ARSession>();
        session.matchFrameRateRequested = false;
        camera.gameObject.AddComponent<ARCameraManager>();
        planes = origin.gameObject.AddComponent<ARPlaneManager>();
        planes.requestedDetectionMode = PlaneDetectionMode.Horizontal | PlaneDetectionMode.Vertical;
        boxes = origin.gameObject.AddComponent<ARBoundingBoxManager>();
        SyncPermission();
    }

    public void Request()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(ScenePermission))
            UnityEngine.Android.Permission.RequestUserPermission(ScenePermission);
#endif
    }

    public string Rescan()
    {
        Ready = false;
        if (!SyncPermission()) { Request(); return Status; }
        bool accepted = false;
#if UNITY_ANDROID && !UNITY_EDITOR
        accepted = session?.subsystem is MetaOpenXRSessionSubsystem meta && meta.TryRequestSceneCapture();
#endif
        captureRequestedAt = accepted ? Time.realtimeSinceStartup : -1f;
        Debug.Log($"RASTRO_SPACE_REQUEST accepted={accepted} session={ARSession.state}");
        return accepted ? "Solicitud enviada al visor." : "El visor no abrió el escaneo.";
    }

    public bool SyncPermission()
    {
        if (Simulation) return true;
        bool allowed = false;
#if UNITY_ANDROID && !UNITY_EDITOR
        allowed = UnityEngine.Android.Permission.HasUserAuthorizedPermission(ScenePermission);
#endif
        if (planes.enabled != allowed) planes.enabled = allowed;
        if (boxes.enabled != allowed) boxes.enabled = allowed;
        // Avoid disabling an occlusion manager before AR Foundation has a provider.
        if(allowed && !occlusion && session.subsystem?.running == true)
        {
            occlusion = eye.gameObject.AddComponent<AROcclusionManager>();
            occlusion.requestedEnvironmentDepthMode = EnvironmentDepthMode.Fastest;
            eye.gameObject.AddComponent<ARShaderOcclusion>();
        }
        if(!allowed) Shader.SetGlobalInt("_IsOcclusionOn",0);
        if (!allowed) Status = "Falta el permiso de datos del espacio.";
        return allowed;
    }

    public bool Stable()
    {
        if (Simulation) return true;
        if (!SyncPermission() || !Ready || ARSession.state != ARSessionState.SessionTracking) return false;
        for (int i = 0; i < trackables.Count; i++)
        {
            var anchor = trackables[i];
            if (!anchor || Vector3.Distance(anchor.position, baseline[i].position) > .10f ||
                Quaternion.Angle(anchor.rotation, baseline[i].rotation) > 6f) return false;
        }
        return true;
    }

    public float Floor { get; private set; }
    ARPlane ground;

    ARPlane FindGround(Vector3 position)
    {
        ARPlane best = null;
        float bestHeight = float.PositiveInfinity;
        bool bestTagged = false;
        foreach (var plane in planes.trackables)
        {
            if (!Usable(plane) || plane.alignment != PlaneAlignment.HorizontalUp ||
                plane.size.x < .75f || plane.size.y < .75f) continue;
            bool tagged = (plane.classifications & PlaneClassifications.Floor) != 0;
            if (!tagged && (plane.classifications & Furniture) != 0) continue;
            var height = plane.center.y;
            float drop = position.y - height;
            if (drop < (tagged ? .45f : .95f) || drop > 2.65f ||
                !FloorBounds(plane, position, .35f)) continue;
            if (!best || (tagged && !bestTagged) || (tagged == bestTagged && height < bestHeight))
            {
                best = plane;
                bestHeight = height;
                bestTagged = tagged;
            }
        }
        return best;
    }

    static bool Usable(ARPlane plane) =>
        plane.trackingState == TrackingState.Tracking && !plane.subsumedBy;

    static bool Usable(ARBoundingBox box) =>
        box.trackingState == TrackingState.Tracking && box.size.y >= .25f && box.size.y <= 3.2f;

    static bool FloorBounds(ARPlane plane, Vector3 point, float margin)
    {
        var local = plane.transform.InverseTransformPoint(point);
        var offset = new Vector2(local.x, local.z) - plane.centerInPlaneSpace;
        return Mathf.Abs(offset.x) <= plane.size.x / 2 + margin &&
            Mathf.Abs(offset.y) <= plane.size.y / 2 + margin;
    }

    public string Report(out string counts)
    {
        if (!SyncPermission())
        {
            counts = "ESPACIO  ·  PERMISO PENDIENTE";
            return Status;
        }
        var floor = FindGround(eye.transform.position);
        int planeCount = 0, trackedPlanes = 0, trackedBoxes = 0, furniture = 0;
        foreach (var plane in planes.trackables)
        {
            planeCount++;
            if (!Usable(plane)) continue;
            trackedPlanes++;
            if ((plane.classifications & Furniture) != 0) furniture++;
        }
        foreach (var box in boxes.trackables)
            if (Usable(box)) trackedBoxes++;
        counts = $"SUELO {(floor ? "OK" : "—")}   PLANOS {trackedPlanes}   MUEBLES {trackedBoxes + furniture}";
        var report = $"session={ARSession.state} planesRunning={planes.subsystem?.running == true} " +
            $"boxesRunning={boxes.subsystem?.running == true} planes={trackedPlanes}/{planeCount} " +
            $"boxes={trackedBoxes} furniturePlanes={furniture} floor={(bool)floor}";
        if (report != lastReport)
        {
            Debug.Log("RASTRO_SPACE " + report);
            lastReport = report;
        }
        if (ARSession.state == ARSessionState.Unsupported)
            return "El visor no pudo abrir el mapa.";
        if (ARSession.state != ARSessionState.SessionTracking)
            return "Esperando seguimiento del visor.";
        if (floor) return "";
        if (captureRequestedAt >= 0 && Time.realtimeSinceStartup - captureRequestedAt < 12f)
            return "Esperando los datos del visor…";
        return trackedPlanes == 0 ? "El visor aún no entrega el mapa." : "Falta suelo cerca de tu posición.";
    }

    public bool Scan(Camera camera)
    {
        Ready = false;
        if (!SyncPermission()) { Request(); return false; }
        Clear();
        if (Simulation) { Floor = 0; Ready = true; return true; }
        ground = FindGround(camera.transform.position);
        if (!ground)
        {
            Status = Report(out _);
            return false;
        }
        Floor = ground.center.y;
        Track(ground.transform);
        foreach (var plane in planes.trackables)
        {
            if (!Usable(plane) || plane == ground) continue;
            var center = new Vector3(plane.centerInPlaneSpace.x, 0, plane.centerInPlaneSpace.y);
            bool vertical = plane.alignment == PlaneAlignment.Vertical;
            bool furniture = (plane.classifications & Furniture) != 0;
            if (!vertical && !furniture) continue;
            Track(plane.transform);
            Box(plane.transform, center, new Vector3(plane.size.x, vertical ? .035f : .08f, plane.size.y));
        }
        foreach (var box in boxes.trackables)
        {
            if (!Usable(box)) continue;
            Track(box.transform);
            Box(box.transform, Vector3.zero, box.size);
        }
        Physics.SyncTransforms();
        Ready = true;
        Status = "Suelo disponible.";
        return Ready;
    }

    public bool ShotBlocked(Vector3 from, Vector3 direction, float range, out RaycastHit hit) =>
        Physics.Raycast(from, direction, out hit, range, Solid, QueryTriggerInteraction.Ignore);

    public bool FloorContains(Vector3 point)
    {
        if (Simulation) return true;
        if (!ground) return false;
        var local = ground.transform.InverseTransformPoint(point);
        var polygon = ground.boundary;
        if (!polygon.IsCreated || polygon.Length < 3) return FloorBounds(ground, point, -.12f);
        bool inside = false;
        for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
        {
            var a = polygon[i];
            var b = polygon[j];
            if ((a.y > local.z) != (b.y > local.z) &&
                local.x < (b.x - a.x) * (local.z - a.y) / (b.y - a.y) + a.x)
                inside = !inside;
        }
        return inside;
    }

    public bool ClearAnimalRoute(Vector3 from, Vector3 to)
    {
        var delta = to - from;
        return Free(to,.32f) && !Physics.SphereCast(from,.32f,delta.normalized,out _,delta.magnitude,Solid,QueryTriggerInteraction.Ignore);
    }
    public bool Blocked(Vector3 from, Vector3 to) =>
        Physics.Linecast(from,to,Solid,QueryTriggerInteraction.Ignore);

    public bool Free(Vector3 at, float radius) =>
        Physics.OverlapSphereNonAlloc(at,radius,overlap,Solid,QueryTriggerInteraction.Ignore) == 0;

    public bool ClearRoute(Vector3 from, Vector3 to)
    {
        var delta = to - from;
        return Free(to,.15f) && !Physics.SphereCast(from,.15f,delta.normalized,out _,delta.magnitude,Solid,QueryTriggerInteraction.Ignore);
    }

    void Track(Transform target)
    {
        trackables.Add(target);
        baseline.Add(new Pose(target.position,target.rotation));
    }

    void Box(Transform parent, Vector3 position, Vector3 size)
    {
        if (size.x < .01f || size.y < .01f || size.z < .01f) return;
        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = "Oclusor espacial";
        cube.layer = SolidLayer;
        cube.transform.SetParent(parent,false);
        cube.transform.localPosition = position;
        cube.transform.localScale = size;
        cube.GetComponent<Renderer>().sharedMaterial = depth;
        colliders.Add(cube);
    }

    readonly List<GameObject> colliders = new();

    void Clear()
    {
        foreach (var item in colliders)
        {
            if (!item) continue;
            item.SetActive(false);
            Object.Destroy(item);
        }
        colliders.Clear();
        trackables.Clear();
        baseline.Clear();
    }
}

