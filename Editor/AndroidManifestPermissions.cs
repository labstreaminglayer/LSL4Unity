using System.IO;
using System.Xml;
using UnityEditor.Android;

namespace LSL4Unity.EditorExtensions
{
    /// <summary>
    /// Adds the permissions that liblsl needs to the Android manifest of every Android build.
    /// </summary>
    /// <remarks>
    /// With the default Internet Access setting (Auto), Unity adds INTERNET to non-development builds only when scripts
    /// use a managed networking API. liblsl opens its sockets in native code.
    /// Without INTERNET, liblsl fails to create sockets and throws LSL.InternalException.
    /// CHANGE_WIFI_MULTICAST_STATE allows AndroidMulticastLock in the runtime assembly to hold a Wi-Fi multicast lock.
    /// </remarks>
    public class AndroidManifestPermissions : IPostGenerateGradleAndroidProject
    {
        const string AndroidNamespace = "http://schemas.android.com/apk/res/android";

        public static readonly string[] Permissions =
        {
            "android.permission.INTERNET",
            "android.permission.CHANGE_WIFI_MULTICAST_STATE",
        };

        public int callbackOrder => 0;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            // path is the unityLibrary module, whose manifest Gradle merges into the app manifest.
            AddPermissions(Path.Combine(path, "src", "main", "AndroidManifest.xml"));
        }

        /// <summary>
        /// Adds each permission in <see cref="Permissions"/> that the manifest does not request yet.
        /// </summary>
        public static void AddPermissions(string manifestPath)
        {
            var document = new XmlDocument();
            document.Load(manifestPath);
            var namespaces = new XmlNamespaceManager(document.NameTable);
            namespaces.AddNamespace("android", AndroidNamespace);
            var manifest = document.DocumentElement;
            bool changed = false;
            foreach (var permission in Permissions)
            {
                if (manifest.SelectSingleNode($"uses-permission[@android:name='{permission}']", namespaces) != null)
                    continue;
                var element = document.CreateElement("uses-permission");
                var name = document.CreateAttribute("android", "name", AndroidNamespace);
                name.Value = permission;
                element.Attributes.Append(name);
                manifest.AppendChild(element);
                changed = true;
            }
            if (changed)
                document.Save(manifestPath);
        }
    }
}
