using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.UI;

public static class SlingshotBuilder
{
    const string Path="Assets/Scenes/Tirachinas.unity";
    static double readyAt;
    static int phase;
    static float shotTime;
    static Vector3 movingTargetPosition;
    [MenuItem("TIRACHINAS/Abrir campo de tiro")]
    public static void Open()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)return;
        if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
        EditorSceneManager.OpenScene(Path);
    }
    [InitializeOnLoadMethod]
    static void Initialize()
    {
        if(SessionState.GetBool("SLINGSHOT_CHECK",false)){phase=0;readyAt=0;EditorApplication.update+=Check;}
        if(Application.isBatchMode)return;
        EditorApplication.delayCall+=()=>
        {
            if(SessionState.GetBool("SLINGSHOT_OPENED",false)||EditorApplication.isPlayingOrWillChangePlaymode||!File.Exists(Path))return;
            for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)return;
            SessionState.SetBool("SLINGSHOT_OPENED",true);Open();
        };
    }
    public static void CreateAndCheck()
    {
        PlayerSettings.productName="Tirachinas Quest 3";
        PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android,"com.sgi.tirachinas");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var rig=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Samples/XR Interaction Toolkit/3.5.1/Starter Assets/Prefabs/XR Origin (XR Rig).prefab"));
        rig.name="Quest XR Origin";rig.SetActive(false);
        new GameObject("XR Interaction Manager").AddComponent<XRInteractionManager>();
        var events=new GameObject("EventSystem",typeof(EventSystem),typeof(XRUIInputModule));
        events.GetComponent<XRUIInputModule>().enableMouseInput=true;events.GetComponent<XRUIInputModule>().enableXRInput=true;
        var camera=new GameObject("Vista escritorio",typeof(Camera),typeof(AudioListener)).GetComponent<Camera>();
        camera.tag="MainCamera";camera.transform.position=new Vector3(.7f,1.85f,-1.65f);
        camera.transform.LookAt(new Vector3(0,1.5f,4));camera.fieldOfView=52;camera.clearFlags=CameraClearFlags.SolidColor;
        var game=new GameObject("Campo de tiro / iniciar Play").AddComponent<SlingshotRange>();game.desktopCamera=camera;game.xrOrigin=rig;
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(),Path);
        EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene(Path,true)};
        AssetDatabase.SaveAssets();SessionState.SetBool("SLINGSHOT_CHECK",true);EditorApplication.isPlaying=true;
    }
    static void Require(bool value,string message){if(!value)throw new Exception(message);Debug.Log("SLINGSHOT_CHECK: "+message);}
    static void Check()
    {
        if(!EditorApplication.isPlaying)return;
        if(readyAt==0){readyAt=EditorApplication.timeSinceStartup+4;return;}
        if(EditorApplication.timeSinceStartup<readyAt)return;
        try
        {
            var game=UnityEngine.Object.FindFirstObjectByType<SlingshotRange>();
            if(phase==4)
            {
                Click("MOVIMIENTO");Require(game.ContinuousNavigation,"Continuous locomotion selected");
                Click("GIRO");Require(game.SmoothTurn,"Smooth turning selected");
                Click("VELOCIDAD");Require(Mathf.Approximately(game.MovementSpeed,1.5f),"Speed setting changes");
                Click("MOVIMIENTO");Require(!game.ContinuousNavigation,"Teleportation selected again");
                Click("PUESTO 3");Require(game.Station==2 && Mathf.Abs(game.Frame.position.z+1.5f)<.01f,"Far station changes shooting position");
                phase=5;readyAt=EditorApplication.timeSinceStartup+.2;return;
            }
            if(phase==5)
            {
                Click("PUESTO 1");Require(game.Station==0 && Mathf.Abs(game.Frame.position.z-3)<.01f,"Near station changes shooting position");
                phase=6;readyAt=EditorApplication.timeSinceStartup+.2;return;
            }
            if(phase==6)
            {
                Click("PUESTO 2");Require(game.Station==1,"Middle station restored");
                phase=7;readyAt=EditorApplication.timeSinceStartup+.2;return;
            }
            if(phase==7)
            {
                Click("TRAYECTORIA");Require(!game.ShowTrajectory,"Trajectory aid can be hidden");
                Click("AYUDA");Click("AYUDA");
                Click("DIFICULTAD");Require(game.Level==1 && game.BottleBody.isKinematic,"Second level selects a moving physical disc");
                movingTargetPosition=game.BottleBody.position;shotTime=Time.time;phase=2;return;
            }
            if(phase==2 || phase==3)
            {
                if(Time.time-shotTime<.7f)return;
                Require(Vector3.Distance(movingTargetPosition,game.BottleBody.position)>.03f,"Moving level advances its physical target");
                if(phase==2)
                {
                    Capture(game.desktopCamera,"Ajustes-y-nivel-2");
                    Click("DIFICULTAD");Require(game.Level==2,"Third level selects the oscillating sphere");
                    movingTargetPosition=game.BottleBody.position;shotTime=Time.time;phase=3;return;
                }
                Capture(game.desktopCamera,"Nivel-3-esfera");
                Click("DIFICULTAD");Require(game.Level==0,"Level selection returns to the stationary bottle");
                Click("AJUSTES");Require(!game.SettingsVisible,"Settings close and the reopening button remains accessible");
                phase=8;readyAt=EditorApplication.timeSinceStartup+.2;return;
            }
            if(phase==8)
            {
                Capture(game.desktopCamera,"Campo-de-tiro");
                Debug.Log("SLINGSHOT_SETTINGS_CHECK_PASSED: hide/reopen, navigation, turn, speed, stations, trajectory and all three target levels.");
                SessionState.SetBool("SLINGSHOT_CHECK",false);EditorApplication.update-=Check;EditorApplication.Exit(0);return;
            }
            if(phase==0)
            {
                Require(game!=null&&game.Desktop,"Desktop fallback starts");
                Require(!game.BeginPull()&&!game.Release()&&game.Shots==0,"Unloaded slingshot cannot fire");
                Capture(game.desktopCamera,"Campo-de-tiro");
                Click("CARGAR");Require(game.Loaded,"UI loads the pouch");
                Require(game.BeginPull(),"Loaded pouch can be pulled");game.SetPull(.01f);
                Require(!game.Release()&&game.Loaded&&game.Shots==0,"Insufficient pull retains ammunition");
                // Exact ballistic low arc aimed at the bottle: test real collision, not a direct scoring call.
                Vector3 origin=game.Anchor,target=new Vector3(0,1.48f,6);
                float speed=17,gravity=-Physics.gravity.y;
                var delta=target-origin;float horizontal=new Vector2(delta.x,delta.z).magnitude;
                float discriminant=Mathf.Pow(speed,4)-gravity*(gravity*horizontal*horizontal+2*delta.y*speed*speed);
                float angle=Mathf.Atan((speed*speed-Mathf.Sqrt(discriminant))/(gravity*horizontal));
                var direction=new Vector3(delta.x,0,delta.z).normalized*Mathf.Cos(angle)+Vector3.up*Mathf.Sin(angle);
                game.Frame.rotation=Quaternion.LookRotation(direction);
                Require(game.BeginPull(),"Second pull starts");game.SetPull(10);
                Require(Mathf.Approximately(game.Draw,.65f),"Draw is limited");
                Require(game.Release()&&!game.Loaded&&game.Shots==1,"Release launches exactly one projectile");
                Require(Mathf.Abs(game.LastProjectile.linearVelocity.magnitude-17)<.01f,"Tension determines launch speed");
                shotTime=Time.time;phase=1;readyAt=EditorApplication.timeSinceStartup+.1;return;
            }
            if(Time.time-shotTime<1.2f)return;
            Debug.Log($"SLINGSHOT_RESULT: ball {game.LastProjectile.position}, bottle {game.BottleBody.position}, game time {Time.time-shotTime}");
            Require(game.BottleDown&&game.Hits==1,"Physical projectile collision scores the bottle");
            Capture(game.desktopCamera,"Botella-derribada");
            Click("REPONER BOTELLA");Require(!game.BottleDown&&game.Hits==1&&game.Shots==1,"Bottle replacement preserves session score");
            Click("REINICIAR");Require(!game.Loaded&&!game.BottleDown&&game.Shots==0&&game.Hits==0,"Full reset clears the session");
            Debug.Log("SLINGSHOT_CHECK_PASSED: load, weak pull rejection, tension limit, projectile velocity, physical bottle impact, replacement and reset.");
            Require(!game.SettingsVisible,"Settings start hidden");Click("AJUSTES");Require(game.SettingsVisible,"Settings open through the persistent button");
            phase=4;readyAt=EditorApplication.timeSinceStartup+.2;
        }
        catch(Exception error){Debug.LogException(error);SessionState.SetBool("SLINGSHOT_CHECK",false);EditorApplication.update-=Check;EditorApplication.Exit(1);}
    }
    static void Click(string name)
    {
        foreach(var button in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None))
        {
            if(button.name!=name)continue;
            Canvas.ForceUpdateCanvases();var pointer=new PointerEventData(EventSystem.current);
            pointer.position=RectTransformUtility.WorldToScreenPoint(button.GetComponentInParent<Canvas>().worldCamera,button.transform.position);
            var hits=new System.Collections.Generic.List<RaycastResult>();EventSystem.current.RaycastAll(pointer,hits);
            Require(hits.Exists(hit=>hit.gameObject==button.gameObject),"Pointer reaches "+name);
            ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerClickHandler);return;
        }
        throw new Exception("Button missing: "+name);
    }
    static void Capture(Camera camera,string name)
    {
        ShaderUtil.allowAsyncCompilation=false;Canvas.ForceUpdateCanvases();
        var target=new RenderTexture(1540,1008,24);camera.targetTexture=target;camera.Render();
        var previous=RenderTexture.active;RenderTexture.active=target;
        var texture=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
        texture.ReadPixels(new Rect(0,0,target.width,target.height),0,0);texture.Apply();
        Directory.CreateDirectory("Preview");File.WriteAllBytes("Preview/"+name+".png",texture.EncodeToPNG());
        camera.targetTexture=null;RenderTexture.active=previous;UnityEngine.Object.DestroyImmediate(texture);UnityEngine.Object.DestroyImmediate(target);
    }
}
