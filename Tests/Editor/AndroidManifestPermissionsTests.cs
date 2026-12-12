using System.IO;
using System.Linq;
using System.Xml;
using LSL4Unity.EditorExtensions;
using NUnit.Framework;

namespace LSL4Unity.Tests
{
    public class AndroidManifestPermissionsTests
    {
        const string AndroidNamespace = "http://schemas.android.com/apk/res/android";

        string manifestPath;

        [SetUp]
        public void WriteManifest()
        {
            manifestPath = Path.GetTempFileName();
            File.WriteAllText(manifestPath,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                "<manifest xmlns:android=\"" + AndroidNamespace + "\" xmlns:tools=\"http://schemas.android.com/tools\">\n" +
                "  <uses-permission android:name=\"android.permission.INTERNET\" />\n" +
                "  <application />\n" +
                "</manifest>\n");
        }

        [TearDown]
        public void DeleteManifest()
        {
            File.Delete(manifestPath);
        }

        static string[] RequestedPermissions(string path)
        {
            var document = new XmlDocument();
            document.Load(path);
            return document.DocumentElement.SelectNodes("uses-permission").Cast<XmlElement>()
                .Select(e => e.GetAttribute("name", AndroidNamespace)).ToArray();
        }

        [Test]
        public void AddPermissions_AddsEachMissingPermissionOnce()
        {
            AndroidManifestPermissions.AddPermissions(manifestPath);
            AndroidManifestPermissions.AddPermissions(manifestPath);

            Assert.That(RequestedPermissions(manifestPath), Is.EquivalentTo(AndroidManifestPermissions.Permissions));
            Assert.That(File.ReadAllText(manifestPath), Does.Contain("android:name=\"android.permission.CHANGE_WIFI_MULTICAST_STATE\""));
        }

        [Test]
        public void AddPermissions_KeepsTheRestOfTheManifest()
        {
            AndroidManifestPermissions.AddPermissions(manifestPath);

            var document = new XmlDocument();
            document.Load(manifestPath);
            Assert.That(document.DocumentElement.SelectNodes("application").Count, Is.EqualTo(1));
            Assert.That(document.DocumentElement.GetAttribute("xmlns:tools"), Is.EqualTo("http://schemas.android.com/tools"));
        }

        [Test]
        public void OnPostGenerateGradleAndroidProject_EditsTheModuleManifest()
        {
            string module = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            string main = Path.Combine(module, "src", "main");
            Directory.CreateDirectory(main);
            try
            {
                string moduleManifest = Path.Combine(main, "AndroidManifest.xml");
                File.Copy(manifestPath, moduleManifest);
                new AndroidManifestPermissions().OnPostGenerateGradleAndroidProject(module);

                Assert.That(RequestedPermissions(moduleManifest), Does.Contain("android.permission.CHANGE_WIFI_MULTICAST_STATE"));
            }
            finally
            {
                Directory.Delete(module, true);
            }
        }
    }
}
