// CG04. Read the packaged extractor. A separate, in-memory consumer handles snapshots.
const assert = require('node:assert/strict');
const path = require('node:path');
const crypto = require('node:crypto');
const root = path.resolve(process.argv[2]);
const manifest = require(path.join(root, 'package.json'));
assert.equal(manifest.name, '@colbymchenry/codegraph-win32-x64');
assert.equal(manifest.version, '1.6.7');
const entry = path.join(root, 'lib/dist/extraction');
const { extractFromSource } = require(entry);
const grammars = require(path.join(entry, 'grammars'));
const hash = text => crypto.createHash('sha256').update(text).digest('hex');

function extract(file, source) {
  const { nodes, unresolvedReferences, errors } = extractFromSource(file, source);
  assert.deepEqual(errors, []);
  return {
    sha256: hash(source),
    ids: nodes.map(n => n.id).sort(),
    calls: unresolvedReferences.filter(r => r.referenceKind === 'calls')
      .map(r => [r.fromNodeId, r.referenceName]).sort()
  };
}

function snapshot(sources, previous = {}, interruptAfter = Infinity) {
  const staged = {};
  let reads = 0;
  for (const file of Object.keys(sources).sort()) {
    if (previous[file]?.sha256 === hash(sources[file])) {
      staged[file] = previous[file];
      continue;
    }
    staged[file] = extract(file, sources[file]);
    if (++reads === interruptAfter) throw new Error('injected interrupt');
  }
  return { files: staged, reads };
}

function measure(run) {
  const start = process.hrtime.bigint();
  const cpu = process.cpuUsage();
  const result = run();
  const elapsed = process.hrtime.bigint() - start;
  const { user, system } = process.cpuUsage(cpu);
  return { ...result, wallUs: Number(elapsed / 1000n), cpuUs: user + system };
}

async function main() {
  await grammars.initGrammars();
  await grammars.loadGrammarsForLanguages(['csharp']);
  const initial = Object.fromEntries(Array.from({ length: 64 }, (_, n) =>
    ['Class' + n + '.cs', 'class C' + n + ' { int Value() => 7; int Run() => Value(); }']));
  const next = { ...initial };
  delete next['Class4.cs'];
  next['Class1.cs'] = '\n' + next['Class1.cs'];
  next['moved/Class3.cs'] = next['Class3.cs'];
  delete next['Class3.cs'];
  next['New.cs'] = 'class New { int NewValue() => 8; }';
  let active = snapshot(initial).files;
  const original = hash(JSON.stringify(active));
  assert.throws(() => { active = snapshot(next, active, 2).files; }, /injected interrupt/);
  assert.equal(hash(JSON.stringify(active)), original);
  const rows = [];
  for (let i = 0; i < 10; i++) {
    const run = partial => measure(() => snapshot(next, partial ? active : {}));
    const a = run(i % 2 === 0);
    const b = run(i % 2 !== 0);
    const [full, delta] = i % 2 ? [a, b] : [b, a];
    assert.deepEqual(delta.files, full.files);
    assert.equal(delta.reads, 3);
    assert.equal(full.reads, 64);
    for (const stale of ['Class3.cs', 'Class4.cs']) assert.ok(!(stale in delta.files));
    assert.notDeepEqual(delta.files['Class1.cs'].ids, active['Class1.cs'].ids);
    const costs = x => ({ reads: x.reads, wallUs: x.wallUs, cpuUs: x.cpuUs });
    rows.push({ full: costs(full), delta: costs(delta) });
  }
  active = snapshot(next, active).files;
  const current = hash(JSON.stringify(active));
  assert.notEqual(current, original);
  console.log(JSON.stringify({ node: process.version, extractor: manifest.version, original,
    current, preservedAfterInterrupt: true, snapshotBytes: Buffer.byteLength(JSON.stringify(active)),
    rssAtEndBytes: process.memoryUsage().rss, rows }, null, 2));
}
main().catch(e => { console.error(e); process.exitCode = 1; });
