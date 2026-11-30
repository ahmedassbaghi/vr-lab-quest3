using System.Collections.Generic;
using UnityEngine;

public sealed class RastroArt
{
    public static readonly Color Amber=new(.99f,.64f,.33f);
    public static readonly Color Ice=new(.58f,.78f,.81f);
    public static readonly Color Ink=new(.043f,.055f,.065f);
    public static readonly Color Paper=new(.86f,.91f,.90f);

    readonly Shader shader;
    readonly Dictionary<(Color,bool),Material> materials=new();
    readonly Dictionary<(Color,bool),Material> labSurfaces=new();
    readonly Font type, condensed;
    readonly Dictionary<Font,Material> fonts=new(), hudFonts=new();
    readonly Dictionary<Material,Material> hudSurfaces=new();

    public RastroArt(Shader shader)
    {
        this.shader=shader;
        type=Resources.Load<Font>("Tipografia/Barlow-Medium");
        condensed=Resources.Load<Font>("Tipografia/BarlowCondensed-SemiBold");
        Font.textureRebuilt+=RefreshFont;
    }

    public void Close()
    {
        Font.textureRebuilt-=RefreshFont;
        foreach(var material in hudFonts.Values) Object.Destroy(material);
        foreach(var material in hudSurfaces.Values) Object.Destroy(material);
    }

    void RefreshFont(Font font)
    {
        if(fonts.TryGetValue(font,out var material)) material.mainTexture=font.material.mainTexture;
        if(hudFonts.TryGetValue(font,out var overlay)) overlay.mainTexture=font.material.mainTexture;
    }

    public void MakeHeadsetHud(Transform panel)
    {
        foreach(var renderer in panel.GetComponentsInChildren<MeshRenderer>(true))
        {
            var label=renderer.GetComponent<TextMesh>();
            var source=renderer.sharedMaterial;
            Material material;
            if(label)
            {
                if(!hudFonts.TryGetValue(label.font,out material))
                    hudFonts[label.font]=material=new Material(source){renderQueue=4002};
            }
            else
            {
                if(!hudSurfaces.TryGetValue(source,out material))
                    hudSurfaces[source]=material=new Material(source);
                material.renderQueue=renderer.gameObject.name=="Placa"?4000:4001;
                material.SetFloat("_Hud",1);
            }
            material.SetFloat("_ZTest",(float)UnityEngine.Rendering.CompareFunction.Always);
            renderer.sharedMaterial=material;
        }
    }

    public Material Surface(Color color,bool flat=false)
    {
        if(materials.TryGetValue((color,flat),out var known)) return known;
        var made=new Material(shader);
        made.SetColor("_BaseColor",color);
        made.SetFloat("_Flat",flat?1:0);
        materials.Add((color,flat),made);
        return made;
    }

    public Material Fur()
    {
        var fur=new Material(shader);
        fur.SetColor("_BaseColor",new Color(.97f,.91f,.83f));
        fur.SetTexture("_BaseMap",Resources.Load<Texture2D>("Rastro/LynxAlbedo"));
        return fur;
    }

    public Transform ContactShadow(Transform parent)
    {
        var item=Shape(parent,"Sombra de contacto",PrimitiveType.Quad,new Vector3(0,.011f,.02f),
            new Vector3(.70f,1.16f,1),Ink);
        item.localRotation=Quaternion.Euler(90,0,0);
        var shader=Resources.Load<Shader>("ContactShadow");
        if(shader) item.GetComponent<Renderer>().sharedMaterial=new Material(shader);
        return item;
    }

    public Transform Group(string name,Transform parent,Vector3 p)
    {
        var t=new GameObject(name).transform;
        t.SetParent(parent,false);
        t.localPosition=p;
        return t;
    }

    public Transform Shape(Transform parent,string name,PrimitiveType shape,Vector3 p,Vector3 size,Color color,bool flat=false,bool solid=false)
    {
        var g=GameObject.CreatePrimitive(shape);
        g.name=name;
        var t=g.transform;
        t.SetParent(parent,false);
        t.localPosition=p; t.localScale=size;
        var renderer=g.GetComponent<MeshRenderer>();
        renderer.sharedMaterial=Surface(color,flat);
        if(solid) g.layer=30;
        else if(g.TryGetComponent<Collider>(out var collider))
        {
            collider.enabled=false;
            Object.Destroy(collider);
        }
        return t;
    }

    public Transform Box(Transform p,string name,Vector3 at,Vector3 size,Color shade,bool flat=false,bool solid=false)
        => Shape(p,name,PrimitiveType.Cube,at,size,shade,flat,solid);

