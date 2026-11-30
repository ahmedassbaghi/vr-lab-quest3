using UnityEngine;

public sealed class ReboteStage
{
    public static readonly Color Gold = new(1f, .64f, .23f);
    public static readonly Color Mint = new(.23f, .89f, .70f);
    public static readonly Color Coral = new(1f, .39f, .31f);
    public static readonly Color Ink = new(.045f, .11f, .15f);
    public static readonly Color Paper = new(.97f, .92f, .78f);
    public readonly Transform Root, Bird, Beak, Bell, Spring, Hint, Ball;
    public readonly Renderer[] Notes = new Renderer[3];
    readonly Shader shader;
    readonly Material textMaterial;
    readonly Font font;
    readonly System.Collections.Generic.Dictionary<Color, Material> materials = new();

    public ReboteStage(Shader shader)
    {
        this.shader = shader;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        textMaterial = new Material(Shader.Find("Aula/WorldText"));
        textMaterial.mainTexture = font.material.mainTexture;
        Root = new GameObject("Circuito").transform;
        Bird = Group("Pájaro", Root);
        Shape(Bird, PrimitiveType.Sphere, new(-.065f,.015f,0), new(.20f,.13f,.125f), Mint);
        Shape(Bird, PrimitiveType.Sphere, new(-.012f,.061f,0), Vector3.one * .097f, Mint);
        Beak = Shape(Bird, PrimitiveType.Cube, new(.033f,.037f,0), new(.084f,.028f,.041f), Gold);
        foreach (float side in new[] { -1f, 1f })
        {
            Shape(Bird, PrimitiveType.Sphere, new(-.005f,.075f,side*.044f), Vector3.one*.018f, Ink);
            Shape(Bird, PrimitiveType.Sphere, new(-.082f,.017f,side*.046f), new(.105f,.064f,.055f), Ink);
        }
        var tail = Shape(Bird, PrimitiveType.Cube, new(-.166f,.038f,0), new(.10f,.019f,.063f), Coral);
        tail.localRotation = Quaternion.Euler(0,0,-28);
        Shape(Bird, PrimitiveType.Cylinder, new(-.091f,-.185f,0), new(.029f,.137f,.029f), Ink);
        Shape(Bird, PrimitiveType.Cylinder, new(-.091f,-.318f,0), new(.14f,.011f,.14f), Gold);

        Bell = Group("Campana", Root);
        Shape(Bell, PrimitiveType.Cylinder, new(0,-.042f,0), new(.11f,.011f,.11f), Ink);
        Shape(Bell, PrimitiveType.Sphere, new(0,-.023f,0), new(.118f,.063f,.118f), Gold);
        for (int i = 0; i < 16; i++)
        {
            float theta = i * Mathf.PI * 2 / 16;
            Shape(Bell, PrimitiveType.Sphere, new(Mathf.Cos(theta)*.055f,0,Mathf.Sin(theta)*.055f),
                Vector3.one*.024f, Gold);
        }
        Spring = BuildSpring("Muelle", Coral);
        Hint = BuildSpring("Silueta de ayuda", Mint, true);
        Ball = Shape(Root, PrimitiveType.Sphere, Vector3.zero, Vector3.one * 2 * ReboteFlight.Radius, Paper);
        for (int i = 0; i < Notes.Length; i++)
        {
            Notes[i] = Shape(Root, PrimitiveType.Cylinder, Vector3.zero,
                new(.05f,.004f,.05f), Ink).GetComponent<Renderer>();
            var label = Label(Notes[i].transform, new Vector3(0,2,0), new[] { "DO", "MI", "SOL" }[i], .023f, Paper);
            label.transform.localScale = new Vector3(20,20,250);
            label.transform.localRotation = Quaternion.Euler(90,0,0);
        }
        Root.gameObject.SetActive(false);
    }

    Transform BuildSpring(string name, Color color, bool ghost = false)
    {
        var spring = Group(name, Root);
        if (!ghost)
        {
            Shape(spring, PrimitiveType.Cylinder, new(0,-.008f,0), new(.146f,.008f,.146f), color);
            Shape(spring, PrimitiveType.Cylinder, new(0,-.026f,0), new(.105f,.009f,.105f), Ink);
        }
        for (int i = 0; i < 18; i++)
        {
            float angle = i * Mathf.PI * 2 / 18;
            Shape(spring, PrimitiveType.Sphere, new(Mathf.Cos(angle)*.071f,0,Mathf.Sin(angle)*.071f),
                Vector3.one * .013f, color);
        }
        Shape(spring, PrimitiveType.Cylinder, Vector3.up*.034f, new(.012f,.035f,.012f), Paper);
        Shape(spring, PrimitiveType.Sphere, Vector3.up*.069f, Vector3.one*.032f, color);
        return spring;
    }

    public static Transform Group(string name, Transform parent)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        return t;
    }

    public Material Material(Color c)
    {
        if (materials.TryGetValue(c, out var material)) return material;
        material = new Material(shader) { color = c };
        material.SetFloat("_Smoothness", .38f);
        materials.Add(c, material);
        return material;
    }

    public Transform Shape(Transform parent, PrimitiveType primitive, Vector3 position, Vector3 scale, Color color)
    {
        var obj = GameObject.CreatePrimitive(primitive);
        if (obj.TryGetComponent<Collider>(out var collider))
        {
            collider.enabled = false;
            Object.Destroy(collider);
        }
        var transform = obj.transform;
        transform.SetParent(parent, false);
        transform.localPosition = position;
        transform.localScale = scale;
        obj.GetComponent<Renderer>().sharedMaterial = Material(color);
        return transform;
    }

    public TextMesh Label(Transform parent, Vector3 position, string value, float height, Color color)
    {
        var t = Group("Texto", parent);
        t.localPosition = position;
        var text = t.gameObject.AddComponent<TextMesh>();
        text.font = font;
        t.GetComponent<MeshRenderer>().sharedMaterial = textMaterial;
        text.anchor = TextAnchor.MiddleCenter;
        text.alignment = TextAlignment.Center;
        text.fontSize = 72;
        text.characterSize = height / 7.2f;
        text.text = value;
        text.color = color;
        return text;
    }

    public void Place(ReboteFlight.Course course)
    {
        Root.SetPositionAndRotation(course.Support.Surface.position, course.Support.Surface.rotation);
        Bird.localPosition = course.Start;
        Bird.localRotation = Quaternion.Euler(0, course.Launch.x > 0 ? 0 : 180, 0);
        Bell.localPosition = course.Bell;
        for (int i = 0; i < Notes.Length; i++)
            Notes[i].transform.localPosition = new Vector3((i-1)*.065f,.006f,
                course.Bell.z - .13f * Mathf.Sign(course.Bell.z == 0 ? 1 : course.Bell.z));
        SetSpring(Hint, course.Solution);
        Hint.gameObject.SetActive(false);
        Root.gameObject.SetActive(true);
    }

    public static void SetSpring(Transform target, ReboteFlight.Spring spring) =>
        target.SetLocalPositionAndRotation(spring.Center, Quaternion.Euler(0,0,-spring.Angle));

    public void Score(int count)
    {
        for (int i = 0; i < Notes.Length; i++)
            Notes[i].sharedMaterial = Material(i < count ? Gold : Ink);
    }
}
