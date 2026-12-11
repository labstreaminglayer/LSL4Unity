using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using LSL;
using LSL4Unity.EditorExtensions;
using LSL4Unity.Utils;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LSL4Unity.Tests
{
    public class LSLComponentTests
    {
        [Test]
        public void SamplingRate_FixedUpdate_IsPhysicsRate()
        {
            Assert.That(LSLCommon.GetSamplingRateFor(MomentForSampling.FixedUpdate), Is.EqualTo(1f / Time.fixedDeltaTime).Within(1e-3));
        }

        [Test]
        public void SamplingRate_Update_UsesTargetFrameRate()
        {
            int previous = Application.targetFrameRate;
            try
            {
                Application.targetFrameRate = 60;
                Assert.That(LSLCommon.GetSamplingRateFor(MomentForSampling.Update), Is.EqualTo(60f), "nominal rate");
                Assert.That(Application.targetFrameRate, Is.EqualTo(60), "frame rate set by the application is kept");
            }
            finally
            {
                Application.targetFrameRate = previous;
            }
        }

        [Test]
        public void Resolver_IsStreamAvailable_FiltersByHostname()
        {
            string name = "lsl4unity-test-" + Guid.NewGuid().ToString("N");
            var go = new GameObject("resolver");
            var outlet = new StreamOutlet(new StreamInfo(name, "Test"));
            var info = outlet.info();
            try
            {
                var resolver = go.AddComponent<Resolver>();
                Assert.That(info.hostname(), Is.Not.Empty);
                resolver.knownStreams.Add(info);
                Assert.That(resolver.IsStreamAvailable(out _, hostName: info.hostname()), Is.True, "own host");
                Assert.That(resolver.IsStreamAvailable(out _, hostName: "no-such-host"), Is.False, "other host");
            }
            finally
            {
                Object.DestroyImmediate(go);
                info.Dispose();
                outlet.Dispose();
            }
        }

        [Test]
        public void Outlet_FixedUpdateMoment_BuildsOnlyInFixedUpdate()
        {
            var go = new GameObject("outlet");
            var component = go.AddComponent<CountingOutlet>();
            try
            {
                component.StreamName = "lsl4unity-test-" + Guid.NewGuid().ToString("N");
                component.StreamType = "Test";
                component.moment = MomentForSampling.FixedUpdate;
                component.RunStart();
                component.RunUpdate();
                component.RunLateUpdate();
                Assert.That(component.Builds, Is.EqualTo(0), "BuildSample called outside FixedUpdate");
                component.RunFixedUpdate();
                Assert.That(component.Builds, Is.EqualTo(1));
            }
            finally
            {
                // OnDestroy does not run in Edit Mode, so close the outlet here.
                var outlet = component.Outlet;
                Object.DestroyImmediate(go);
                outlet?.Dispose();
            }
        }

        [Test]
        public void StreamWindow_RowsKeepNamesWithSpaces()
        {
            var rowsField = typeof(LSLShowStreamsWindow).GetField("streamRows", BindingFlags.Instance | BindingFlags.NonPublic);
            if (rowsField == null)
                Assert.Ignore("This version of the window does not keep stream rows.");
            var update = typeof(LSLShowStreamsWindow).GetMethod("UpdateStreams", BindingFlags.Instance | BindingFlags.NonPublic);
            string name = "lsl4unity test " + Guid.NewGuid().ToString("N").Substring(0, 8);
            var outlet = new StreamOutlet(new StreamInfo(name, "Spaced Type", 1, 0, channel_format_t.cf_float32, name));
            var window = ScriptableObject.CreateInstance<LSLShowStreamsWindow>();
            try
            {
                window.Init();
                var rows = (List<string[]>)rowsField.GetValue(window);
                var deadline = DateTime.UtcNow.AddSeconds(5);
                while (!rows.Any(r => r[0] == name) && DateTime.UtcNow < deadline)
                {
                    System.Threading.Thread.Sleep(100);
                    update.Invoke(window, null);
                }
                var row = rows.FirstOrDefault(r => r[0] == name);
                Assert.That(row, Is.Not.Null, "stream listed");
                Assert.That(row[1], Is.EqualTo("Spaced Type"));
                using var info = outlet.info();
                Assert.That(row[2], Is.EqualTo(info.hostname()));
            }
            finally
            {
                Object.DestroyImmediate(window);
                outlet.Dispose();
            }
        }
    }
}
