using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

public class PrismaStation : MonoBehaviour
{
    public Renderer core;
    public Renderer[] indicators;
    public Light coreLight;
    public TMP_Text worldStatus;
    public TMP_Text desktopStatus;
    public Button[] amberButtons;
    public Button[] cyanButtons;
    public GameObject xrOrigin;
    public GameObject worldInterface;
    public GameObject desktopInterface;
    public Camera desktopCamera;
    public int Activations { get; private set; }
    public string Mode { get; private set; } = "NEUTRAL";
    public static readonly Color Amber = new Color(1f, 0.49f, 0.12f);
    public static readonly Color Cyan = new Color(0.12f, 0.85f, 1f);
    Coroutine pulse;
    Vector3 initialScale;
    AudioSource speaker;

    IEnumerator Start()
    {
        initialScale = core.transform.localScale;
        speaker = gameObject.AddComponent<AudioSource>();
        speaker.playOnAwake = false;
        speaker.spatialBlend = 0;
        // Allow the OpenXR loader to initialize before choosing the local preview.
        float deadline = Time.realtimeSinceStartup + 1.5f;
        while (!XRSettings.isDeviceActive && Time.realtimeSinceStartup < deadline)
            yield return null;
        bool preview = !XRSettings.isDeviceActive && Application.platform != RuntimePlatform.Android;
        xrOrigin.SetActive(!preview);
        desktopCamera.gameObject.SetActive(preview);
        desktopInterface.SetActive(preview);
        worldInterface.SetActive(!preview);
    }

    public void PressAmber() => Activate("AMBAR", Amber, 440f);
    public void PressCyan() => Activate("CIAN", Cyan, 660f);

    void Activate(string mode, Color color, float frequency)
    {
        Mode = mode;
        Activations++;
        Paint(core, color);
        foreach (var indicator in indicators) Paint(indicator, color);
        coreLight.color = color;
        string message = $"{mode} ACTIVADO  /  PULSACIONES: {Activations}";
        worldStatus.text = message;
        desktopStatus.text = message;
        foreach (var button in amberButtons) SetButton(button, mode == "AMBAR", Amber);
        foreach (var button in cyanButtons) SetButton(button, mode == "CIAN", Cyan);
        if (!Application.isPlaying) return;
        if (pulse != null) StopCoroutine(pulse);
        pulse = StartCoroutine(Pulse());
        PlayTone(frequency);
        foreach (var node in new[] { XRNode.LeftHand, XRNode.RightHand })
        {
            var device = InputDevices.GetDeviceAtXRNode(node);
            if (device.TryGetHapticCapabilities(out var capabilities) && capabilities.supportsImpulse)
                device.SendHapticImpulse(0, 0.25f, 0.07f);
        }
    }

    static void Paint(Renderer target, Color color)
    {
        var material = Application.isPlaying ? target.material : target.sharedMaterial;
        material.color = color;
        material.EnableKeyword("_EMISSION");
        material.SetColor("_EmissionColor", color * 1.2f);
    }

    static void SetButton(Button button, bool selected, Color accent)
    {
        var colors = button.colors;
        colors.normalColor = selected ? accent : accent * 0.6f;
        colors.normalColor = new Color(colors.normalColor.r, colors.normalColor.g, colors.normalColor.b, 1);
        colors.highlightedColor = Color.Lerp(accent, Color.white, 0.25f);
        colors.pressedColor = accent * 0.45f;
        colors.selectedColor = colors.highlightedColor;
        button.colors = colors;
    }

    IEnumerator Pulse()
    {
        for (float t = 0; t < 0.3f; t += Time.deltaTime)
        {
            core.transform.localScale = initialScale * (1 + 0.12f * Mathf.Sin(t / 0.3f * Mathf.PI));
            yield return null;
        }
        core.transform.localScale = initialScale;
        pulse = null;
    }

    void PlayTone(float frequency)
    {
        const int rate = 22050;
        var samples = new float[2205];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = Mathf.Sin(2 * Mathf.PI * frequency * i / rate) * 0.1f * (1f - (float)i / samples.Length);
        var clip = AudioClip.Create("PRISMA confirmation", samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        speaker.PlayOneShot(clip);
        Destroy(clip, 0.3f);
    }
}
