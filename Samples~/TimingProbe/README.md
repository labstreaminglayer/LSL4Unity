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

   To run full screen on the display with the photodiode, add `-screen-fullscreen 1 -monitor N`.
   `N` counts from 1, which is the main display.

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

liblsl 1.18.0.b11, Unity 6000.7.0f1, 100 events each, 60 Hz displays, DAQs sampling at 10 kHz. Audio was
recorded with an MCC USB-1608FS-Plus on macOS and a LabStreamer elsewhere; video with a photodiode on the
LabStreamer. Mean ± SD in ms. These depend on the audio device, its buffer size, the display, and the
compositor, so measure your own setup.

| Platform | Audio: onset − `t_online` | Video: onset − `t_update` | Video: onset − `ft_present_called` |
|---|---|---|---|
| macOS (Mac mini, headphone jack) | 23.79 ± 0.03 | 54.67 ± 0.36 \* | not measured |
| Windows 11, NVIDIA | 111.97 ± 0.23 | 37.98 ± 0.13 | 21.13 ± 0.15 |
| Ubuntu 26.04, GNOME, NVIDIA | 85.53 ± 0.12 | 92.33 ± 1.51 | not available |

\* The photodiode signal on this monitor was too weak for `analyze.py`'s detector. Each flash was
timed at 50 % of its own rise instead.

For comparison, `t_call` is the time the script triggers the stimulus, which is how markers are usually stamped.
It trails the tone by 135.5 ± 6.2 ms on macOS and 221.7 ± 8.7 ms on Windows: far too late and too variable to use.

A display that re-times frames (some portable and dock displays have their own scaler) can add a slow
sawtooth one frame (16.7 ms) wide to the video latency. A directly connected monitor removes it.

On Linux, Unity's FrameTiming timestamps are not on the LSL clock, so the analysis skips the FrameTiming candidates.
