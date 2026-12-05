#if UNITY_ANDROID
using System.IO;
using System.Xml.Linq;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.PackageManager;

/// <summary>Keep the Meta AR Foundation provider and Quest hand tracking in the final Gradle manifest.</summary>
public sealed class EspectroAndroidPlugins : IPostGenerateGradleAndroidProject
{
    public int callbackOrder => 50;
    public void OnPostGenerateGradleAndroidProject(string libraryPath)
    {
        const string nativeLibrary = "libUnityARFoundationMeta.so";
        var package = PackageInfo.FindForAssetPath("Packages/com.unity.xr.meta-openxr/package.json");
        if (package == null) throw new BuildFailedException("No se encontró el proveedor Unity OpenXR: Meta.");
        var source = Path.Combine(package.resolvedPath,"Runtime","Plugins","android","arm64",nativeLibrary);
        if (!File.Exists(source)) throw new BuildFailedException("Falta el proveedor ARM64 de AR Foundation para Meta.");
        var unityLibrary = Directory.Exists(Path.Combine(libraryPath,"src","main")) ? libraryPath : Path.Combine(libraryPath,"unityLibrary");
        var destination = Path.Combine(unityLibrary,"src","main","jniLibs","arm64-v8a",nativeLibrary);
        if (!File.Exists(destination)) { Directory.CreateDirectory(Path.GetDirectoryName(destination)); File.Copy(source,destination); }

        XNamespace android="http://schemas.android.com/apk/res/android";
        XNamespace tools="http://schemas.android.com/tools";

        // Unity OpenXR and Meta OVRPlugin both bundle this loader. Keep the Khronos
        // loader from openxr_loader and discard the duplicate contributed by OVRPlugin.
        var launcherGradle=Path.Combine(libraryPath,"launcher","build.gradle");
        if(!File.Exists(launcherGradle))
        {
            var parent=Directory.GetParent(libraryPath)?.FullName;
            launcherGradle=parent==null?null:Path.Combine(parent,"launcher","build.gradle");
        }
        if(string.IsNullOrEmpty(launcherGradle)||!File.Exists(launcherGradle))
            throw new BuildFailedException("No se encontró launcher/build.gradle para resolver libopenxr_loader.so.");

        // Unity's Quest plug-in manifest declares GameActivity but this generated
        // launcher manifest had no MAIN/LAUNCHER filter, so Quest installed the
        // package without an activity it could start from the library.
        var launcherManifestPath=Path.Combine(Path.GetDirectoryName(launcherGradle),"src","main","AndroidManifest.xml");
        if(!File.Exists(launcherManifestPath)) throw new BuildFailedException("No se encontró launcher/src/main/AndroidManifest.xml.");
        var launcherManifest=XDocument.Load(launcherManifestPath);
        var launcherRoot=launcherManifest.Root;
        launcherRoot.SetAttributeValue(XNamespace.Xmlns+"tools",tools.NamespaceName);
        var application=launcherRoot.Element("application");
        if(application==null) throw new BuildFailedException("El manifiesto del launcher no contiene <application>.");
        const string handTrackingPermission="com.oculus.permission.HAND_TRACKING";
        var hasHandTrackingPermission=false;
        foreach(var permission in launcherRoot.Elements("uses-permission"))
            if((string)permission.Attribute(android+"name")==handTrackingPermission) { hasHandTrackingPermission=true; break; }
        if(!hasHandTrackingPermission) launcherRoot.Add(new XElement("uses-permission",new XAttribute(android+"name",handTrackingPermission)));
        XElement handTrackingFeature=null;
        foreach(var feature in launcherRoot.Elements("uses-feature"))
            if((string)feature.Attribute(android+"name")=="oculus.software.handtracking") { handTrackingFeature=feature; break; }
        if(handTrackingFeature==null)
        {
            handTrackingFeature=new XElement("uses-feature",new XAttribute(android+"name","oculus.software.handtracking"));
            launcherRoot.Add(handTrackingFeature);
        }
        handTrackingFeature.SetAttributeValue(android+"required","false");
        const string activityName="com.unity3d.player.UnityPlayerGameActivity";
        XElement launchActivity=null;
        foreach(var activity in application.Elements("activity"))
            if((string)activity.Attribute(android+"name")==activityName) { launchActivity=activity; break; }
        if(launchActivity==null)
        {
            launchActivity=new XElement("activity",new XAttribute(android+"name",activityName));
            application.Add(launchActivity);
        }
        launchActivity.SetAttributeValue(android+"exported","true");
        launchActivity.SetAttributeValue(android+"theme","@style/BaseUnityGameActivityTheme");
        launchActivity.SetAttributeValue(android+"label","@string/app_name");
        launchActivity.SetAttributeValue(android+"launchMode","singleTask");
        launchActivity.SetAttributeValue(android+"configChanges","mcc|mnc|locale|touchscreen|keyboard|keyboardHidden|navigation|orientation|screenLayout|uiMode|screenSize|smallestScreenSize|fontScale|layoutDirection|density");
        launchActivity.SetAttributeValue(tools+"replace","android:configChanges");
        XElement mainFilter=null;
        foreach(var filter in launchActivity.Elements("intent-filter"))
            foreach(var action in filter.Elements("action"))
                if((string)action.Attribute(android+"name")=="android.intent.action.MAIN") { mainFilter=filter; break; }
        if(mainFilter==null) { mainFilter=new XElement("intent-filter"); launchActivity.Add(mainFilter); }
        void AddActionOrCategory(string element,string name)
        {
            foreach(var existing in mainFilter.Elements(element))
                if((string)existing.Attribute(android+"name")==name) return;
            mainFilter.Add(new XElement(element,new XAttribute(android+"name",name)));
        }
        AddActionOrCategory("action","android.intent.action.MAIN");
        AddActionOrCategory("category","android.intent.category.LAUNCHER");
        AddActionOrCategory("category","com.oculus.intent.category.VR");
        void AddMetaData(string name,string value)
        {
            foreach(var existing in launchActivity.Elements("meta-data"))
                if((string)existing.Attribute(android+"name")==name) return;
            launchActivity.Add(new XElement("meta-data",new XAttribute(android+"name",name),new XAttribute(android+"value",value)));
        }
        AddMetaData("unityplayer.UnityActivity","true");
        AddMetaData("android.app.lib_name","game");
        launcherManifest.Save(launcherManifestPath);

        var originalGradle=File.ReadAllText(launcherGradle);
        var gradle=originalGradle.Replace("}packaging {","}\r\n\r\n    packaging {");
        const string pickFirst="pickFirsts += [\"lib/arm64-v8a/libopenxr_loader.so\"]";
        if(!gradle.Contains(pickFirst))
        {
            const string jniLibsBlock="        jniLibs {";
            int jniIndex=gradle.IndexOf(jniLibsBlock,System.StringComparison.Ordinal);
            if(jniIndex>=0) gradle=gradle.Substring(0,jniIndex)+jniLibsBlock+"\r\n            "+pickFirst+gradle.Substring(jniIndex+jniLibsBlock.Length);
            else
            {
                const string insertionPoint="    buildTypes {";
                if(!gradle.Contains(insertionPoint)) throw new BuildFailedException("No se pudo insertar la regla para libopenxr_loader.so en Gradle.");
                const string packaging="    packaging {\r\n        jniLibs {\r\n            "+pickFirst+"\r\n        }\r\n    }\r\n\r\n";
                gradle=gradle.Replace(insertionPoint,packaging+insertionPoint);
            }
        }
        if(gradle!=originalGradle) File.WriteAllText(launcherGradle,gradle);
    }
}
#endif
