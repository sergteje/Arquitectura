import path from 'node:path'
import ts from 'typescript'

export type EdgeKind = 'type' | 'value'
export interface Edge {
  from: string
  to: string
  kind: EdgeKind
  specifier: string
  reexport: boolean
}

export interface Exception {
  edge: string
  reason: string
}

interface Graph {
  files: string[]
  edges: Edge[]
  diagnostics: string[]
}

type Area =
  | { layer: 'app' | 'shared'; legacy?: boolean }
  | { layer: 'module'; module: string; slice?: string; public?: boolean; slicePublic?: boolean; legacy?: boolean }

const legacyDomains = ['auth', 'organizations', 'requests', 'notifications', 'jobs', 'weather'] as const
const legacyServices: Record<string, string> = {
  documentSeriesApi: 'organizations',
  labRequestAuditApi: 'requests',
  labRequestDashboardApi: 'requests',
  labRequestTraceApi: 'requests',
  labRequestWorkflowApi: 'requests',
  labRequestsApi: 'requests',
  organizationAdministrationApi: 'organizations',
  organizationJobsApi: 'jobs',
  organizationNotificationsApi: 'notifications',
  organizationSettingsApi: 'organizations',
  organizationsApi: 'organizations',
  requestImportsApi: 'requests',
  weatherApi: 'weather',
}

/** Logical ownership during incremental migration. Unknown locations are errors. */
function area(file: string): Area | undefined {
  const [first, second, third, fourth] = file.split('/')
  if (first === 'app') return { layer: 'app' }
  if (first === 'shared') return { layer: 'shared' }
  if (first === 'modules' && second && third) {
    const slice = third === 'features' ? fourth : undefined
    return {
      layer: 'module', module: second, slice,
      public: file === 'modules/' + second + '/index.ts',
      slicePublic: !!slice && file === 'modules/' + second + '/features/' + slice + '/index.ts',
    }
  }
  if (first === 'components') {
    const owner = legacyDomains.find(name => name === second)
    if (owner) return { layer: 'module', module: owner, legacy: true }
    if (['data-grid', 'ui', 'common', 'Background.tsx', 'LanguageSelect.tsx', 'ThemeToggle.tsx'].includes(second))
      return { layer: 'shared', legacy: true }
    if (['workspace', 'Header.tsx', 'SessionQueryProvider.tsx', 'ThemeProvider.tsx'].includes(second))
      return { layer: 'app', legacy: true }
  }
  if (first === 'services' && file === 'services/' + second && second.endsWith('.ts')) {
    const owner = legacyServices[second.slice(0, -3)]
    if (Object.prototype.hasOwnProperty.call(legacyServices, second.slice(0, -3)) && owner) return { layer: 'module', module: owner, legacy: true }
  }
  if (['stores/authStore.ts', 'pages/Login.tsx', 'lib/accountRecoveryLink.ts'].includes(file))
    return { layer: 'module', module: 'auth', legacy: true }
  if (['pages/WeatherForm.tsx', 'pages/WeatherList.tsx'].includes(file))
    return { layer: 'module', module: 'weather', legacy: true }
  if (file === 'lib/organizationPermissionLabels.ts') return { layer: 'module', module: 'organizations', legacy: true }
  if (['lib/constants.ts', 'lib/problem.ts', 'lib/theme.ts', 'lib/uiText.en.ts', 'lib/uiText.es.ts', 'lib/uiText.ts', 'lib/utils.ts'].includes(file))
    return { layer: 'shared', legacy: true }
  if (['App.tsx', 'main.tsx', 'vite-env.d.ts'].includes(file)) return { layer: 'app', legacy: true }
}

function onlyTypeImport(node: ts.ImportDeclaration): boolean {
  const clause = node.importClause
  return !!clause && (clause.isTypeOnly || (!clause.name && !!clause.namedBindings &&
    ts.isNamedImports(clause.namedBindings) && clause.namedBindings.elements.length > 0 &&
    clause.namedBindings.elements.every(item => item.isTypeOnly)))
}

function onlyTypeExport(node: ts.ExportDeclaration): boolean {
  const clause = node.exportClause
  return node.isTypeOnly || (!!clause && ts.isNamedExports(clause) && clause.elements.length > 0 &&
    clause.elements.every(item => item.isTypeOnly))
}

export const edgeKey = (edge: Pick<Edge, 'from' | 'to' | 'kind'>) => edge.kind + ' ' + edge.from + ' -> ' + edge.to

function srcPath(root: string, file: string): string {
  return path.relative(path.join(root, 'src'), file).split(path.sep).join('/').replaceAll('\\', '/')
}