    public TextMesh Text(Transform parent,string value,Vector3 p,float size,Color color,bool title=false,TextAnchor anchor=TextAnchor.MiddleLeft)
    {
        var t=Group("Etiqueta",parent,p).gameObject.AddComponent<TextMesh>();
        var chosen=title?condensed:type;
        if(!chosen) chosen=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.font=chosen;
        t.fontSize=64; t.characterSize=size*.24f;
        t.text=value;t.color=color;t.anchor=anchor;
        if(!fonts.TryGetValue(chosen,out var material))
        {
            material=new Material(Resources.Load<Shader>("WorldText"));
            material.mainTexture=chosen.material.mainTexture;
            fonts.Add(chosen,material);
        }
        t.GetComponent<MeshRenderer>().sharedMaterial=material;
        return t;
    }

    public Transform Launcher()
    {
        var tool=Group("Emisor de campo",null,Vector3.zero);
        var body=new Color(.24f,.30f,.31f);
        Box(tool,"Cuerpo",new(0,0,.09f),new(.102f,.084f,.35f),body);
        Box(tool,"Inserto de polímero",new(0,-.015f,-.079f),new(.106f,.082f,.112f),Ink);
        Box(tool,"Apoyo de mano",new(0,-.086f,.012f),new(.038f,.106f,.068f),Ink)
            .localRotation=Quaternion.Euler(-12,0,0);
        Box(tool,"Pletina",new(0,.054f,.016f),new(.051f,.014f,.188f),Ink);
        for(int i=0;i<5;i++)
            Box(tool,"Refrigeración",new(.052f,0,.091f+i*.023f),new(.007f,.040f,.011f),Ink);
        Cylinder(tool,"Aro de salida",new(0,0,.276f),new(.090f,.031f,.090f),Ink);
        Cylinder(tool,"Emisor",new(0,0,.309f),new(.059f,.004f,.059f),Amber,true);
        Cylinder(tool,"Óptica",new(0,.080f,.039f),new(.059f,.057f,.059f),Ink);
        Cylinder(tool,"Vidrio",new(0,.080f,-.023f),new(.044f,.003f,.044f),Ice,true);
        Box(tool,"Indicador",new(0,.045f,-.068f),new(.037f,.008f,.041f),Amber,true);
        for(int i=-1;i<=1;i+=2)
            Box(tool,"Cara lateral",new(i*.055f,-.013f,.129f),new(.005f,.011f,.139f),Ice,true);
        Text(tool,"R–04",new(-.057f,.017f,.061f),.015f,Paper,true).transform.localRotation=Quaternion.Euler(0,90,0);
        return tool;
    }

    Transform Cylinder(Transform root,string name,Vector3 p,Vector3 size,Color color,bool flat=false)
    {
        var cylinder=Shape(root,name,PrimitiveType.Cylinder,p,size,color,flat);
        cylinder.localRotation=Quaternion.Euler(90,0,0);
        return cylinder;
    }

    public Transform Footprints()
    {
        var root=Group("Punto de observación",null,Vector3.zero);
        for(int i=0;i<12;i++)
        {
            float a=i*Mathf.PI/6;
            var p=new Vector3(Mathf.Sin(a)*.26f,.006f,Mathf.Cos(a)*.26f);
            Box(root,"Segmento",p,new(.091f,.008f,.012f),Amber,true).localRotation=Quaternion.Euler(0,30*i,0);
        }
        return root;
    }

