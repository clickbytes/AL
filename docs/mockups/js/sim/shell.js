// A pretend shell: text in, lines out. It never evaluates anything.
window.AL = window.AL || {};

AL.shell = (function () {
  const folders = {
    'E:\\Git\\AL': ['docs', 'spikes', 'src', 'tests', 'tools', 'AGENTS.md', 'README.md', 'START.MD'],
    'E:\\Git\\AL\\src': ['AL.Commands', 'AL.Desktop', 'AL.Discovery', 'AL.Extensions', 'AL.Resources', 'AL.SessionHost', 'AL.Terminal', 'AL.Workspaces'],
    'E:\\Git\\AL\\docs': ['adr', 'evidence', 'mockups', 'plans', 'ROADMAP.md', 'SOFTWAREGRAPH.md', 'VALIDATION.md'],
    'E:\\Git\\ModuleApps': ['platform', 'samples', 'tests', 'ModuleApps.slnx'],
    'E:\\Git\\NERVE': ['notebooks', 'notes', 'reports', 'runs', 'eval.py', 'sweep.py'],
    'C:\\work\\synapse': ['experiments', 'simulate.py'],
  };
  const parent = path => path.replace(/\\[^\\]+$/, '');

  const prompt = s => s.profile === 'fixture.terminal' ? 'provider>' : s.profile === 'ssh' ? `dev@${s.project}:~$` : s.profile === 'cmd' ? `${s.cwd}>` : `PS ${s.cwd}>`;
  const plain = text => [{ text }];
  const failed = text => [[{ text, tone: 'r' }]];
  const missing = (session, name) => session.profile === 'ssh' ? `${name}: command not found` : `${name}: The term '${name}' is not recognized as a name of a cmdlet, function or program.`;

  function changeFolder(session, argument) {
    const path = argument.replace(/\//g, '\\').replace(/\\$/, '');
    const target = path === '..' ? parent(session.cwd) : path.includes(':') ? path : `${session.cwd}\\${path}`;
    const known = Object.keys(folders).find(f => f.toLowerCase() === target.toLowerCase());
    return known ? { lines: [], cwd: known } : { lines: failed(`cd: Cannot find path '${target}' because it does not exist.`) };
  }
  function listFolder(session) {
    const entries = folders[session.cwd] || (session.profile === 'ssh' ? ['checkpoints', 'logs', 'run.sh'] : []);
    return { lines: entries.length ? entries.map(e => e.includes('.') && !e.startsWith('AL.') ? `-a---  ${e}` : `d----  {b:${e}}`) : ['Directory is empty.'] };
  }

  const build = ['  AL.Session.Contracts -> bin\\Release\\net10.0', '  AL.Terminal -> bin\\Release\\net10.0', '  AL.Desktop -> bin\\Release\\net10.0\\win-x64', '{g:Build succeeded.}  0 Warning(s), 0 Error(s)'];
  const tests = ['  Building tests', '{g:Passed}  Splitting stops at four panes {d:[2 ms]}', '{g:Passed}  Detach keeps the session running {d:[9 ms]}', '{g:Passed}  A stale epoch cannot write {d:[3 ms]}', '{g:Test Run Successful.}  Total 61, Passed 61, 3.4 s'];
  const sweep = ['schedule cosine   loss 0.4121', 'schedule linear   loss 0.4098', 'schedule warmup   loss 0.4036', 'schedule step     loss 0.4187', 'schedule plateau  loss 0.4110', 'schedule cyclic   loss 0.4092', 'schedule onecycle loss 0.4051', '{g:Done.}  Best: warmup'];

  // Returns lines, and optionally clear, exit, cwd, leak, or delayed lines with their CPU demand and process name.
  function run(session, text) {
    const [name = '', ...rest] = text.trim().split(/\s+/);
    const argument = rest.join(' ');
    if (session.profile === 'fixture.terminal') {
      if (name === 'ping') return { lines: ['PROVIDER PONG'] };
      if (name === 'unicode') return { lines: ['PROVIDER ZAŻÓŁĆ'] };
      if (name === 'exit') return { exit: true, lines: [] };
      return { lines: name ? ['Try: ping, unicode, exit'] : [] };
    }
    switch (name.toLowerCase()) {
      case '': return { lines: [] };
      case 'help': return { lines: ['Try: dir, cd docs, git status, dotnet build, dotnet test, python sweep.py, stress, leak, cls, exit'] };
      case 'cls': case 'clear': return { clear: true, lines: [] };
      case 'exit': return { exit: true, lines: [] };
      case 'pwd': return { lines: [plain(session.cwd)] };
      case 'echo': return { lines: [plain(argument)] };
      case 'date': return { lines: [plain(new Date().toLocaleString('en-GB'))] };
      case 'hostname': return { lines: [plain(session.profile === 'ssh' ? session.project : AL.fixtures.host.name)] };
      case 'dir': case 'ls': return listFolder(session);
      case 'cd': return changeFolder(session, argument);
      case 'git': return { lines: argument.startsWith('status')
        ? ['On branch {g:main}', ' {r:M} src/AL.Desktop/SessionController.cs', ' {r:M} src/AL.Desktop/WorkspaceLayoutView.cs', '{r:??} src/AL.Extensions/ExtensionPackage.cs']
        : ['{y:b89d678} Write the AL README in English', '{y:845d01b} Publish AL terminal through R02'] };
      case 'dotnet': return { lines: ['  Determining projects to restore...'], process: 'dotnet', demand: 28, later: argument.startsWith('test') ? tests : build };
      case 'python': case 'py': return { lines: [`Running ${argument || 'sweep.py'}`], process: 'python', demand: 45, later: sweep };
      case 'stress': return { lines: ['Starting 16 busy workers. The session limit stays in force.'], demand: 90, later: [...Array(4).fill('{d:workers running}'), 'Workers stopped.'] };
      case 'leak': return { lines: ['Allocating memory until Windows refuses.'], leak: true };
      default: return { lines: failed(missing(session, name)) };
    }
  }

  // Agents answer with a short acknowledgement. A real adapter would stream its own output here.
  const agentReply = text => [plain(''), [{ text: '> ', tone: 'd' }, { text }], '', '{a:•} Noted. I will take that into account after the current step.'];

  return { prompt, run, agentReply };
})();