function isLocalSpecifier(specifier: string, options: ts.CompilerOptions): boolean {
  return specifier.startsWith('.') || specifier.startsWith('/') ||
    Object.keys(options.paths ?? {}).some(pattern => {
      const star = pattern.indexOf('*')
      return star < 0 ? specifier === pattern :
        specifier.startsWith(pattern.slice(0, star)) && specifier.endsWith(pattern.slice(star + 1))
    })
}

export function productionGraph(clientRoot: string): Graph {
  const configPath = path.join(clientRoot, 'tsconfig.json')
  const config = ts.readConfigFile(configPath, ts.sys.readFile)
  if (config.error) throw new Error(ts.flattenDiagnosticMessageText(config.error.messageText, '\n'))
  const parsed = ts.parseJsonConfigFileContent(config.config, ts.sys, clientRoot)
  if (parsed.errors.length) throw new Error(parsed.errors.map(error => ts.flattenDiagnosticMessageText(error.messageText, '\n')).join('\n'))
  const files = ts.sys.readDirectory(path.join(clientRoot, 'src'), ['.ts', '.tsx'],
    ['**/test/**', '**/*.test.ts', '**/*.test.tsx', '**/*.spec.ts', '**/*.spec.tsx'])
  return scanGraph(clientRoot, files, parsed.options, ts.sys)
}

/** The compiler resolves actual files; there is no string/regex import graph heuristic. */
export function scanGraph(
  clientRoot: string, absoluteFiles: readonly string[], options: ts.CompilerOptions, host: ts.ModuleResolutionHost,
): Graph {
  const files = absoluteFiles.map(file => srcPath(clientRoot, file)).sort()
  const fileSet = new Set(files)
  const edges: Edge[] = []
  const diagnostics: string[] = []
  const cache = ts.createModuleResolutionCache(clientRoot, file => ts.sys.useCaseSensitiveFileNames ? file : file.toLowerCase(), options)

  for (const file of absoluteFiles) {
    const from = srcPath(clientRoot, file)
    const source = host.readFile(file)
    if (source === undefined) { diagnostics.push('Cannot read ' + from); continue }
    const ast = ts.createSourceFile(file, source, ts.ScriptTarget.Latest, true)
    const owner = area(from)
    const add = (specifier: ts.Node | undefined, kind: EdgeKind, reexport = false) => {
      if (!specifier || !ts.isStringLiteralLike(specifier)) {
        diagnostics.push('Non-literal import cannot be analyzed: ' + from)
        return
      }
      const name = specifier.text
      // Styles are deliberately outside the TypeScript architecture graph.
      if (/\.css$/i.test(name)) return
      const resolved = ts.resolveModuleName(name, file, options, host, cache).resolvedModule
      if (!resolved) {
        if (isLocalSpecifier(name, options)) diagnostics.push('Unresolved local import: ' + from + ' -> ' + name)
        return // external package; tsc validates availability
      }
      const to = srcPath(clientRoot, resolved.resolvedFileName)
      if (fileSet.has(to)) edges.push({ from, to, kind, specifier: name, reexport })
      else if (isLocalSpecifier(name, options) || (!resolved.isExternalLibraryImport && !to.startsWith('../')))
        diagnostics.push('Local import outside production graph: ' + from + ' -> ' + to)
    }

    function visit(node: ts.Node) {
      if (ts.isImportDeclaration(node)) add(node.moduleSpecifier, onlyTypeImport(node) ? 'type' : 'value')
      else if (ts.isExportDeclaration(node) && node.moduleSpecifier) {
        if (owner?.layer === 'module' && (owner.public || owner.slicePublic) &&
          (!node.exportClause || ts.isNamespaceExport(node.exportClause)))
          diagnostics.push('Public API needs explicit named exports: ' + from + ' -> ' + node.moduleSpecifier.getText(ast))
        add(node.moduleSpecifier, onlyTypeExport(node) ? 'type' : 'value', true)
      } else if (ts.isImportTypeNode(node)) {
        add(ts.isLiteralTypeNode(node.argument) ? node.argument.literal : undefined, 'type')
      } else if (ts.isImportEqualsDeclaration(node) && ts.isExternalModuleReference(node.moduleReference)) {
        add(node.moduleReference.expression, node.isTypeOnly ? 'type' : 'value')
      } else if (ts.isCallExpression(node) && node.expression.kind === ts.SyntaxKind.ImportKeyword) {
        add(node.arguments[0], 'value')
      }
      ts.forEachChild(node, visit)
    }
    visit(ast)
  }
  return { files, edges, diagnostics }
}

