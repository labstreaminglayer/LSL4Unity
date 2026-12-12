"""Compare the timing probe's candidate timestamps with stimulus onsets measured on a DAQ.

Latency = DAQ onset - candidate timestamp. The mean is a constant you can calibrate out;
the SD (jitter) is what decides whether a candidate is usable.

    python analyze.py run.npz [--audio-chan N] [--video-chan N] [--daq MCCDaq]
    python analyze.py --selftest
"""
import argparse
import json

import numpy as np

PROBE = ["UnityProbeAudio", "UnityProbeVideo", "UnityProbeAudioClock", "UnityProbeFrames"]


def load(path, daq):
    z = np.load(path)
    streams = {}
    for n in PROBE + [daq]:
        streams[n] = dict(data=z[f"{n}__data"], ts=z[f"{n}__ts"], offsets=z[f"{n}__offsets"])
    return streams


def to_recorder_clock(values, offsets):
    """Map times from a stream's source clock to the recorder clock with its time_correction() history."""
    if len(offsets) == 0:
        return values
    if len(offsets) < 2:
        return values + np.median(offsets[:, 1])
    # Interpolate rather than fit one line: NTP slewing either clock (chrony, w32time) bends the
    # offset mid-recording, and a single fit puts that bend straight into the latencies.
    # The offsets are indexed by recorder time, and source clocks can have a very different epoch:
    # map roughly first.
    approx = values + np.median(offsets[:, 1])
    return values + np.interp(approx, offsets[:, 0], offsets[:, 1])


def detect_onsets(t, x, frac=0.3, refractory=0.3):
    """Times where |x - baseline| first crosses frac * peak, at most one per refractory period."""
    dev = np.abs(x - np.median(x))
    peak = np.percentile(dev, 99.99)
    noise = 1.4826 * np.median(np.abs(dev - np.median(dev))) + 1e-12
    if peak < 20 * noise:
        return np.empty(0), np.empty(0, dtype=int)
    thr = frac * peak
    idx = np.flatnonzero((dev[1:] >= thr) & (dev[:-1] < thr)) + 1
    keep, last = [], -np.inf
    for i in idx:
        if t[i] - last >= refractory:
            keep.append(i)
            last = t[i]
    keep = np.asarray(keep, dtype=int)
    # Interpolate the crossing between the two samples around it.
    w = (thr - dev[keep - 1]) / (dev[keep] - dev[keep - 1])
    return t[keep - 1] + w * (t[keep] - t[keep - 1]), keep


def oscillates(x, onset_idx, n_after):
    """True if the signal changes sign repeatedly right after onsets (a tone, not a photodiode step)."""
    if len(onset_idx) == 0:
        return False
    base = np.median(x)
    flips = [np.count_nonzero(np.diff(np.sign(x[i:i + n_after] - base))) for i in onset_idx[:50]]
    return np.median(flips) >= 3


def match(onsets, refs, window=0.3):
    """For each reference time, the nearest onset within the window (nan if none)."""
    out = np.full(len(refs), np.nan)
    if len(onsets) == 0:
        return out
    j = np.clip(np.searchsorted(onsets, refs), 1, len(onsets) - 1)
    near = np.where(np.abs(onsets[j - 1] - refs) < np.abs(onsets[j] - refs), onsets[j - 1], onsets[j])
    ok = np.abs(near - refs) < window
    out[ok] = near[ok]
    return out


def stats(lat):
    lat = lat[np.isfinite(lat)] * 1000
    if len(lat) == 0:
        return dict(n=0)
    p = np.percentile(lat, [0, 5, 50, 95, 100])
    return dict(n=int(len(lat)), mean=float(lat.mean()), sd=float(lat.std(ddof=1)) if len(lat) > 1 else 0.0,
                min=float(p[0]), p5=float(p[1]), median=float(p[2]), p95=float(p[3]), max=float(p[4]))


