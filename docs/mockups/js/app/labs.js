// Runs work that PULSE offers. PULSE owns experiments and findings, AL owns the processes (START.MD §10.2).
window.AL = window.AL || {};

AL.labOps = function ({ store, host, state, core, note, refuse, as }) {
  const DOMAIN = 'research';
  const all = () => state().labs.flatMap(lab => lab.experiments.map(e => ({ lab, experiment: e })));
  const find = id => all().find(x => x.experiment.id === id) || refuse('not_found', `Experiment “${id}” is not known here.`);
  const needPulse = () => { if (state().pulse !== 'connected') refuse('timeout', 'PULSE is not answering. Nothing was sent and nothing was lost.'); };

  function begin({ lab, experiment }) {
    const session = core.createSession({ id: 'cmd', name: `Experiment ${experiment.id}`, kind: 'shell', process: 'cmd' }, {
      alias: 'sim', domain: DOMAIN, cwd: AL.fixtures.projects[lab.project].path, writer: null, stream: 'sim', policy: 'Checkpointed', checkpoint: 'step 0',
      experiment: experiment.id, processes: ['cmd', 'python'], lines: [`${experiment.id}  ${experiment.title}`], demand: 9,
      cpu: { limit: experiment.cpu, demand: 9 }, mem: { limit: experiment.memory, used: 1.2 }, procs: { limit: 32, used: 4 },
    });
    store.change(() => Object.assign(experiment, { state: 'Running', session: session.id }));
    return `${experiment.id} runs as ${session.id} inside ${DOMAIN}.`;
  }

  // Admission checks slots and limits. If only a slot is missing the work waits for it.
  function runExperiment(id) {
    const found = find(id), { experiment } = found;
    if (experiment.state === 'Running' || experiment.state === 'Queued') return `${id} is already ${experiment.state.toLowerCase()}.`;
    needPulse();
    const verdict = AL.governor.admit(state(), DOMAIN);
    if (verdict.ok) return note(begin(found));
    if (!verdict.full) refuse(verdict.code, `${id} was not admitted. ${verdict.reason}`);
    store.change(() => { experiment.state = 'Queued'; });
    return note(`${id} waits for a free slot. ${verdict.reason}`);
  }
  function cancelExperiment(id) {
    const { experiment } = find(id), { session } = experiment;
    store.change(() => Object.assign(experiment, { state: 'Cancelled', session: null }));
    if (session && host.find(session)) core.end(session);
    return note(`${id} was cancelled at ${Math.round(experiment.progress)}%.`);
  }

  function finish(experiment, session) {
    store.change(() => {
      Object.assign(experiment, { state: 'Completed', progress: 100, session: null, results: ['metrics.csv', 'run.log'].map(f => `artifacts/${experiment.id}/${f}`) });
      Object.assign(session, { state: 'exited', writer: null });
    });
    as('System', () => note(`${experiment.id} finished. Its results are ready to send. A result is not yet a finding.`));
  }
  function advance() {
    for (const { lab, experiment } of all()) {
      if (experiment.state === 'Queued' && AL.governor.admit(state(), DOMAIN).ok) as('System', () => note(begin({ lab, experiment })));
      if (experiment.state !== 'Running') continue;
      const session = host.find(experiment.session);
      if (!session || session.state === 'exited') store.change(() => Object.assign(experiment, { state: 'Stopped', session: null }));
      else if (session.state === 'running') {
        experiment.progress = Math.min(100, experiment.progress + 6000 / experiment.steps);
        session.checkpoint = `step ${Math.floor(experiment.progress / 100 * experiment.steps / 1000) * 1000}`;
        if (experiment.progress >= 100) finish(experiment, session);
      }
    }
  }

  function syncResults() {
    needPulse();
    const ready = all().map(x => x.experiment).filter(e => e.state === 'Completed' && !e.sent);
    if (!ready.length) return 'There is nothing new to send.';
    store.change(() => ready.forEach(e => { e.sent = true; }));
    return note(`Sent result references for ${ready.map(e => e.id).join(', ')}. PULSE decides whether they become findings.`);
  }
  function setPulse(pulse) {
    store.change(s => { s.pulse = pulse; });
    as('System', () => note(pulse === 'connected' ? 'PULSE answers again.' : 'PULSE stopped answering. Work already running here continues.', pulse === 'connected' ? 'info' : 'bad'));
  }

  return { experiments: all, runExperiment, cancelExperiment, advance, syncResults, setPulse };
};