function forbidden(edge: Edge, collaborations: Set<string>): string | undefined {
  const origin = area(edge.from)
  const destination = area(edge.to)
  if (!origin || !destination) return 'Unclassified dependency'
  if (origin.layer === 'shared')
    return destination.layer === 'shared' ? undefined : 'Shared cannot depend on ' + destination.layer
  if (origin.layer === 'app') {
    if (destination.layer !== 'module') return
    if (!destination.public) return 'App cannot access module internals'
    return edge.specifier.startsWith('@/') ? undefined : 'Use the alias for module public API'
  }
  if (origin.layer !== 'module') return
  if (destination.layer === 'app') return 'Module cannot depend on composition root'
  if (destination.layer !== 'module') return

  if (origin.module !== destination.module) {
    if (!destination.public) return 'Cross-module private import'
    if (edge.reexport && (origin.public || origin.slicePublic)) return 'Public API cannot reexport another module'
    if (!edge.specifier.startsWith('@/')) return 'Use the alias for module public API'
    if (!collaborations.has(edgeKey(edge))) return 'Cross-module public collaboration needs a documented reason'
  } else if (origin.slice && destination.public) {
    return 'Feature cannot import its own module barrel; use its own shared contract'
  } else if (destination.slice && origin.slice !== destination.slice && !origin.public) {
    if (!destination.slicePublic) return 'Cross-slice private import'
    if (edge.reexport && origin.slicePublic) return 'Public slice API cannot reexport another slice'
    if (!edge.specifier.startsWith('@/')) return 'Use the alias for slice public API'
    if (!collaborations.has(edgeKey(edge))) return 'Cross-slice public collaboration needs a documented reason'
  }
}

/** An edge is cyclic exactly when its target can reach its source. At this scale
 * (~730 edges) reachability is simpler than introducing a graph library. */
function cyclicEdges(edges: Edge[]): Set<string> {
  const adjacency = new Map<string, Set<string>>()
  for (const edge of edges) {
    const neighbors = adjacency.get(edge.from) ?? new Set<string>()
    neighbors.add(edge.to)
    adjacency.set(edge.from, neighbors)
  }
  const reaches = (from: string, to: string): boolean => {
    const seen = new Set<string>()
    const pending = [from]
    while (pending.length) {
      const next = pending.pop()
      if (next === undefined) break
      if (next === to) return true
      if (seen.has(next)) continue
      seen.add(next)
      pending.push(...(adjacency.get(next) ?? []))
    }
    return false
  }
  return new Set(edges.filter(edge => reaches(edge.to, edge.from)).map(edgeKey))
}

function justified(entries: readonly Exception[], label: string, diagnostics: string[]): Set<string> {
  const result = new Set<string>()
  for (const { edge, reason } of entries) {
    if (result.has(edge) || !reason.trim()) diagnostics.push('Duplicate or unjustified ' + label + ': ' + edge)
    result.add(edge)
  }
  return result
}

export function architectureProblems(
  graph: Graph,
  legacy: readonly Exception[] = [],
  existingCycles: readonly Exception[] = [],
  publicCollaborations: readonly Exception[] = [],
): string[] {
  const diagnostics = [...graph.diagnostics]
  for (const file of graph.files) if (!area(file)) diagnostics.push('Unclassified production file: ' + file)
  const legacyKeys = justified(legacy, 'legacy edge', diagnostics)
  const cycleKeys = justified(existingCycles, 'legacy cycle edge', diagnostics)
  const collaborationKeys = justified(publicCollaborations, 'public collaboration', diagnostics)
  const usedLegacy = new Set<string>()
  const usedCollaborations = new Set<string>()

  for (const edge of graph.edges) {
    const key = edgeKey(edge)
    const rule = forbidden(edge, collaborationKeys)
    if (rule) {
      // Only an exact, pre-existing legacy-to-legacy edge may be grandfathered.
      if (legacyKeys.has(key) && area(edge.from)?.legacy && area(edge.to)?.legacy) usedLegacy.add(key)
      else diagnostics.push(rule + ': ' + key)
    } else if (collaborationKeys.has(key) && forbidden(edge, new Set())?.includes('documented reason')) {
      usedCollaborations.add(key)
    }
  }
  for (const key of legacyKeys) if (!usedLegacy.has(key)) diagnostics.push('Remove obsolete legacy exception: ' + key)
  for (const key of collaborationKeys) if (!usedCollaborations.has(key)) diagnostics.push('Remove obsolete public collaboration: ' + key)

  const currentCycles = cyclicEdges(graph.edges)
  for (const edge of graph.edges) {
    const key = edgeKey(edge)
    if (currentCycles.has(key) && !(cycleKeys.has(key) && area(edge.from)?.legacy && area(edge.to)?.legacy))
      diagnostics.push('New cycle edge: ' + key)
  }
  for (const key of cycleKeys) if (!currentCycles.has(key)) diagnostics.push('Remove obsolete cycle exception: ' + key)
  return [...new Set(diagnostics)].sort()
}
