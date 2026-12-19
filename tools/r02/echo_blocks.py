"""Descriptive within-block p95 and full slow sample list for an audited ABBA set."""
import argparse
from pathlib import Path

from compositor import analyze
from metrics import stats
from publish import require, write
from verify import EVIDENCE
from verify_sessions import read


def observe(folder, index, mode):
    times = []
    summary = analyze(folder, times)
    require(summary == read(folder / 'summary.json'), 'series changed')
    require(summary['cpuRate'] == (500 if mode == 'lab' else 0), 'wrong CPU policy')
    data = read(folder / 'paint.json')
    slow = []
    for sample, total in zip(data['Samples'], times, strict=True):
        if total <= 50:
            continue
        def elapsed(key):
            return (sample[key] - sample['SubmitTick']) * 1000 / data['Frequency']
        ready = elapsed('FrameReadyTick')
        slow.append(dict(run=index, sample=sample['Index'], mode=mode,
                         readyMs=round(ready, 4), drawMs=round(elapsed('DrawTick'), 4),
                         composedMs=round(total, 4), over100=total > 100, priorHalf=ready >= total/2))
    return times, slow


def compute(folder, trial):
    plan = read(EVIDENCE / 'perf/protocol.json')
    summary = read(folder / 'summary.json')['echo']
    totals = {mode: [] for mode in ('lab', 'comparison')}
    pairs, slow = [], []
    for block in range(1 if trial else plan['blocksABBA']):
        values = {mode: [] for mode in totals}
        for step, mode in enumerate(('lab', 'comparison', 'comparison', 'lab'), 1):
            index = block*4 + step
            name = f"{plan['candidate']}-{index:02}-{mode}"
            samples, late = observe(folder / name, index, mode)
            require(len(samples) == plan['samplesPerRun'], 'sample count')
            slow.extend(late)
            values[mode].extend(samples)
            totals[mode].extend(samples)
        a, b = [stats(values[k])['p95'] for k in ('lab', 'comparison')]
        pairs.append(dict(block=block+1, lab=a, comparison=b, delta=round(a-b, 4)))
    counts = {}
    for mode, times in totals.items():
        late = [s for s in slow if s['mode'] == mode]
        worst = [s for s in late if s['over100']]
        counts[mode] = dict(over50=len(late), over100=len(worst),
                            beforeFrameHalfOfOver100=sum(s['priorHalf'] for s in worst))
        require(stats(times) == summary[mode]['composedMs'] and
                len(late) == summary[mode]['over50'] and len(worst) == summary[mode]['over100'], 'wrong summary')
    return dict(blocks=pairs, counts=counts, slow=slow)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--trial', type=Path)
    parser.add_argument('--save', action='store_true')
    args = parser.parse_args()
    base = args.trial or EVIDENCE / 'perf'
    result = compute(base, bool(args.trial))
    target = base / 'blocks.json'
    if args.save:
        write(target, result)
    if target.exists():
        require(result == read(target), 'blocks mismatch')
    print(result['blocks'])
    print(result['counts'])
