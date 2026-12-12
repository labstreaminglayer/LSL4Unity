# LSL4Unity

LSL4Unity was originally created by @xfleckx several years ago. That version has been [archived](https://github.com/labstreaminglayer/LSL4Unity/releases/tag/archive).

LSL4Unity is reborn as a [Unity Custom Package](https://docs.unity3d.com/Manual/CustomPackages.html).

The package comprises:

* [liblsl-Csharp](https://github.com/labstreaminglayer/liblsl-Csharp) as a [Unity Native plug-in](https://docs.unity3d.com/Manual/NativePlugins.html).
    * Has LSL.cs and shared object files for various platforms.
* General assets to facilitate using liblsl in Unity.
* Simple Editor Integration to lookup LSL streams. 
* Samples to show basic functionality, including continuous inlets, outlets, and event outlets.

## Adding to your project

### Option 1 - From the Editor

Open the Package Manager Window, click on the `+` dropdown, and [choose `Add package from git URL...`](https://docs.unity3d.com/Manual/upm-ui-giturl.html). Enter the followingURL: 

`https://github.com/labstreaminglayer/LSL4Unity.git`

### Option 2 - Modify Project Package Manifest

This option is preferred if this package will be a dependency of another package.

Edit `<your project folder>/Packages/manifest.json` and [add the following to your dependencies section](https://docs.unity3d.com/2020.3/Documentation/Manual/upm-git.html):

`"com.labstreaminglayer.lsl4unity": "https://github.com/labstreaminglayer/LSL4Unity.git"`

Append `#<tag or commit hash>` to the URL to pin a version.

### Option 3 - Using OpenUPM

[OpenUPM](https://openupm.com/packages/com.labstreaminglayer.lsl4unity/) serves tagged releases of this package from a scoped registry. With [openupm-cli](https://openupm.com/docs/getting-started-cli.html) installed, run this in your project folder:

`openupm add com.labstreaminglayer.lsl4unity`

Without the CLI, add the registry and the package to `<your project folder>/Packages/manifest.json`:

```json
{
  "scopedRegistries": [
    {
      "name": "package.openupm.com",
      "url": "https://package.openupm.com",
      "scopes": ["com.labstreaminglayer.lsl4unity"]
    }
  ],
  "dependencies": {
    "com.labstreaminglayer.lsl4unity": "1.18.0"
  }
}
```

OpenUPM builds a version for each Git tag whose version matches the `version` field in `package.json`, for example `v1.18.0`.

## Using LSL4Unity

The easiest way is to use the Package Manager window, select the LSL4Unity package, and choose to Import one or more of the Samples.

The samples appear in `Assets/labstreaminglayer for Unity/1.18.0/{sample name}`. Open the sample's scene.

The [manual](Documentation~/LSL4Unity.md) explains how to write inlet and outlet components, receive markers, and stream data that has its own sampling rate. It also covers common problems with stream discovery and native libraries.

### Simple Inlet Scale Object

This scene uses LSL.cs only, and not any of the Utilitis or helpers that come with LSL4Unity. Thus it demonstrates the minimum required steps to resolve, open, and pull data from an LSL Inlet in Unity.

You will need a separate process running an LSL outlet with at least 3 float channels. In an active Python environment with [`pylsl`](https://github.com/labstreaminglayer/liblsl-Python) installed, run `python -m pylsl.examples.SendDataAdvanced`.

The cylinder will update its scale according to the data coming in from the found stream.

### Simple Physics Event Outlet

This scene uses LSL.cs only, and shows the minimal amount of code to setup a Markers stream and send events.

A sphere oscillates back and forth. Whenever it enters or exits the collider of a nearby cube, an event is transmitted.

Note that this sample is designed to send out physics events (collisions) and thus the events are timestamped when the collision is detected in code.

If you wanted to instead timestamp stimulus events then it would be better to send out the Marker on `WaitForEndOfFrame`. There is an example of this in the Complex Sample scene.

### Complex Outlet Inlet Event

A capsule continuously streams its pose over an outlet. Occassionally (every 2 seconds by default), the position is reset and new velocities are applied to the capsule.

A cube has its pose set (+ a static offset) by the values coming in from an inlet, the very same stream that the capsule is sending out.

Thus the cube should move the same as the capsule, except delayed by the capsule outlet -> cube inlet LSL transmission.

A plane changes its colours occassionally (every ~3.4 seconds). The colour change events also stream out a marker string of the new colour.
The marker is sent out using WaitForEndOfFrame, so its timestamp should be as close as possible to the actual colour change on-screen.

## Android (Meta Quest, Pico, phones)

The package contains liblsl for the Android application binary interfaces `arm64-v8a`, `armeabi-v7a`, and `x86_64`. Unity packages the libraries that match the Target Architectures in the Player Settings.

The package prepares Android builds in two ways:

* It adds the `INTERNET` and `CHANGE_WIFI_MULTICAST_STATE` permissions to the Android manifest. With the default Internet Access setting (Auto), Unity adds `INTERNET` to non-development builds only when scripts use a managed networking API, and liblsl opens its sockets in native code. Without `INTERNET`, liblsl cannot open sockets and throws `LSL.InternalException`.
* It acquires a Wi-Fi multicast lock when the app starts. Android drops multicast packets over Wi-Fi unless an app holds this lock. LSL uses multicast to discover streams, so without the lock the app finds no streams and other computers do not see its outlets.

Standalone headsets such as Meta Quest and Pico need these Player Settings (Other Settings):

1. Set Scripting Backend to IL2CPP. Unity supports ARM64 only with IL2CPP.
2. Enable ARM64 under Target Architectures.

The device and the computer that runs the other LSL applications must be in the same subnet. Many guest and public Wi-Fi networks isolate clients from each other, which blocks LSL. The firewall of the computer must allow LSL traffic. If discovery still fails, add the IP address of the device to `KnownPeers` in the `lsl_api.cfg` of the computer. The [network connectivity guide](https://labstreaminglayer.readthedocs.io/info/network-connectivity.html) lists the ports and configuration options.

## Running the tests

The package contains Edit Mode and Play Mode tests in `Tests/`. To run them in a project that uses the package, list the package under `testables` in `Packages/manifest.json`:

```json
"testables": [
  "com.labstreaminglayer.lsl4unity"
]
```

Then open the Test Runner window (Window > General > Test Runner). To run the tests from the command line:

```
Unity -batchmode -projectPath <project> -runTests -testPlatform EditMode -testResults editmode.xml
Unity -batchmode -projectPath <project> -runTests -testPlatform PlayMode -testResults playmode.xml
```

The tests in `Tests/Runtime` also run in a player. This checks the native calls under IL2CPP, which marshals them differently from the Editor. Save `{ "scriptingBackend": "IL2CPP" }` as `il2cpp.json` and run, with the build target of your platform:

```
Unity -batchmode -projectPath <project> -runTests -testPlatform StandaloneWindows64 -testSettingsFile il2cpp.json -testResults player.xml
```

The tests create short-lived LSL streams whose names start with `lsl4unity`. Other LSL applications on the network can see these streams while the tests run.
