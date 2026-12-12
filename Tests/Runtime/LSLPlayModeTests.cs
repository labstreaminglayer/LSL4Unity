using System;
using System.Collections;
using System.Collections.Generic;
using LSL;
using LSL4Unity.Utils;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace LSL4Unity.Tests
{
    public class LSLPlayModeTests
    {
        readonly List<Object> objects = new List<Object>();
        readonly List<IDisposable> handles = new List<IDisposable>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var o in objects)
                if (o != null)
                    Object.Destroy(o);
            foreach (var h in handles)
                h.Dispose();
            objects.Clear();
            handles.Clear();
            // Let Destroy finish so that the next test cannot find these objects.
            yield return null;
        }

        static string NewName() => "lsl4unity-test-" + Guid.NewGuid().ToString("N");

        T Add<T>(string name) where T : Component
        {
            var go = new GameObject(name);
            objects.Add(go);
            return go.AddComponent<T>();
        }

        void AddOutlet(string name, string type)
        {
            handles.Add(new StreamOutlet(new StreamInfo(name, type, 1, 0, channel_format_t.cf_float32, name)));
        }

        static int CountStreams(string name, double timeout)
        {
            var found = LSL.LSL.resolve_stream("name", name, 1, timeout);
            foreach (var info in found)
                info.Dispose();
            return found.Length;
        }

        static IEnumerator WaitUntil(Func<bool> condition, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!condition() && Time.realtimeSinceStartup < end)
                yield return null;
        }

        [UnityTest]
        public IEnumerator Resolver_LateSubscriber_StillResolves()
        {
            var resolver = Add<Resolver>("resolver");
            // Let Start run while nothing is subscribed.
            for (int frame = 0; frame < 5; frame++)
                yield return null;
            string name = NewName();
            bool found = false;
            resolver.OnStreamFound += info => found |= info.name() == name;
            AddOutlet(name, "Test");
            yield return WaitUntil(() => found, 5f);
            Assert.That(found, Is.True, "late subscriber never notified");
        }

        [UnityTest]
        public IEnumerator Outlet_Destroyed_StreamDisappears()
        {
            var outlet = Add<CountingOutlet>("outlet");
            string name = NewName();
            outlet.StreamName = name;
            outlet.StreamType = "Test";
            outlet.moment = MomentForSampling.FixedUpdate;
            yield return null;
            yield return null;
            Assert.That(CountStreams(name, 3.0), Is.EqualTo(1), "outlet visible");
            Object.Destroy(outlet.gameObject);
            yield return null;
            yield return null;
            Assert.That(CountStreams(name, 2.0), Is.EqualTo(0), "outlet still visible after Destroy");
        }

        [UnityTest]
        public IEnumerator Inlet_ReceivesFromOutlet_EndToEnd()
        {
            string name = NewName();
            var outlet = Add<CountingOutlet>("outlet");
            outlet.StreamName = name;
            outlet.StreamType = "Test";
            outlet.moment = MomentForSampling.FixedUpdate;
            var inlet = Add<RecordingInlet>("inlet");
            inlet.StreamName = name;
            inlet.StreamType = "Test";
            inlet.moment = MomentForSampling.Update;
            yield return WaitUntil(() => inlet.Values.Count >= 10, 10f);
            Assert.That(inlet.Values.Count, Is.GreaterThanOrEqualTo(10), "samples received");
            for (int i = 1; i < inlet.Values.Count; i++)
                Assert.That(inlet.Values[i], Is.EqualTo(inlet.Values[i - 1] + 1), "samples arrive in order without gaps");
        }

        [UnityTest]
        public IEnumerator MarkerInlet_ReceivesIrregularStringStream()
        {
            string name = NewName();
            var outlet = new StreamOutlet(new StreamInfo(name, "Markers", 1, LSL.LSL.IRREGULAR_RATE, channel_format_t.cf_string, name));
            handles.Add(outlet);
            var inlet = Add<RecordingMarkerInlet>("inlet");
            inlet.StreamName = name;
            inlet.StreamType = "Markers";
            inlet.moment = MomentForSampling.Update;
            // An inlet receives only the samples pushed after it connects.
            yield return WaitUntil(() => outlet.have_consumers(), 10f);
            Assert.That(outlet.have_consumers(), Is.True, "inlet connected");
            var sent = new[] { "start", "stimulus", "stop" };
            foreach (var marker in sent)
                outlet.push_sample(new[] { marker });
            yield return WaitUntil(() => inlet.Markers.Count >= sent.Length, 10f);
            Assert.That(inlet.Markers, Is.EqualTo(sent));
        }

        [UnityTest]
        public IEnumerator Inlet_Destroyed_ResolverDoesNotCallIt()
        {
            string type = "lsl4unity-test-" + Guid.NewGuid().ToString("N");
            var resolver = Add<Resolver>("resolver");
            // Keep the resolver polling after the inlet is gone.
            resolver.OnStreamFound += _ => { };
            var inlet = Add<RecordingInlet>("inlet");
            inlet.StreamName = "";
            inlet.StreamType = type;
            yield return null;
            yield return null;
            Object.Destroy(inlet.gameObject);
            yield return null;
            AddOutlet(NewName(), type);
            // A callback on the destroyed inlet logs a MissingReferenceException, and the test runner fails the test.
            yield return new WaitForSecondsRealtime(1.5f);
        }
    }
}
