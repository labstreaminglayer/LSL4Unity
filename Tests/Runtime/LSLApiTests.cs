using System;
using LSL;
using NUnit.Framework;

namespace LSL4Unity.Tests
{
    // Round trips through the liblsl wrapper in Runtime/LSL.cs.
    // These tests sit in the Play Mode assembly so that they also run in players. IL2CPP players marshal P/Invoke calls differently from the Editor.
    public class LSLApiTests
    {
        // An outlet and a connected inlet for one test stream.
        sealed class Link : IDisposable
        {
            public readonly StreamOutlet Outlet;
            public readonly StreamInlet Inlet;

            public Link(channel_format_t format, int channels)
            {
                string name = "lsl4unity-test-" + Guid.NewGuid().ToString("N");
                Outlet = new StreamOutlet(new StreamInfo(name, "Test", channels, 100, format, name));
                try
                {
                    var found = LSL.LSL.resolve_stream("name", name, 1, 5.0);
                    Assert.That(found.Length, Is.EqualTo(1), "stream resolved");
                    Inlet = new StreamInlet(found[0]);
                    found[0].Dispose();
                    Inlet.open_stream(5.0);
                    Assert.That(Outlet.wait_for_consumers(5.0), Is.True, "inlet connected");
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            public void Dispose()
            {
                Inlet?.Dispose();
                Outlet.Dispose();
            }
        }

        // Pulls chunks until the expected number of samples arrived or 5 s passed. Returns the number of samples pulled.
        static int PullAll<T>(T[,] buffer, double[] timestamps, int expected, Func<T[,], double[], int> pull)
        {
            int got = 0;
            var chunk = new T[buffer.GetLength(0), buffer.GetLength(1)];
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (got < expected && DateTime.UtcNow < deadline)
            {
                int n = pull(chunk, timestamps);
                for (int s = 0; s < n && got + s < buffer.GetLength(0); s++)
                    for (int c = 0; c < buffer.GetLength(1); c++)
                        buffer[got + s, c] = chunk[s, c];
                got += n;
            }
            return got;
        }

        [Test]
        public void LibraryLoads()
        {
            Assert.That(LSL.LSL.library_version(), Is.GreaterThan(100));
            Assert.That(LSL.LSL.local_clock(), Is.GreaterThan(0));
        }

        [Test]
        public void PullChunk_Float()
        {
            using var link = new Link(channel_format_t.cf_float32, 3);
            for (int s = 0; s < 10; s++)
                link.Outlet.push_sample(new float[] { s, s + 0.5f, -s });
            var buffer = new float[10, 3];
            var timestamps = new double[10];
            Assert.That(PullAll(buffer, timestamps, 10, (b, t) => link.Inlet.pull_chunk(b, t, 0.2)), Is.EqualTo(10));
            for (int s = 0; s < 10; s++)
            {
                Assert.That(buffer[s, 0], Is.EqualTo(s));
                Assert.That(buffer[s, 1], Is.EqualTo(s + 0.5f));
                Assert.That(buffer[s, 2], Is.EqualTo(-s));
            }
        }

        [Test]
        public void PullChunk_Double_Int_Short()
        {
            using var doubles = new Link(channel_format_t.cf_double64, 2);
            using var ints = new Link(channel_format_t.cf_int32, 2);
            using var shorts = new Link(channel_format_t.cf_int16, 2);
            for (int s = 0; s < 5; s++)
            {
                doubles.Outlet.push_sample(new double[] { s * 1.25, -s });
                ints.Outlet.push_sample(new int[] { s * 1000, -s });
                shorts.Outlet.push_sample(new short[] { (short)(s * 7), (short)-s });
            }
            var d = new double[5, 2];
            var i = new int[5, 2];
            var h = new short[5, 2];
            var timestamps = new double[5];
            Assert.That(PullAll(d, timestamps, 5, (b, t) => doubles.Inlet.pull_chunk(b, t, 0.2)), Is.EqualTo(5));
            Assert.That(PullAll(i, timestamps, 5, (b, t) => ints.Inlet.pull_chunk(b, t, 0.2)), Is.EqualTo(5));
            Assert.That(PullAll(h, timestamps, 5, (b, t) => shorts.Inlet.pull_chunk(b, t, 0.2)), Is.EqualTo(5));
            for (int s = 0; s < 5; s++)
            {
                Assert.That(d[s, 0], Is.EqualTo(s * 1.25));
                Assert.That(d[s, 1], Is.EqualTo(-s));
                Assert.That(i[s, 0], Is.EqualTo(s * 1000));
                Assert.That(i[s, 1], Is.EqualTo(-s));
                Assert.That(h[s, 0], Is.EqualTo(s * 7));
                Assert.That(h[s, 1], Is.EqualTo(-s));
            }
        }

        [Test]
        public void PushChunk_Float_Then_PullSample()
        {
            using var link = new Link(channel_format_t.cf_float32, 2);
            var chunk = new float[4, 2];
            for (int s = 0; s < 4; s++)
            {
                chunk[s, 0] = s;
                chunk[s, 1] = 10 * s;
            }
            link.Outlet.push_chunk(chunk);
            var sample = new float[2];
            for (int s = 0; s < 4; s++)
            {
                Assert.That(link.Inlet.pull_sample(sample, 5.0), Is.GreaterThan(0));
                Assert.That(sample[0], Is.EqualTo(s));
                Assert.That(sample[1], Is.EqualTo(10 * s));
            }
        }

        [Test]
        public void PushChunk_Int_WithTimestamps_Then_PullChunk()
        {
            using var link = new Link(channel_format_t.cf_int32, 3);
            var chunk = new int[4, 3];
            for (int s = 0; s < 4; s++)
                for (int c = 0; c < 3; c++)
                    chunk[s, c] = 100 * s + c;
            double t0 = LSL.LSL.local_clock();
            link.Outlet.push_chunk(chunk, new[] { t0, t0 + 0.01, t0 + 0.02, t0 + 0.03 });
            var buffer = new int[4, 3];
            var timestamps = new double[4];
            Assert.That(PullAll(buffer, timestamps, 4, (b, t) => link.Inlet.pull_chunk(b, t, 0.2)), Is.EqualTo(4));
            for (int s = 0; s < 4; s++)
                for (int c = 0; c < 3; c++)
                    Assert.That(buffer[s, c], Is.EqualTo(100 * s + c));
        }

        [Test]
        public void PushChunk_String_Then_PullChunk()
        {
            using var link = new Link(channel_format_t.cf_string, 2);
            var chunk = new string[3, 2];
            for (int s = 0; s < 3; s++)
            {
                chunk[s, 0] = "a" + s;
                chunk[s, 1] = "b" + s;
            }
            link.Outlet.push_chunk(chunk);
            var buffer = new string[3, 2];
            var timestamps = new double[3];
            Assert.That(PullAll(buffer, timestamps, 3, (b, t) => link.Inlet.pull_chunk(b, t, 0.2)), Is.EqualTo(3));
            for (int s = 0; s < 3; s++)
            {
                Assert.That(buffer[s, 0], Is.EqualTo("a" + s));
                Assert.That(buffer[s, 1], Is.EqualTo("b" + s));
            }
        }

        [Test]
        public void PushChunk_Char_Then_PullChunk()
        {
            using var link = new Link(channel_format_t.cf_int8, 2);
            var chunk = new char[3, 2];
            for (int s = 0; s < 3; s++)
            {
                chunk[s, 0] = (char)('a' + s);
                chunk[s, 1] = (char)('A' + s);
            }
            link.Outlet.push_chunk(chunk);
            var buffer = new char[3, 2];
            var timestamps = new double[3];
            Assert.That(PullAll(buffer, timestamps, 3, (b, t) => link.Inlet.pull_chunk(b, t, 0.2)), Is.EqualTo(3));
            for (int s = 0; s < 3; s++)
            {
                Assert.That(buffer[s, 0], Is.EqualTo((char)('a' + s)));
                Assert.That(buffer[s, 1], Is.EqualTo((char)('A' + s)));
            }
        }

        [Test]
        public void PullChunk_EmptyBuffer_ReturnsZero()
        {
            using var link = new Link(channel_format_t.cf_float32, 2);
            link.Outlet.push_sample(new float[] { 1, 2 });
            Assert.That(link.Inlet.pull_chunk(new float[0, 2], new double[0]), Is.EqualTo(0));
        }

        [Test]
        public void Exceptions_KeepMessageAndInnerException()
        {
            var inner = new InvalidOperationException("inner");
            var lost = new LostException("lost", inner);
            var internalError = new InternalException("internal", inner);
            Assert.That(lost.Message, Is.EqualTo("lost"));
            Assert.That(lost.InnerException, Is.SameAs(inner));
            Assert.That(internalError.Message, Is.EqualTo("internal"));
            Assert.That(internalError.InnerException, Is.SameAs(inner));
        }
    }
}
