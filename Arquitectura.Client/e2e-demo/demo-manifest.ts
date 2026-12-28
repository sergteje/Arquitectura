import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'

interface DemoCase { file: string; title: string }
interface DemoChapter { id: string; title: string; expectedScenes: number; cases: DemoCase[] }
interface DemoManifest { sourceFrontend: string; expectedScenarioCount: number; chapters: DemoChapter[] }

// Shared by Playwright selection and the recording fixture. The Node artifact
// validator reads the same manifest, so omissions cannot silently pass.
export const demoManifest = JSON.parse(readFileSync(resolve('e2e-demo/demo-chapters.json'), 'utf8')) as DemoManifest
export const demoCases = demoManifest.chapters.flatMap(chapter => chapter.cases.map(item => ({
  ...item, chapterId: chapter.id, chapterTitle: chapter.title,
})))
if (demoCases.length !== demoManifest.expectedScenarioCount || new Set(demoCases.map(item => item.title)).size !== demoCases.length)
  throw new Error('Demo manifest has missing or duplicate scenario titles')

export function demoCase(title: string) {
  const match = demoCases.find(item => item.title === title)
  if (!match) throw new Error('Scenario is outside the recording manifest: ' + title)
  return match
}
