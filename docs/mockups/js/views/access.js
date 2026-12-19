// What agents and other devices may ask for, and what is waiting for an answer.
window.AL = window.AL || {};

AL.accessView = function (store, ops, host) {
  const { h, button, parts } = AL;

  function request(r) {
    const session = host.find(r.session), budget = r.type === 'budget';
    return [r.from, budget ? `${r.cpu}% CPU for ${r.session}, now ${session?.cpu.limit}%` : `Control of ${r.session}`, r.reason || 'No reason given', parts.clock(r.at),
      h('div', { class: 'row' }, button(budget ? 'Allow' : 'Hand over', () => ops.decide(r.id, true), { kind: 'primary' }), button('Refuse', () => ops.decide(r.id, false)))];
  }

  return { render() {
    const { tools, devices, requests } = store.state;
    return { el: parts.surface({ title: requests.length ? `${parts.count(requests.length, 'request')} ${requests.length === 1 ? 'waits' : 'wait'} for you` : 'Agent access', stage: parts.stage('proposed', 'IT-0018'),
      text: 'Agents reach AL through MCP and are tied to their own session. They can ask for more. Only you can grant it.' },
    h('h2', {}, 'Waiting for you'), parts.table(['From', 'Wants', 'Reason', 'Asked', ''], requests.map(request), 'Nobody is waiting'),
    h('h2', {}, 'Tools agents may use'),
    parts.table(['Tool', 'What it does', 'Calls today', 'Access'], tools.map(t => [h('code', {}, t.name), t.about, String(t.calls), parts.select(`Access to ${t.name}`, ['Allow', 'Ask', 'Block'], t.access, v => ops.setTool(t.name, v), t.name)])),
    h('p', { class: 'hint' }, 'There is no tool for ending sessions, reading other terminals, starting programs or changing limits directly.'),
    h('h2', {}, 'Other devices'),
    parts.table(['Device', 'Last seen', 'Access'], devices.map(d => [d.name, d.last, parts.select(`Access for ${d.name}`, [{ value: 'Watch', label: 'Watch, ask to control' }, { value: 'Block', label: 'Block' }], d.access, v => ops.setDevice(d.name, v), 'device-' + d.name)]), 'No other device may connect'),
    h('p', { class: 'hint' }, 'The processes and their limits stay on this computer. A device that loses its connection loses control, not the work.')) };
  } };
};