def analyze(streams, daq, audio_chan=None, video_chan=None):
    result = dict(notes=[])
    note = result["notes"].append

    d = streams[daq]
    t_daq = to_recorder_clock(d["ts"], d["offsets"])
    srate = 1.0 / np.median(np.diff(t_daq))
    chans = {}
    for c in range(d["data"].shape[1]):
        on, idx = detect_onsets(t_daq, d["data"][:, c])
        if len(on):
            chans[c] = dict(onsets=on, tone=oscillates(d["data"][:, c], idx, int(0.003 * srate)))
    result["daq_channels"] = {c: dict(onsets=len(v["onsets"]), kind="tone" if v["tone"] else "step")
                              for c, v in chans.items()}
    n_events = len(streams["UnityProbeAudio"]["ts"])
    if audio_chan is None:
        tones = [c for c, v in chans.items() if v["tone"]]
        audio_chan = max(tones, key=lambda c: -abs(len(chans[c]["onsets"]) - n_events), default=None)
    if video_chan is None:
        steps = [c for c, v in chans.items() if not v["tone"]]
        video_chan = max(steps, key=lambda c: -abs(len(chans[c]["onsets"]) - n_events), default=None)
    result["audio_chan"], result["video_chan"] = audio_chan, video_chan

    # Audio candidates.
    a = streams["UnityProbeAudio"]
    off = a["offsets"]
    ev = a["data"]
    cand = dict(t_call=to_recorder_clock(ev[:, 1], off),
                t_online=np.where(ev[:, 3] > 0, to_recorder_clock(ev[:, 3], off), np.nan))
    clk = streams["UnityProbeAudioClock"]
    if len(clk["ts"]) > 10:
        dsp, local = clk["data"][:, 0], to_recorder_clock(clk["data"][:, 1], clk["offsets"])
        x0 = dsp[0]
        slope, intercept = np.polyfit(dsp - x0, local, 1)
        resid = local - (intercept + slope * (dsp - x0))
        cand["t_fit"] = intercept + slope * (ev[:, 2] - x0)
        # Callback delays only add time, so the lower envelope is the better estimate of the mix time.
        cand["t_fit_low"] = cand["t_fit"] + np.percentile(resid, 5)
        steps = np.diff(dsp)
        result["audio_clock"] = dict(
            callbacks=int(len(dsp)), drift_ppm=float((slope - 1) * 1e6),
            resid_sd_ms=float(resid.std() * 1000), resid_p5_p95_ms=[float(np.percentile(resid, 5) * 1000),
                                                                 float(np.percentile(resid, 95) * 1000)],
            repeated_dsp_fraction=float(np.mean(steps == 0)),
            median_buffer_frames=float(np.median(clk["data"][:, 2])))
    if audio_chan is not None:
        onset = match(chans[audio_chan]["onsets"], np.where(np.isfinite(cand["t_online"]), cand["t_online"],
                                                            cand["t_call"] + 0.1))
        result["audio"] = {k: stats(onset - v) for k, v in cand.items()}
    else:
        note("no tone channel found on the DAQ")

    # Does the FrameTiming CPU timer share the LSL clock? Its rows lag a few frames behind t_update.
    f = streams["UnityProbeFrames"]["data"]
    ft = f[f[:, 3] > 0]
    period = np.median(np.diff(f[:, 1])) if len(f) > 1 else np.nan
    lag = np.median(ft[:, 1] - ft[:, 3]) if len(ft) else np.nan
    if len(f) > 1:
        result["frame_timing"] = dict(
            rows_with_timing=int(len(ft)), update_minus_frame_start_ms=float(lag * 1000),
            frame_period_ms=float(period * 1000), frame_period_sd_ms=float(np.std(np.diff(f[:, 1])) * 1000),
            stopwatch_minus_lsl_ms=float(np.median(f[:, 2] - f[:, 1]) * 1000))

    # Video candidates.
    v = streams["UnityProbeVideo"]
    vev = v["data"]
    if video_chan is None or len(vev) == 0:
        note("no photodiode channel found on the DAQ; video skipped")
        return result
    voff = v["offsets"]
    vcand = dict(t_update=to_recorder_clock(vev[:, 2], voff), t_end_of_frame=to_recorder_clock(vev[:, 3], voff))
    if len(ft):
        if 0 <= lag < 20 * period:
            starts, rows = np.unique(ft[:, 3], return_index=True)
            u = vev[:, 2]
            k = np.searchsorted(starts, u, side="right") - 1
            ok = (k >= 0) & (u - starts[np.clip(k, 0, None)] < 1.5 * period)
            row = ft[rows[np.clip(k, 0, None)]]
            for col, name in [(3, "ft_frame_start"), (5, "ft_present_called"), (6, "ft_frame_complete")]:
                vals = np.where(ok & (row[:, col] > 0), row[:, col], np.nan)
                vcand[name] = to_recorder_clock(vals, voff)
        else:
            note("FrameTiming timestamps are not on the LSL clock; FrameTiming candidates skipped")
    onset = match(chans[video_chan]["onsets"], vcand["t_update"])
    result["video"] = {k: stats(onset - val) for k, val in vcand.items()}
    return result


