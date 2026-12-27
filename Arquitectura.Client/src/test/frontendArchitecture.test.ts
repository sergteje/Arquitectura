// @vitest-environment node
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import ts from 'typescript'
import { describe, expect, it } from 'vitest'
import { architectureProblems, edgeKey, productionGraph, scanGraph, type Exception } from './frontendArchitecture'
import { legacyCycles, legacyEdges, publicCollaborations } from './frontendArchitectureBaseline'

const clientRoot = fileURLToPath(new URL('../../', import.meta.url))

/** Fixture files are never written to disk; exercise the real TS parser and resolver. */
function fixture(sources: Record<string, string>, excluded: string[] = []) {
  const root = path.resolve(clientRoot, 'architecture-fixture')
  const files = new Map(Object.entries(sources).map(([file, source]) => [path.normalize(path.join(root, 'src', file)), source]))
  const host: ts.ModuleResolutionHost = {
    fileExists: file => files.has(path.normalize(file)),
    readFile: file => files.get(path.normalize(file)),
    directoryExists: directory => [...files.keys()].some(file => file.startsWith(path.normalize(directory) + path.sep)),
    getCurrentDirectory: () => root,
  }
  const { options } = ts.parseJsonConfigFileContent({
    compilerOptions: { module: 'esnext', moduleResolution: 'bundler', paths: { '@/*': ['./src/*'] } },
  }, ts.sys, root)
  const productionFiles = [...files.keys()].filter(file => !excluded.some(item => file === path.normalize(path.join(root, 'src', item))))
  return scanGraph(root, productionFiles, options, host)
}

const exception = (edge: string): Exception => ({ edge, reason: 'Existing fixture contract' })

