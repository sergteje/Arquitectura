import assert from 'node:assert/strict'
import { createHash } from 'node:crypto'
import { basename, isAbsolute, join, relative, resolve } from 'node:path'
import { readFileSync, readdirSync, statSync, writeFileSync } from 'node:fs'

const root = resolve('visual-artifacts')
const manifest = JSON.parse(readFileSync('e2e-visual/visual-manifest.json', 'utf8'))
assert.equal(manifest.sourceFunctionalBase, process.env.VISUAL_BASE_SHA, 'Wrong functional source')
assert.match(process.env.GITHUB_SHA ?? '', /^[0-9a-f]{40}$/i, 'Missing harness SHA')
const expectedTests = new Map(manifest.tests.map(item => [item.title,item]))
const expectedScenes = new Map(manifest.tests.flatMap(item => item.scenes.map(scene => [scene,item.title])))
assert.equal(expectedTests.size, manifest.expectedTests)
assert.equal(expectedScenes.size, manifest.expectedScenes)

const report = JSON.parse(readFileSync('visual-results/report.json', 'utf8'))
assert.equal(report.stats.expected, manifest.expectedTests, 'Incomplete recorded fixtures')
for(const key of ['unexpected','flaky','skipped']) assert.equal(report.stats[key], 0, 'Nonpassing visual fixture: ' + key)
const actualTests = new Set()
function visit(suite) {
  for (const spec of suite.specs ?? []) {
    const expected = expectedTests.get(spec.title)
    assert.ok(expected && !actualTests.has(spec.title), 'Unexpected/duplicate test')
    assert.equal(basename(spec.file ?? suite.file ?? ''), expected.file)
    assert.equal(spec.ok, true)
    assert.equal(spec.tests.length, 1)
    assert.equal(spec.tests[0].results.length, 1)
    assert.equal(spec.tests[0].results[0].status, 'passed')
    actualTests.add(spec.title)
  }
  for(const child of suite.suites ?? []) visit(child)
}
for (const suite of report.suites) visit(suite)
assert.deepEqual([...actualTests].sort(), [...expectedTests.keys()].sort())

