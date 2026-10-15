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

public class LabGame : MonoBehaviour
{
    public bool advanced;
    public Camera desktopCamera;
    public GameObject xrOrigin;
    public bool Desktop { get; private set; }
    public bool Completed { get; private set; }
    public int Delivered { get; private set; }
    public int Errors { get; private set; }
    public float Pressure { get; private set; }
    public bool SettingsVisible { get; private set; }
    public bool Continuous { get; private set; }
    public bool Smooth { get; private set; }
    public float Speed { get; private set; } = 1;
    public int Selected { get; private set; } = -1;
    public int Count => pieces.Count;
    readonly List<Transform> pieces=new List<Transform>();
    readonly List<Vector3> starts=new List<Vector3>();
    readonly List<bool> placed=new List<bool>();
    readonly List<XRGrabInteractable> grabs=new List<XRGrabInteractable>();
    readonly List<Transform> docks=new List<Transform>();
    readonly List<Material> materials=new List<Material>();
    readonly List<TMP_Text> status=new List<TMP_Text>();
    readonly List<GameObject> panels=new List<GameObject>();
    readonly Dictionary<string,List<TMP_Text>> options=new Dictionary<string,List<TMP_Text>>();
    Canvas desktopUI,worldUI;
    ContinuousMoveProvider move; ContinuousTurnProvider turn; SnapTurnProvider snap; TeleportationProvider teleport;
    Transform valve,fan;
    Renderer indicator;
    Material amber,cyan,metal,dark,white,green;
    AudioSource sound;
    bool dragging;
    Plane dragPlane; Vector3 dragOffset;
    string message="";
    float started;
    bool IsHeld { get { foreach(var grab in grabs)if(grab.isSelected)return true;return false; } }
    public Transform Piece(int index)=>pieces[index];
    public Transform Dock(int index)=>docks[advanced?index:index%2];
    public Quaternion RequiredRotation(int index)=>advanced&&index==1?Quaternion.Euler(0,0,90):Quaternion.identity;
    public float RequiredScale(int index)=>advanced&&index==2?.8f:1;