describe('Frontend architecture', () => {
  it('enforces production dependency directions, the exact legacy debt ledger and cycles', () => {
    const graph = productionGraph(clientRoot)
    expect(graph.files.length).toBeGreaterThan(0)
    expect(graph.edges.length).toBeGreaterThan(0)
    expect(architectureProblems(graph, legacyEdges, legacyCycles, publicCollaborations)).toEqual([])
  })

  it('allows app to named module API, same slice, technical shared and documented public collaboration', () => {
    const graph = fixture({
      'app/Shell.tsx': "import { create } from '@/modules/requests'",
      'modules/requests/index.ts': "export { create } from './features/create/action'",
      'modules/requests/features/create/action.ts': [
        "import { helper } from './helper'",
        "import { technical } from '@/shared/utils/technical'",
        "import type { Scope } from '@/modules/organizations'",
        'export const create = [helper, technical]; export type Context = Scope',
      ].join('\n'),
      'modules/requests/features/create/helper.ts': 'export const helper = 1',
      'shared/utils/technical.ts': 'export const technical = 2',
      'modules/organizations/index.ts': 'export type Scope = string',
    })
    expect(graph.edges).toHaveLength(5)
    expect(architectureProblems(graph, [], [], [exception(
      'type modules/requests/features/create/action.ts -> modules/organizations/index.ts',
    )])).toEqual([])
  })

  it('rejects private cross-module imports through both aliases and relative paths', () => {
    const graph = fixture({
      'modules/requests/features/edit/action.ts': [
        "import { role } from '@/modules/organizations/features/manage/role'",
        "import { secret } from '../../../organizations/features/manage/secret'",
      ].join('\n'),
      'modules/organizations/features/manage/role.ts': 'export const role = 1',
      'modules/organizations/features/manage/secret.ts': 'export const secret = 2',
    })
    expect(architectureProblems(graph)).toEqual([
      'Cross-module private import: value modules/requests/features/edit/action.ts -> modules/organizations/features/manage/role.ts',
      'Cross-module private import: value modules/requests/features/edit/action.ts -> modules/organizations/features/manage/secret.ts',
    ])
  })

  it('rejects app internals and module access back to app', () => {
    const graph = fixture({
      'app/Shell.tsx': "import { secret } from '@/modules/auth/secret'",
      'app/internal.ts': 'export const shellOnly = 1',
      'modules/auth/secret.ts': 'export const secret = 1',
      'modules/auth/status.ts': "import { shellOnly } from '@/app/internal'",
    })
    expect(architectureProblems(graph)).toEqual([
      'App cannot access module internals: value app/Shell.tsx -> modules/auth/secret.ts',
      'Module cannot depend on composition root: value modules/auth/status.ts -> app/internal.ts',
    ])
  })

  it('rejects new shared dependencies on the historical organization scope and app', () => {
    const graph = fixture({
      'shared/security/session.ts': [
        "import type { Scope } from '@/components/organizations/organizationScope'",
        "const shell = import('@/app/Shell')",
      ].join('\n'),
      'components/organizations/organizationScope.ts': 'export interface Scope { id: string }',
      'app/Shell.tsx': 'export const shell = 1',
    })
    expect(architectureProblems(graph)).toEqual([
      'Shared cannot depend on app: value shared/security/session.ts -> app/Shell.tsx',
      'Shared cannot depend on module: type shared/security/session.ts -> components/organizations/organizationScope.ts',
    ])
  })

  it('rejects another feature private path and access to own module barrel', () => {
    const graph = fixture({
      'modules/requests/features/edit/action.ts': [
        "import { privateValue } from '../create/privateValue'",
        "import { create } from '@/modules/requests'",
      ].join('\n'),
      'modules/requests/index.ts': "export { create } from './features/create/create'",
      'modules/requests/features/create/create.ts': 'export const create = 1',
      'modules/requests/features/create/privateValue.ts': 'export const privateValue = 2',
    })
    expect(architectureProblems(graph)).toEqual([
      'Cross-slice private import: value modules/requests/features/edit/action.ts -> modules/requests/features/create/privateValue.ts',
      'Feature cannot import its own module barrel; use its own shared contract: value modules/requests/features/edit/action.ts -> modules/requests/index.ts',
    ])
  })

  it('requires documented public cross-module/slice collaboration and alias', () => {
    const graph = fixture({
      'modules/requests/features/edit/action.ts': [
        "import { create } from '@/modules/requests/features/create'",
        "import { org } from '@/modules/organizations'",
      ].join('\n'),
      'modules/requests/features/create/index.ts': 'export const create = 1',
      'modules/organizations/index.ts': 'export const org = 2',
    })
    expect(architectureProblems(graph)).toEqual([
      'Cross-module public collaboration needs a documented reason: value modules/requests/features/edit/action.ts -> modules/organizations/index.ts',
      'Cross-slice public collaboration needs a documented reason: value modules/requests/features/edit/action.ts -> modules/requests/features/create/index.ts',
    ])
    expect(architectureProblems(graph, [], [], [
      exception('value modules/requests/features/edit/action.ts -> modules/organizations/index.ts'),
      exception('value modules/requests/features/edit/action.ts -> modules/requests/features/create/index.ts'),
    ])).toEqual([])
    const relative = fixture({
      'modules/requests/action.ts': "import { org } from '../organizations'",
      'modules/organizations/index.ts': 'export const org = 2',
    })
    expect(architectureProblems(relative)).toEqual([
      'Use the alias for module public API: value modules/requests/action.ts -> modules/organizations/index.ts',
    ])
  })

  it('follows reexports and rejects a private dependency laundered through a module barrel', () => {
    const graph = fixture({
      'app/Shell.tsx': "import { secret } from '@/modules/requests'",
      'modules/requests/index.ts': "export { secret } from '@/modules/organizations/private'",
      'modules/organizations/private.ts': 'export const secret = 1',
    })
    expect(architectureProblems(graph)).toEqual([
      'Cross-module private import: value modules/requests/index.ts -> modules/organizations/private.ts',
    ])
    const foreign = fixture({
      'modules/requests/index.ts': "export { org } from '@/modules/organizations'",
      'modules/organizations/index.ts': 'export const org = 1',
    })
    expect(architectureProblems(foreign, [], [], [exception(
      'value modules/requests/index.ts -> modules/organizations/index.ts',
    )])).toContain('Public API cannot reexport another module: value modules/requests/index.ts -> modules/organizations/index.ts')
  })

  it('rejects wildcard and namespace reexports in public APIs', () => {
    const graph = fixture({
      'modules/requests/index.ts': "export * from './feature'; export * as all from './feature'",
      'modules/requests/feature.ts': 'export const create = 1',
    })
    expect(architectureProblems(graph)).toEqual(["Public API needs explicit named exports: modules/requests/index.ts -> './feature'"])
  })

  it('diagnoses type-only imports including import type expressions and dynamic import literals', () => {
    const graph = fixture({
      'shared/utils/technical.ts': [
        "import { type Scope } from '@/modules/organizations/private'",
        "type Other = import('@/modules/organizations/private').Scope",
        "const lazy = import('@/modules/organizations/private')",
      ].join('\n'),
      'modules/organizations/private.ts': 'export type Scope = string',
    })
    expect(graph.edges.map(edgeKey)).toEqual([
      'type shared/utils/technical.ts -> modules/organizations/private.ts',
      'type shared/utils/technical.ts -> modules/organizations/private.ts',
      'value shared/utils/technical.ts -> modules/organizations/private.ts',
    ])
    expect(architectureProblems(graph)).toEqual([
      'Shared cannot depend on module: type shared/utils/technical.ts -> modules/organizations/private.ts',
      'Shared cannot depend on module: value shared/utils/technical.ts -> modules/organizations/private.ts',
    ])
  })

  it('fails explicitly for dynamic nonliteral imports, unresolved local aliases and unknown ownership', () => {
    const graph = fixture({
      'shared/utils/technical.ts': "const name = './hidden'; const lazy = import(name); import '@/missing'",
      'unclassified.ts': 'export const value = 1',
    })
    expect(architectureProblems(graph)).toEqual([
      'Non-literal import cannot be analyzed: shared/utils/technical.ts',
      'Unclassified production file: unclassified.ts',
      'Unresolved local import: shared/utils/technical.ts -> @/missing',
    ])
  })

  it('does not silently skip a local dependency excluded from the production graph', () => {
    const graph = fixture({
      'shared/utils/technical.ts': "import { mock } from '@/test/mock'",
      'test/mock.ts': 'export const mock = true',
    }, ['test/mock.ts'])
    expect(architectureProblems(graph)).toEqual([
      'Local import outside production graph: shared/utils/technical.ts -> test/mock.ts',
    ])
  })

  it('rejects private type reexports and removes obsolete documented public collaborations', () => {
    const graph = fixture({
      'modules/requests/index.ts': "export { type Secret } from '@/modules/organizations/private'",
      'modules/organizations/private.ts': 'export type Secret = string',
    })
    expect(architectureProblems(graph)).toEqual([
      'Cross-module private import: type modules/requests/index.ts -> modules/organizations/private.ts',
    ])
    expect(architectureProblems(graph, [], [], [exception(
      'type modules/requests/action.ts -> modules/organizations/index.ts',
    )])).toContain('Remove obsolete public collaboration: type modules/requests/action.ts -> modules/organizations/index.ts')
  })

  it('detects runtime and type cycle edges, including self-imports', () => {
    const graph = fixture({
      'shared/utils/a.ts': "import type { B } from './b'; export type A = B",
      'shared/utils/b.ts': "import { a } from './a'; export type B = typeof a",
      'shared/utils/self.ts': "export { self } from './self'",
    })
    expect(architectureProblems(graph)).toEqual([
      'New cycle edge: type shared/utils/a.ts -> shared/utils/b.ts',
      'New cycle edge: value shared/utils/b.ts -> shared/utils/a.ts',
      'New cycle edge: value shared/utils/self.ts -> shared/utils/self.ts',
    ])
  })

  it('allows only exact legacy debt, refuses new edges and removes stale exceptions', () => {
    const legacy = exception('type components/jobs/jobsQueries.ts -> components/organizations/organizationScope.ts')
    const base = {
      'components/jobs/jobsQueries.ts': "import type { Scope } from '../organizations/organizationScope'",
      'components/organizations/organizationScope.ts': 'export type Scope = string',
    }
    expect(architectureProblems(fixture(base), [legacy])).toEqual([])
    const upgraded = fixture({ ...base,
      'components/jobs/jobsQueries.ts': "import { Scope } from '../organizations/organizationScope'",
    })
    expect(architectureProblems(upgraded, [legacy])).toEqual([
      'Cross-module private import: value components/jobs/jobsQueries.ts -> components/organizations/organizationScope.ts',
      'Remove obsolete legacy exception: type components/jobs/jobsQueries.ts -> components/organizations/organizationScope.ts',
    ])
    const extra = fixture({ ...base, 'components/jobs/new.ts': "import type { Scope } from '../organizations/organizationScope'" })
    expect(architectureProblems(extra, [legacy])).toEqual([
      'Cross-module private import: type components/jobs/new.ts -> components/organizations/organizationScope.ts',
    ])
    const attemptedBypass = fixture({
      'shared/utils/a.ts': "import { secret } from '@/modules/organizations/secret'",
      'modules/organizations/secret.ts': 'export const secret = 1',
    })
    expect(architectureProblems(attemptedBypass, [exception(
      'value shared/utils/a.ts -> modules/organizations/secret.ts',
    )])).toContain('Shared cannot depend on module: value shared/utils/a.ts -> modules/organizations/secret.ts')
  })

  it('accepts existing legacy cycle edges only, and reports new or obsolete edges', () => {
    const a = exception('type lib/uiText.en.ts -> lib/uiText.ts')
    const b = exception('value lib/uiText.ts -> lib/uiText.en.ts')
    const base = {
      'lib/uiText.en.ts': "import type { Key } from './uiText'; export const en: Key = 'key'",
      'lib/uiText.ts': "import { en } from './uiText.en'; export type Key = 'key'; export { en }",
    }
    expect(architectureProblems(fixture(base), [], [a, b])).toEqual([])
    const expanded = fixture({ ...base,
      'lib/uiText.en.ts': base['lib/uiText.en.ts'] + "; import './utils'",
      'lib/utils.ts': "import { en } from './uiText.en'; export const text = en",
    })
    expect(architectureProblems(expanded, [], [a, b])).toEqual([
      'New cycle edge: value lib/uiText.en.ts -> lib/utils.ts',
      'New cycle edge: value lib/utils.ts -> lib/uiText.en.ts',
    ])
    const fixed = fixture({ ...base, 'lib/uiText.en.ts': "export const en = 'key'" })
    expect(architectureProblems(fixed, [], [a, b])).toEqual([
      'Remove obsolete cycle exception: type lib/uiText.en.ts -> lib/uiText.ts',
      'Remove obsolete cycle exception: value lib/uiText.ts -> lib/uiText.en.ts',
    ])
  })
})
