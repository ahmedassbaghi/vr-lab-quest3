#if UNITY_ANDROID
using System.IO;
using System.Xml.Linq;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.PackageManager;

public sealed class ReboteAndroidPlugins : IPostGenerateGradleAndroidProject
{
    public int callbackOrder => 50;

    public void OnPostGenerateGradleAndroidProject(string libraryPath)
    {
        const string library = "libUnityARFoundationMeta.so";
        var package = PackageInfo.FindForAssetPath("Packages/com.unity.xr.meta-openxr/package.json");
        if (package == null)
            throw new BuildFailedException("No se encontró el paquete Unity OpenXR: Meta.");

        var source = Path.Combine(package.resolvedPath, "Runtime", "Plugins", "android", "arm64", library);
        if (!File.Exists(source))
            throw new BuildFailedException("El paquete Unity OpenXR: Meta no contiene el proveedor nativo ARM64.");

        // Unity 6.5 can treat the package's importer entry as an executable.
        // Put the provider in the Android library module when Unity omitted it.
        var destination = Path.Combine(libraryPath, "src", "main", "jniLibs", "arm64-v8a", library);
        if (!File.Exists(destination))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            File.Copy(source, destination);
        }

        const string hands = "oculus.software.handtracking";
        XNamespace android = "http://schemas.android.com/apk/res/android";
        var manifestPath = Path.Combine(libraryPath, "src", "main", "AndroidManifest.xml");
        var manifest = XDocument.Load(manifestPath);
        foreach (var feature in manifest.Root.Elements("uses-feature"))
        {
            if ((string)feature.Attribute(android + "name") != hands)
                continue;
            feature.SetAttributeValue(android + "required", "true");
            manifest.Save(manifestPath);
            return;
        }
        throw new BuildFailedException("Falta Hand Tracking Subsystem en la configuración Android de OpenXR.");
    }
}
#endif
