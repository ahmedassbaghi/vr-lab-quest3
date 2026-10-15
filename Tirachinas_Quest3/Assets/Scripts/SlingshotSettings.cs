using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;

public partial class SlingshotRange
{
    public bool SettingsVisible { get; private set; }
    public bool ShowTrajectory { get; private set; } = true;
    public bool ContinuousNavigation { get; private set; }
    public bool SmoothTurn { get; private set; }
    public float MovementSpeed { get; private set; } = 1;
    public float TargetSize { get; private set; } = 1;
    public int Station { get; private set; } = 1;
    public int Level { get; private set; }
    public string LevelName => Level==0?"botella fija":Level==1?"disco movil":"esfera oscilante";
    readonly List<GameObject> settingsPanels = new List<GameObject>();
    readonly List<GameObject> helpPanels = new List<GameObject>();
    readonly Dictionary<string,List<TMP_Text>> settingLabels = new Dictionary<string,List<TMP_Text>>();
    bool showHelp = true;
    ContinuousMoveProvider moveProvider;
    ContinuousTurnProvider turnProvider;
    SnapTurnProvider snapProvider;
    TeleportationProvider teleportProvider;
    TeleportationArea floorArea;
    readonly float[] distances = {3,5.65f,7.5f};

    void InitializeNavigation()
    {
        moveProvider=xrOrigin.GetComponentInChildren<ContinuousMoveProvider>(true);
        turnProvider=xrOrigin.GetComponentInChildren<ContinuousTurnProvider>(true);
        snapProvider=xrOrigin.GetComponentInChildren<SnapTurnProvider>(true);
        teleportProvider=xrOrigin.GetComponentInChildren<TeleportationProvider>(true);
        var floor=transform.Find("Suelo");
        floorArea=floor.gameObject.AddComponent<TeleportationArea>();floorArea.teleportationProvider=teleportProvider;
        for(int i=0;i<distances.Length;i++)
        {
            float z=6-distances[i];
            Shape("Puesto "+(i+1),PrimitiveType.Cube,transform,new Vector3(.8f,.015f,z-1.5f),new Vector3(1.8f,.012f,.06f),cream);
            var sign=new GameObject("Distancia puesto "+(i+1)).AddComponent<TextMeshPro>();
            sign.transform.position=new Vector3(-1.25f,.2f,z);sign.text=$"<b>{distances[i]:0.0} m</b>";
            sign.fontSize=2;sign.color=Color.white;sign.alignment=TextAlignmentOptions.Center;
            sign.rectTransform.sizeDelta=new Vector2(1,.5f);sign.transform.rotation=Quaternion.Euler(45,0,0);
        }
    }
    public void ToggleSettings()
    {
        SettingsVisible=!SettingsVisible;
        foreach(var panel in settingsPanels)panel.SetActive(SettingsVisible);
        RefreshSettingLabels();
    }
    public void ToggleTrajectory(){ShowTrajectory=!ShowTrajectory;RefreshSettingLabels();}
    public void ToggleNavigation(){if(Busy())return;ContinuousNavigation=!ContinuousNavigation;ApplyNavigation();RefreshSettingLabels();}
    public void ToggleTurning(){SmoothTurn=!SmoothTurn;ApplyNavigation();RefreshSettingLabels();}
    public void CycleSpeed(){MovementSpeed=MovementSpeed>=2?.5f:MovementSpeed+.5f;ApplyNavigation();RefreshSettingLabels();}
    public void CycleDifficulty()
    {
        if(Busy())return;
        Level=(Level+1)%3;
        RespawnBottle();RefreshSettingLabels();
    }
    public void ToggleHelp(){showHelp=!showHelp;foreach(var panel in helpPanels)panel.SetActive(showHelp);RefreshSettingLabels();}
    bool Busy()=>drawing||pouchGrab.isSelected||frame.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>().isSelected;
    public void GoToStation(int index)
    {
        if(Busy()) { message="Suelta el tirachinas antes de cambiar de puesto.";return; }
        Station=Mathf.Clamp(index,0,2);
        Vector3 previous=initialFrame;initialFrame=new Vector3(0,1.22f,6-distances[Station]);
        Vector3 delta=initialFrame-previous;
        frame.position=initialFrame;frame.rotation=Quaternion.LookRotation(new Vector3(0,.14f,1));pouch.position=Anchor;
        if(Desktop)
        {
            desktopCamera.transform.position=new Vector3(.7f,1.85f,initialFrame.z-2);
            desktopCamera.transform.LookAt(new Vector3(0,1.5f,6));
        }
        else
        {
            var camera=xrOrigin.GetComponentInChildren<Camera>(true);
            var destination=new Vector3(.5f,xrOrigin.transform.position.y,initialFrame.z-1.4f);
            var offset=camera.transform.position-xrOrigin.transform.position;offset.y=0;
            xrOrigin.transform.position=destination-offset;
        }
        foreach(string name in new[]{"Caja de municion","Soporte municion"})transform.Find(name).position+=delta;
        for(int i=0;i<ammunition.Count;i++)ammunition[i].transform.position=new Vector3(-.77f+(i%2)*.17f,1.02f,initialFrame.z+(i/2)*.17f);
        worldUI.transform.position=new Vector3(-1.15f,1.5f,initialFrame.z+.45f);
        message=$"Puesto {Station+1}: {distances[Station]:0.0} metros.";RefreshSettingLabels();
    }
    void ApplyNavigation()
    {
        bool blocked=drawing||pouchGrab.isSelected;
        if(moveProvider!=null){moveProvider.enabled=!Desktop&&ContinuousNavigation&&!blocked;moveProvider.moveSpeed=MovementSpeed;}
        if(teleportProvider!=null)teleportProvider.enabled=!Desktop&&!ContinuousNavigation&&!blocked;
        if(floorArea!=null)floorArea.enabled=!Desktop&&!ContinuousNavigation&&!blocked;
        if(snapProvider!=null){snapProvider.enabled=!Desktop&&!SmoothTurn&&!blocked;snapProvider.turnAmount=30;}
        if(turnProvider!=null){turnProvider.enabled=!Desktop&&SmoothTurn&&!blocked;turnProvider.turnSpeed=45;}
    }
    void UpdateNavigation()
    {
        ApplyNavigation();
        if(bottle!=null&&!BottleDown&&Level>0)
        {
            float x=Mathf.Sin(Time.time*(Level==1?1.2f:1.9f))*(Level==1?.9f:1.05f);
            float y=Level==1?1.45f:1.65f+Mathf.Sin(Time.time*2.7f)*.35f;
            bottle.MovePosition(new Vector3(x,y,6));
        }
        if(!Desktop||!ContinuousNavigation||drawing||Keyboard.current==null)return;
        var keys=Keyboard.current;Vector3 direction=Vector3.zero;
        if(keys.wKey.isPressed)direction+=desktopCamera.transform.forward;if(keys.sKey.isPressed)direction-=desktopCamera.transform.forward;
        if(keys.aKey.isPressed)direction-=desktopCamera.transform.right;if(keys.dKey.isPressed)direction+=desktopCamera.transform.right;
        direction.y=0;var delta=Vector3.ClampMagnitude(direction,1)*MovementSpeed*Time.deltaTime;
        var next=desktopCamera.transform.position+delta;next.x=Mathf.Clamp(next.x,-3,3);next.z=Mathf.Clamp(next.z,-4,4);
        delta=next-desktopCamera.transform.position;desktopCamera.transform.position=next;
        frame.position+=delta;pouch.position+=delta;
    }
    void RefreshSettingLabels()
    {
        SetLabel("settings",SettingsVisible?"CERRAR AJUSTES":"AJUSTES");
        SetLabel("navigation",ContinuousNavigation?"Movimiento: continuo":"Movimiento: teletransporte");
        SetLabel("turn",SmoothTurn?"Giro: suave":"Giro: pasos de 30°");
        SetLabel("speed",$"Velocidad: {MovementSpeed:0.0} m/s");
        SetLabel("difficulty",$"Nivel {Level+1}: {LevelName}");
        SetLabel("trajectory",ShowTrajectory?"Trayectoria: visible":"Trayectoria: oculta");
        SetLabel("help",showHelp?"Ayuda: visible":"Ayuda: oculta");
        SetLabel("station1","3 m");SetLabel("station2","5.7 m");SetLabel("station3","7.5 m");
        SetLabel("replace","REPONER OBJETIVO");
    }
    void SetLabel(string key,string value){if(settingLabels.TryGetValue(key,out var list))foreach(var text in list)text.text=value;}
    GameObject Panel(Transform parent,string name,Vector2 position,Vector2 dimensions)
    {
        var go=new GameObject(name,typeof(RectTransform),typeof(Image));go.transform.SetParent(parent,false);
        var rect=(RectTransform)go.transform;rect.anchoredPosition=position;rect.sizeDelta=dimensions;
        go.GetComponent<Image>().color=new Color(.035f,.06f,.085f,.94f);return go;
    }
    TMP_Text PrettyText(Transform parent,string value,float x,float y,float size,Vector2 dimensions)
    {
        var text=Text(parent,value,x,y,size,dimensions);text.color=new Color(.92f,.95f,.97f);text.lineSpacing=8;return text;
    }
    void SettingButton(Transform parent,string name,string key,float x,float y,UnityEngine.Events.UnityAction action,float width=264)
    {
        var go=new GameObject(name,typeof(RectTransform),typeof(Image),typeof(Button));go.transform.SetParent(parent,false);
        var rect=(RectTransform)go.transform;rect.anchoredPosition=new Vector2(x,y);rect.sizeDelta=new Vector2(width,38);
        var image=go.GetComponent<Image>();image.color=new Color(.13f,.23f,.29f);
        var button=go.GetComponent<Button>();button.targetGraphic=image;button.onClick.AddListener(action);
        var colors=button.colors;colors.highlightedColor=new Color(.8f,.94f,1);colors.pressedColor=new Color(.5f,.75f,.8f);button.colors=colors;
        var label=PrettyText(go.transform,name,0,0,14,new Vector2(width-16,34));
        if(key!=null){if(!settingLabels.ContainsKey(key))settingLabels[key]=new List<TMP_Text>();settingLabels[key].Add(label);}
    }
    void BuildInterfacePanels()
    {
        desktopUI=Canvas("Controles escritorio",false);worldUI=Canvas("Controles VR",true);
        worldUI.transform.position=new Vector3(-1.15f,1.5f,.8f);worldUI.transform.rotation=Quaternion.Euler(0,-25,0);worldUI.transform.localScale=Vector3.one*.0015f;
        foreach(var canvas in new[]{desktopUI,worldUI})
        {
            var hud=Panel(canvas.transform,"Marcador",new Vector2(-300,266),new Vector2(450,145));
            PrettyText(hud.transform,"<b>CAMPO DE TIRO</b>  <color=#F4C879>/ TIRACHINAS</color>",0,48,17,new Vector2(430,30));
            labels.Add(PrettyText(hud.transform,"",0,-12,19,new Vector2(420,95)));
            SettingButton(canvas.transform,"AJUSTES","settings",405,310,ToggleSettings,240);
            var panel=Panel(canvas.transform,"Panel de configuracion",new Vector2(390,15),new Vector2(292,500));settingsPanels.Add(panel);
            PrettyText(panel.transform,"<b>CONFIGURACION</b>",0,216,21,new Vector2(270,36));
            PrettyText(panel.transform,"Comodidad y ayudas de tiro",0,183,13,new Vector2(270,26));
            SettingButton(panel.transform,"MOVIMIENTO","navigation",0,142,ToggleNavigation);
            SettingButton(panel.transform,"GIRO","turn",0,96,ToggleTurning);
            SettingButton(panel.transform,"VELOCIDAD","speed",0,50,CycleSpeed);
            SettingButton(panel.transform,"DIFICULTAD","difficulty",0,4,CycleDifficulty);
            SettingButton(panel.transform,"TRAYECTORIA","trajectory",0,-42,ToggleTrajectory);
            SettingButton(panel.transform,"AYUDA","help",0,-88,ToggleHelp);
            PrettyText(panel.transform,"<b>PUESTO DE TIRO</b>",0,-135,14,new Vector2(270,26));
            SettingButton(panel.transform,"PUESTO 1","station1",-88,-176,()=>GoToStation(0),80);
            SettingButton(panel.transform,"PUESTO 2","station2",0,-176,()=>GoToStation(1),80);
            SettingButton(panel.transform,"PUESTO 3","station3",88,-176,()=>GoToStation(2),80);
            PrettyText(panel.transform,"Cerca        Medio        Lejos",0,-211,13,new Vector2(270,26));
            panel.SetActive(false);
            var bar=Panel(canvas.transform,"Acciones de tiro",new Vector2(0,-265),new Vector2(600,62));
            SettingButton(bar.transform,"CARGAR",null,-190,0,Load,175);
            SettingButton(bar.transform,"REPONER BOTELLA","replace",0,0,RespawnBottle,175);
            SettingButton(bar.transform,"REINICIAR",null,190,0,ResetGame,175);
            var help=Panel(canvas.transform,"Ayuda de controles",new Vector2(0,-320),new Vector2(1060,40));helpPanels.Add(help);
            PrettyText(help.transform,canvas==desktopUI?"<b>C</b> cargar   ·   <b>R</b> reponer   ·   <b>TAB</b> ajustes   |   Apunta → manten clic y baja el raton → suelta":"Agarra el mango → carga una bola en la bolsa → tira de la bolsa → suelta",0,0,14,new Vector2(1040,36));
        }
        RefreshSettingLabels();worldUI.gameObject.SetActive(false);
    }
}
