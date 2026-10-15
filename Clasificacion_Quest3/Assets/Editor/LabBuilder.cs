using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.UI;

public static class LabBuilder
{
    const string ScenePath="Assets/Scenes/Laboratorio.unity";
    static double ready;
    static int phase;
    [MenuItem("PRÁCTICA/Abrir experiencia")]
    public static void Open(){if(EditorApplication.isPlayingOrWillChangePlaymode)return;if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;EditorSceneManager.OpenScene(ScenePath);}
    [InitializeOnLoadMethod]
    static void Initialize()
    {
        if(SessionState.GetBool("LAB_CHECK",false)){phase=0;ready=0;EditorApplication.update+=Check;}
        if(Application.isBatchMode)return;
        EditorApplication.delayCall+=()=>{if(SessionState.GetBool("LAB_OPEN",false)||EditorApplication.isPlayingOrWillChangePlaymode||!File.Exists(ScenePath))return;for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)return;SessionState.SetBool("LAB_OPEN",true);Open();};
    }
    public static void CreateAndCheck()
    {
        bool advanced=Application.dataPath.Contains("Taller_Quest3");
        PlayerSettings.productName=advanced?"Taller de energía Quest 3":"Clasificación Quest 3";
        PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android,advanced?"com.sgi.taller":"com.sgi.clasificacion");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var rig=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Samples/XR Interaction Toolkit/3.5.1/Starter Assets/Prefabs/XR Origin (XR Rig).prefab"));rig.name="Quest XR Origin";rig.SetActive(false);
        new GameObject("XR Interaction Manager").AddComponent<XRInteractionManager>();
        new GameObject("EventSystem",typeof(EventSystem),typeof(XRUIInputModule));
        var camera=new GameObject("Vista escritorio",typeof(Camera),typeof(AudioListener)).GetComponent<Camera>();camera.tag="MainCamera";
        camera.transform.position=new Vector3(0,2.3f,-2.1f);camera.transform.LookAt(new Vector3(0,1.2f,2));camera.fieldOfView=52;camera.clearFlags=CameraClearFlags.SolidColor;
        var game=new GameObject("Experiencia / pulsa Play").AddComponent<LabGame>();game.advanced=advanced;game.desktopCamera=camera;game.xrOrigin=rig;
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene(),ScenePath);EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene(ScenePath,true)};AssetDatabase.SaveAssets();
        SessionState.SetBool("LAB_CHECK",true);EditorApplication.isPlaying=true;
    }
    static void Require(bool value,string message){if(!value)throw new Exception(message);Debug.Log("LAB_CHECK: "+message);}
    static void Check()
    {
        if(!EditorApplication.isPlaying)return;if(ready==0){ready=EditorApplication.timeSinceStartup+4;return;}if(EditorApplication.timeSinceStartup<ready)return;
        try
        {
            var game=UnityEngine.Object.FindFirstObjectByType<LabGame>();
            if(phase==0)
            {
                Require(game!=null&&game.Desktop,"Desktop fallback");Require(!game.SettingsVisible,"Settings start hidden");
                foreach(var item in game.xrOrigin.GetComponentsInChildren<Transform>(true))Require(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(item.gameObject)==0,"Rig scripts intact: "+item.name);
                Require(game.xrOrigin.GetComponentInChildren<UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement.ContinuousMoveProvider>(true)!=null,"Continuous move provider available");
                Capture(game.desktopCamera,"Inicio");
                // Exercise pickup offset, depth and the actual release path.
                Vector2 pointer=game.desktopCamera.WorldToScreenPoint(game.Piece(0).position);pointer+=new Vector2(2,1);
                Vector3 start=game.Piece(0).position;Vector3 scale=game.Piece(0).localScale;
                Require(game.BeginDrag(pointer),"Mouse pickup works");game.Drag(pointer);
                Require(Vector3.Distance(start,game.Piece(0).position)<.001f,"Pickup preserves its offset");
                float depth=game.desktopCamera.WorldToScreenPoint(start).z;game.Drag(pointer+new Vector2(35,20));
                Require(Mathf.Abs(game.desktopCamera.WorldToScreenPoint(game.Piece(0).position).z-depth)<.001f&&game.Piece(0).localScale==scale,"Drag preserves depth and size");
                game.Drag(game.desktopCamera.WorldToScreenPoint(game.Dock(1).position));game.EndDrag();
                Require(game.Delivered==0&&game.Errors>0,"Wrong receiver is rejected");game.ResetTask();
                if(game.advanced)Require(!game.Activate()&&!game.Completed,"Activation is locked before repair");
                for(int i=0;i<game.Count;i++)
                {
                    Physics.SyncTransforms();Vector2 pickup=game.desktopCamera.WorldToScreenPoint(game.Piece(i).position);
                    Require(game.BeginDrag(pickup),"Pick piece "+i);
                    game.Drag(game.desktopCamera.WorldToScreenPoint(game.Dock(i).position));game.EndDrag();
                    if(game.advanced&&i>0)
                    {
                        Require(game.Delivered==i,"Invalid orientation or scale is rejected");
                        if(i==1)for(int n=0;n<6;n++)Click("GIRAR +15°");
                        else for(int n=0;n<4;n++)Click("TAMAÑO -");
                        Require(game.TryPlace(i),"Correct adjustment is accepted");
                    }
                }
                Require(game.Delivered==game.Count,"All parts delivered");
                if(game.advanced){Require(!game.Activate(),"Pressure interlock remains active");Click("VÁLVULA");Click("VÁLVULA");Require(Mathf.Approximately(game.Pressure,.5f),"Valve reaches target pressure");Click("ACTIVAR");}
                Require(game.Completed,"Task completes");
                Capture(game.desktopCamera,"Completado");Click("AJUSTES");Require(game.SettingsVisible,"Settings reopen through persistent button");phase=1;ready=EditorApplication.timeSinceStartup+.2;return;
            }
            if(phase==1)
            {
                Click("MOVIMIENTO");Require(game.Continuous,"Continuous navigation");Click("GIRO");Require(game.Smooth,"Smooth turn");Click("VELOCIDAD");Require(Mathf.Approximately(game.Speed,1.5f),"Speed changes");Click("MOVIMIENTO");Require(!game.Continuous,"Teleportation mode");
                Click("IZQUIERDA");Require(game.desktopCamera.transform.position.x< -2,"Left viewpoint jump");phase=2;ready=EditorApplication.timeSinceStartup+.2;return;
            }
            if(phase==2){Click("FRENTE");phase=3;ready=EditorApplication.timeSinceStartup+.2;return;}
            if(phase==3)
            {
                Capture(game.desktopCamera,"Ajustes");Click("AJUSTES");Require(!game.SettingsVisible,"Panel closes");Click("REINICIAR");Require(!game.Completed&&game.Delivered==0&&game.Errors==0&&game.Pressure==0,"Reset clears the task");
                phase=4;ready=EditorApplication.timeSinceStartup+.2;return;
            }
            Capture(game.desktopCamera,"Inicio");Debug.Log("LAB_CHECK_PASSED: "+(game.advanced?"Taller":"Clasificacion")+" pickup, depth, rejection, full task, UI, navigation, settings and reset.");
            SessionState.SetBool("LAB_CHECK",false);EditorApplication.update-=Check;EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);SessionState.SetBool("LAB_CHECK",false);EditorApplication.update-=Check;EditorApplication.Exit(1);}
    }
    static void Click(string title)
    {
        foreach(var button in UnityEngine.Object.FindObjectsByType<Button>(FindObjectsSortMode.None))if(button.name==title)
        {
            Canvas.ForceUpdateCanvases();var p=new PointerEventData(EventSystem.current);p.position=RectTransformUtility.WorldToScreenPoint(button.GetComponentInParent<Canvas>().worldCamera,button.transform.position);
            var hits=new System.Collections.Generic.List<RaycastResult>();EventSystem.current.RaycastAll(p,hits);Require(hits.Exists(h=>h.gameObject==button.gameObject),"UI ray reaches "+title);ExecuteEvents.Execute(button.gameObject,p,ExecuteEvents.pointerClickHandler);return;
        }
        throw new Exception("Button missing: "+title);
    }
    static void Capture(Camera camera,string name)
    {
        ShaderUtil.allowAsyncCompilation=false;Canvas.ForceUpdateCanvases();var target=new RenderTexture(1540,1008,24);camera.targetTexture=target;camera.Render();var previous=RenderTexture.active;RenderTexture.active=target;
        var image=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,target.width,target.height),0,0);image.Apply();Directory.CreateDirectory("Preview");File.WriteAllBytes("Preview/"+name+".png",image.EncodeToPNG());
        camera.targetTexture=null;RenderTexture.active=previous;UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(target);
    }
}
