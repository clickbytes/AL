"""Audit the independently rebuilt instrumented WindowRecovery run."""
import re

from publish import ROOT, digest
from Release.projects import GUI, SHARED
from verify_publication import check_pins, recorded_paths
from verify_sessions import image_lines, lines, read, require


def changes(a, b):
    return {k for k in a.keys() | b.keys() if a.get(k) != b.get(k)}


def verify(root, candidate, archive=False):
    stage = root / 'review/window-01'
    build = root / 'build' / candidate
    src = read(stage / 'desktop-inputs.json')
    test = read(stage / 'test-inputs.json')
    inputs = read(build / 'inputs.json')
    paths = recorded_paths(inputs, archive)
    if not archive:
        require(set(SHARED).issubset(inputs), 'missing shared inputs')
    projects = {GUI, 'AL.Session.Contracts', 'AL.Session.Client', 'AL.Session.Transport'}
    # Older archived Desktop builds predate these four dependencies.
    for name in ('AL.Extensions', 'AL.Discovery', 'AL.Workspaces', 'AL.Commands'):
        if f'{paths[name]}/{name}.csproj' in inputs:
            projects.add(name)
    roots = tuple(paths[name] + '/' for name in projects)
    require(src == {k: v for k, v in inputs.items() if k.startswith(roots) or k in SHARED}, 'window sources')
    desktop = paths[GUI]
    probe = desktop + '/WindowRecoveryProbe.cs'
    require(changes(src, test) == {desktop + '/Program.cs', probe}, 'window instrumentation')
    if not archive:
        require(digest(ROOT / 'tests/Integration/WindowRecovery/WindowRecoveryProbe.cs') == test[probe],
                'STALE window test')
    lab = read(stage / 'lab.json')
    require(changes(lab, read(build / 'lab.json')) == {'AL.Desktop.exe', 'session.images'}, 'window lab')
    check_pins(lab, True)
    log = lines(stage.with_suffix('.log'))
    names = ('AL.Desktop.exe', 'AL.SessionHost.exe', 'TerminalFixture.exe', 'session.images')
    require(image_lines(log[1:5]) == {k: lab[k] for k in names}, 'window images')
    patterns = [
        'empty_isolated_owner', 'routed_unicode fixture_ack',
        r'window_resize (\d+)x(\d+) -> (\d+)x(\d+)',
        r'ui_pause_ms=\d+ paused_offset=(\d+) observed_offset=(\d+)',
        r'alternate_gap start=(\d+) drawn=(\d+) observer=(\d+) history=\d+ runs=(\d+)',
        'gap_status_and_drawn_owner_snapshot', r'main_restored offset=(\d+) and_fresh_fixture_ack',
        r'fixture_tick_active offset=(\d+)', 'routed_ctrl_c stopped_active_fixture and_fresh_shell_output',
        'session_cleanup',
    ]
    values = []
    for pattern, line in zip(patterns, log[5:], strict=True):
        match = re.fullmatch('PASS ' + pattern, line)
        require(match, 'window record')
        values.extend(map(int, match.groups()))
    x, y, a, b, paused, end, start, drawn, observer, runs, main, tick = values
    require(min(x, y, a, b, runs) > 0 and x != a and y != b and start <= paused and
            end - paused > 65536 and end == drawn == observer < main < tick, 'window recovery')
    print('PASS routed input, resize, gap, drawn state and Ctrl+C on instrumented Desktop')
