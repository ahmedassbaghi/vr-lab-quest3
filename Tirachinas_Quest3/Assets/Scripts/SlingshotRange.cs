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
using UnityEngine.XR.Interaction.Toolkit.UI;

public partial class SlingshotRange : MonoBehaviour
{
    public Camera desktopCamera;
    public GameObject xrOrigin;
    public bool Desktop { get; private set; }
    public bool Loaded { get; private set; }
    public bool BottleDown { get; private set; }
    public int Shots { get; private set; }
    public int Hits { get; private set; }
    public float Draw { get; private set; }
    public Transform Frame => frame;
    public Vector3 Anchor => frame.TransformPoint(new Vector3(0, .23f, 0));
    public Rigidbody BottleBody => bottle;
    public Rigidbody LastProjectile { get; private set; }
    Transform frame, pouch, loadedBall;
    XRGrabInteractable pouchGrab;
    Rigidbody bottle;
    readonly List<XRGrabInteractable> ammunition = new List<XRGrabInteractable>();
    readonly List<GameObject> projectiles = new List<GameObject>();
    readonly List<TMP_Text> labels = new List<TMP_Text>();
    readonly List<Material> materials = new List<Material>();
    LineRenderer leftBand, rightBand, trajectory;
    Canvas desktopUI, worldUI;
    AudioSource sound;
    Material wood, metal, rubber, leather, stone, glass, red, cream;
    Vector2 dragStart;
    bool drawing;
    string message = "Carga una bola para empezar.";
    const float MaxDraw = .65f;
    Vector3 initialFrame = new Vector3(0, 1.22f, .35f);

