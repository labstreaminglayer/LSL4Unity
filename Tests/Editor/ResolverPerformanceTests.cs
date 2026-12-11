using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using LSL;
using LSL4Unity.Utils;
using NUnit.Framework;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace LSL4Unity.Tests
{
    public class ResolverPerformanceTests
    {
        const int Streams = 20;
        const int PollsPerBlock = 200;
        const int Blocks = 9;

        // Measures one Resolver poll with 20 known streams and logs the median of 9 blocks of 200 polls.
        [Test, Category("Performance")]
        public void ResolverPoll_Cost()
        {
            string type = "lsl4unity-test-" + Guid.NewGuid().ToString("N");
            var outlets = new List<StreamOutlet>();
            for (int i = 0; i < Streams; i++)
                outlets.Add(new StreamOutlet(new StreamInfo(type + "-" + i, type, 1, 0, channel_format_t.cf_float32, type + "-" + i)));
            var continuous = new ContinuousResolver("type", type);
            var go = new GameObject("resolver");
            try
            {
                var clock = Stopwatch.StartNew();
                while (continuous.results().Length < Streams && clock.Elapsed.TotalSeconds < 10)
                    System.Threading.Thread.Sleep(100);
                Assert.That(continuous.results().Length, Is.EqualTo(Streams), "resolver saw all streams");

                // Start does not run in Edit Mode. Inject the resolver and step the polling coroutine by hand.
                var resolver = go.AddComponent<Resolver>();
                typeof(Resolver).GetField("resolver", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(resolver, continuous);
                resolver.OnStreamFound += _ => { };
                var poll = (IEnumerator)typeof(Resolver).GetMethod("resolveContinuously", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(resolver, null);
                poll.MoveNext();
                Assert.That(resolver.knownStreams.Count, Is.EqualTo(Streams), "first poll fills knownStreams");

                GC.Collect();
                GC.WaitForPendingFinalizers();
                var microseconds = new List<double>();
                for (int b = 0; b < Blocks; b++)
                {
                    clock.Restart();
                    for (int p = 0; p < PollsPerBlock; p++)
                        poll.MoveNext();
                    microseconds.Add(clock.Elapsed.TotalMilliseconds * 1000.0 / PollsPerBlock);
                }
                microseconds.Sort();
                Debug.Log($"PERF resolver poll: median {microseconds[Blocks / 2]:F1} us/poll (min {microseconds[0]:F1}, max {microseconds[Blocks - 1]:F1}) with {Streams} streams, {Blocks} blocks of {PollsPerBlock} polls");
                Assert.That(resolver.knownStreams.Count, Is.EqualTo(Streams), "streams kept across polls");
            }
            finally
            {
                Object.DestroyImmediate(go);
                continuous.Dispose();
                foreach (var outlet in outlets)
                    outlet.Dispose();
            }
        }
    }
}