const events = readFileSync(join(root,'captures.jsonl'),'utf8').trim().split('\n').map(line=>JSON.parse(line))
assert.ok(events.length >= expectedScenes.size)
const scenes = new Map()
const files = new Set()
const dims = new Set(manifest.profiles.map(p => p.width + 'x' + p.height))
const signature = Buffer.from([137,80,78,71,13,10,26,10])
for (const event of events) {
  assert.equal(expectedScenes.get(event.scene), event.test, 'Unknown or misplaced scene')
  assert.equal(event.source, manifest.sourceFunctionalBase)
  assert.equal(event.harness, process.env.GITHUB_SHA)
  assert.ok(['es-ES','en-US'].includes(event.locale), 'Unknown locale')
  assert.ok(['light','dark'].includes(event.theme) && ['light','dark'].includes(event.systemTheme))
  assert.ok(typeof event.browser === 'string')
  assert.ok(typeof event.route === 'string' && !/[?#@]/.test(event.route))
  assert.ok(typeof event.file === 'string' && !isAbsolute(event.file) && !event.file.includes('..') && event.file.startsWith('screens/') && event.file.endsWith('.png'))
  const path = resolve(root,event.file)
  assert.ok(path.startsWith(root+'/'))
  assert.ok(!files.has(path), 'Duplicate capture')
  files.add(path)
  assert.ok(statSync(path).isFile())
  const png = readFileSync(path)
  assert.ok(png.length > 33 && png.subarray(0,8).equals(signature) && png.subarray(12,16).toString() === 'IHDR')
  assert.equal(png.readUInt32BE(16), event.viewport.width, 'PNG width mismatch')
  assert.equal(png.readUInt32BE(20), event.viewport.height, 'PNG height mismatch')
  assert.equal(createHash('sha256').update(png).digest('hex'), event.sha256)
  assert.ok(Array.isArray(event.contrast) && typeof event.document.horizontalOverflow === 'boolean')
  for(const probe of event.contrast) assert.ok(probe.textRatio === null || Number.isFinite(probe.textRatio))
  const list = scenes.get(event.scene) ?? []
  list.push(event)
  scenes.set(event.scene,list)
}
assert.deepEqual([...scenes.keys()].sort(), [...expectedScenes.keys()].sort())
assert.equal(readdirSync(join(root,'screens')).length,files.size,'Unreferenced screenshot')
for(const scene of manifest.responsiveScenes){
  const found = new Set(scenes.get(scene).map(e => e.viewport.width + 'x' + e.viewport.height))
  for(const dimension of dims) assert.ok(found.has(dimension), 'Missing responsive capture: ' + scene + ':' + dimension)
}
for(const [scene, theme, system] of [['visual-weather-dark-os-light','dark','light'],['visual-weather-light-os-dark','light','dark']]){
  assert.ok(scenes.get(scene).every(e=>e.theme===theme&&e.preference===theme&&e.systemTheme===system), 'Explicit opposite OS theme was not exercised')
}
for(const scene of ['visual-weather-english','language-weather-en'])
  assert.ok(scenes.get(scene).every(e=>e.locale==='en-US'), 'English fixture not exercised')
const geometry = JSON.parse(readFileSync(join(root,'pin-geometry.json'),'utf8'))
assert.ok(typeof geometry.exercised === 'boolean' && Number.isFinite(geometry.actualScrollDelta))
assert.ok(geometry.before && geometry.after && geometry.deltas, 'Pin evidence missing')
const settled = JSON.parse(readFileSync(join(root,'pin-geometry-settled.json'),'utf8'))
// Safe numeric proof in the log even if the settled visual gate fails.
console.log('Actual paired/settled pin geometry: '+JSON.stringify([geometry,settled].map(p=>({exercised:p.exercised,actualScrollDelta:p.actualScrollDelta,deltas:p.deltas,leftHeaderStayed:p.leftHeaderStayed,leftCellStayed:p.leftCellStayed,rightHeaderStayed:p.rightHeaderStayed,rightCellStayed:p.rightCellStayed}))))
assert.ok(settled.exercised && settled.actualScrollDelta > 10 && settled.leftHeaderStayed && settled.leftCellStayed && settled.rightHeaderStayed && settled.rightCellStayed, 'Actual settled mobile sticky geometry is not stable')
const sort = JSON.parse(readFileSync(join(root,'weather-sort-samples.json'),'utf8'))
assert.equal(sort.samples.length,6)
for(const direction of ['ascending','descending']){
  const samples = sort.samples.filter(s=>s.direction===direction)
  assert.equal(samples.length,3)
  assert.ok(samples.every(x=>Number.isFinite(x.elapsedMs)&&x.elapsedMs>=0))
}
const profileCounts = {}
for(const event of events) {
  const key = [event.viewport.width+'x'+event.viewport.height,event.locale,event.theme,'os-'+event.systemTheme].join('/')
  profileCounts[key] = (profileCounts[key] ?? 0)+1
}
const overflow = events.filter(e=>e.document.horizontalOverflow).map(e=>({scene:e.scene,viewport:e.viewport,theme:e.theme,locale:e.locale,extraPx:e.document.scrollWidth-e.document.clientWidth}))
const lowContrast = events.flatMap(e=>e.contrast.filter(p=>p.textRatio!==null&&p.textRatio<4.5).map(p=>({scene:e.scene,viewport:e.viewport,theme:e.theme,probe:p.name,textRatio:p.textRatio})))
const median = values => [...values].sort((a,b)=>a-b)[Math.floor(values.length/2)]
const summary = { sourceFunctionalBase:manifest.sourceFunctionalBase, comparisonBaseline:manifest.comparisonBaseline, harness:process.env.GITHUB_SHA,
  passedTests:actualTests.size, scenes:scenes.size, screenshots:files.size,
  browserVersions:[...new Set(events.map(e=>e.browser))], profileCounts,
  overflowCaptureCount:overflow.length, overflow,
  contrastObservationCount:events.reduce((sum,e)=>sum+e.contrast.filter(p=>p.textRatio!==null).length,0),
  lowContrastObservationCount:lowContrast.length, lowContrast,
  pinGeometry:geometry, pinGeometrySettled:settled,
  sortBaseline: { samples:sort.samples, medianAscendingMs:median(sort.samples.filter(s=>s.direction==='ascending').map(s=>s.elapsedMs)),
    medianDescendingMs:median(sort.samples.filter(s=>s.direction==='descending').map(s=>s.elapsedMs)) },
  caution: 'AFTER matched observations, not whole-app WCAG/performance certification. Primary geometry is directly comparable; supplemental settled pinning must remain fixed. Synthetic ids/times may vary between runs.' }
writeFileSync(join(root,'summary.json'),JSON.stringify(summary,null,2)+'\n')
writeFileSync(join(root,'visual-manifest.json'),JSON.stringify(manifest,null,2)+'\n')
console.log('Verified visual AFTER: '+actualTests.size+' passed real tests, '+scenes.size+' checkpoint IDs, '+files.size+' explicit redacted screenshots')
console.log('Horizontal overflow captures: '+overflow.length+'; raw <4.5 text ratio observations: '+lowContrast.length+'; pin exercised: '+geometry.exercised)
