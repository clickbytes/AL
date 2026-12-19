// Synthetic things outside the local shell: extensions, connections, labs, agent tools and devices.
window.AL = window.AL || {};

AL.outside = (function () {
  const extension = (id, name, o) => ({ id, name, version: '0.1.0', state: 'Dormant', placement: 'Shared worker', permissions: [], granted: [], limits: '2% CPU, 128 MiB, 2 processes', restarts: 0, pid: null, ...o });
  const extensions = () => [
    extension('al.ssh', 'SSH', { permissions: ['network.connect', 'credentials.reference'], about: 'Remote shells with host key checks. Limits apply to the local client only.' }),
    extension('al.sftp', 'SFTP', { permissions: ['network.connect', 'files.write'], limits: '3% CPU, 128 MiB, 2 processes', about: 'File transfer over SSH with progress and cancel.' }),
    extension('al.ftps', 'FTPS', { permissions: ['network.connect', 'files.write'], about: 'File transfer over TLS. Certificates are always checked.' }),
    extension('al.rdp', 'RDP', { version: '0.0.1', state: 'Failed', placement: 'Dedicated worker', permissions: ['network.connect'], about: 'Remote desktop. The backend is not chosen yet.', fault: 'Protocol 2.0 offered, this host accepts 1.x. Nothing was started.' }),
    extension('al.lab', 'LAB for PULSE', { version: '0.0.3', state: 'Ready', pid: 23108, granted: ['sessions.start', 'resources.read'], placement: 'Dedicated worker', permissions: ['sessions.start', 'resources.read'], limits: '2% CPU, 192 MiB, 2 processes', about: 'Runs approved experiment work from PULSE. Findings stay in PULSE.' }),
    extension('fixture.session-provider', 'External Terminal Provider Fixture', {
      worker: false, state: 'Registered', placement: 'New terminal tab', permissions: ['fixture.session'],
      limits: '1.75% CPU, 96 MiB, 1 process', about: 'Opens an independent terminal session in the selected admission domain.',
      provider: { id: 'fixture.terminal', cpu: 1.75, memory: 96 / 1024, processes: 1 },
    }),
    extension('al.fixture', 'Counter fixture', { version: '1.0.0', state: 'Ready', placement: 'External process', limits: '1% CPU, 64 MiB, 1 process', about: 'Synthetic worker used by the lifecycle tests.', pid: 22816 }),
  ];

  const connections = () => [
    { id: 'lab01', scheme: 'SSH', address: 'lab01.home:22', user: 'dev', trust: 'New', key: 'SHA256:q3vN…7dKw', credential: 'al/lab01, key', domain: 'development', reconnect: 'Ask', timeout: '15 s' },
    { id: 'build-02', scheme: 'SSH', address: 'build-02.home:22', user: 'dev', trust: 'Changed', key: 'SHA256:Zp1x…e90A', was: 'SHA256:hT84…1mQc', credential: 'al/build-02, key', domain: 'development', reconnect: 'Ask', timeout: '15 s' },
    { id: 'storage', scheme: 'SFTP', address: 'storage.home:22', user: 'backup', trust: 'Trusted', key: 'SHA256:b7Ru…Vx2s', credential: 'al/storage, key', domain: 'background', reconnect: 'Up to 3 times', timeout: '30 s' },
    { id: 'archive', scheme: 'FTPS', address: 'archive.home:990', user: 'backup', trust: 'Trusted', key: 'Certificate valid until 2027-08-01', credential: 'al/archive, password', domain: 'background', reconnect: 'Never', timeout: '30 s' },
    { id: 'old-nas', scheme: 'FTP', address: 'old-nas.home:21', user: 'guest', trust: 'Not encrypted', key: 'None', credential: 'None', domain: 'background', reconnect: 'Never', timeout: '30 s' },
    { id: 'workstation', scheme: 'RDP', address: 'workstation.home:3389', user: 'dev', trust: 'New', key: 'None yet', credential: 'al/workstation, password', domain: 'background', reconnect: 'Never', timeout: '30 s' },
  ];
  const remoteFiles = [
    { name: 'r07-step-06000.ckpt', size: 1840 }, { name: 'r07-metrics.csv', size: 12 }, { name: 'r08-step-04000.ckpt', size: 1790 }, { name: 'notes.md', size: 1 },
  ];

  const labs = () => [
    { id: 'SYNAPSE', project: 'SYNAPSE', experiments: [
      { id: 'R07', title: 'Coupling sweep, seed 1184', state: 'Running', session: 'sim-07', progress: 31, steps: 20000, cpu: 25, memory: 32, timeout: '6 h', results: [] },
      { id: 'R08', title: 'Coupling sweep, seed 2291', state: 'Offered', session: null, progress: 0, steps: 8000, cpu: 15, memory: 8, timeout: '2 h', results: [] },
      { id: 'R05', title: 'Baseline without coupling', state: 'Completed', session: null, progress: 100, steps: 20000, cpu: 25, memory: 32, timeout: '6 h', results: ['artifacts/R05/metrics.csv', 'artifacts/R05/run.log'] },
    ] },
    { id: 'NERVE', project: 'NERVE', experiments: [
      { id: 'N12', title: 'Activation schedule, holdout', state: 'Offered', session: null, progress: 0, steps: 4000, cpu: 10, memory: 8, timeout: '1 h', results: [] },
    ] },
  ];

  const tools = () => [
    { name: 'al_resources_get_available', about: 'See free budget and limits in force', access: 'Allow', calls: 14 },
    { name: 'al_session_get_budget', about: 'See its own limits', access: 'Allow', calls: 9 },
    { name: 'al_session_request_budget', about: 'Ask for different limits', access: 'Ask', calls: 1 },
    { name: 'al_tasks_enqueue', about: 'Queue work in its own domain', access: 'Ask', calls: 0 },
    { name: 'al_agents_list', about: 'See agent names, without keys or settings', access: 'Block', calls: 0 },
    { name: 'al_workspace_get_context', about: 'See project name and branch, not files', access: 'Allow', calls: 3 },
  ];
  const devices = () => [{ name: 'Laptop', last: 'Today, 08:55', access: 'Watch' }, { name: 'Tablet', last: 'Never connected', access: 'Block' }];

  return { extensions, connections, remoteFiles, labs, tools, devices };
})();
