// Diagnostic fixture for the bundled CodeGraph 1.6.7 extractor, without an index.
const path = require('node:path');
const assert = require('node:assert/strict');

const bundle = path.resolve(process.argv[2]);
const manifest = require(path.join(bundle, 'package.json'));
assert.equal(manifest.name, '@colbymchenry/codegraph-win32-x64');
assert.equal(manifest.version, '1.6.7');
const extraction = path.join(bundle, 'lib/dist/extraction');
const grammars = require(path.join(extraction, 'grammars'));
const { extractFromSource } = require(extraction);

const cases = [
  {
    file: 'Sample.cs', language: 'csharp', callee: 'Double', caller: 'Run',
    source: `class Sample {
  int Double(int value) => value * 2;
  string Double(string value) => value + value;
  public int Run() => Double(7);
}`
  },
  {
    file: 'sample.rs', language: 'rust', callee: 'double', caller: 'run',
    source: `fn double(value: i32) -> i32 { value * 2 }
pub fn run() -> i32 { double(7) }`
  },
  {
    file: 'sample.py', language: 'python', callee: 'double', caller: 'run',
    source: `from math import floor as rounded
def double(value):
    return value * 2
def run():
    return rounded(double(7))`
  },
  {
    file: 'sample.ts', language: 'typescript', callee: 'double', caller: 'run',
    source: `import { floor as rounded } from './round';
function double(value: number) { return value * 2; }
export function run() { return rounded(double(7)); }`
  }
];

function inspect(test, file, source, caller) {
  const result = extractFromSource(file, source);
  assert.deepEqual(result.errors, []);
  const symbol = result.nodes.find(node => node.name === caller);
  assert.ok(symbol, file);
  assert.equal(symbol.language, test.language);
  const calls = result.unresolvedReferences
    .filter(ref => ref.fromNodeId === symbol.id && ref.referenceKind === 'calls')
    .map(ref => ref.referenceName);
  return {
    id: symbol.id,
    calls,
    targets: result.nodes.filter(node => node.name === test.callee).map(node => node.id),
    callEdges: result.edges.filter(edge => edge.kind === 'calls').length
  };
}

async function main() {
  await grammars.initGrammars();
  await grammars.loadGrammarsForLanguages(cases.map(test => test.language));
  for (const test of cases) {
    const { file, source, caller } = test;
    const baseline = inspect(test, file, source, caller);
    assert.ok(baseline.targets.length > 0);
    const variants = {
      repeat: inspect(test, file, source, caller),
      blankLine: inspect(test, file, '\n' + source, caller),
      edit: inspect(test, file, source.replace('(7)', '(8)'), caller),
      rename: inspect(test, file, source.replace(caller + '(', 'execute('), 'execute'),
      move: inspect(test, 'moved/' + file, source, caller)
    };
    assert.deepEqual(variants.repeat, baseline);
    const sameId = {};
    for (const [variant, value] of Object.entries(variants)) {
      sameId[variant] = value.id === baseline.id;
    }
    console.log(JSON.stringify({ file, baseline, sameId }));
  }
}

main().catch(error => {
  console.error(error);
  process.exitCode = 1;
});