    void Awake()
    {
        wood = Material("Madera", new Color(.34f,.15f,.065f));
        metal = Material("Acero", new Color(.55f,.61f,.65f), .75f);
        rubber = Material("Goma roja", new Color(.85f,.12f,.07f));
        leather = Material("Cuero", new Color(.16f,.075f,.035f));
        stone = Material("Bola", new Color(.75f,.77f,.8f), .25f);
        glass = Material("Botella verde", new Color(.045f,.38f,.16f), .65f);
        red = Material("Blanco", new Color(.8f,.075f,.04f));
        cream = Material("Etiqueta", new Color(.94f,.87f,.65f));
        sound = gameObject.AddComponent<AudioSource>();
        BuildRange(); BuildSlingshot(); BuildAmmo(); RespawnBottle(); BuildUI(); InitializeNavigation();
    }
    Material Material(string name, Color color, float smoothness = .15f)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.name = name; m.SetColor("_BaseColor", color); m.SetFloat("_Smoothness", smoothness);
        materials.Add(m); return m;
    }
    IEnumerator Start()
    {
        float end = Time.realtimeSinceStartup + 1.5f;
        while (!XRSettings.isDeviceActive && Time.realtimeSinceStartup < end) yield return null;
        Desktop = !XRSettings.isDeviceActive && Application.platform != RuntimePlatform.Android;
        desktopCamera.gameObject.SetActive(Desktop); xrOrigin.SetActive(!Desktop);
        desktopUI.gameObject.SetActive(Desktop); worldUI.gameObject.SetActive(!Desktop);
        if (Desktop) pouchGrab.enabled = false;
        ApplyNavigation();
    }
    GameObject Shape(string name, PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Material material, bool collider = false)
    {
        var go = GameObject.CreatePrimitive(type); go.name = name; go.transform.SetParent(parent, false);
        go.transform.localPosition = position; go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = material;
        if (!collider) Destroy(go.GetComponent<Collider>());
        return go;
    }
    void BuildRange()
    {
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(.48f,.52f,.58f);
        desktopCamera.backgroundColor = new Color(.57f,.73f,.82f);
        var sun = new GameObject("Luz del campo").AddComponent<Light>();
        sun.type = LightType.Directional; sun.intensity = 1.8f; sun.transform.rotation = Quaternion.Euler(40,-35,0);
        var ground = Material("Suelo", new Color(.24f,.32f,.22f));
        Shape("Suelo", PrimitiveType.Cube, transform, new Vector3(0,-.08f,4),new Vector3(14,.16f,16),ground,true);
        Shape("Tabla de tiro",PrimitiveType.Cube,transform,new Vector3(0,1.16f,6),new Vector3(2.5f,.12f,.75f),wood,true);
        foreach (float x in new[]{-1f,1f}) Shape("Pata",PrimitiveType.Cube,transform,new Vector3(x,.56f,6),new Vector3(.1f,1.12f,.5f),wood,true);
        Shape("Panel de fondo",PrimitiveType.Cube,transform,new Vector3(0,1.65f,7.2f),new Vector3(4.6f,3.3f,.15f),wood,true);
        for(int i=0;i<9;i++) Shape("Liston",PrimitiveType.Cube,transform,new Vector3(-2.05f+i*.51f,1.65f,7.1f),new Vector3(.47f,3.25f,.07f), i%2==0?wood:leather);
        Shape("Diana",PrimitiveType.Cylinder,transform,new Vector3(0,1.66f,7.03f),new Vector3(.9f,.025f,.9f),cream).transform.rotation=Quaternion.Euler(90,0,0);
        Shape("Centro de diana",PrimitiveType.Cylinder,transform,new Vector3(0,1.66f,6.995f),new Vector3(.24f,.03f,.24f),red).transform.rotation=Quaternion.Euler(90,0,0);
        Shape("Caja de municion",PrimitiveType.Cube,transform,new Vector3(-.65f,.9f,.45f),new Vector3(.48f,.12f,.38f),wood,true);
        Shape("Soporte municion",PrimitiveType.Cube,transform,new Vector3(-.65f,.45f,.45f),new Vector3(.12f,.9f,.12f),wood,true);
        for(int i=0;i<7;i++) Shape("Marca de distancia",PrimitiveType.Cube,transform,new Vector3(-1.65f,.01f,i),new Vector3(.25f,.012f,.03f),cream);
    }
    void BuildSlingshot()
    {
        frame = new GameObject("Tirachinas / sujetar con una mano").transform;
        frame.position = initialFrame; frame.rotation = Quaternion.LookRotation(new Vector3(0,.14f,1));
        var body = frame.gameObject.AddComponent<Rigidbody>(); body.isKinematic=true; body.useGravity=false;
        var collider = frame.gameObject.AddComponent<BoxCollider>(); collider.center=new Vector3(0,.025f,0);collider.size=new Vector3(.37f,.55f,.12f);
        var grip = frame.gameObject.AddComponent<XRGrabInteractable>(); grip.throwOnDetach=false; grip.trackScale=false; grip.movementType=XRBaseInteractable.MovementType.Kinematic;
        Shape("Mango de madera",PrimitiveType.Capsule,frame,new Vector3(0,-.13f,0),new Vector3(.095f,.17f,.08f),wood);
        for(int i=0;i<5;i++) Shape("Agarre estriado",PrimitiveType.Cylinder,frame,new Vector3(0,-.24f+i*.047f,0),new Vector3(.102f,.009f,.087f),leather);
        foreach(float side in new[]{-1f,1f})
        {
            var arm=Shape("Horquilla",PrimitiveType.Capsule,frame,new Vector3(side*.1f,.13f,0),new Vector3(.07f,.15f,.075f),wood);
            arm.transform.localRotation=Quaternion.Euler(0,0,-side*25);
            Shape("Abrazadera",PrimitiveType.Cylinder,frame,new Vector3(side*.15f,.25f,0),new Vector3(.09f,.026f,.09f),metal);
        }
        pouch = new GameObject("Bolsa / tirar y soltar").transform;
        pouch.position=Anchor;
        var pouchBody=pouch.gameObject.AddComponent<Rigidbody>();pouchBody.isKinematic=true;pouchBody.useGravity=false;
        var pouchCollider=pouch.gameObject.AddComponent<BoxCollider>();pouchCollider.size=new Vector3(.13f,.09f,.08f);
        Shape("Bolsa de cuero",PrimitiveType.Cube,pouch,Vector3.zero,new Vector3(.115f,.065f,.035f),leather);
        pouchGrab=pouch.gameObject.AddComponent<XRGrabInteractable>(); pouchGrab.throwOnDetach=false; pouchGrab.trackRotation=false;pouchGrab.trackScale=false;
        pouchGrab.movementType=XRBaseInteractable.MovementType.Kinematic;
        pouchGrab.selectExited.AddListener(_ => { if(!Desktop) Release(); });
        leftBand=Line("Goma izquierda",rubber,.018f);rightBand=Line("Goma derecha",rubber,.018f);
        trajectory=Line("Trayectoria prevista",cream,.006f);trajectory.positionCount=32;
        loadedBall=Shape("Bola cargada",PrimitiveType.Sphere,pouch,new Vector3(0,0,.025f),Vector3.one*.065f,stone).transform;
        loadedBall.gameObject.SetActive(false);
    }
    LineRenderer Line(string name,Material material,float width)
    {
        var line=new GameObject(name).AddComponent<LineRenderer>();line.sharedMaterial=material;
        line.startWidth=line.endWidth=width;line.positionCount=2;return line;
    }
    void BuildAmmo()
    {
        for(int i=0;i<4;i++)
        {
            var go=Shape("Bola de reserva",PrimitiveType.Sphere,null,new Vector3(-.77f+(i%2)*.17f,1.02f,.35f+(i/2)*.17f),Vector3.one*.075f,stone,true);
            var body=go.AddComponent<Rigidbody>();body.isKinematic=true;body.useGravity=false;
            var grab=go.AddComponent<XRGrabInteractable>();grab.throwOnDetach=false;grab.trackScale=false;grab.movementType=XRBaseInteractable.MovementType.Kinematic;
            ammunition.Add(grab);
        }
    }
    public void Load()
    {
        if(Loaded) { message="Ya hay una bola en la bolsa.";return; }
        Loaded=true;loadedBall.gameObject.SetActive(true);message="Apunta, tensa la goma y suelta.";Tone(550);
    }
    public void SetDesktopAim(Vector3 target)
    {
        if(!Desktop || drawing) return;
        var direction=target-Anchor;
        if(direction.z>.5f) frame.rotation=Quaternion.LookRotation(direction.normalized);
    }
    public bool BeginPull()
    {
        if(!Loaded) { message="Primero carga una bola: C o CARGAR.";return false; }
        drawing=true;Draw=0;return true;
    }
    public void SetPull(float distance)
    {
        if(!drawing) return;
        Draw=Mathf.Clamp(distance,0,MaxDraw);pouch.position=Anchor-frame.forward*Draw;
    }
    public bool Release()
    {
        bool wasPulling=drawing||pouchGrab.isSelected||!Desktop;
        drawing=false;
        if(!Loaded||!wasPulling) { Draw=0;pouch.position=Anchor;return false; }
        Vector3 displacement=Anchor-pouch.position;
        float pull=Mathf.Min(displacement.magnitude,MaxDraw);
        if(pull<.06f) { Draw=0;pouch.position=Anchor;message="Tira un poco mas de la goma.";return false; }
        var ball=Shape("Proyectil",PrimitiveType.Sphere,null,Anchor,Vector3.one*.065f,stone,true);
        Physics.IgnoreCollision(ball.GetComponent<Collider>(),frame.GetComponent<Collider>());
        Physics.IgnoreCollision(ball.GetComponent<Collider>(),pouch.GetComponent<Collider>());
        var body=ball.AddComponent<Rigidbody>();body.mass=.08f;body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
        body.linearVelocity=displacement.normalized*Speed(pull);
        ball.AddComponent<SlingshotProjectile>().range=this;
        LastProjectile=body;projectiles.Add(ball);Destroy(ball,12);
        Loaded=false;loadedBall.gameObject.SetActive(false);Shots++;Draw=0;pouch.position=Anchor;
        message="Disparo. Carga otra bola para repetir.";Tone(220);Haptic(.4f);
        return true;
    }
    float Speed(float pull)=>4+20*pull;
    public void RegisterImpact(Rigidbody target,Vector3 impulse)
    {
        if(target!=bottle||BottleDown||impulse.magnitude<.02f) return;
        BottleDown=true;Hits++;message="¡Objetivo derribado! Pulsa R para reponerlo.";
        bottle.isKinematic=false;bottle.useGravity=true;
        bottle.AddForce(impulse*.8f,ForceMode.Impulse);Tone(950);Haptic(.65f);
    }
    public void RespawnBottle()
    {
        if(bottle!=null) Destroy(bottle.gameObject);
        BottleDown=false;
        var root=new GameObject("Objetivo nivel "+(Level+1));root.transform.position=new Vector3(0,1.22f,6);
        if(Level==0)
        {
        Shape("Cuerpo de botella",PrimitiveType.Cylinder,root.transform,new Vector3(0,.18f,0),new Vector3(.17f,.18f,.17f),glass);
        Shape("Hombro",PrimitiveType.Sphere,root.transform,new Vector3(0,.36f,0),new Vector3(.17f,.13f,.17f),glass);
        Shape("Cuello",PrimitiveType.Cylinder,root.transform,new Vector3(0,.445f,0),new Vector3(.072f,.072f,.072f),glass);
        Shape("Chapa",PrimitiveType.Cylinder,root.transform,new Vector3(0,.521f,0),new Vector3(.085f,.014f,.085f),metal);
        Shape("Etiqueta",PrimitiveType.Cylinder,root.transform,new Vector3(0,.19f,0),new Vector3(.174f,.065f,.174f),cream);
        var hitbox=root.AddComponent<BoxCollider>();hitbox.center=new Vector3(0,.26f,0);hitbox.size=new Vector3(.17f,.52f,.17f);
        }
        else if(Level==1)
        {
            var disc=Shape("Disco movil",PrimitiveType.Cylinder,root.transform,new Vector3(0,.26f,0),new Vector3(.42f,.04f,.42f),cream);
            disc.transform.localRotation=Quaternion.Euler(90,0,0);
            var center=Shape("Centro del disco",PrimitiveType.Cylinder,root.transform,new Vector3(0,.26f,-.05f),new Vector3(.14f,.012f,.14f),red);
            center.transform.localRotation=Quaternion.Euler(90,0,0);
            var collider=disc.AddComponent<MeshCollider>();collider.sharedMesh=disc.GetComponent<MeshFilter>().sharedMesh;collider.convex=true;
        }
        else
        {
            Shape("Esfera oscilante",PrimitiveType.Sphere,root.transform,new Vector3(0,.26f,0),Vector3.one*.19f,red);
            Shape("Banda de la esfera",PrimitiveType.Cylinder,root.transform,new Vector3(0,.26f,0),new Vector3(.194f,.02f,.194f),cream);
            var collider=root.AddComponent<SphereCollider>();collider.center=new Vector3(0,.26f,0);collider.radius=.097f;
        }
        root.transform.localScale=Vector3.one*TargetSize;
        bottle=root.AddComponent<Rigidbody>();bottle.mass=.12f;bottle.linearDamping=.15f;bottle.angularDamping=.12f;
        bottle.isKinematic=Level>0;bottle.useGravity=Level==0;
        if(Level>0)bottle.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
        message=$"Nivel {Level+1}: {LevelName}. Carga y dispara.";
    }
    public void ResetGame()
    {
        foreach(var go in projectiles) if(go!=null)Destroy(go);projectiles.Clear();
        Shots=Hits=0;Loaded=drawing=false;Draw=0;loadedBall.gameObject.SetActive(false);
        frame.position=initialFrame;frame.rotation=Quaternion.LookRotation(new Vector3(0,.14f,1));pouch.position=Anchor;
        RespawnBottle();
    }
    void Update()
    {
        if(Desktop) DesktopInput();
        else
        {
            foreach(var ammo in ammunition)
            {
                if(!Loaded&&!ammo.isSelected&&Vector3.Distance(ammo.transform.position,pouch.position)<.17f)
                { Load();ammo.transform.position=new Vector3(-.7f,1.03f,initialFrame.z+.1f); }
            }
            if(pouchGrab.isSelected) Draw=Mathf.Clamp(Vector3.Distance(Anchor,pouch.position),0,MaxDraw);
            else { Draw=0;pouch.position=Anchor; }
        }
        pouch.rotation=frame.rotation;
        leftBand.SetPosition(0,frame.TransformPoint(new Vector3(-.15f,.25f,0)));leftBand.SetPosition(1,pouch.position);
        rightBand.SetPosition(0,frame.TransformPoint(new Vector3(.15f,.25f,0)));rightBand.SetPosition(1,pouch.position);
        trajectory.enabled=Loaded && ShowTrajectory;
        Vector3 direction=Draw>.02f?(Anchor-pouch.position).normalized:frame.forward;
        Vector3 velocity=direction*Speed(Draw>.02f?Draw:.5f);
        for(int i=0;i<32;i++){float t=i*.025f;trajectory.SetPosition(i,Anchor+velocity*t+Physics.gravity*(.5f*t*t));}
        foreach(var label in labels) label.text=$"<b>{Shots}</b> disparos    <b>{Hits}</b> aciertos\n<size=15>{message}</size>\n<color=#F4C879>{(Loaded?"Bola cargada":"Bolsa vacia")}  ·  Tension {Mathf.RoundToInt(Draw/MaxDraw*100)}%</color>";
        UpdateNavigation();
    }
    void DesktopInput()
    {
        var mouse=Mouse.current;var keys=Keyboard.current;
        if(keys!=null){if(keys.cKey.wasPressedThisFrame)Load();if(keys.rKey.wasPressedThisFrame)RespawnBottle();if(keys.tabKey.wasPressedThisFrame)ToggleSettings();}
        if(mouse==null)return;
        bool overUI=EventSystem.current!=null&&EventSystem.current.IsPointerOverGameObject();
        if(!drawing&&!overUI)
        {
            var ray=desktopCamera.ScreenPointToRay(mouse.position.ReadValue());
            if(new Plane(Vector3.back,new Vector3(0,0,6)).Raycast(ray,out var distance))SetDesktopAim(ray.GetPoint(distance));
        }
        if(mouse.leftButton.wasPressedThisFrame&&!overUI&&BeginPull())dragStart=mouse.position.ReadValue();
        if(drawing&&mouse.leftButton.isPressed)SetPull((dragStart.y-mouse.position.ReadValue().y)/Mathf.Max(desktopCamera.pixelHeight*.33f,100)*MaxDraw);
        if(drawing&&mouse.leftButton.wasReleasedThisFrame)Release();
    }
    void BuildUI()
    {
        BuildInterfacePanels();
    }
    Canvas Canvas(string name,bool world)
    {
        var go=new GameObject(name,typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
        var canvas=go.GetComponent<Canvas>();canvas.renderMode=world?RenderMode.WorldSpace:RenderMode.ScreenSpaceCamera;
        canvas.worldCamera=world?xrOrigin.GetComponentInChildren<Camera>(true):desktopCamera;canvas.planeDistance=.5f;
        ((RectTransform)go.transform).sizeDelta=new Vector2(1100,720);
        if(world)go.AddComponent<TrackedDeviceGraphicRaycaster>();
        else{go.AddComponent<GraphicRaycaster>();var scaler=go.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1100,720);}
        return canvas;
    }
    TMP_Text Text(Transform parent,string value,float x,float y,float size,Vector2 dimensions)
    {
        var go=new GameObject("Texto",typeof(RectTransform),typeof(TextMeshProUGUI));go.transform.SetParent(parent,false);
        var rect=(RectTransform)go.transform;rect.anchoredPosition=new Vector2(x,y);rect.sizeDelta=dimensions;
        var text=go.GetComponent<TextMeshProUGUI>();text.font=TMP_Settings.defaultFontAsset;text.text=value;text.fontSize=size;text.alignment=TextAlignmentOptions.Center;text.color=new Color(.08f,.1f,.12f);text.raycastTarget=false;return text;
    }
    void Button(Transform parent,string name,float x,float y,UnityEngine.Events.UnityAction action)
    {
        var go=new GameObject(name,typeof(RectTransform),typeof(Image),typeof(Button));go.transform.SetParent(parent,false);
        var rect=(RectTransform)go.transform;rect.anchoredPosition=new Vector2(x,y);rect.sizeDelta=new Vector2(170,38);
        go.GetComponent<Image>().color=new Color(.94f,.86f,.65f);go.GetComponent<Button>().onClick.AddListener(action);
        Text(go.transform,name,0,0,14,new Vector2(164,34));
    }
    void Haptic(float amount){foreach(var node in new[]{XRNode.LeftHand,XRNode.RightHand}){var device=InputDevices.GetDeviceAtXRNode(node);if(device.TryGetHapticCapabilities(out var caps)&&caps.supportsImpulse)device.SendHapticImpulse(0,amount,.06f);}}
    void Tone(float frequency)
    {
        var samples=new float[2205];for(int i=0;i<samples.Length;i++)samples[i]=Mathf.Sin(i*frequency*2*Mathf.PI/22050)*.12f*(1-(float)i/samples.Length);
        var clip=AudioClip.Create("Feedback",samples.Length,1,22050,false);clip.SetData(samples,0);sound.PlayOneShot(clip);Destroy(clip,.3f);
    }
    void OnDestroy(){foreach(var m in materials)if(m!=null)Destroy(m);}
}

public class SlingshotProjectile : MonoBehaviour
{
    public SlingshotRange range;
    void OnCollisionEnter(Collision collision)
    {
        if(range!=null&&collision.rigidbody!=null)
            range.RegisterImpact(collision.rigidbody,GetComponent<Rigidbody>().mass*collision.relativeVelocity);
    }
}