def report(r):
    print("DAQ channels with onsets:", r["daq_channels"])
    print(f"audio channel {r['audio_chan']}, photodiode channel {r['video_chan']}")
    if "audio_clock" in r:
        print("audio clock:", {k: (round(v, 3) if isinstance(v, float) else v) for k, v in r["audio_clock"].items()})
    if "frame_timing" in r:
        print("frame timing:", {k: round(v, 3) for k, v in r["frame_timing"].items()})
    for kind in ("audio", "video"):
        if kind not in r:
            continue
        print(f"\n{kind} latency (onset - candidate), ms")
        print(f"  {'candidate':<20}{'n':>5}{'mean':>9}{'sd':>8}{'min':>9}{'p5':>9}{'median':>9}{'p95':>9}{'max':>9}")
        for name, s in r[kind].items():
            if s["n"] == 0:
                print(f"  {name:<20}{0:>5}")
                continue
            print(f"  {name:<20}{s['n']:>5}{s['mean']:>9.2f}{s['sd']:>8.2f}"
                  + "".join(f"{s[k]:>9.2f}" for k in ("min", "p5", "median", "p95", "max")))
    for n in r["notes"]:
        print("note:", n)


def selftest():
    """Synthetic run with known latencies: 23 ms audio, 30 ms video, 0.5 ms jitter."""
    rng = np.random.default_rng(0)
    fs, dur = 10000.0, 120.0
    # The probe machine's clock has another epoch and drifts 45 ppm: recorder = probe + offset(recorder).
    offset = lambda tr: -148000.0 - 45e-6 * tr
    probe = lambda tr: tr - offset(tr)
    t = np.arange(0, dur, 1 / fs)
    ev_t = np.arange(5, dur - 5, 1.0) + rng.uniform(-0.25, 0.25, int(dur - 10))
    on_t = ev_t + 0.1
    true_audio = on_t + 0.023 + rng.normal(0, 0.0005, len(ev_t))
    upd = on_t + rng.uniform(0, 1 / 60, len(ev_t))
    true_video = upd + 0.030 + rng.normal(0, 0.0005, len(ev_t))
    t_call, t_online, t_update = probe(ev_t), probe(on_t), probe(upd)
    dsp0 = 1000.0
    dsp_sched = on_t - ev_t[0] + dsp0
    x = rng.normal(0, 0.002, (len(t), 3))
    for a, vt in zip(true_audio, true_video):
        i = np.searchsorted(t, a)
        n = int(0.010 * fs)
        x[i:i + n, 0] += 0.5 * np.cos(2 * np.pi * 1000 * (t[i:i + n] - a))
        j = np.searchsorted(t, vt)
        x[j:j + int(0.1 * fs), 2] += 1.0 - np.exp(-(t[j:j + int(0.1 * fs)] - vt) / 0.0005)
    cb = np.arange(ev_t[0] - 1, ev_t[-1] + 1, 0.0107)
    clk = np.column_stack([cb - ev_t[0] + dsp0, probe(cb + rng.exponential(0.0003, len(cb))), np.full(len(cb), 512)])
    offs = np.array([[s, offset(s)] for s in np.arange(0, dur, 5.0)])
    zero = np.zeros((0, 2))
    streams = {
        "MCCDaq": dict(data=x, ts=t, offsets=zero),
        "UnityProbeAudio": dict(data=np.column_stack([np.arange(len(ev_t)), t_call, dsp_sched, t_online]),
                                ts=t_online, offsets=offs),
        "UnityProbeVideo": dict(data=np.column_stack([np.arange(len(ev_t)), np.arange(len(ev_t)), t_update,
                                                      t_update + 0.002]), ts=t_update, offsets=offs),
        "UnityProbeAudioClock": dict(data=clk, ts=clk[:, 1], offsets=offs),
        "UnityProbeFrames": dict(data=np.zeros((0, 9)), ts=np.zeros(0), offsets=offs),
    }
    r = analyze(streams, "MCCDaq")
    report(r)
    assert r["audio_chan"] == 0 and r["video_chan"] == 2, r["daq_channels"]
    assert abs(r["audio"]["t_online"]["mean"] - 23) < 0.2 and r["audio"]["t_online"]["sd"] < 0.7
    assert abs(r["audio"]["t_fit_low"]["mean"] - 23) < 0.3
    assert abs(r["video"]["t_update"]["mean"] - 30) < 0.3, r["video"]
    print("\nselftest passed")


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("npz", nargs="?")
    p.add_argument("--daq", default="MCCDaq")
    p.add_argument("--audio-chan", type=int)
    p.add_argument("--video-chan", type=int)
    p.add_argument("--selftest", action="store_true")
    args = p.parse_args()
    if args.selftest:
        return selftest()
    r = analyze(load(args.npz, args.daq), args.daq, args.audio_chan, args.video_chan)
    report(r)
    with open(args.npz.replace(".npz", "") + ".summary.json", "w") as fh:
        json.dump(r, fh, indent=2, default=str)


if __name__ == "__main__":
    main()