    public void Lab()
    {
        var root=Group("Laboratorio de simulación",null,Vector3.zero);
        Color concrete=new(.17f,.21f,.239f), steel=new(.23f,.31f,.33f), crate=new(.34f,.37f,.32f);
        AddSurface(Box(root,"Suelo",new(0,-.05f,3.5f),new(12,.10f,11),concrete),false);
        AddSurface(Box(root,"Pared del fondo",new(0,1.64f,7.3f),new(11,3.28f,.16f),concrete,false,true),false);
        AddSurface(Box(root,"Pared lateral",new(-4.3f,1.64f,3.6f),new(.15f,3.28f,8),concrete,false,true),false);
        AddSurface(Box(root,"Pared lateral",new(4.3f,1.64f,3.6f),new(.15f,3.28f,8),concrete,false,true),false);
        Box(root,"Techo",new(0,3.22f,3.8f),new(8.9f,.12f,8),Ink);
        var rng=new System.Random(981);
        for(int x=-4;x<=4;x++)
        for(int z=-1;z<7;z++)
        {
            float variation=.91f+rng.Next(5)*.035f;
            AddSurface(Box(root,"Baldosa",new(x,.001f,z+.5f),new(.987f,.003f,.987f),concrete*variation),false);
        }
        for(int i=0;i<5;i++)
        {
            Box(root,"Marquesina",new((i-2)*1.55f,2.96f,4.1f),new(.68f,.132f,3.6f),steel);
            Box(root,"Luz difusa",new((i-2)*1.55f,2.889f,4.1f),new(.57f,.012f,3.42f),new Color(.75f,.87f,.84f),true);
        }
        for(int i=-3;i<=3;i++)
        {
            Box(root,"Panel acústico",new(i*1.05f,1.64f,7.19f),new(1.0f,2.95f,.07f),steel*(i%2==0?.78f:.93f));
            for(int j=0;j<4;j++)
                Box(root,"Junta vertical",new(i*1.05f+(j-1.5f)*.24f,1.64f,7.144f),new(.009f,2.85f,.009f),Ink);
        }
        Case(root,new Vector3(0,0,2.65f), new Vector3(1.21f,1.12f,.76f),crate,"M-07");
        Case(root,new Vector3(-2.88f,0,4.45f),new Vector3(1.3f,1.43f,.90f),steel,"ARCHIVO");
        Case(root,new Vector3(2.95f,0,4.76f),new Vector3(1.75f,1.27f,.95f),steel,"S-12");
        for(int i=-1;i<=1;i++)
        {
            float x=i*1.93f;
            Box(root,"Mesa técnica",new(x,.94f,6.28f),new(1.70f,.106f,.69f),steel,false,true);
            for(int leg=-1;leg<=1;leg+=2)
                Box(root,"Pata",new(x+leg*.74f,.48f,6.28f),new(.053f,.92f,.52f),Ink,false,true);
            Box(root,"Consola",new(x,1.24f,6.44f),new(.81f,.48f,.13f),Ink);
            Box(root,"Display",new(x,1.25f,6.367f),new(.74f,.38f,.009f),new Color(.072f,.14f,.16f),true);
            Text(root,"OBS  /  "+(i+2),new(x-.27f,1.32f,6.358f),.052f,Ice,true);
            for(int j=0;j<4;j++)
                Box(root,"Telemetría",new(x-.19f+j*.079f,1.20f,6.357f),new(.045f,.014f,.007f),j==2?Amber:Ice,true);
            Box(root,"Teclado",new(x,.999f,6.1f),new(.49f,.031f,.145f),Ink);
        }
        Box(root,"Cartel",new(0,2.18f,7.10f),new(2.65f,.52f,.032f),Ink);
        Text(root,"LAB · BIOACÚSTICA",new(-1.15f,2.244f,7.078f),.125f,Paper,true);
        Text(root,"ÁREA DE OBSERVACIÓN     /     SECTOR 04",new(-1.15f,2.077f,7.077f),.043f,Ice);
        Line(root,-1.83f);Line(root,1.83f);
    }

    void Line(Transform root,float x)
    {
        for(int j=0;j<12;j++) Box(root,"Baliza del pasillo",new(x,.004f,.5f+j*.53f),new(.026f,.003f,.28f),Amber*.64f,true);
    }

    void AddSurface(Transform item,bool metal)
    {
        var renderer=item.GetComponent<MeshRenderer>();
        var color=renderer.sharedMaterial.GetColor("_BaseColor");
        if(!labSurfaces.TryGetValue((color,metal),out var material))
        {
            material=new Material(shader);
            material.SetColor("_BaseColor",Color.Lerp(color,Paper,metal?.31f:.33f));
            material.SetFloat("_WorldSurface",1);
            material.SetTexture("_BaseMap",Resources.Load<Texture2D>(metal?"Rastro/metal":"Rastro/concrete"));
            labSurfaces[(color,metal)]=material;
        }
        renderer.sharedMaterial=material;
    }

    void Case(Transform room,Vector3 p,Vector3 size,Color color,string label)
    {
        var frame=Group("Contenedor "+label,room,p);
        AddSurface(Box(frame,"Volumen",Vector3.up*(size.y*.5f),size,color,false,true),true);
        for(int i=0;i<6;i++)
            AddSurface(Box(frame,"Listón",new((i-2.5f)*size.x*.154f,size.y*.44f,-size.z/2-.012f),new(size.x*.126f,size.y*.68f,.024f),color*.82f),true);
        for(int side=-1;side<=1;side+=2)
        {
            Box(frame,"Esquina",new(side*(size.x*.48f),size.y/2,-size.z*.50f-.022f),new(.064f,size.y,.034f),Ink);
            Box(frame,"Refuerzo",new(0,size.y*(.52f+side*.40f),-size.z*.5f-.026f),new(size.x,.066f,.038f),Ink);
        }
        Box(frame,"Placa",new(0,size.y*.755f,-size.z*.5f-.027f),new(size.x*.56f,.14f,.02f),Ink);
        Text(frame,label,new(0,size.y*.758f,-size.z*.5f-.041f),.054f,Paper,true,TextAnchor.MiddleCenter);
    }
}
