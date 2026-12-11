using System.Collections.Generic;
using LSL4Unity.Utils;

namespace LSL4Unity.Tests
{
    // String inlet that records the first channel of every processed sample.
    public class RecordingMarkerInlet : AStringInlet
    {
        public readonly List<string> Markers = new List<string>();

        protected override void Process(string[] newSample, double timestamp)
        {
            Markers.Add(newSample[0]);
        }
    }
}
