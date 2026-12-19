// What a pane shows when its process is gone, and the one safe way forward.
window.AL = window.AL || {};

AL.gonePane = function (pane, session, ops) {
  const { h, button } = AL;
  const name = session ? session.name : pane.saved.profile;

  function explain() {
    if (!session) return [`${name} is not running`, `${pane.saved.session || 'This session'} has ended. The layout kept its place.`, `Start ${name}`];
    if (session.experiment) return [`${name} ${session.state === 'exited' ? 'ended' : 'was interrupted'}`, 'Labs shows the results and the last complete checkpoint.', null];
    if (session.stopped) return [`${name} was stopped`, 'You stopped it together with its child processes.', `Start ${name} again`];
    if (session.state === 'exited') return [`${name} exited`, 'The process finished normally.', `Start ${name} again`];
    if (session.kind === 'agent' && session.conversation) return [`${name} was interrupted`, 'The process ended with Windows. The conversation can continue, and the last command will not run again.', 'Resume conversation'];
    if (session.policy === 'Checkpointed') return [`${name} was interrupted`, `The process ended with Windows. The last complete checkpoint is ${session.checkpoint}.`, `Continue from ${session.checkpoint}`];
    return [`${name} was interrupted`, 'The process ended with Windows. A new one opens in the same folder, without the old output.', `Start ${name}`];
  }

  const [title, text, action] = explain();
  return h('div', { class: 'gone-pane' }, h('h3', {}, title), h('p', {}, text), h('div', { class: 'row' },
    action ? button(action, () => session ? ops.resume(session.id) : ops.startSaved(pane.id), { kind: 'primary' }) : button('Open Labs', () => ops.openSurface('labs', session.experiment), { kind: 'primary' }),
    button('Close pane', () => session ? ops.end(session.id) : ops.closePane(pane.id))));
};
