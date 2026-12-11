///<summary>
/// Copy-Pasted the base Resolver class from the LSL4Unity toolbox to correct 
/// for a few bugs in the code. 
/// 
/// </summary>
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System.Linq;
using LSL;


namespace LSL4Unity.Utils
{
    /// <summary>
    /// Encapsulates the lookup logic for LSL streams with an event based appraoch
    /// your custom stream inlet implementations could be subscribed to the OnStreamFound
    /// </summary>
    public class Resolver : MonoBehaviour
    {
        // StreamInfo wraps a native handle, so Unity cannot serialize this list.
        [System.NonSerialized]
        public List<StreamInfo> knownStreams = new List<StreamInfo>();
        // public List<StreamInfoWrapper> knownStreams = new List<StreamInfoWrapper>;

        public float forgetStreamAfter = 1.0f;

        private ContinuousResolver resolver;

        public delegate void StreamFound(StreamInfo streamInfo);  // Declare callback signature when stream found.
        public StreamFound OnStreamFound;                         // delegate instance to hold callbacks.

        public delegate void StreamLost(StreamInfo streamInfo);
        public StreamLost OnStreamLost;

        public bool Resolve
        {
            get { return (OnStreamFound != null || OnStreamLost != null); }
            set {  }
        }

        public void Start()
        {
            resolver = new ContinuousResolver(forgetStreamAfter);
            StartCoroutine(resolveContinuously());
        }

        private void OnDestroy()
        {
            // Stop the background resolve now instead of when the garbage collector finalizes it.
            if (resolver != null)
            {
                resolver.Dispose();
                resolver = null;
            }
        }

        public bool IsStreamAvailable(out StreamInfo info, string streamName = "", string streamType = "", string hostName = "")
        {
            var result = knownStreams.Where(i =>

            (streamName == "" || i.name().Equals(streamName)) &&
            (streamType == "" || i.type().Equals(streamType)) &&
            (hostName == "" || i.hostname().Equals(hostName))
            );

            if (result.Any())
            {
                info = result.First();
                return true;
            }
            else
            {
                info = null;
                return false;
            }
        }

        private IEnumerator resolveContinuously()
        {
            // We don't bother checking the resolver unless we have any registered callbacks.
            //  This gives other objects time to setup and register before streams go into knownStreams!
            // Keep polling while nobody is subscribed, so that objects that subscribe later still get callbacks.
            while (true)
            {
                if (!Resolve)
                {
                    yield return new WaitForSecondsRealtime(0.1f);
                    continue;
                }

                var results = resolver.results();
                // Read each name once: every name() call crosses into liblsl and allocates a string.
                var resultNames = new string[results.Length];
                for (int i = 0; i < results.Length; i++)
                    resultNames[i] = results[i].name();
                var resultNameSet = new HashSet<string>(resultNames);

                var lostStreams = knownStreams.Where(s => !resultNameSet.Contains(s.name())).ToList();
                foreach (var item in lostStreams)
                {
                    OnStreamLost?.Invoke(item);
                }

                // remove lost streams from cache
                knownStreams.RemoveAll(lostStreams.Contains);

                // add new found streams to the cache
                var knownNames = new HashSet<string>(knownStreams.Select(s => s.name()));
                for (int i = 0; i < results.Length; i++)
                {
                    var item = results[i];
                    if (knownNames.Add(resultNames[i]))
                    {
                        Debug.Log(string.Format("Found new Stream {0}", resultNames[i]));
                        // var newStreamInfo = new StreamInfoWrapper(item);
                        knownStreams.Add(item);  // newStreamInfo);
                        OnStreamFound?.Invoke(item);  // newStreamInfo);
                    }
                    else
                    {
                        // Already known: this handle never reaches user code, so free it now instead of in the finalizer.
                        item.Dispose();
                    }
                }

                yield return new WaitForSecondsRealtime(0.1f);
            }
        }
    }
}
