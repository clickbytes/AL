"""Derive nearest-rank p95 and check every sample before aggregation."""
import json
import math
import statistics


def require(test, label):
    if not test:
        raise ValueError(label)


def stats(values):
    seq = sorted(values)
    require(seq and all(math.isfinite(x) and x >= 0 for x in seq), "invalid_values")
    return dict(n=len(seq), median=round(statistics.median(seq), 4),
                p95=round(seq[math.ceil(.95 * len(seq)) - 1], 4), maximum=round(seq[-1], 4))


def paint_stats(data):
    samples = data['Samples']
    freq = data['Frequency']
    require(data['Passed'] and data["Mode"] == 'echo' and freq > 0, 'report')
    require([r['Index'] for r in samples] == list(range(65)), 'sequence')
    last = -1
    for row in samples:
        require(row['PixelMatch'] and row['ExpectedRgb'] == row['ActualRgb'], 'pixel')
        require(row['SubmitTick'] <= row['WriteCompletedTick'] and
                row['SubmitTick'] <= row['FrameReadyTick'] <= row['DrawTick'] <= row['ReadbackTick'], 'time')
        require(row['Offset'] > last, 'offset')
        last = row['Offset']
    keys = ('WriteCompletedTick', 'FrameReadyTick', 'DrawTick', 'ReadbackTick')
    durations = {key: stats((row[key] - row['SubmitTick']) * 1000 / freq for row in samples) for key in keys}
    counts = {key: sum(row[key] for row in samples) for key in
              ('PendingBefore', 'PendingAfter', 'FramesReady', 'FramesDrawn', 'ReadyFramesSkipped')}
    return dict(ms=durations, counts=counts)


def echo_stats(root):
    data = json.loads((root / 'paint.json').read_bytes())
    summary = paint_stats(data)
    run = json.loads((root / 'run.json').read_bytes())
    require(run['exit'] == 0 and run['pid']['desktop'] == data['ProcessId'], 'identity')
    start = data['Samples'][0]['SubmitTick'] * 10**9 // data['Frequency']
    end = data['Samples'][-1]['ReadbackTick'] * 10**9 // data['Frequency']
    rows = [json.loads(line) for line in (root / 'monitor.jsonl').read_bytes().splitlines()]
    rows = [r for r in rows if start <= r['ns'] <= end]
    for a, b in zip(rows, rows[1:]):
        require(0 < b["ns"] - a["ns"] < 500_000_000, "cpu_sampling")
        require(all(a[key]['cpu'] <= b[key]['cpu'] for key in run['pid']), "cpu_counter")
    duration = (rows[-1]['ns'] - rows[0]['ns']) / 10**9
    require(duration >= .90 * (end-start) / 10**9, "cpu_window")
    summary['cpuSeconds'] = round(duration, 3)
    summary['cpuPercentOfOneCore'] = {
        key: round(100 * (rows[-1][key]['cpu'] - rows[0][key]['cpu']) / duration, 3)
        for key in run['pid']}
    return summary
