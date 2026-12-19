const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');
const vm = require('node:vm');

const root = path.join(__dirname, '..');
const page = fs.readFileSync(path.join(root, 'index.html'), 'utf8');
const scripts = [...page.matchAll(/<script src="([^"]+)"><\/script>/g)]
  .map(match => match[1]).filter(file => !file.startsWith('js/views/') && file !== 'js/app/main.js');
const context = vm.createContext({ structuredClone, setTimeout, clearTimeout, queueMicrotask });
vm.runInContext('window = globalThis', context);
for (const script of scripts) vm.runInContext(fs.readFileSync(path.join(root, script), 'utf8'), context, { filename: script });

function mockup() {
  const { AL } = context;
  const store = AL.createStore(AL.scenarios.starts.working());
  const host = AL.createHost(store);
  return { store, host, ops: AL.createOperations(store, host) };
}

test('device block clears pending requests and rejects stale approval', () => {
  const { store, host, ops } = mockup();
  ops.ask({ type: 'control', from: 'Laptop', session: 'claude-01' });
  const request = store.state.requests[0];
  const session = host.find('claude-01');
  ops.setDevice('Laptop', 'Block');
  assert.equal(store.state.requests.length, 0);
  store.state.requests.push(request);
  ops.decide(request.id, true);
  assert.equal(session.writer, 'me');
  assert.equal(store.state.requests.length, 0);
  assert.equal(store.state.log[0].result, 'permission_denied');
  ops.ask({ type: 'control', from: 'Laptop', session: session.id });
  assert.equal(store.state.requests.length, 0);
});

test('control approval expires after takeover and block revokes a granted lease', () => {
  const { store, host, ops } = mockup();
  const session = host.find('claude-01');
  ops.ask({ type: 'control', from: 'Laptop', session: session.id });
  ops.takeControl(session.id);
  ops.decide(store.state.requests[0].id, true);
  assert.equal(store.state.log[0].result, 'stale_epoch');
  assert.equal(session.writer, 'me');
  ops.ask({ type: 'control', from: 'Laptop', session: session.id });
  ops.decide(store.state.requests[0].id, true);
  assert.equal(session.writer, 'Laptop');
  const epoch = session.epoch;
  ops.setDevice('Laptop', 'Block');
  assert.equal(session.writer, null);
  assert.equal(session.epoch, epoch + 1);
  assert.equal(session.devices.includes('Laptop'), false);
});

test('budget approval rechecks the tool policy and writer', () => {
  const { store, host, ops } = mockup();
  const session = host.find('codex-01');
  const request = { type: 'budget', from: session.id, session: session.id, cpu: 35 };
  ops.ask(request);
  ops.decide(store.state.requests[0].id, true);
  assert.equal(session.cpu.limit, 20);
  assert.equal(store.state.log[0].result, 'observer');
  ops.takeControl(session.id);
  ops.ask(request);
  const old = store.state.requests[0];
  ops.setTool('al_session_request_budget', 'Block');
  assert.equal(store.state.requests.length, 0);
  store.state.requests.push(old);
  ops.decide(old.id, true);
  assert.equal(session.cpu.limit, 20);
  assert.equal(store.state.log[0].result, 'permission_denied');
  ops.setTool('al_session_request_budget', 'Ask');
  ops.ask(request);
  ops.decide(store.state.requests[0].id, true);
  assert.equal(session.cpu.limit, 35);
});

test('CPU changes check the live writer through both Commands and a captured slider lease', () => {
  const { store, host, ops } = mockup();
  const session = host.find('codex-01');
  const plan = ops.registry.plan('sessions("codex-01").cpu.limit = 12%');
  assert.equal(ops.run(plan)[0].code, 'observer');
  assert.equal(session.cpu.limit, 20);
  ops.takeControl(session.id);
  const lease = { generation: session.generation, epoch: session.epoch };
  ops.takeControl(session.id);
  ops.setSessionLimit(session.id, 'cpu', 16, lease);
  assert.equal(store.state.log[0].result, 'stale_epoch');
  assert.equal(ops.run(plan)[0].ok, true);
  assert.equal(session.cpu.limit, 12);
  ops.setLink('lost');
  ops.setSessionLimit(session.id, 'cpu', 17);
  assert.equal(session.cpu.limit, 12);
});

test('provider checks permission, reserves a session and leaves the worker dormant', () => {
  const { store, ops } = mockup();
  const ext = ops.findExtension('fixture.session-provider'), before = store.state.sessions.length;
  ops.openProviderSession(ext.id, ext.provider.id, 'development');
  assert.equal(store.state.sessions.length, before);
  ops.grant(ext.id, 'fixture.session', true);
  ops.openProviderSession(ext.id, 'wrong-id', 'development');
  assert.equal(store.state.sessions.length, before);
  ops.openProviderSession(ext.id, ext.provider.id, 'development');
  const session = ops.activeSession();
  assert.equal(store.state.sessions.length, before + 1);
  assert.equal(session.profile, 'fixture.terminal');
  assert.equal(session.domain, 'development');
  assert.equal(session.cpu.limit, 1.75);
  assert.equal(ext.pid, null);
  assert.equal(ext.granted.length, 0);
  ops.setSessionLimit(session.id, 'cpu', 2);
  assert.equal(session.cpu.limit, 1.75);
});

test('a provider cannot start while admission is paused', () => {
  const { store, ops } = mockup();
  const ext = ops.findExtension('fixture.session-provider'), before = store.state.sessions.length;
  ops.grant(ext.id, 'fixture.session', true);
  ops.pause('development', true);
  ops.openProviderSession(ext.id, ext.provider.id, 'development');
  assert.equal(store.state.sessions.length, before);
  assert.equal(ext.pid, null);
  assert.equal(ext.granted.includes('fixture.session'), true);
});
