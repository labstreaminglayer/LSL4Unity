"""Record the timing-probe streams and a DAQ stream to an .npz file for analyze.py.

Timestamps are stored raw, with periodic time_correction() offsets per stream (like XDF), so that
streams from other machines can be mapped onto the recorder's clock offline.

    python record.py run.npz --duration 240 --daq MCCDaq
"""
import argparse
import time

import numpy as np
import pylsl

PROBE = ["UnityProbeAudio", "UnityProbeVideo", "UnityProbeAudioClock", "UnityProbeFrames"]


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("out")
    p.add_argument("--duration", type=float, default=600.0,
                   help="maximum seconds to record; recording also stops when the probe player quits")
    p.add_argument("--daq", default="MCCDaq", help="name of the DAQ stream")
    p.add_argument("--extra", nargs="*", default=[], help="more stream names to record, e.g. RawData")
    p.add_argument("--wait", type=float, default=120.0, help="seconds to wait for the streams to appear")
    args = p.parse_args()

    names = PROBE + [args.daq] + args.extra
    inlets = {}
    deadline = time.monotonic() + args.wait
    while len(inlets) < len(names) and time.monotonic() < deadline:
        for info in pylsl.resolve_streams(wait_time=1.0):
            if info.name() in names and info.name() not in inlets:
                inlets[info.name()] = pylsl.StreamInlet(info, max_buflen=360, recover=False)
                print(f"found {info.name()} on {info.hostname()}", flush=True)
    missing = set(names) - set(inlets)
    if missing:
        raise SystemExit(f"streams not found: {sorted(missing)}")

    infos = {}
    for n, inlet in inlets.items():
        inlet.open_stream(timeout=10)
        infos[n] = inlet.info(timeout=10)  # the full header; it cannot be read once the stream is lost
    data = {n: [] for n in inlets}
    stamps = {n: [] for n in inlets}
    offsets = {n: [] for n in inlets}

    print("recording", flush=True)
    t_end = time.monotonic() + args.duration
    next_offset = 0.0
    lost = set()
    while time.monotonic() < t_end and not set(PROBE) <= lost:
        for n, inlet in inlets.items():
            if n in lost:
                continue
            try:
                d, t = inlet.pull_chunk(timeout=0.0, max_samples=200000)
            except pylsl.util.LostError:
                print(f"{n} lost", flush=True)
                lost.add(n)
                continue
            if t:
                data[n].append(np.asarray(d, dtype=float))
                stamps[n].append(np.asarray(t))
        if time.monotonic() >= next_offset:
            for n, inlet in inlets.items():
                if n not in lost:
                    offsets[n].append((pylsl.local_clock(), inlet.time_correction(timeout=5.0)))
            next_offset = time.monotonic() + 5.0
        time.sleep(0.005)

    out = {}
    for n in inlets:
        nch = infos[n].channel_count()
        out[f"{n}__data"] = np.concatenate(data[n]) if data[n] else np.empty((0, nch))
        out[f"{n}__ts"] = np.concatenate(stamps[n]) if stamps[n] else np.empty(0)
        out[f"{n}__offsets"] = np.asarray(offsets[n])
        out[f"{n}__info"] = np.asarray(infos[n].as_xml())
        print(f"{n}: {len(out[f'{n}__ts'])} samples", flush=True)
    np.savez_compressed(args.out, **out)
    print(f"saved {args.out}")


if __name__ == "__main__":
    main()
