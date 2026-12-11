# TimingProbe

Measures how Unity's timestamps relate to when a tone leaves the audio output and when the screen
changes. At jittered intervals the probe schedules a 10 ms tone and turns the screen white for 0.1 s.
For each event it streams several candidate timestamps on the LSL clock (see `TimingProbe.cs`).
A DAQ records the audio output and a photodiode on the screen, and `Analysis~/analyze.py` compares
each candidate with the measured onsets.

## Running it

1. Connect the audio output and a photodiode to a DAQ that streams over LSL (for example App-MeasurementComputing
   or a LabStreamer). Place the photodiode on the screen.
2. Build a player with **LSL > Timing Probe > Build Player**. Editor timing is not representative.
3. Start the recorder, then the player:

   ```
   python Analysis~/record.py run.npz --daq MCCDaq --duration 260
   ./TimingProbe -probeEvents 200
   ```

4. Analyze:

   ```
   python Analysis~/analyze.py run.npz [--daq NAME] [--audio-chan N] [--video-chan N]
   ```

   The analysis detects the tone and photodiode channels if they are not given.

Latency is the DAQ onset minus a candidate timestamp. The mean is a constant that you can calibrate out
for one machine. The SD is the jitter that remains, and decides whether a candidate is usable.
`t_online` is the audio timestamp an application can use live. `t_update` is the `Update()` time of
the frame that turned white, and `ft_present_called` is when Unity handed that frame to the graphics API.

## Example results

200 events each, Unity 6000.7.0f1, 60 Hz displays, DAQs sampling at 10 kHz. Mean ± SD in ms.
These depend on the audio device, its buffer size, the display, and the compositor, so measure your own setup.

| Platform | Audio: onset − `t_online` | Video: onset − `t_update` | Video: onset − `ft_present_called` |
|---|---|---|---|
| macOS | 23.82 ± 0.03 | not measured | not measured |
| Windows | 112.32 ± 0.27 | 39.12 ± 0.21 | 22.29 ± 0.22 |
| Ubuntu 26.04, GNOME, NVIDIA | 85.56 ± 0.09 | 99.44 ± 0.83 | not available |

On Linux, Unity's FrameTiming timestamps are not on the LSL clock, so the analysis skips the FrameTiming candidates.
