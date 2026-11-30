using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class RastroLynx
{
    public readonly Transform Root;
    public readonly Collider Target;
    readonly Transform chest, head, tail;
    readonly Transform[] legs = new Transform[4], paws = new Transform[4];
    Vector3 previous;
    float stride, speed, recoil;

    public RastroLynx(Material fur)
    {
        var model = Resources.Load<TextAsset>("Rastro/Lynx");
        if (!model) throw new System.InvalidOperationException("No se encuentra el modelo de lince.");
        Root = new GameObject("Lince euroasiático").transform;
        Root.localScale = Vector3.one * .86f;
        var baseBone = Bone(Root, "Base", Vector3.zero);
        chest = Bone(baseBone, "Columna", new Vector3(0,.48f,0));
        head = Bone(chest, "Cabeza", new Vector3(0,.16f,.25f));
        tail = Bone(chest, "Cola", new Vector3(0,.05f,-.32f));
        Transform[] bones = new Transform[12];
        bones[0]=baseBone; bones[1]=chest; bones[2]=head; bones[3]=tail;
        for(int i=0;i<4;i++)
        {
            float x=i%2==0?-.105f:.105f, z=i<2?.205f:-.235f;
            legs[i]=Bone(baseBone,"Pata "+i,new Vector3(x,.39f,z));
            paws[i]=Bone(legs[i],"Apoyo "+i,new Vector3(0,-.19f,i<2?.015f:-.006f));
            bones[4+2*i]=legs[i]; bones[5+2*i]=paws[i];
        }
        var render = Root.gameObject.AddComponent<SkinnedMeshRenderer>();
        render.bones=bones;
        render.quality=SkinQuality.Bone4;
        render.rootBone=baseBone;
        render.sharedMesh=ReadMesh(model,bones);
        render.sharedMaterial=fur;
        render.localBounds=new Bounds(new Vector3(0,.40f,0),new Vector3(1.1f,1.3f,1.45f));
        var hit = Root.gameObject.AddComponent<BoxCollider>();
        hit.center=new Vector3(0,.40f,.04f);
        hit.size=new Vector3(.46f,.72f,.82f);
        hit.isTrigger=true;
        Root.gameObject.layer=29;
        Target=hit;
    }

    static Transform Bone(Transform parent,string label,Vector3 at)
    {
        var node=new GameObject(label).transform;
        node.SetParent(parent,false);
        node.localPosition=at;
        return node;
    }

    Mesh ReadMesh(TextAsset data, Transform[] bones)
    {
        using var stream=new BinaryReader(new MemoryStream(data.bytes));
        int count=stream.ReadInt32(), length=stream.ReadInt32();
        var vertices=new Vector3[count];
        var normals=new Vector3[count];
        var uv=new Vector2[count];
        var weights=new BoneWeight[count];
        for(int i=0;i<count;i++)
        {
            var p=new Vector3(stream.ReadSingle(),stream.ReadSingle(),stream.ReadSingle());
            vertices[i]=p;
            normals[i]=new Vector3(stream.ReadSingle(),stream.ReadSingle(),stream.ReadSingle());
            uv[i]=new Vector2(stream.ReadSingle(),stream.ReadSingle());
            int leg=(p.z>=0?0:2)+(p.x<0?0:1);
            float extremity=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.24f,.46f,p.y));
            float lower=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.085f,.23f,p.y));
            float face=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.22f,.35f,p.z)) *
                Mathf.SmoothStep(0,1,Mathf.InverseLerp(.47f,.62f,p.y));
            float tailWeight=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.32f,.42f,-p.z))*
                Mathf.SmoothStep(0,1,Mathf.InverseLerp(.31f,.51f,p.y));
            float detail=Mathf.Max(face,tailWeight)*(1-extremity);
            weights[i]=new BoneWeight
            {
                boneIndex0=1, weight0=1-extremity-detail,
                boneIndex1=4+2*leg, weight1=extremity*(1-lower),
                boneIndex2=5+2*leg, weight2=extremity*lower,
                boneIndex3=face>=tailWeight?2:3, weight3=detail
            };
        }
        var indices=new int[length];
        for(int i=0;i<length;i++) indices[i]=stream.ReadInt32();
        var bind=new Matrix4x4[bones.Length];
        for(int i=0;i<bind.Length;i++) bind[i]=bones[i].worldToLocalMatrix*Root.localToWorldMatrix;
        return new Mesh { name="Lince · geometría reducida", indexFormat=IndexFormat.UInt32,
            vertices=vertices,normals=normals,uv=uv,triangles=indices,bindposes=bind,boneWeights=weights };
    }

    public void Place(Vector3 at,Vector3 facing)
    {
        previous=at;
        speed=0;
        Root.SetPositionAndRotation(at,Quaternion.LookRotation(facing));
    }

    public void Mark() => recoil=.32f;

    public void Step(Vector3 at,Vector3 look,float dt,bool alert)
    {
        var delta=at-previous;
        speed=Mathf.Lerp(speed,delta.magnitude/Mathf.Max(dt,.001f),Mathf.Clamp01(dt*7));
        var horizontal=Vector3.ProjectOnPlane(delta,Vector3.up);
        if(horizontal.sqrMagnitude>.000003f)
            Root.rotation=Quaternion.Slerp(Root.rotation,Quaternion.LookRotation(horizontal),Mathf.Clamp01(dt*6));
        previous=at;
        Root.position=at;
        stride+=dt*(5+speed*5);
        float motion=Mathf.InverseLerp(.06f,.94f,speed);
        recoil=Mathf.Max(0,recoil-dt);
        chest.localPosition=new Vector3(0,.48f+Mathf.Sin(stride*2)*motion*.013f+
            Mathf.Sin(Time.time*2.1f)*.003f,0);
        var local=Root.InverseTransformDirection(look-at);
        float yaw=Mathf.Clamp(Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg,-42,42);
        head.localRotation=Quaternion.Euler(alert?-7:Mathf.Sin(stride)*2, yaw*(1-motion*.67f),recoil*13);
        tail.localRotation=Quaternion.Euler(Mathf.Sin(stride*.63f)*6,Mathf.Sin(stride)*9,0);
        for(int i=0;i<4;i++)
        {
            float wave=Mathf.Sin(stride+((i==0||i==3)?0:Mathf.PI));
            legs[i].localRotation=Quaternion.Euler(wave*26*motion,0,0);
            paws[i].localRotation=Quaternion.Euler(Mathf.Max(0,-wave)*25*motion,0,0);
            var p=legs[i].localPosition;
            p.y=.39f+Mathf.Max(0,-wave)*.025f*motion;
            legs[i].localPosition=p;
        }
    }
}
