using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LSL4Unity.Samples.TimingProbe.Editor
{
    /// <summary>
    /// Builds a player that runs only the timing probe. Editor timing is not representative, so measure a player.
    /// Note: this sets Frame Timing Stats, Run In Background and full-screen window in the project's Player Settings.
    ///
    /// Batch mode:
    ///   Unity -batchmode -quit -projectPath P -buildTarget OSXUniversal|Win64|Linux64
    ///         -executeMethod LSL4Unity.Samples.TimingProbe.Editor.TimingProbeBuild.BuildBatch [-probeOutput PATH]
    /// </summary>
    public static class TimingProbeBuild
    {
        const string ScenePath = "Assets/TimingProbe.unity";

        [MenuItem("LSL/Timing Probe/Build Player")]
        public static void BuildFromMenu() => Build(DefaultOutput());

        public static void BuildBatch()
        {
            string output = DefaultOutput();
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-probeOutput")
                    output = args[i + 1];
            EditorApplication.Exit(Build(output) ? 0 : 1);
        }

        static string DefaultOutput()
        {
            switch (EditorUserBuildSettings.activeBuildTarget)
            {
                case BuildTarget.StandaloneOSX: return "Builds/TimingProbe.app";
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64: return "Builds/TimingProbe/TimingProbe.exe";
                default: return "Builds/TimingProbe/TimingProbe.x86_64";
            }
        }

        static bool Build(string output)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = new GameObject("Probe Camera");
            go.tag = "MainCamera";
            go.AddComponent<Camera>();
            go.AddComponent<AudioListener>();
            go.AddComponent<TimingProbe>();
            EditorSceneManager.SaveScene(scene, ScenePath);

            PlayerSettings.enableFrameTimingStats = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = output,
                target = EditorUserBuildSettings.activeBuildTarget,
                options = BuildOptions.None,
            });
            Debug.Log($"TimingProbe build {report.summary.result}: {output}");
            return report.summary.result == BuildResult.Succeeded;
        }
    }
}