    void Awake()
    {
        amber=Mat(new Color(.95f,.48f,.13f));cyan=Mat(new Color(.05f,.7f,.8f));metal=Mat(new Color(.55f,.62f,.65f));
        dark=Mat(new Color(.06f,.1f,.14f));white=Mat(new Color(.9f,.91f,.84f));green=Mat(new Color(.2f,.85f,.4f));
        sound=gameObject.AddComponent<AudioSource>();
        BuildWorld();BuildPieces();BuildUI();
        move=xrOrigin.GetComponentInChildren<ContinuousMoveProvider>(true);turn=xrOrigin.GetComponentInChildren<ContinuousTurnProvider>(true);
        snap=xrOrigin.GetComponentInChildren<SnapTurnProvider>(true);teleport=xrOrigin.GetComponentInChildren<TeleportationProvider>(true);
        transform.Find("Suelo").gameObject.AddComponent<TeleportationArea>().teleportationProvider=teleport;
        started=Time.time;message=advanced?"Instala las tres piezas. Después regula la presión y activa la estación.":"Lleva cada paquete a la bandeja con su misma forma.";
    }
    IEnumerator Start()
    {
        float deadline=Time.realtimeSinceStartup+1.5f;while(!XRSettings.isDeviceActive&&Time.realtimeSinceStartup<deadline)yield return null;
        Desktop=!XRSettings.isDeviceActive&&Application.platform!=RuntimePlatform.Android;
        xrOrigin.SetActive(!Desktop);desktopCamera.gameObject.SetActive(Desktop);desktopUI.gameObject.SetActive(Desktop);worldUI.gameObject.SetActive(!Desktop);
        foreach(var grab in grabs)grab.enabled=!Desktop;
        ApplyNavigation();
    }
    Material Mat(Color color){var m=new Material(Shader.Find("Universal Render Pipeline/Lit"));m.SetColor("_BaseColor",color);materials.Add(m);return m;}
    GameObject Shape(string name,PrimitiveType type,Transform parent,Vector3 position,Vector3 scale,Material mat,bool collider=false)
    {
        var go=GameObject.CreatePrimitive(type);go.name=name;go.transform.SetParent(parent,false);go.transform.localPosition=position;go.transform.localScale=scale;
        go.GetComponent<Renderer>().sharedMaterial=mat;if(!collider)Destroy(go.GetComponent<Collider>());return go;
    }
    void WorldLabel(string text,Vector3 position,float width=1.2f)
    {
        var t=new GameObject(text).AddComponent<TextMeshPro>();t.transform.SetParent(transform,false);t.transform.position=position;t.fontSize=1.4f;
        t.text=text;t.color=Color.white;t.alignment=TextAlignmentOptions.Center;t.rectTransform.sizeDelta=new Vector2(width,.4f);
    }
    void BuildWorld()
    {
        RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;RenderSettings.ambientLight=new Color(.48f,.53f,.6f);
        desktopCamera.backgroundColor=new Color(.13f,.2f,.27f);
        var light=new GameObject("Luz del taller").AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.5f;light.transform.rotation=Quaternion.Euler(45,-35,0);
        Shape("Suelo",PrimitiveType.Cube,transform,new Vector3(0,-.08f,2),new Vector3(12,.16f,12),dark,true);
        Shape("Mesa",PrimitiveType.Cube,transform,new Vector3(0,.98f,2),new Vector3(4.2f,.14f,2.1f),metal,true);
        foreach(float x in new[]{-1.8f,1.8f})Shape("Pata",PrimitiveType.Cube,transform,new Vector3(x,.45f,2),new Vector3(.12f,.9f,1.5f),dark);
        int count=advanced?3:2;
        for(int i=0;i<count;i++)
        {
            float x=advanced?(i-1)*1.2f:(i==0?-.95f:.95f);
            var dock=new GameObject("Receptor "+i).transform;dock.SetParent(transform,false);dock.position=new Vector3(x,1.25f,2.6f);docks.Add(dock);
            Shape("Bandeja",PrimitiveType.Cube,dock,new Vector3(0,-.13f,0),new Vector3(.85f,.08f,.7f),i%2==0?amber:cyan);
            WorldLabel(advanced?(i==0?"1 · BATERÍA":i==1?"2 · FUSIBLE\nGiro Z: 90°":"3 · ACOPLE\nEscala: 80%"):(i==0?"CUADRADOS":"CILINDROS"),new Vector3(x,1.7f,3));
        }
        if(advanced)
        {
            valve=new GameObject("Válvula").transform;valve.SetParent(transform,false);valve.position=new Vector3(1.7f,1.25f,2.1f);
            Shape("Rueda",PrimitiveType.Cylinder,valve,Vector3.zero,new Vector3(.3f,.025f,.3f),amber);
            Shape("Manecilla",PrimitiveType.Cube,valve,new Vector3(0,.04f,.06f),new Vector3(.04f,.04f,.22f),dark);
            var c=valve.gameObject.AddComponent<SphereCollider>();c.radius=.18f;
            valve.gameObject.AddComponent<XRSimpleInteractable>().selectEntered.AddListener(_=>TurnValve());
            indicator=Shape("Estado",PrimitiveType.Sphere,transform,new Vector3(-1.75f,1.35f,2.8f),Vector3.one*.2f,amber).GetComponent<Renderer>();
            fan=new GameObject("Ventilador").transform;fan.SetParent(transform,false);fan.position=new Vector3(-2.0f,1.8f,3.7f);
            for(int i=0;i<3;i++){var blade=Shape("Aspa",PrimitiveType.Cube,fan,Vector3.zero,new Vector3(.48f,.07f,.06f),cyan);blade.transform.localRotation=Quaternion.Euler(0,0,i*60);}
        }
    }
    void BuildPieces()
    {
        for(int i=0;i<(advanced?3:6);i++)
        {
            int index=i;var root=new GameObject("Pieza "+(i+1)).transform;root.SetParent(transform,false);
            root.position=new Vector3(advanced?(i-1)*1.1f:-1.5f+i*.6f,1.27f,1.35f);
            pieces.Add(root);starts.Add(root.position);placed.Add(false);
            var body=root.gameObject.AddComponent<Rigidbody>();body.isKinematic=true;body.useGravity=false;
            var col=root.gameObject.AddComponent<BoxCollider>();col.size=Vector3.one*.3f;
            Shape("Cuerpo",!advanced&&i%2==1?PrimitiveType.Cylinder:PrimitiveType.Cube,root,Vector3.zero,new Vector3(.25f,.22f,.25f),i%2==0?amber:cyan);
            if(advanced)
            {
                if(i==0){for(int n=0;n<2;n++)Shape("Terminal",PrimitiveType.Cylinder,root,new Vector3(n==0?-.07f:.07f,.15f,0),new Vector3(.055f,.035f,.055f),metal);}
                if(i==1){Shape("Fusible",PrimitiveType.Cylinder,root,Vector3.zero,new Vector3(.1f,.24f,.1f),white);}
                if(i==2){for(int n=0;n<6;n++){float angle=n*Mathf.PI/3;Shape("Diente",PrimitiveType.Cube,root,new Vector3(Mathf.Sin(angle)*.16f,0,Mathf.Cos(angle)*.16f),new Vector3(.09f,.16f,.09f),metal);}}
            }
            var grab=root.gameObject.AddComponent<XRGrabInteractable>();grab.trackScale=false;grab.throwOnDetach=false;grab.movementType=XRBaseInteractable.MovementType.Kinematic;
            grab.selectEntered.AddListener(_=>Selected=index);grab.selectExited.AddListener(_=>TryPlace(index));grabs.Add(grab);
        }
    }
    public bool BeginDrag(Vector2 screen)
    {
        if(!Desktop||Completed)return false;Physics.SyncTransforms();var ray=desktopCamera.ScreenPointToRay(screen);
        for(int i=0;i<pieces.Count;i++)if(!placed[i]&&pieces[i].GetComponent<Collider>().Raycast(ray,out var hit,15))
        {
            Selected=i;dragPlane=new Plane(desktopCamera.transform.forward,pieces[i].position);
            if(!dragPlane.Raycast(ray,out float d))return false;dragOffset=pieces[i].position-ray.GetPoint(d);dragging=true;return true;
        }
        return false;
    }
    public void Drag(Vector2 screen){if(dragging&&dragPlane.Raycast(desktopCamera.ScreenPointToRay(screen),out float d))pieces[Selected].position=desktopCamera.ScreenPointToRay(screen).GetPoint(d)+dragOffset;}
    public void EndDrag()
    {
        if(!dragging)return;dragging=false;
        var piece=pieces[Selected];int nearest=-1;float best=desktopCamera.pixelHeight*.08f;
        for(int i=0;i<docks.Count;i++){float distance=Vector2.Distance(desktopCamera.WorldToScreenPoint(piece.position),desktopCamera.WorldToScreenPoint(docks[i].position));if(distance<best){best=distance;nearest=i;}}
        if(nearest>=0)piece.position=docks[nearest].position;
        TryPlace(Selected);
    }
    public bool TryPlace(int index)
    {
        if(placed[index])return false;
        var p=pieces[index];bool near=Vector3.Distance(p.position,Dock(index).position)<.27f;
        if(!near){message="Acerca la pieza a la bandeja correcta.";Errors++;Tone(160);return false;}
        if(advanced&&(Quaternion.Angle(p.rotation,RequiredRotation(index))>12||Mathf.Abs(p.localScale.x-RequiredScale(index))>.04f))
        {message=index==1?"Fusible: gira 90° sobre Z.":"Acople: ajusta la escala al 80%.";Errors++;Tone(160);return false;}
        p.SetPositionAndRotation(Dock(index).position+(!advanced?Vector3.up*.25f*(index/2):Vector3.zero),RequiredRotation(index));p.localScale=Vector3.one*RequiredScale(index);placed[index]=true;grabs[index].enabled=false;Delivered++;
        message=advanced?"Pieza instalada.":"Paquete clasificado.";Tone(650);Haptic(.2f);
        if(!advanced&&Delivered==Count){Completed=true;message="¡Clasificación completada! Pulsa Reiniciar para repetir.";}
        if(advanced&&Delivered==Count)message="Piezas listas. Presión al 50% y después ACTIVAR.";
        return true;
    }
    public void RotateSelected(){if(Selected>=0&&!placed[Selected])pieces[Selected].Rotate(0,0,15,Space.Self);}
    public void ScaleSelected(float delta){if(Selected>=0&&!placed[Selected])pieces[Selected].localScale=Vector3.one*Mathf.Clamp(pieces[Selected].localScale.x+delta,.6f,1.4f);}
    public void TurnValve(){if(!advanced||Completed)return;Pressure=Pressure>=1?0:Pressure+.25f;valve.localRotation=Quaternion.Euler(0,Pressure*270,0);message=$"Presión: {Pressure*100:0}% · objetivo 50%.";Tone(420);}
    public bool Activate()
    {
        if(!advanced||Completed)return false;
        if(Delivered!=Count||!Mathf.Approximately(Pressure,.5f)){message="Bloqueo: instala las tres piezas y ajusta la presión al 50%.";Errors++;Tone(160);return false;}
        Completed=true;indicator.sharedMaterial=green;message="¡Estación reparada y en marcha!";Tone(950);Haptic(.5f);return true;
    }
    public void ResetTask()
    {
        if(IsHeld)return;dragging=false;Completed=false;Delivered=Errors=0;Pressure=0;Selected=-1;started=Time.time;
        for(int i=0;i<Count;i++){placed[i]=false;pieces[i].SetPositionAndRotation(starts[i],Quaternion.identity);pieces[i].localScale=Vector3.one;grabs[i].enabled=!Desktop;}
        if(advanced){indicator.sharedMaterial=amber;valve.rotation=Quaternion.identity;}
        message="Nueva tarea preparada.";
    }
    public void ToggleSettings(){SettingsVisible=!SettingsVisible;foreach(var p in panels)p.SetActive(SettingsVisible);RefreshOptions();}
    public void ToggleNavigation(){if(dragging||IsHeld)return;Continuous=!Continuous;ApplyNavigation();RefreshOptions();}
    public void ToggleTurn(){Smooth=!Smooth;ApplyNavigation();RefreshOptions();}
    public void CycleSpeed(){Speed=Speed>=2?.5f:Speed+.5f;ApplyNavigation();RefreshOptions();}
    public void GoTo(int station)
    {
        if(dragging||IsHeld)return;
        var positions=new[]{new Vector3(0,2.3f,-2.1f),new Vector3(-2.5f,2.1f,1),new Vector3(2.5f,2.1f,1)};
        var pos=positions[Mathf.Clamp(station,0,2)];
        if(Desktop){desktopCamera.transform.position=pos;desktopCamera.transform.LookAt(new Vector3(0,1.2f,2));}
        else{var c=xrOrigin.GetComponentInChildren<Camera>(true);var offset=c.transform.position-xrOrigin.transform.position;offset.y=0;pos.y=xrOrigin.transform.position.y;xrOrigin.transform.position=pos-offset;}
    }
    void ApplyNavigation()
    {
        bool free=!dragging&&!IsHeld;
        if(move!=null){move.enabled=!Desktop&&Continuous&&free;move.moveSpeed=Speed;}
        if(teleport!=null)teleport.enabled=!Desktop&&!Continuous&&free;
        if(turn!=null){turn.enabled=!Desktop&&Smooth&&free;turn.turnSpeed=45;}
        if(snap!=null){snap.enabled=!Desktop&&!Smooth&&free;snap.turnAmount=30;}
    }
    void Update()
    {
        ApplyNavigation();
        if(Completed&&advanced)fan.Rotate(0,0,Time.deltaTime*180);
        foreach(var t in status)t.text=$"<b>{Delivered}/{Count}</b> {(advanced?"piezas instaladas":"paquetes clasificados")}  ·  {Errors} intentos fallidos\n<size=15>{message}</size>\n<color=#F3C574>{(Selected>=0?"Pieza "+(Selected+1)+" · escala "+Mathf.RoundToInt(pieces[Selected].localScale.x*100)+"%":"Selecciona una pieza")}{(advanced?" · presión "+Pressure*100+"%":"")}</color>";
        if(!Desktop)return;
        var keys=Keyboard.current;var mouse=Mouse.current;
        if(keys!=null){if(keys.tabKey.wasPressedThisFrame)ToggleSettings();if(keys.eKey.wasPressedThisFrame)RotateSelected();if(keys.rKey.wasPressedThisFrame)ResetTask();}
        if(mouse!=null)
        {
            bool ui=EventSystem.current!=null&&EventSystem.current.IsPointerOverGameObject();
            if(mouse.leftButton.wasPressedThisFrame&&!ui)
            {
                var ray=desktopCamera.ScreenPointToRay(mouse.position.ReadValue());
                if(advanced&&valve.GetComponent<Collider>().Raycast(ray,out var hit,15))TurnValve();else BeginDrag(mouse.position.ReadValue());
            }
            if(dragging&&mouse.leftButton.isPressed)Drag(mouse.position.ReadValue());
            if(mouse.leftButton.wasReleasedThisFrame)EndDrag();
            if(!dragging&&!ui&&mouse.scroll.ReadValue().y!=0)ScaleSelected(Mathf.Sign(mouse.scroll.ReadValue().y)*.05f);
        }
        if(keys!=null&&Continuous&&!dragging)
        {
            var v=Vector3.zero;if(keys.wKey.isPressed)v+=desktopCamera.transform.forward;if(keys.sKey.isPressed)v-=desktopCamera.transform.forward;
            if(keys.aKey.isPressed)v-=desktopCamera.transform.right;if(keys.dKey.isPressed)v+=desktopCamera.transform.right;v.y=0;
            var p=desktopCamera.transform.position+Vector3.ClampMagnitude(v,1)*Speed*Time.deltaTime;p.x=Mathf.Clamp(p.x,-4,4);p.z=Mathf.Clamp(p.z,-4,4);desktopCamera.transform.position=p;
        }
    }
    Canvas MakeCanvas(string name,bool world)
    {
        var go=new GameObject(name,typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));go.transform.SetParent(transform,false);
        var c=go.GetComponent<Canvas>();c.renderMode=world?RenderMode.WorldSpace:RenderMode.ScreenSpaceCamera;c.worldCamera=world?xrOrigin.GetComponentInChildren<Camera>(true):desktopCamera;c.planeDistance=.5f;
        ((RectTransform)go.transform).sizeDelta=new Vector2(1100,720);
        if(world)go.AddComponent<TrackedDeviceGraphicRaycaster>();else{go.AddComponent<GraphicRaycaster>();var scaler=go.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1100,720);}
        return c;
    }
    GameObject Panel(Transform parent,string name,Vector2 position,Vector2 size)
    {
        var go=new GameObject(name,typeof(RectTransform),typeof(Image));go.transform.SetParent(parent,false);var r=(RectTransform)go.transform;r.anchoredPosition=position;r.sizeDelta=size;
        go.GetComponent<Image>().color=new Color(.035f,.065f,.09f,.95f);return go;
    }
    TMP_Text Text(Transform parent,string text,float y,float size,float width=700,float height=40)
    {
        var go=new GameObject("Texto",typeof(RectTransform),typeof(TextMeshProUGUI));go.transform.SetParent(parent,false);var r=(RectTransform)go.transform;r.anchoredPosition=new Vector2(0,y);r.sizeDelta=new Vector2(width,height);
        var t=go.GetComponent<TextMeshProUGUI>();t.text=text;t.font=TMP_Settings.defaultFontAsset;t.fontSize=size;t.alignment=TextAlignmentOptions.Center;t.color=Color.white;t.raycastTarget=false;return t;
    }
    void Button(Transform parent,string name,float x,float y,UnityEngine.Events.UnityAction action,float width=155,string key=null)
    {
        var go=Panel(parent,name,new Vector2(x,y),new Vector2(width,38));go.GetComponent<Image>().color=new Color(.15f,.27f,.33f);
        var b=go.AddComponent<Button>();b.targetGraphic=go.GetComponent<Image>();b.onClick.AddListener(action);var t=Text(go.transform,name,0,14,width-8,34);
        if(key!=null){if(!options.ContainsKey(key))options[key]=new List<TMP_Text>();options[key].Add(t);}
    }
    void RefreshOptions()
    {
        foreach(var entry in options)foreach(var t in entry.Value)t.text=entry.Key=="settings"?(SettingsVisible?"CERRAR AJUSTES":"AJUSTES"):entry.Key=="nav"?(Continuous?"Movimiento continuo":"Teletransporte"):entry.Key=="turn"?(Smooth?"Giro suave":"Giro por pasos"):"Velocidad: "+Speed.ToString("0.0")+" m/s";
    }
    void BuildUI()
    {
        desktopUI=MakeCanvas("Panel escritorio",false);worldUI=MakeCanvas("Panel VR",true);
        worldUI.transform.position=new Vector3(-1.6f,1.7f,1);worldUI.transform.rotation=Quaternion.Euler(0,-25,0);worldUI.transform.localScale=Vector3.one*.0014f;
        foreach(var c in new[]{desktopUI,worldUI})
        {
            var header=Panel(c.transform,"Marcador",new Vector2(-100,275),new Vector2(840,125));
            Text(header.transform,advanced?"<b>TALLER / ESTACIÓN DE ENERGÍA</b>":"<b>LOGÍSTICA / CLASIFICA LOS PAQUETES</b>",40,20,800);
            status.Add(Text(header.transform,"",-18,18,810,78));
            Button(c.transform,"AJUSTES",415,315,ToggleSettings,210,"settings");
            var panel=Panel(c.transform,"Configuración",new Vector2(395,60),new Vector2(270,380));panels.Add(panel);
            Text(panel.transform,"<b>COMODIDAD</b>",153,20,250);
            Button(panel.transform,"MOVIMIENTO",0,102,ToggleNavigation,240,"nav");Button(panel.transform,"GIRO",0,55,ToggleTurn,240,"turn");Button(panel.transform,"VELOCIDAD",0,8,CycleSpeed,240,"speed");
            Text(panel.transform,"<b>PUNTOS DE VISTA</b>",-40,14,250);
            Button(panel.transform,"FRENTE",0,-83,()=>GoTo(0),240);Button(panel.transform,"IZQUIERDA",-62,-135,()=>GoTo(1),116);Button(panel.transform,"DERECHA",62,-135,()=>GoTo(2),116);panel.SetActive(false);
            var bar=Panel(c.transform,"Acciones",new Vector2(0,-255),new Vector2(1010,65));
            Button(bar.transform,"GIRAR +15°",-410,0,RotateSelected);Button(bar.transform,"TAMAÑO -",-245,0,()=>ScaleSelected(-.05f));Button(bar.transform,"TAMAÑO +",-80,0,()=>ScaleSelected(.05f));
            if(advanced){Button(bar.transform,"VÁLVULA",85,0,TurnValve);Button(bar.transform,"ACTIVAR",250,0,()=>Activate());}
            Button(bar.transform,"REINICIAR",415,0,ResetTask);
            var help=Panel(c.transform,"Ayuda",new Vector2(0,-320),new Vector2(1060,45));
            Text(help.transform,c==desktopUI?"Arrastra y suelta · E: girar · Rueda: tamaño · TAB: ajustes · R: reiniciar · WASD: movimiento continuo":"Agarra las piezas y suéltalas en las bandejas · Usa los botones para girar, escalar y configurar",0,13,1040,40);
        }
        RefreshOptions();worldUI.gameObject.SetActive(false);
    }
    void Haptic(float amount){foreach(var node in new[]{XRNode.LeftHand,XRNode.RightHand}){var d=InputDevices.GetDeviceAtXRNode(node);if(d.TryGetHapticCapabilities(out var c)&&c.supportsImpulse)d.SendHapticImpulse(0,amount,.05f);}}
    void Tone(float f){var data=new float[2205];for(int i=0;i<data.Length;i++)data[i]=Mathf.Sin(i*f*2*Mathf.PI/22050)*.08f*(1-(float)i/data.Length);var clip=AudioClip.Create("Feedback",data.Length,1,22050,false);clip.SetData(data,0);sound.PlayOneShot(clip);Destroy(clip,.3f);}
    void OnDestroy(){foreach(var m in materials)if(m!=null)Destroy(m);}
}
