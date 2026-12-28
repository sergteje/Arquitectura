import { readFileSync, readdirSync, statSync, writeFileSync } from 'node:fs'
import { basename, isAbsolute, join, relative, resolve } from 'node:path'
import assert from 'node:assert/strict'

const root = resolve('demo-results')
const manifest = JSON.parse(readFileSync(resolve('e2e-demo/demo-chapters.json'), 'utf8'))
const expected = new Map(manifest.chapters.flatMap(chapter => chapter.cases.map(item => [
  item.title, { ...item, chapterId: chapter.id, expectedScenes: chapter.expectedScenes },
])))
assert.equal(expected.size, manifest.expectedScenarioCount, 'Manifest has duplicate scenarios')

const report = JSON.parse(readFileSync(join(root, 'results.json'), 'utf8'))
assert.equal(report.stats.expected, expected.size, 'Missing real demo scenarios')
for (const key of ['unexpected', 'flaky', 'skipped']) assert.equal(report.stats[key], 0, 'Nonpassing demo: ' + key)
const actual = new Set()
function visit(suite) {
  for (const spec of suite.specs ?? []) {
    const item = expected.get(spec.title)
    assert.ok(item, 'Unknown demo scenario: ' + spec.title)
    assert.equal(basename(spec.file ?? suite.file ?? ''), item.file, 'Scenario in wrong recording file')
    assert.ok(!actual.has(spec.title), 'Duplicate demo scenario: ' + spec.title)
    actual.add(spec.title)
    assert.equal(spec.ok, true)
    assert.equal(spec.tests.length, 1)
    assert.equal(spec.tests[0].results.length, 1)
    assert.equal(spec.tests[0].results[0].status, 'passed')
  }
  for (const child of suite.suites ?? []) visit(child)
}
for (const suite of report.suites) visit(suite)
assert.deepEqual([...actual].sort(), [...expected.keys()].sort())

function walk(dir) {
  return readdirSync(dir, { withFileTypes: true }).flatMap(entry => {
    const path = join(dir, entry.name)
    return entry.isDirectory() ? walk(path) : [path]
  })
}
const files = walk(root)
const manifests = files.filter(path => basename(path) === 'scenes.jsonl')
assert.equal(manifests.length, expected.size, 'Each real demo needs a scene manifest')
const byTest = new Map()
const referencedVideos = new Set()
for (const path of manifests) {
  const events = readFileSync(path, 'utf8').trim().split('\n').map(line => JSON.parse(line))
  const end = events.pop()
  assert.ok(end?.end && end.status === 'passed', 'Scenario did not finish successfully')
  const item = expected.get(end.test)
  assert.ok(item && !byTest.has(end.test), 'Unknown or duplicate manifest')
  assert.equal(events.length, item.expectedScenes, 'Unexpected scene count: ' + end.test)
  let previousSeq = 0
  let previousAt = 0
  const offsets = new Map()
  for (const event of events) {
    assert.equal(event.test, end.test)
    assert.equal(event.chapterId, item.chapterId)
    assert.ok(event.seq > previousSeq && Number.isFinite(event.at) && event.at >= previousAt)
    previousSeq = event.seq; previousAt = event.at
    assert.ok(typeof event.title === 'string' && event.title.trim() && event.title.length < 180)
    assert.ok(typeof event.file === 'string' && !isAbsolute(event.file) && !event.file.split('/').includes('..'))
    assert.ok(event.file.endsWith('.webm'))
    const video = resolve(root, event.file)
    assert.ok(video.startsWith(root + '/'), 'Recording path escapes demo-results')
    assert.ok(statSync(video).isFile() && statSync(video).size > 0, 'Missing recorded video')
    assert.ok(Number.isFinite(event.offset) && event.offset >= 0)
    assert.ok(event.offset >= (offsets.get(video) ?? 0), 'Scene offset moved backwards for one video')
    offsets.set(video, event.offset)
    assert.ok(Number.isInteger(event.viewport?.width) && event.viewport.width > 0)
    assert.ok(Number.isInteger(event.viewport?.height) && event.viewport.height > 0)
    referencedVideos.add(video)
  }
  assert.ok(end.seq > previousSeq && Number.isFinite(end.at) && end.at >= previousAt)
  byTest.set(end.test, { scenes: events.length, manifest: relative(root, path).replaceAll('\\', '/') })
}
assert.deepEqual([...byTest.keys()].sort(), [...expected.keys()].sort())

// Suite only: one video per test, no unrelated playback or sample downloads.
const recorded = files.filter(path => path.endsWith('.webm')).map(path => resolve(path))
assert.equal(recorded.length, expected.size, 'Expected one native recording per demo scenario')
assert.deepEqual(recorded.sort(), [...referencedVideos].sort(), 'Unreferenced native recording')
assert.ok([...byTest.values()].every(item => item.scenes >= 3), 'Incomplete chapter scene coverage')
const summary = {
  sourceFrontend: manifest.sourceFrontend,
  recordingBase: process.env.DEMO_MASTER_SHA ?? null,
  expectedScenarios: expected.size, passedScenarios: actual.size, referencedVideos: referencedVideos.size,
  scenes: [...byTest.values()].reduce((sum, item) => sum + item.scenes, 0),
  chapters: manifest.chapters.map(chapter => ({ ...chapter, cases: chapter.cases.map(item => ({
    ...item, ...byTest.get(item.title),
  })) })),
}
assert.ok(/^[0-9a-f]{40}$/i.test(summary.recordingBase ?? ''), 'Exact recording master provenance missing')
assert.equal(summary.recordingBase, summary.sourceFrontend, 'Recording runtime provenance mismatch')
writeFileSync(join(root, 'demo-summary.json'), JSON.stringify(summary, null, 2) + '\n')
console.log(`Verified ${summary.passedScenarios} real scenarios, ${summary.scenes} scenes and ${summary.referencedVideos} referenced videos`)
