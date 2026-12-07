using System.Collections.Generic;
using LSL;
using LSL4Unity.Utils;

namespace LSL4Unity.Tests
{
    // Single-channel outlet that counts its BuildSample and push calls. Each sample holds the push count.
    public class CountingOutlet : AFloatOutlet
    {
        public int Builds;
        public int Pushes;

        public override List<string> ChannelNames => new List<string> { "count" };

        public StreamOutlet Outlet => outlet;

        protected override bool BuildSample()
        {
            Builds++;
            return true;
        }

        protected override void pushSample(double timestamp = 0)
        {
            Pushes++;
            sample[0] = Pushes;
            base.pushSample(timestamp);
        }

        // Unity messages are protected. Edit Mode tests call them through these wrappers.
        public void RunStart() => Start();
        public void RunFixedUpdate() => FixedUpdate();
        public void RunUpdate() => Update();
        public void RunLateUpdate() => LateUpdate();
    }
}
