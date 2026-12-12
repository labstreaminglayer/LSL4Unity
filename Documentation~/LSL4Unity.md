# LSL4Unity manual

LSL4Unity connects Unity scenes to the Lab Streaming Layer (LSL).

## Writing inlet and outlet components

Some samples use LSL.cs directly. The package also contains base classes that handle stream lookup, buffers, and the frame loop for you.

### Inlets

Derive a component from the inlet class that matches the channel format of the stream: `AFloatInlet`, `ADoubleInlet`, `AIntInlet`, `AShortInlet`, `ACharInlet`, or `AStringInlet`. Override `Process`, which receives one sample and its LSL timestamp:

```csharp
using LSL4Unity.Utils;
using UnityEngine;

public class ScaleFromStream : AFloatInlet
{
    protected override void Process(float[] newSample, double timestamp)
    {
        transform.localScale = new Vector3(newSample[0], newSample[1], newSample[2]);
    }
}
```

Set `StreamName`, `StreamType`, or both in the Inspector. The inlet opens a stream whose name and type match these fields, and an empty field matches any value. Give each stream a unique name if several streams of the same type are on the network. `moment` selects the frame callback in which the inlet pulls data. Each pull fetches the samples that arrived since the previous pull, up to 0.2 s of data (26 samples for an irregular-rate stream), and calls `Process` once per sample. Samples beyond that wait for the next pull. Set `ProcessLastInChunkOnly` to process only the newest sample. Override `OnStreamAvailable` to read the stream metadata after the inlet opens, and `OnStreamLost` to react when the stream disappears.

All inlets in a scene share one `Resolver` component. The first inlet adds it to its GameObject if the scene has none. The `Resolver` runs a single continuous resolver in the background and notifies the inlets when streams appear or disappear. The blocking `resolve_stream` calls in the LSL examples for other languages would stall the frame loop. One shared continuous resolver also sends fewer queries over the network than one resolver per inlet. Code can subscribe to `Resolver.OnStreamFound` and `Resolver.OnStreamLost` or call `Resolver.IsStreamAvailable`.

### Receiving markers

Marker streams send strings at irregular times and declare a nominal rate of 0 (`LSL.LSL.IRREGULAR_RATE`). Receive them with `AStringInlet`:

```csharp
using LSL4Unity.Utils;
using UnityEngine;

public class MarkerListener : AStringInlet
{
    void Reset()
    {
        StreamType = "Markers";
    }

    protected override void Process(string[] newSample, double timestamp)
    {
        Debug.Log($"Marker {newSample[0]} at {timestamp}");
    }
}
```

### Outlets

Derive a component from `AFloatOutlet`, `ADoubleOutlet`, `AIntOutlet`, `AShortOutlet`, `ACharOutlet`, or `AStringOutlet`. Implement `ChannelNames` and `BuildSample`. `BuildSample` writes the values of the current frame into the `sample` array and returns `true` if the outlet should push them. The outlet pushes one sample in each frame callback that `moment` selects.

The nominal sampling rate of the stream follows `moment`. `FixedUpdate` declares the physics rate (`1 / Time.fixedDeltaTime`). `Update` and `LateUpdate` declare `Application.targetFrameRate`. If the application sets no target frame rate, the outlet sets it to the refresh rate of the display. `EndOfFrame` declares an irregular rate. Set `IrregularRate` for data that does not arrive once per frame. For stimulus markers, `EndOfFrame` is closer to the screen change than the other moments, because it pushes the sample after Unity has rendered the frame. The frame still reaches the screen later, typically 20 to 100 ms later, depending on the platform, the graphics driver and the display. Some displays also add jitter of up to one frame. To measure and correct this delay on your setup, use the TimingProbe sample, which compares Unity timestamps with a photodiode and the audio output recorded by a DAQ.

### Data at its own sampling rate

Some data arrives at a rate that is independent of the frame rate, such as gaze samples from a 120 Hz eye tracker in a headset that renders at 90 Hz. Create the outlet with LSL.cs and declare the rate of the device. In each frame, push all samples that arrived since the previous frame with `push_chunk`. LSL assigns the given timestamp to the newest sample of a chunk and back-dates the older samples by the nominal sampling interval. Pass one timestamp per sample if the device reports its own timestamps.

```csharp
var info = new StreamInfo("EyeTracker", "Gaze", 2, 120.0, channel_format_t.cf_float32, "eye-tracker-serial-number");
var outlet = new StreamOutlet(info);
// In Update: samples is a float[n, 2] with the n samples that arrived since the previous frame.
outlet.push_chunk(samples);
```

If the device has its own SDK, a separate process that streams the device data over LSL avoids the dependency on the frame loop altogether.

## Troubleshooting

### No streams found, or other computers do not see the outlets

* LSL discovers streams with UDP multicast and broadcast packets. Both computers must be in the same subnet, and the firewalls must allow LSL traffic.
* Check with [LabRecorder](https://github.com/labstreaminglayer/App-LabRecorder/releases) on each computer whether the streams are visible outside Unity.
* If multicast does not reach the other computer, list its address under `KnownPeers` in `lsl_api.cfg`. The [network connectivity guide](https://labstreaminglayer.readthedocs.io/info/network-connectivity.html) and the [configuration file reference](https://labstreaminglayer.readthedocs.io/info/lslapicfg.html) describe the options and where liblsl looks for the file.
* On macOS 15 and newer, the Unity Editor and each built player need the Local Network permission. Without it, they resolve only streams on the same computer, and other computers do not see their outlets. macOS asks for the permission the first time an app with a window uses the local network. Click Allow, or turn the app on later in System Settings > Privacy & Security > Local Network. The Editor in batch mode never asks, so open it with a window once to get the prompt. This is the likely cause of [#56](https://github.com/labstreaminglayer/LSL4Unity/issues/56).

### DllNotFoundException or duplicate type errors

* The project must contain only one copy of LSL.cs and of liblsl. Remove other copies, for example from [liblsl-Csharp](https://github.com/labstreaminglayer/liblsl-Csharp) or from an older LSL4Unity version in `Assets`.
* Platforms for which the package contains no liblsl build, such as iOS and visionOS, need a liblsl build for that platform in the project. iOS and visionOS apps also need the `com.apple.developer.networking.multicast` entitlement for stream discovery.

### Unity crashes or inlets stop after a script change in Play Mode

Unity reloads all scripts when it recompiles during Play Mode. Open LSL inlets, outlets, and resolvers do not survive the reload. Set Preferences > General > Script Changes While Playing to "Recompile After Finished Playing" or "Stop Playing and Recompile".
