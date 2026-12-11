using UnityEngine;
using UnityEditor;
using LSL;
using System.Collections.Generic;

namespace LSL4Unity.EditorExtensions
{
    public class LSLShowStreamsWindow : EditorWindow
    {
        public double WaitOnResolveStreams = 2;

        private const string noStreamsFound = "No streams found!";
        private const string clickLookUpFirst = "Click lookup first";
        private const string nStreamsFound = " Streams found";

        // Seconds between resolver queries. OnGUI runs several times per frame, so it must not query liblsl itself.
        private const double RefreshInterval = 1.0;
        private double nextRefresh;

        // One row per stream: name, type, hostname, nominal rate.
        private readonly List<string[]> streamRows = new List<string[]>();

        private Vector2 scrollVector;
        private string streamLookUpResult;

        private ContinuousResolver resolver;
        private string lslVersionInfos;

        public void Init()
        {
            if (resolver != null)
                resolver.Dispose();
            resolver = new ContinuousResolver();

            var libVersion = LSL.LSL.library_version();
            var protocolVersion = LSL.LSL.protocol_version();

            var lib_major = libVersion / 100;
            var lib_minor = libVersion % 100;
            var prot_major = protocolVersion / 100;
            var prot_minor = protocolVersion % 100;

            lslVersionInfos = string.Format("You are using LSL library: {0}.{1} implementing protocol version: {2}.{3}", lib_major, lib_minor, prot_major, prot_minor);
            
            this.titleContent = new GUIContent("LSL Utility");
        }

        void Update()
        {
            if (resolver == null || EditorApplication.timeSinceStartup < nextRefresh)
                return;
            nextRefresh = EditorApplication.timeSinceStartup + RefreshInterval;
            UpdateStreams();
            Repaint();
        }

        void OnDestroy()
        {
            // Stop the background resolve when the window closes.
            if (resolver != null)
            {
                resolver.Dispose();
                resolver = null;
            }
        }

        void OnGUI()
        {
            if (resolver == null)
                Init();

            EditorGUILayout.BeginVertical();

            EditorGUILayout.Space();

            EditorGUILayout.LabelField(lslVersionInfos, EditorStyles.miniLabel);

            EditorGUILayout.BeginHorizontal();
            
            EditorGUILayout.LabelField(streamLookUpResult, EditorStyles.boldLabel);
            
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space();
            EditorGUILayout.Separator();

            scrollVector = EditorGUILayout.BeginScrollView(scrollVector, GUILayout.Width(EditorGUIUtility.currentViewWidth));
            GUILayoutOption fieldWidth = GUILayout.Width(EditorGUIUtility.currentViewWidth / 4.3f);

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Name", EditorStyles.boldLabel, fieldWidth);
            EditorGUILayout.LabelField("Type", EditorStyles.boldLabel, fieldWidth);
            EditorGUILayout.LabelField("HostName", EditorStyles.boldLabel, fieldWidth);
            EditorGUILayout.LabelField("Data Rate", EditorStyles.boldLabel, fieldWidth);
            EditorGUILayout.EndHorizontal();

            foreach (var s in streamRows)
            {
                EditorGUILayout.BeginHorizontal();

                EditorGUILayout.LabelField(new GUIContent(s[0], s[0]), fieldWidth);
                EditorGUILayout.LabelField(new GUIContent(s[1], s[1]), fieldWidth);
                EditorGUILayout.LabelField(new GUIContent(s[2], s[2]), fieldWidth);
                EditorGUILayout.LabelField(new GUIContent(s[3], s[3]), fieldWidth);


                EditorGUILayout.EndHorizontal();

            }
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();

        }

        private void UpdateStreams()
        {
            streamRows.Clear();

            StreamInfo[] streamInfos = resolver.results();
            foreach (var item in streamInfos)
            {
                // Separate fields, so that names with spaces stay in their column.
                streamRows.Add(new[] { item.name(), item.type(), item.hostname(), item.nominal_srate().ToString() });
                item.Dispose();
            }

            streamLookUpResult = streamRows.Count == 0 ? noStreamsFound : streamRows.Count + nStreamsFound;
        }
    }

}