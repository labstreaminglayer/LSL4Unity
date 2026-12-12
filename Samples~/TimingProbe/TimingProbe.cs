using System.Collections;
using System.Diagnostics;
using UnityEngine;
using LSL;
using Debug = UnityEngine.Debug;

namespace LSL4Unity.Samples.TimingProbe
{
    /// <summary>
    /// Measures how Unity's timestamps relate to when stimuli actually reach the user.
    ///
    /// At jittered intervals it schedules a short tone with AudioSource.PlayScheduled and turns the whole
    /// screen white for a few frames. It streams several candidate timestamps for each event, all on the
    /// LSL clock, plus the raw clocks needed to compute more candidates offline:
    ///   UnityProbeAudio      event, t_call, dsp_scheduled, t_online (dsp_scheduled mapped by a running fit)
    ///   UnityProbeVideo      event, frame, t_update, t_end_of_frame
    ///   UnityProbeAudioClock dsp_time, t_local, buffer_frames    (one sample per audio callback)
    ///   UnityProbeFrames     frame, t_update, t_stopwatch, ft_frame_start, ft_first_submit,
    ///                        ft_present_called, ft_frame_complete, cpu_frame_ms, gpu_frame_ms
    /// Record them together with a microphone/line-in and photodiode on a DAQ, then run Analysis~/analyze.py.
    ///
    /// Put this on the GameObject that has the Camera and the AudioListener: OnAudioFilterRead on the
    /// listener sees every mixed buffer, which is how the DSP clock is mapped to the LSL clock.
    /// </summary>
    [RequireComponent(typeof(Camera), typeof(AudioListener))]
    public class TimingProbe : MonoBehaviour
    {
        [Tooltip("Stimulus events before the player quits. 0 runs until stopped. Command line: -probeEvents N")]
        public int eventCount = 200;
        public double meanInterval = 1.0;
        public double intervalJitter = 0.25;
        [Tooltip("How far ahead each tone is scheduled on the DSP clock.")]
        public double audioLead = 0.1;
        public double flashDuration = 0.1;
        [Tooltip("Seconds to wait after start so that recorders can connect.")]
        public double startDelay = 5.0;
        public float toneHz = 1000f;
        public float toneMs = 10f;
        public float toneAmplitude = 0.8f;

        Camera cam;
        AudioSource source;
        StreamOutlet audioEvents, videoEvents, audioClock, frames;
        readonly double[] audioEventSample = new double[4];
        readonly double[] videoEventSample = new double[4];
        readonly double[] clockSample = new double[3];
        readonly double[] frameSample = new double[9];
        readonly FrameTiming[] timings = new FrameTiming[1];
        double cpuTimerFrequency;

        int eventId;
        double nextEventTime, lastEventTime;
        double flipTime = double.MaxValue;
        double flashOffTime = double.MaxValue;
        int pendingFlipId;

        // Recent (dspTime, LSL clock) pairs, written on the audio thread. On Windows a single pair is off by up
        // to one DSP buffer (callbacks are not locked to the DSP clock), so the online estimate fits a line to many.
        const int ClockPairs = 1024;
        readonly object clockLock = new object();
        readonly double[] pairDsp = new double[ClockPairs], pairLocal = new double[ClockPairs];
        int pairCount, pairNext;

        void Start()
        {
            QualitySettings.vSyncCount = 1;
            Application.targetFrameRate = -1;
            Application.runInBackground = true;
            ReadCommandLine();

            cam = GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.cullingMask = 0;

            // The source lives on a child: OnAudioFilterRead on this object must filter the listener, not the source.
            var tone = new GameObject("Probe Tone");
            tone.transform.SetParent(transform, false);
            source = tone.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.clip = MakeTone();

            cpuTimerFrequency = FrameTimingManager.GetCpuTimerFrequency();
            audioEvents = MakeOutlet("UnityProbeAudio", "event", "t_call", "dsp_scheduled", "t_online");
            videoEvents = MakeOutlet("UnityProbeVideo", "event", "frame", "t_update", "t_end_of_frame");
            frames = MakeOutlet("UnityProbeFrames", "frame", "t_update", "t_stopwatch", "ft_frame_start",
                "ft_first_submit", "ft_present_called", "ft_frame_complete", "cpu_frame_ms", "gpu_frame_ms");
            audioClock = MakeOutlet("UnityProbeAudioClock", "dsp_time", "t_local", "buffer_frames");

            nextEventTime = LSL.LSL.local_clock() + startDelay;
            Debug.Log($"TimingProbe: {eventCount} events, FrameTiming CPU timer {cpuTimerFrequency} Hz, Stopwatch {Stopwatch.Frequency} Hz");
        }

        void ReadCommandLine()
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-probeEvents" && int.TryParse(args[i + 1], out int n))
                    eventCount = n;
        }

        StreamOutlet MakeOutlet(string name, params string[] channels)
        {
            var info = new StreamInfo(name, "UnityProbe", channels.Length, LSL.LSL.IRREGULAR_RATE,
                channel_format_t.cf_double64, name + "@" + SystemInfo.deviceName);
            var chans = info.desc().append_child("channels");
            foreach (var c in channels)
                chans.append_child("channel").append_child_value("label", c);
            AudioSettings.GetDSPBufferSize(out int bufferLength, out int numBuffers);
            var probe = info.desc().append_child("probe");
            probe.append_child_value("unity", Application.unityVersion);
            probe.append_child_value("platform", Application.platform.ToString());
            probe.append_child_value("graphics", SystemInfo.graphicsDeviceType.ToString());
            probe.append_child_value("refresh_hz", Screen.currentResolution.refreshRateRatio.value.ToString("R"));
            probe.append_child_value("output_sample_rate", AudioSettings.outputSampleRate.ToString());
            probe.append_child_value("dsp_buffer_length", bufferLength.ToString());
            probe.append_child_value("dsp_num_buffers", numBuffers.ToString());
            probe.append_child_value("cpu_timer_hz", cpuTimerFrequency.ToString("R"));
            probe.append_child_value("stopwatch_hz", Stopwatch.Frequency.ToString());
            probe.append_child_value("audio_lead", audioLead.ToString("R"));
            return new StreamOutlet(info);
        }

