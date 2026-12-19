const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const start = performance.now();
const [bundle, ...files] = process.argv.slice(2);
const manifest = require(path.resolve(bundle, 'package.json'));
assert.equal(manifest.name, '@colbymchenry/codegraph-win32-x64');
assert.equal(manifest.version, '1.6.7');
const extraction = path.resolve(bundle, 'lib/dist/extraction');
const grammars = require(path.join(extraction, 'grammars'));
const { extractFromSource } = require(extraction);

async function extract() {
    await grammars.initGrammars();
    await grammars.loadGrammarsForLanguages(['csharp']);
    const nodes = [], calls = [], edges = [];
    for (const file of files) {
        const result = extractFromSource(file, fs.readFileSync(file, 'utf8'));
        assert.deepEqual(result.errors, []);
        for (const node of result.nodes.filter(n => n.kind === 'method')) {
            nodes.push({ id: node.id, name: node.name, qualified: node.qualifiedName,
                key: path.basename(node.filePath) + ':' + node.startLine });
        }
        calls.push(...result.unresolvedReferences.filter(r => r.referenceKind === 'calls'));
        edges.push(...result.edges.filter(e => e.kind === 'calls'));
    }
    const keys = new Map(nodes.map(node => [node.id, node.key]));
    assert.equal(keys.size, nodes.length);
    assert.equal(new Set(keys.values()).size, nodes.length);
    const pairs = edges.filter(e => keys.has(e.source) && keys.has(e.target))
        .map(e => [keys.get(e.source), keys.get(e.target)]);
    console.log(JSON.stringify({version: manifest.version, runtime: process.version, nodes, calls, edges, pairs}));
    const usage = process.resourceUsage();
    console.error(JSON.stringify({workMs: performance.now() - start,
        cpuMs: (usage.userCPUTime + usage.systemCPUTime) / 1000, peakBytes: usage.maxRSS * 1024}));
}
extract().catch(error => { console.error(error); process.exitCode = 1; });
