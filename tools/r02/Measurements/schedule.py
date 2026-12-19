"""Shared run order for measurement and replay."""
from datetime import datetime


def schedule(phase, candidate, blocks, count):
    if phase == 'T10':
        for mode in ('cold-process', 'warm'):
            yield 'startup', 'lab', candidate + '-' + mode, [mode, '--count', str(count)]
        yield 'idle', 'lab', candidate + '-idle', []
        yield 'sandbox', 'lab', candidate + '-starts', ['--count', str(count)]
    elif phase == 'P10':
        for i, mode in enumerate(('lab', 'comparison', 'comparison', 'lab') * blocks, 1):
            yield 'compositor', mode, f'{candidate}-{i:02}-{mode}', []
    else:
        raise ValueError(phase)


def limits(plan, phase):
    return [int(datetime.fromisoformat(x).timestamp()) for x in plan['windows'][phase]]
