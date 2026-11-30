using System;
using System.IO;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public sealed class RastroGame : MonoBehaviour
{
    public Shader lit, roomDepth;

    enum Phase { Cover, Approach, Peek, Cross, Retreat, Marked }
    enum Mode { Setup, Field, Pause, Result }
    readonly struct Route
    {
        public readonly Vector3 shelter, peek, exit, station;
        public Route(Vector3 shelter,Vector3 peek,Vector3 exit,Vector3 station)
        { this.shelter=shelter;this.peek=peek;this.exit=exit;this.station=station; }
    }
    static readonly string[] Missions={"Primer rastro","Entre coberturas","Doble registro"};
    static readonly string[] Levels={"Exploración","Operativo","Experto"};
    readonly AulaInput input=new();
    readonly Route[] routes=new Route[2];
    RastroArt art;
    RastroRoom room;
    RastroLynx animal;
    Camera eye;
    AudioSource speaker;
    AudioClip shot, mark, rustle, load;
    Transform tool, ring, pulse, dot, board, contactShadow, menuBeam;
    readonly Transform[] actions=new Transform[4];
    readonly TextMesh[] labels=new TextMesh[4];
    readonly Renderer[] buttonFaces=new Renderer[4];
    readonly MaterialPropertyBlock buttonTint=new();
    static readonly int BaseColor=Shader.PropertyToID("_BaseColor");
    static readonly Color SecondaryButton=new(.16f,.23f,.25f);
    int hovering=-1, beamHand=-1;
    Vector2 beamTarget;
    bool beamOnPanel, singleRoute, returnHome;
    float nextSpaceReport, noticeUntil;
    string spaceHint="", spaceCounts="";
    TextMesh heading, kicker, guidance, readings;
    Mode mode;
    Phase phase;
    int mission, marked, ammo, attempts, misses, difficulty=1;
    bool sim, qa, capture, left, won, planReady, moved, armed, focus=true;
    bool qaTriedBlock, qaDidReload, qaSawPeek;
    Vector3 startPosition, waypoint, playerHome, previousPlayer;
    Route current;
    float elapsed, timeInPhase, shotTimer, kick, proximity, reload, missing, uiTimer, qaClock;
    string notice="";
    string recording;
    RenderTexture rt;
    Texture2D pixels;
    int frame;
    float Timer => (mission==2?76:55)*(difficulty==0?1.35f:difficulty==2?.88f:1);
    int Need => mission==2?2:1;
    float VisibleWindow => (difficulty==0?2.2f:difficulty==2?.86f:1.42f)*(mission==0?1.18f:1);

    void Start()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        sim=false;
#else
        sim=true;
#endif
        var args=Environment.GetCommandLineArgs();
        qa=sim&&Array.IndexOf(args,"-rastro-qa")>=0;
        int idx=Array.IndexOf(args,"-rastro-record");
        capture=qa&&idx>=0&&idx+1<args.Length;
        if(capture)
        {
            recording=args[idx+1];
            Directory.CreateDirectory(recording);
            Time.captureFramerate=25;
        }
        if(qa) Application.runInBackground=true;
        left=PlayerPrefs.GetInt("Rastro.Left")!=0;
        difficulty=Mathf.Clamp(PlayerPrefs.GetInt("Rastro.Difficulty",1),0,2);
        if(qa) difficulty=1;
        Application.targetFrameRate=72;
        var rig=new GameObject("Origen XR");
        eye=new GameObject("Cámara de campo").AddComponent<Camera>();
        eye.tag="MainCamera";
        eye.transform.SetParent(rig.transform,false);
        eye.clearFlags=CameraClearFlags.SolidColor;
        eye.backgroundColor=sim?new Color(.075f,.102f,.12f):Color.clear;
        eye.nearClipPlane=.046f; eye.farClipPlane=30;
        eye.fieldOfView=sim?49:60;
        eye.gameObject.AddComponent<AudioListener>();
        if(sim) eye.transform.SetPositionAndRotation(new Vector3(0,1.63f,.15f),Quaternion.Euler(12,0,0));
        else
        {
            var origin=rig.AddComponent<XROrigin>();
            var offset=new GameObject("Camera Offset");
            offset.transform.SetParent(rig.transform,false);
            eye.transform.SetParent(offset.transform,false);
            origin.Camera=eye;
            origin.CameraFloorOffsetObject=offset;
            origin.RequestedTrackingOriginMode=XROrigin.TrackingOriginMode.Floor;
            var pose=eye.gameObject.AddComponent<TrackedPoseDriver>();
            pose.positionInput=new InputActionProperty(new InputAction("Posición",binding:"<XRHMD>/centerEyePosition"));
            pose.rotationInput=new InputActionProperty(new InputAction("Orientación",binding:"<XRHMD>/centerEyeRotation"));
        }
        input.Camera=eye;
        art=new RastroArt(lit);
        if(sim) art.Lab();
        room=new RastroRoom(rig.transform,eye,new Material(roomDepth),sim);
        animal=new RastroLynx(art.Fur());
        if(sim) contactShadow=art.ContactShadow(animal.Root);
        animal.Root.gameObject.SetActive(false);
        tool=art.Launcher();
        tool.gameObject.SetActive(false);
        ring=art.Footprints();
        ring.gameObject.SetActive(false);
        dot=art.Shape(null,"Retícula",PrimitiveType.Sphere,Vector3.zero,Vector3.one*.013f,RastroArt.Ice,true);
        pulse=art.Shape(null,"Pulso de marcaje",PrimitiveType.Cylinder,Vector3.zero,Vector3.one,RastroArt.Amber,true);
        dot.gameObject.SetActive(false);
        pulse.gameObject.SetActive(false);
        speaker=new GameObject("Audio de campo").AddComponent<AudioSource>();
        speaker.spatialBlend=.82f;
        speaker.minDistance=.5f; speaker.maxDistance=9;
        shot=Sound("Descarga",.22f,260,90,.39f);
        mark=Sound("Confirmación",.25f,460,880,.04f);
        rustle=Sound("Roce junto a la cobertura",.57f,94,52,.28f);
        load=Sound("Acople",.23f,170,360,.11f);
        Hud();
        SetMode(Mode.Setup);
        if(!sim) Debug.Log("RASTRO_HUD_READY: panel vinculado a la cámara del visor.");
        if(qa) Prepare();
    }

    void OnDestroy()
    {
        art?.Close();
        if(rt) Destroy(rt);
        if(pixels) Destroy(pixels);
    }

    void OnApplicationFocus(bool active)
    {
        focus=active;
        armed=false;
    }

    void Hud()
    {
        board=art.Group("Instrumento de campo",null,Vector3.zero);
        art.Box(board,"Placa",Vector3.zero,new Vector3(.76f,.34f,.019f),RastroArt.Ink,true);
        art.Box(board,"Marca de sección",new(-.355f,.054f,-.013f),new(.007f,.115f,.009f),RastroArt.Amber,true);
        kicker=art.Text(board,"",new(-.33f,.129f,-.016f),.030f,RastroArt.Ice,true);
        heading=art.Text(board,"",new(-.33f,.076f,-.016f),.067f,RastroArt.Paper,true);
        guidance=art.Text(board,"",new(-.33f,.012f,-.016f),.035f,RastroArt.Paper);
        readings=art.Text(board,"",new(-.33f,-.052f,-.016f),.031f,RastroArt.Amber,true);
        for(int i=0;i<4;i++)
        {
            actions[i]=art.Group("Control "+i,board,new Vector3((i-1.5f)*.176f,-.112f,-.013f));
            buttonFaces[i]=art.Box(actions[i],"Tecla",Vector3.zero,new Vector3(.165f,.054f,.012f),i==0?RastroArt.Amber:SecondaryButton,true).GetComponent<Renderer>();
            labels[i]=art.Text(actions[i],"",new(0,0,-.010f),.032f,i==0?RastroArt.Ink:RastroArt.Paper,true,TextAnchor.MiddleCenter);
        }
        if(!sim)
        {
            board.SetParent(eye.transform,false);
            art.MakeHeadsetHud(board);
            menuBeam=art.Shape(null,"Rayo del menú",PrimitiveType.Cylinder,Vector3.zero,Vector3.one,RastroArt.Ice,true);
            art.MakeHeadsetHud(menuBeam);
            menuBeam.gameObject.SetActive(false);
        }
    }

    void SetMode(Mode next)
    {
        mode=next;
        armed=false;
        bool inField=mode==Mode.Field;
        tool.gameObject.SetActive(inField);
        ring.gameObject.SetActive(inField);
        if(!inField) dot.gameObject.SetActive(false);
        for(int i=0;i<4;i++) actions[i].gameObject.SetActive(!inField);
        if(!sim)
        {
            board.localPosition=inField?new Vector3(-.32f,.20f,1.10f):new Vector3(0,-.035f,1.05f);
            board.localRotation=Quaternion.identity;
            board.localScale=Vector3.one*(inField?.61f:1f);
            menuBeam.gameObject.SetActive(false);
            beamHand=-1;
            Highlight(-1);
        }
        if(inField) return;
        if(sim)
        {
            var forward=Vector3.ProjectOnPlane(eye.transform.forward,Vector3.up).normalized;
            if(forward.sqrMagnitude<.5f) forward=Vector3.forward;
            board.localScale=Vector3.one;
            board.SetPositionAndRotation(eye.transform.position+forward*1.05f-Vector3.up*.035f,Quaternion.LookRotation(forward));
        }
        kicker.text=sim?"RASTRO NOCTURNO  /  SIMULACIÓN":"RASTRO NOCTURNO  /  QUEST 3";
        switch(mode)
        {
            case Mode.Setup:
                heading.text="Rastro nocturno";
                guidance.text=sim?"Entra en el laboratorio de observación.":"Leyendo el espacio del visor…";
                readings.text=sim?notice:"";
                nextSpaceReport=0;
                labels[0].text=planReady?"Comenzar":"Preparar";
                labels[1].text=sim?"Reubicar":"Escanear";
                break;
            case Mode.Pause:
                heading.text="En pausa";
                guidance.text="Vuelve al punto o reinicia el encuentro.";
                readings.text=notice;
                labels[0].text="Continuar";
                labels[1].text="Reiniciar";
                break;
            default:
                heading.text=won?"Marcaje registrado":"Rastro perdido";
                guidance.text=won&&mission==2?"Expedición completada.":won?"Prepara el siguiente recorrido.":"Puedes volver a intentarlo.";
                readings.text=$"MARCAS {marked}/{Need}    DISPAROS {attempts}";
                labels[0].text=won&&mission<2?"Siguiente":"Repetir";
                labels[1].text="Inicio";
                break;
        }
        labels[2].text=Levels[difficulty];
        labels[3].text=left?"Mano izq.":"Mano der.";
    }

    void Button(int selected)
    {
        if(selected==2)
        {
            difficulty=(difficulty+1)%3;
            PlayerPrefs.SetInt("Rastro.Difficulty",difficulty); PlayerPrefs.Save();
            SetMode(mode);
            return;
        }
        if(selected==3)
        {
            left=!left;
            PlayerPrefs.SetInt("Rastro.Left",left?1:0); PlayerPrefs.Save();
            SetMode(mode);
            return;
        }
        if(mode==Mode.Setup)
        {
            if(selected==0)
            {
                if(planReady) Begin();
                else Prepare();
            }
            else if(sim){ planReady=false; notice=""; SetMode(Mode.Setup); }
            else
            {
                planReady=false;
                ShowNotice(room.Rescan(),5f);
                SetMode(Mode.Setup);
            }
        }
        else if(mode==Mode.Pause)
        {
            if(selected==1) Begin(); else SetMode(Mode.Field);
        }
        else if(selected==0)
        {
            if(won&&mission<2) mission++;
            Begin();
        }
        else
        {
            mission=0;
            animal.Root.gameObject.SetActive(false);
            SetMode(Mode.Setup);
        }
    }

    void Prepare()
    {
        planReady=room.Scan(eye);
        singleRoute=false;
        var at=eye.transform.position;
        playerHome=new Vector3(at.x,room.Floor,at.z);
        if(planReady)
        {
            if(sim)
            {
                playerHome=new Vector3(0,0,.15f);
                for(int i=0;i<2;i++)
                {
                    int sign=i==0?-1:1;
                    routes[i]=new Route(new Vector3(sign*.12f,0,3.44f),
                        new Vector3(sign*1.09f,0,3.48f),new Vector3(sign*1.87f,0,4.08f),
                        new Vector3(sign*.84f,0,.56f));
                }
            }
            else
            {
                bool leftRoute=FindRoute(at,eye.transform.forward,-1,out routes[0]);
                bool rightRoute=FindRoute(at,eye.transform.forward,1,out routes[1]);
                planReady=leftRoute||rightRoute;
                singleRoute=leftRoute!=rightRoute;
                if(singleRoute) routes[leftRoute?1:0]=routes[leftRoute?0:1];
                Debug.Log($"RASTRO_ROUTE left={leftRoute} right={rightRoute}");
            }
        }
        ShowNotice(planReady?"":room.Ready?"Gira hacia una mesa con paso libre.":room.Status,6f);
        SetMode(Mode.Setup);
        if(qa&&planReady) Begin();
    }

    void ShowNotice(string message,float seconds)
    {
        notice=message;
        noticeUntil=Time.unscaledTime+seconds;
    }

    static readonly Vector2[] StationOffsets={new(.66f,.25f),new(.56f,.05f),new(.52f,.42f),new(.40f,.38f)};

    bool FindRoute(Vector3 eyePosition,Vector3 view,int sign,out Route route)
    {
        route=default;
        var f=Vector3.ProjectOnPlane(view,Vector3.up).normalized;
        if(f.sqrMagnitude<.5f) f=Vector3.forward;
        var side=Vector3.Cross(Vector3.up,f)*sign;
        if(!room.FloorContains(playerHome)) return false;
        var waist=Vector3.up*.48f;
        foreach(var offset in StationOffsets)
        {
            var station=playerHome+side*offset.x+f*offset.y;
            if(!room.FloorContains(station)||!room.ClearRoute(playerHome+waist,station+waist)||
               !room.ClearRoute(playerHome+Vector3.up*.85f,station+Vector3.up*.85f)) continue;
            if(FindCoveredRoute(eyePosition,f,side,station,waist,out route)) return true;
        }
        return false;
    }

    bool FindCoveredRoute(Vector3 eyePosition,Vector3 f,Vector3 side,Vector3 station,Vector3 waist,out Route route)
    {
        route=default;
        var viewer=station+Vector3.up*(eyePosition.y-room.Floor);
        for(float distance=1.34f;distance<=3.9f;distance+=.18f)
        for(float offset=-.48f;offset<=.70f;offset+=.16f)
        {
            var shelter=playerHome+f*distance+side*offset;
            if(!room.FloorContains(shelter)||!room.Free(shelter+waist,.32f)||
               !room.Blocked(eyePosition,shelter+waist)||!room.Blocked(viewer,shelter+waist)) continue;
            for(float across=.47f;across<=1.34f;across+=.15f)
            {
                var peek=shelter+side*across;
                var exit=peek+side*.44f+f*.23f;
                if(!room.FloorContains(peek)||!room.FloorContains(exit)||room.Blocked(viewer,peek+waist)||
                   !room.ClearAnimalRoute(shelter+waist,peek+waist)||
                   !room.ClearAnimalRoute(peek+waist,exit+waist)) continue;
                route=new Route(shelter,peek,exit,station);
                return true;
            }
        }
        return false;
    }

    void Begin()
    {
        if(!planReady||!room.Stable())
        {
            planReady=false;
            ShowNotice("El espacio ha cambiado. Pulsa Preparar.",5f);
            SetMode(Mode.Setup);
            return;
        }
        marked=attempts=misses=0;
        elapsed=qaClock=reload=kick=shotTimer=missing=uiTimer=0;
        ammo=3;
        qaTriedBlock=qaDidReload=qaSawPeek=false;
        won=false; notice="";
        startPosition=playerHome;
        returnHome=false;
        if(qa) eye.transform.position=playerHome+Vector3.up*1.63f;
        SetMode(Mode.Field);
        Replay(mission%2);
    }

    void Replay(int side)
    {
        current=routes[side];
        ring.position=current.station;
        animal.Root.gameObject.SetActive(true);
        animal.Place(current.shelter,(current.peek-current.shelter).normalized);
        waypoint=current.shelter;
        moved=false;
        previousPlayer=eye.transform.position;
        proximity=.8f;
        SetPhase(Phase.Cover);
    }

    void SetPhase(Phase state)
    {
        phase=state;
        timeInPhase=0;
        if(phase==Phase.Approach) Play(rustle,animal.Root.position);
        if(phase==Phase.Peek) qaSawPeek=true;
    }

    void Update()
    {
        if(!focus&&!qa) return;
        var keys=Keyboard.current;
        if(mode!=Mode.Field)
        {
            if(qa&&mode==Mode.Result)
            {
                qaClock+=Delta;
                if(qaClock>1.35f)
                {
                    if(won&&mission<2){mission++;Begin();}
                    else {if(capture) recording=null;Application.Quit(won?0:6);}
                }
                return;
            }
            input.Read(sim);
            if(sim) HitMenu(input.right);
            else UpdateHandMenu();
            if(sim&&keys!=null&&keys.enterKey.wasPressedThisFrame) Button(0);
            return;
        }

        float dt=Delta;
        if(dt<=0)return;
        if(!room.Stable())
        {
            planReady=false;
            ShowNotice("Se perdió el mapa. Pulsa Preparar.",5f);
            animal.Root.gameObject.SetActive(false);
            SetMode(Mode.Setup);
            return;
        }
        if(sim&&keys!=null&&keys.escapeKey.wasPressedThisFrame){SetMode(Mode.Pause);return;}
        input.Read(sim);
        var primary=left&&!sim?input.left:input.right;
        var secondary=left&&!sim?input.right:input.left;
        if(!sim)
        {
            if(primary.tracked&&secondary.tracked)missing=0; else missing+=dt;
            if(missing>0)
            {
                armed=false;
                tool.gameObject.SetActive(false);
                dot.gameObject.SetActive(false);
                FieldHud("Muestra las dos manos.", true);
                return;
            }
            if(primary.pinch&&secondary.pinch&&Vector3.Distance(primary.point,secondary.point)>.48f)
            { notice=""; SetMode(Mode.Pause);return; }
        }
        tool.gameObject.SetActive(true);
        bool shoot, refill;
        Vector3 direction, origin;
        if(qa) Simulate(dt,out origin,out direction,out shoot,out refill);
        else if(sim)
        {
            ManualMove(dt,keys);
            var mouse=Mouse.current;
            var point=mouse!=null?mouse.position.ReadValue():new Vector2(Screen.width*.5f,Screen.height*.5f);
            var ray=eye.ScreenPointToRay(point);
            origin=eye.transform.position;
            direction=ray.direction;
            shoot=mouse!=null&&mouse.leftButton.wasPressedThisFrame;
            refill=keys!=null&&keys.rKey.wasPressedThisFrame;
        }
        else
        {
            origin=primary.palm+Vector3.up*.04f+primary.forward*.08f;
            direction=primary.forward;
            float supportDistance=Vector3.Distance(secondary.point,origin+direction*.18f);
            bool supported=supportDistance<.115f;
            if(!primary.pinch) armed=true;
            shoot=armed&&primary.pressed&&supported;
            if(primary.pressed)armed=false;
            refill=secondary.pressed&&supportDistance>.18f&&!primary.pinch;
        }
        if(direction.sqrMagnitude<.5f) direction=eye.transform.forward;
        AimTool(origin,direction,dt);
        if(refill&&ammo<3&&reload<=0){reload=.66f;Play(load,tool.position);}
        float previousReload=reload;
        reload=Mathf.Max(0,reload-dt);
        if(previousReload>0&&reload==0)ammo=3;
        shotTimer=Mathf.Max(0,shotTimer-dt);
        if(shotTimer<=.20f) pulse.gameObject.SetActive(false);
        if(shoot&&reload<=0&&shotTimer<=0) Fire(origin,direction);
        if(mode!=Mode.Field)return;
        elapsed+=dt;
        if(elapsed>=Timer){End(false);return;}
        TickAnimal(dt);
        FieldHud(notice,false);
    }

    float Delta => qa&&!capture ? .05f : Mathf.Min(Time.deltaTime,.05f);

    void HitMenu(AulaInput.Hand hand)
    {
        if(!hand.pressed) return;
        var mouse=Mouse.current;
        var ray=sim&&mouse!=null?eye.ScreenPointToRay(mouse.position.ReadValue()):new Ray(hand.palm,hand.forward);
        var plane=new Plane(-board.forward,board.position);
        if(!plane.Raycast(ray,out float d)||d>2) return;
        var target=board.InverseTransformPoint(ray.GetPoint(d));
        for(int i=0;i<actions.Length;i++)
        {
            var v=target-actions[i].localPosition;
            if(Mathf.Abs(v.x)<.083f&&Mathf.Abs(v.y)<.028f){Button(i);return;}
        }
    }

    void UpdateHandMenu()
    {
        var primary=left?input.left:input.right;
        var secondary=left?input.right:input.left;
        bool usePrimary=primary.menuTracked;
        bool primaryOnPanel=TryMenuTarget(primary,out var target);
        bool secondaryOnPanel=TryMenuTarget(secondary,out var other);
        if(!primaryOnPanel && (!usePrimary || secondaryOnPanel))
        {
            usePrimary=false;
            target=other;
        }
        bool onPanel=usePrimary?primaryOnPanel:secondaryOnPanel;
        var active=usePrimary?primary:secondary;
        if(mode==Mode.Setup)
        {
            if(Time.unscaledTime>=nextSpaceReport)
            {
                spaceHint=room.Report(out spaceCounts);
                nextSpaceReport=Time.unscaledTime+.25f;
            }
            kicker.text=spaceCounts;
            bool hasNotice=Time.unscaledTime<noticeUntil && notice!="";
            guidance.text=planReady?(singleRoute?"Zona lista · un paso lateral.":"Zona lista · dos pasos laterales."):
                hasNotice?notice:spaceHint!=""?spaceHint:"Mapa recibido. Pulsa Preparar.";
            readings.text=!active.menuTracked?"Muestra una mano al visor.":
                active.menuPinch?"Abre la pinza para volver a pulsar.":"Apunta al botón y junta índice y pulgar.";
        }
        if(!active.menuTracked)
        {
            beamHand=-1;
            menuBeam.gameObject.SetActive(false);
            Highlight(-1);
            return;
        }

        int handId=usePrimary?(left?0:1):(left?1:0);
        bool reset=beamHand!=handId || beamOnPanel!=onPanel;
        float blend=reset?1f:1f-Mathf.Exp(-24f*Time.unscaledDeltaTime);
        beamTarget=Vector2.Lerp(beamTarget,target,blend);
        beamHand=handId;
        beamOnPanel=onPanel;
        int button=onPanel?MenuButtonAt(beamTarget):-1;
        Highlight(button);

        var ray=active.menuRay;
        var end=onPanel?board.TransformPoint(new Vector3(beamTarget.x,beamTarget.y,-.022f)):ray.GetPoint(.65f);
        var segment=end-ray.origin;
        menuBeam.SetPositionAndRotation(ray.origin+segment*.5f,Quaternion.FromToRotation(Vector3.up,segment));
        menuBeam.localScale=new Vector3(.005f,segment.magnitude*.5f,.005f);
        menuBeam.gameObject.SetActive(true);
        if(button>=0&&active.menuPressed)
        {
            Debug.Log($"RASTRO_MENU_PINCH: {button}");
            Button(button);
        }
    }

    bool TryMenuTarget(AulaInput.Hand hand,out Vector2 target)
    {
        target=default;
        if(!hand.menuTracked) return false;
        var plane=new Plane(-board.forward,board.position);
        if(!plane.Raycast(hand.menuRay,out float distance)||distance>2f) return false;
        var hit=board.InverseTransformPoint(hand.menuRay.GetPoint(distance));
        target=new Vector2(hit.x,hit.y);
        return Mathf.Abs(hit.x)<=.395f && Mathf.Abs(hit.y)<=.18f;
    }

    int MenuButtonAt(Vector2 target)
    {
        for(int i=0;i<actions.Length;i++)
        {
            var offset=target-(Vector2)actions[i].localPosition;
            if(Mathf.Abs(offset.x)<.088f&&Mathf.Abs(offset.y)<.047f) return i;
        }
        return -1;
    }

    void Highlight(int button)
    {
        if(hovering==button) return;
        if(hovering>=0)
        {
            buttonFaces[hovering].SetPropertyBlock(null);
            labels[hovering].color=hovering==0?RastroArt.Ink:RastroArt.Paper;
        }
        hovering=button;
        if(button<0) return;
        buttonTint.SetColor(BaseColor,RastroArt.Ice);
        buttonFaces[button].SetPropertyBlock(buttonTint);
        labels[button].color=RastroArt.Ink;
    }

    void ManualMove(float dt,Keyboard keys)
    {
        if(keys==null)return;
        float x=(keys.dKey.isPressed?1:0)-(keys.aKey.isPressed?1:0);
        float z=(keys.wKey.isPressed?1:0)-(keys.sKey.isPressed?1:0);
        MoveView(new Vector3(x,0,z).normalized*dt*1.04f);
    }

    void MoveView(Vector3 delta)
    {
        var original=eye.transform.position;
        var position=original+delta;
        position.x=Mathf.Clamp(position.x,-2.45f,2.45f);
        position.z=Mathf.Clamp(position.z,-.30f,2.28f);
        if(room.ClearRoute(original-Vector3.up*.55f,position-Vector3.up*.55f)) eye.transform.position=position;
    }

    void Simulate(float dt,out Vector3 origin,out Vector3 direction,out bool fire,out bool refill)
    {
        qaClock+=dt;
        if(qaClock>1.20f)
        {
            var desired=(current.station+Vector3.up*1.63f)-eye.transform.position;
            MoveView(Vector3.ClampMagnitude(desired, dt*1.0f));
        }
        var sight=animal.Root.position+Vector3.up*.42f;
        var ideal=Quaternion.LookRotation(sight-eye.transform.position,Vector3.up);
        eye.transform.rotation=Quaternion.Slerp(eye.transform.rotation,ideal,dt*(phase==Phase.Cover?1.15f:3.4f));
        origin=eye.transform.position;
        direction=(sight-origin).normalized;
        fire=false;
        refill=false;
        if(!qaTriedBlock&&qaClock>.72f&&qaClock<1.15f)
        {qaTriedBlock=true; fire=true;}
        if(!qaDidReload&&ammo==2&&qaClock>1.12f)
        {qaDidReload=true; refill=true;}
        if((phase==Phase.Peek&&timeInPhase>VisibleWindow*.62f ||
            phase==Phase.Cross&&timeInPhase>.25f)&&shotTimer<=0&&ammo>0&&
           !room.Blocked(origin,sight)) fire=true;
    }

    void AimTool(Vector3 origin,Vector3 direction,float dt)
    {
        var aimed=Quaternion.LookRotation(direction,Vector3.up);
        var next=sim?eye.transform.position+eye.transform.right*.17f-eye.transform.up*.186f+
            eye.transform.forward*.38f:origin;
        kick=Mathf.Max(0,kick-dt*4.8f);
        next-=direction*kick*.036f;
        tool.position=next;
        tool.rotation=aimed*Quaternion.Euler(-kick*7,0,0);
        float range=8;
        if(room.ShotBlocked(origin,direction,range,out var wall))range=Mathf.Max(.27f,wall.distance-.012f);
        if(animal.Target.Raycast(new Ray(origin,direction),out var seen,range))range=seen.distance-.012f;
        dot.position=origin+direction*range;
        dot.localScale=Vector3.one*(sim?Mathf.Clamp(range*.006f,.008f,.021f):.010f);
        dot.gameObject.SetActive(sim||reload<=0);
    }

    void Fire(Vector3 origin,Vector3 direction)
    {
        shotTimer=.37f;
        if(ammo==0){notice="Sin carga. Recarga.";return;}
        ammo--; attempts++;
        kick=1;
        Play(shot,tool.position);
        var ray=new Ray(origin,direction);
        bool visible=phase==Phase.Peek||phase==Phase.Cross;
        bool intersects=animal.Target.Raycast(ray,out var target,8);
        bool hasWall=room.ShotBlocked(origin,direction,8,out var wall);
        float end=hasWall?wall.distance:7;
        if(intersects&&(!hasWall||target.distance<wall.distance)) end=target.distance;
        var finish=ray.GetPoint(end);
        var muzzle=tool.TransformPoint(new Vector3(0,0,.31f));
        var segment=finish-muzzle;
        pulse.SetPositionAndRotation((muzzle+finish)*.5f,Quaternion.FromToRotation(Vector3.up,segment));
        pulse.localScale=new Vector3(.012f,segment.magnitude*.5f,.012f);
        pulse.gameObject.SetActive(true);
        if(hasWall&&(!intersects||wall.distance<=target.distance))
        {
            misses++; notice="Impacto contra cobertura.";
            if(qa)Debug.Log($"RASTRO_COVER mission={mission+1}");
            return;
        }
        if(!intersects||!visible){misses++;notice="Fuera de ventana.";return;}
        marked++;
        animal.Mark();
        Play(mark,animal.Root.position);
        notice="Marcaje confirmado.";
        SetPhase(Phase.Marked);
        if(qa)Debug.Log($"RASTRO_MARK mission={mission+1} marked={marked} walked={moved} peek={qaSawPeek}");
    }

    void TickAnimal(float dt)
    {
        timeInPhase+=dt;
        var cameraGround=eye.transform.position;
        cameraGround.y=room.Floor;
        var root=animal.Root.position;
        float stationDistance=Vector3.Distance(cameraGround,current.station);
        if(returnHome && Vector3.Distance(cameraGround,playerHome)<.23f)
        {
            returnHome=false;
            ring.position=current.station;
        }
        moved|=!returnHome && stationDistance<.36f && Vector3.Distance(cameraGround,new Vector3(startPosition.x,room.Floor,startPosition.z))>.37f;
        float animalDistance=Vector3.Distance(cameraGround,root);
        var bodyMovement=Vector3.ProjectOnPlane(eye.transform.position-previousPlayer,Vector3.up);
        previousPlayer=eye.transform.position;
        bool tooClose=animalDistance<(difficulty==2?1.34f:.99f);
        bool startled=tooClose||animalDistance<1.8f&&bodyMovement.magnitude/dt>(difficulty==2?.72f:1.23f);
        if(phase==Phase.Cover&&moved&&timeInPhase>proximity&&!tooClose)
        {
            notice=""; waypoint=current.peek; SetPhase(Phase.Approach);
        }
        if(phase==Phase.Approach&&Vector3.Distance(root,current.peek)<.02f)SetPhase(Phase.Peek);
        if(phase==Phase.Peek&&(timeInPhase>=VisibleWindow||startled))
        {
            waypoint=startled?current.shelter:current.exit;
            SetPhase(startled?Phase.Retreat:Phase.Cross);
            if(startled)notice="El lince se ha alertado.";
        }
        if(phase==Phase.Cross&&Vector3.Distance(root,current.exit)<.02f)
        {waypoint=current.peek;SetPhase(Phase.Retreat);}
        if(phase==Phase.Retreat&&Vector3.Distance(root,waypoint)<.025f)
        {
            if(Vector3.Distance(waypoint,current.shelter)>.05f)waypoint=current.shelter;
            else {proximity=1.15f;notice="Ha vuelto a cubrirse.";SetPhase(Phase.Cover);}
        }
        if(phase==Phase.Marked)
        {
            waypoint=current.exit;
            if(timeInPhase>.92f)
            {
                if(marked>=Need){End(true);return;}
                startPosition=eye.transform.position;
                Replay(1-mission%2);
                if(singleRoute)
                {
                    startPosition=playerHome;
                    returnHome=true;
                    ring.position=playerHome;
                }
                return;
            }
        }
        float speed=phase==Phase.Cross?1.65f:phase==Phase.Approach?.86f:phase==Phase.Marked?1.06f:1.45f;
        if(phase==Phase.Peek||phase==Phase.Cover)waypoint=root;
        animal.Step(Vector3.MoveTowards(root,waypoint,speed*dt),eye.transform.position,dt,phase==Phase.Peek);
        Physics.SyncTransforms();
    }

    void End(bool success)
    {
        won=success;
        qaClock=0;
        SetMode(Mode.Result);
        if(qa)Debug.Log($"RASTRO_RESULT mission={mission+1} won={success} marked={marked} shots={attempts}");
    }

    void FieldHud(string status,bool urgent)
    {
        if(sim)
        {
            var forward=eye.transform.forward;
            board.localScale=Vector3.one*.61f;
            board.SetPositionAndRotation(eye.transform.position+forward*1.22f-
               eye.transform.right*.36f+eye.transform.up*.24f,eye.transform.rotation);
        }
        if(!urgent&&elapsed<uiTimer)return;
        uiTimer=elapsed+.09f;
        kicker.text=sim?$"SIMULACIÓN  /  0{mission+1}":"RASTRO NOCTURNO  /  0"+(mission+1);
        heading.text=Missions[mission];
        guidance.text=urgent?status:reload>0?"Recargando…":status!=""?status:
            returnHome?"Vuelve al punto de inicio.":
            !moved?(sim?"WASD · alcanza el punto lateral.":"Camina hasta el círculo lateral."):
            phase==Phase.Cover?"Espera y escucha.":phase==Phase.Peek||phase==Phase.Cross?"Tienes ángulo.":"Mantén el ángulo.";
        readings.text=$"MARCAS {marked}/{Need}     CARGA {ammo}/3     {Mathf.CeilToInt(Timer-elapsed):00} s";
    }

    void LateUpdate()
    {
        if(recording==null||frame>=1950)return;
        if(!rt)
        {
            rt=new RenderTexture(1280,720,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=4};
            pixels=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        }
        var request=new UniversalRenderPipeline.SingleCameraRequest{destination=rt};
        if(!RenderPipeline.SupportsRenderRequest(eye,request))return;
        RenderPipeline.SubmitRenderRequest(eye,request);
        var previous=RenderTexture.active;
        try
        {
            RenderTexture.active=rt;
            pixels.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0,false);
            pixels.Apply(false);
            File.WriteAllBytes(Path.Combine(recording,$"{frame++:D5}.jpg"),pixels.EncodeToJPG(92));
        }
        finally{RenderTexture.active=previous;}
    }

    void Play(AudioClip clip,Vector3 at)
    {
        if(capture) Debug.Log($"RASTRO_AUDIO frame={frame} cue={(clip==shot?"shot":clip==mark?"mark":clip==load?"load":"step")}");
        speaker.transform.position=at;
        speaker.PlayOneShot(clip,.72f);
    }

    static AudioClip Sound(string name,float length,float from,float to,float grain)
    {
        const int sampleRate=22050;
        var samples=new float[Mathf.RoundToInt(sampleRate*length)];
        var noise=new System.Random(7721);
        float phase=0, smooth=0;
        for(int i=0;i<samples.Length;i++)
        {
            float t=i/(float)samples.Length;
            phase+=Mathf.Lerp(from,to,t)*Mathf.PI*2/sampleRate;
            smooth=.76f*smooth+.24f*((float)noise.NextDouble()*2-1);
            float env=Mathf.Clamp01(t*47)*Mathf.Exp(-t*5)*(1-t);
            samples[i]=env*(Mathf.Sin(phase)*.39f+Mathf.Sin(phase*1.52f)*.15f+smooth*grain);
        }
        var clip=AudioClip.Create(name,samples.Length,1,sampleRate,false);
        clip.SetData(samples,0);
        return clip;
    }
}