        AudioClip MakeTone()
        {
            int rate = AudioSettings.outputSampleRate;
            int n = Mathf.Max(1, (int)(rate * toneMs / 1000f));
            var data = new float[n];
            // Cosine starts at its peak, so the onset is a step that the DAQ sees in its first sample.
            for (int i = 0; i < n; i++)
                data[i] = toneAmplitude * Mathf.Cos(2f * Mathf.PI * toneHz * i / rate);
            var clip = AudioClip.Create("Probe Tone", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        void Update()
        {
            double now = LSL.LSL.local_clock();
            PushFrameTiming(now);

            if (flashOffTime <= now)
            {
                cam.backgroundColor = Color.black;
                flashOffTime = double.MaxValue;
            }
            if (flipTime <= now)
            {
                cam.backgroundColor = Color.white;
                flipTime = double.MaxValue;
                flashOffTime = now + flashDuration;
                videoEventSample[0] = pendingFlipId;
                videoEventSample[1] = Time.frameCount;
                videoEventSample[2] = now;
                StartCoroutine(StampEndOfFrame());
            }

            bool done = eventCount > 0 && eventId >= eventCount;
            if (!done && nextEventTime <= now)
                ScheduleEvent(now);
            if (done && now > lastEventTime + 2.0)
                Application.Quit();
        }

        void PushFrameTiming(double now)
        {
            // Results lag by a few frames and carry no frame number; the analysis matches them by frame start time.
            FrameTimingManager.CaptureFrameTimings();
            uint n = FrameTimingManager.GetLatestTimings(1, timings);
            frameSample[0] = Time.frameCount;
            frameSample[1] = now;
            frameSample[2] = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
            bool ok = n > 0 && cpuTimerFrequency > 0;
            frameSample[3] = ok ? timings[0].frameStartTimestamp / cpuTimerFrequency : 0;
            frameSample[4] = ok ? timings[0].firstSubmitTimestamp / cpuTimerFrequency : 0;
            frameSample[5] = ok ? timings[0].cpuTimePresentCalled / cpuTimerFrequency : 0;
            frameSample[6] = ok ? timings[0].cpuTimeFrameComplete / cpuTimerFrequency : 0;
            frameSample[7] = ok ? timings[0].cpuFrameTime : 0;
            frameSample[8] = ok ? timings[0].gpuFrameTime : 0;
            frames.push_sample(frameSample, now);
        }

        void ScheduleEvent(double now)
        {
            double dsp = AudioSettings.dspTime + audioLead;
            source.PlayScheduled(dsp);
            double tCall = LSL.LSL.local_clock();
            double tOnline = DspToLocal(dsp);

            audioEventSample[0] = eventId;
            audioEventSample[1] = tCall;
            audioEventSample[2] = dsp;
            audioEventSample[3] = tOnline;
            audioEvents.push_sample(audioEventSample, tOnline > 0 ? tOnline : tCall);

            pendingFlipId = eventId;
            flipTime = tCall + audioLead;
            lastEventTime = now;
            eventId++;
            nextEventTime = now + meanInterval + (Random.value * 2 - 1) * intervalJitter;
        }

        /// <summary>LSL time at which the mixer handles the given DSP time, from a least-squares line; 0 if unknown.</summary>
        double DspToLocal(double dsp)
        {
            lock (clockLock)
            {
                int n = pairCount;
                if (n < 2)
                    return 0;
                double x0 = pairDsp[0], y0 = pairLocal[0], sx = 0, sy = 0, sxx = 0, sxy = 0;
                for (int i = 0; i < n; i++)
                {
                    double x = pairDsp[i] - x0, y = pairLocal[i] - y0;
                    sx += x; sy += y; sxx += x * x; sxy += x * y;
                }
                double den = n * sxx - sx * sx;
                double slope = den > 0 ? (n * sxy - sx * sy) / den : 1.0;
                double intercept = (sy - slope * sx) / n;
                return y0 + intercept + slope * (dsp - x0);
            }
        }

        IEnumerator StampEndOfFrame()
        {
            yield return new WaitForEndOfFrame();
            videoEventSample[3] = LSL.LSL.local_clock();
            videoEvents.push_sample(videoEventSample, videoEventSample[2]);
        }

        // Audio thread: once per mixed buffer. dspTime here is the DSP time of the buffer being mixed.
        void OnAudioFilterRead(float[] data, int channels)
        {
            double local = LSL.LSL.local_clock();
            double dsp = AudioSettings.dspTime;
            lock (clockLock)
            {
                pairDsp[pairNext] = dsp;
                pairLocal[pairNext] = local;
                pairNext = (pairNext + 1) % ClockPairs;
                if (pairCount < ClockPairs)
                    pairCount++;
            }
            var outlet = audioClock;
            if (outlet == null)
                return;
            clockSample[0] = dsp;
            clockSample[1] = local;
            clockSample[2] = data.Length / channels;
            outlet.push_sample(clockSample, local);
        }

        void OnDestroy()
        {
            var outlets = new[] { audioEvents, videoEvents, frames, audioClock };
            audioClock = null;
            foreach (var o in outlets)
                o?.Dispose();
        }
    }
}
