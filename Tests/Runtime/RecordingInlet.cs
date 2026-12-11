using System.Collections.Generic;
using LSL4Unity.Utils;

namespace LSL4Unity.Tests
{
    // Float inlet that records the first channel of every processed sample.
    public class RecordingInlet : AFloatInlet
    {
        public readonly List<float> Values = new List<float>();

        protected override void Process(float[] newSample, double timestamp)
        {
            Values.Add(newSample[0]);
        }
    }
}
