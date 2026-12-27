# LAB3 — aceptación del frontend (FE-07)

## Alcance y referencias
Laboratorio para el futuro ERP, sin incorporar negocio ERP ni modificar contratos públicos, NuGets, dependencias frontend o producción en estos slices. Arquitectura objetivo en [FRONTEND_ARCHITECTURE.md](../FRONTEND_ARCHITECTURE.md); [#231](https://github.com/sergteje/Arquitectura/issues/231), [#264](https://github.com/sergteje/Arquitectura/issues/264). FE-00 y FE-NAV preceden los slices. La nueva identidad visual [#267](https://github.com/sergteje/Arquitectura/issues/267) es independiente.

## Resultados por etapa

| Entrega | Evidencia y reutilización real |
|---|---|
| FE-00 / FE-NAV (#241, #245, #240) | Documento objetivo, guardas AST/imports con ledger exacto y shell/rutas/menú empresarial; deep links, móvil y guards de permisos/dirty. No migración masiva. |
| FE-01 (#261 / #272) | Transporte de sesión compartido por organizationRequest y DataTableRestAdapter: conserva tokens en memoria, rutas, encabezados, inyección del adaptador, cancelación y JSON/Blob. RFC9457 y decodificadores básicos compartidos por servicios de solicitudes, trazas, workflow, auditoría, administración y trabajos; preserva Result discriminado, errores esperados y BIGINT. |
| FE-02 (#265 / #269) | `useScopedOperation` en OrganizationJobsPanel, useGeneratePdfJob y LabRequestTracePanel, después también administración, WorkContext y borradores: exclusión síncrona de duplicados, señal combinada y limpieza. `organizationQueryFilters` distingue identidad completa (sesión/usuario/empresa/revisión/grants), invalida todos los idiomas de la familia correcta; jobs/inbox/importación y después administración/settings. ImportRequestsPanel conserva su cancelación y commit específicos; comparte únicamente la invalidación. Helper de descarga Blob reutilizado por trabajos y trazas/adjuntos, con revocación en finally. |
| FE-03 (#263 / #271) | TextField reutilizado por recuperación/cambio de contraseña, series, ajustes, sujeto y valores custom de solicitudes; SelectField por series, ajustes y valores custom; PendingButton por recuperación/cambio de contraseña, series y ajustes. Etiquetas asociadas, IDs/aria-describedby, estado, teclado y validación específica sin megaformulario. Weather mantiene React Hook Form/Zod/FormControl existentes, elimina el cast inseguro del resolver y reutiliza estilos; no migra a estos campos/botón. El formulario complejo conserva su modelo y guardas. |
| FE-04 (#266 / #270, #277) | Catálogo ES canónico separado de runtime (EN consume tipo canónico), linePricing sin dependencia circular; 4 aristas cíclicas eliminadas. OrganizationAdmin compone tres editores, los tres usan useAdminAction y MemberEditor/InvitationEditor comparten RoleChoices; WorkContext separa modelo/decodificación, API, selección, asignaciones y administración. `requestDraftModel` puro conserva cantidades/importes en string, esquema y versión CAS. |
| FE-05 (#262 / #273) | Transiciones puras extraídas de useDataGrid (873→666 líneas) a stateTransitions; agrupación, filtros, selección, páginas, vistas y reconciliación permanecen en el mismo motor. Guardas frente a revisiones/prefs remotas obsoletas, también tras escritura asíncrona de caché y flush. No motor nuevo. |
| FE-06 (#268 / #274, #275) | SelectField reutilizado por WorkContext, ajustes y series sin ocultar permisos ni consultas de dominio; DecimalField controlado, sin Number/coerción: editor de líneas (cantidad/precio, escala por divisa) y campo custom (decimal hasta 4 posiciones). HistoryPager reutilizado por historial de workflow y auditoría (paginación hasta 1.000.000, busy/aria, números localizados; auditoría conserva el reset al filtrar). Sin selectores universales ni editor genérico sin segundo consumidor: las reglas de dominio permanecen específicas. |

## Regresiones verificadas
- Transporte: rechazo de respuestas tardías/revocadas, también durante lectura de body; estado HTTP real/RFC9457, JSON/Blob malformado, rutas y tokens, sin contaminación entre ámbitos.
- Caché: TanStack Query trata arrays en prefijos como partial match; predicado exacto de identidad/grants evita invalidación de otra lease. Las operaciones abortadas/desmontadas no liberan slots ajenos ni actualizan un editor nuevo; revocar URL Blob incluso ante fallo.
- Administración/contexto: un POST cancelado puede haber persistido; proyecciones marcadas stale al iniciar y revalidadas tras finalizar, al reabrir no se habilitan escrituras hasta GET fresco. Casos deterministas de invitación/assignment persistidos antes del recibo tardío, 1 POST, sin renderizar token o aviso antiguo. Edición de rol desmontada revalida grants en misma lease; respuesta obsoleta al cambiar de empresa no refresca ningún otro scope. No se afirma que cancelar equivale a rollback.
- DataGrid: reconcileRemote/savePreferences/flushInternal añaden una comprobación de identidad del registro inmediatamente después de la escritura asíncrona en caché (además de las guardas existentes de generación/reset); una revisión reemplazada no publica un broadcast, aviso remoto o estado de sincronización obsoleto. Tests con proveedor asíncrono controlado, cross-tab/local.
- Solicitud: conservar esquema y CAS, datos exactos >MAX_SAFE_INT, KWD/JPY, coma/punto y valores parciales sin conversión; errores no envían payload; dirty/recibos inciertos se conservan.
- Historial/auditoría: límite real del backend, no Int32; filtro vuelve a página 1, estados vacíos, permisos, respuestas tardías y test real con 21 eventos/20+1 y segundo ámbito denegado.

## Comparativa reproducible
Partida: `2bd89514e9ab03bb0175275bc7eea6640f320fb8` (árbol `4d4f041400e4bd4f5c7db8c5d1ed28fc37f5881a`), después de FE-NAV. Candidato final: `0402d164f00f764f0772e6ff98fea4c48bd57d31` (#275), mismo árbol `079826c8f2530914cd2734b903383757672c6a13` que master funcional `7d2c44aab793509cc3ecfc33e787dfb4ef3028f5`.

| Indicador | Partida | Final |
|---|---:|---:|
| TS/TSX de aplicación (archivos/líneas físicas) | 196 / 18.008 | 217 / 18.585 |
| `components/` (archivos/líneas) | 153 / 13.165 | 169 / 13.660 |
| Componentes TSX / mediana | 81 / 73 | 92 / 67 |
| Componentes TSX ≤100 líneas / >200 líneas | 53 / 7 | 67 / 6 |
| DataGrid (archivos/líneas) | 89 / 8.302 | 90 / 8.302 |
| `useDataGrid.ts` (líneas) | 873 | 666 |
| `OrganizationAdmin.tsx` (líneas) | 332 | 49 |
| Servicios (archivos/líneas) | 13 / 1.264 | 13 / 1.238 |
| UI (archivos/líneas) | 13 / 1.017 | 15 / 1.109 |
| Common (archivos/líneas) | 8 / 388 | 8 / 388 |
| Shared (archivos/líneas) | 0 / 0 | 5 / 144 |
| Excepciones legacy de imports | 72 | 72 |
| Aristas cíclicas del ledger | 4 (2 ciclos) | 0 |
| Colaboraciones públicas explícitas del ledger | 0 | 0 |

Método: blobs de Git bajo `Arquitectura.Client/src`, extensiones `.ts/.tsx`, excluyendo `src/test/` y archivos `*.test.ts(x)` y `*.spec.ts(x)`. Contar líneas físicas, incluida línea en blanco, sin duplicar la última por salto terminal. Para repetir, desde raíz del repo con Node ya instalado (cambiar SHA en el argumento; no modifica el checkout):

```bash
node - 7d2c44aab793509cc3ecfc33e787dfb4ef3028f5 <<'NODE'
const { execFileSync } = require('node:child_process')
const sha = process.argv[2]
const git = (...args) => execFileSync('git', args, { encoding: 'utf8' })
const paths = git('ls-tree', '-rz', '--name-only', sha, '--', 'Arquitectura.Client/src')
  .split('\0').filter(p => /\.tsx?$/.test(p) && !p.includes('/src/test/')
    && !/\.(test|spec)\.tsx?$/.test(p))
const rows = paths.map(p => {
  const blob = git('show', sha + ':' + p)
  return [p, blob ? blob.split(/\r?\n/).length - Number(blob.endsWith('\n')) : 0]
})
const group = prefix => rows.filter(([p]) => p.startsWith('Arquitectura.Client/src/' + prefix))
const count = r => [r.length, r.reduce((sum, [, n]) => sum + n, 0)]
const tsx = group('components/').filter(([p]) => p.endsWith('.tsx'))
  .map(([, n]) => n).sort((a, b) => a - b)
console.log('all', count(rows), 'components', count(group('components/')))
console.log('tsx', tsx.length, 'median', (tsx[Math.floor((tsx.length - 1) / 2)]
  + tsx[Math.ceil((tsx.length - 1) / 2)]) / 2, '<=100', tsx.filter(n => n <= 100).length,
  '>200', tsx.filter(n => n > 200).length)
for (const p of ['components/data-grid/', 'components/ui/', 'components/common/', 'services/', 'shared/'])
  console.log(p, count(group(p)))
```

El ledger está en `Arquitectura.Client/src/test/frontendArchitectureBaseline.ts`: contar entradas exactas de `legacyEdges`, `legacyCycles` y `publicCollaborations` por SHA. La prueba AST/resolver impide nuevos ciclos e imports prohibidos; las 72 excepciones estrechas permanecen visibles como deuda, no se declara una estructura modular completamente migrada. La comparación Git completa entre estos SHAs contiene 83 archivos: 77 bajo src, 2 E2E y 4 documentos ODD; no hay cambios de manifiesto/lockfile, workflow, SQL o backend.

La extracción mueve código; el aumento de líneas refleja validación, separación de responsabilidades y guardas. No es una métrica de calidad ni objetivo LOC. Los bytes de cálculos, idioma, transición o presentación trasladados no cuentan como duplicación eliminada.

## CI, evidencias y límites
Candidato exacto #275: 6 workflows y 17/17 checks exitosos, incluido GitGuardian. Master final: 6/6 workflows exitosos; 15 jobs verdes y un `dependency-review` omitido por su condición existente de evento (se ejecutó con éxito en la PR). Los logs verifican 373 Vitest en 47 archivos, 47 Playwright reales en Chromium, 1.446 backend ordinarios + 51 casos gated (mismo número que la partida), 12 SQL/Redis y 33 AuthLive, sin fallos en estos dos carriles; Grid benchmark ejecuta otros 6 tests por cada tamaño. Cobertura combinada `10594/11545` (91,76 %, igual a la partida); candidato `10607/11545` (91,88 %). No se rebajó el floor 82 % ni los floors por módulo; el gate negativo sigue rechazando XML inválidos y live omitidos. No se modifica el código ni los casos de prueba backend entre ambos SHAs; el pequeño diferencial de cobertura del candidato no prueba una mejora funcional de cobertura.

| Workflow | Partida | Candidato final | Master final |
|---|---|---|---|
| Build | [52055153955](https://github.com/sergteje/Arquitectura/actions/runs/52055153955) | [52077908592](https://github.com/sergteje/Arquitectura/actions/runs/52077908592) | [52079143886](https://github.com/sergteje/Arquitectura/actions/runs/52079143886) |
| Integration | [52055153948](https://github.com/sergteje/Arquitectura/actions/runs/52055153948) | [52077908589](https://github.com/sergteje/Arquitectura/actions/runs/52077908589) | [52079143890](https://github.com/sergteje/Arquitectura/actions/runs/52079143890) |
| Auth lifecycle | [52055154025](https://github.com/sergteje/Arquitectura/actions/runs/52055154025) | [52077908620](https://github.com/sergteje/Arquitectura/actions/runs/52077908620) | [52079143899](https://github.com/sergteje/Arquitectura/actions/runs/52079143899) |
| Deployment smoke | [52055153956](https://github.com/sergteje/Arquitectura/actions/runs/52055153956) | [52077908614](https://github.com/sergteje/Arquitectura/actions/runs/52077908614) | [52079143893](https://github.com/sergteje/Arquitectura/actions/runs/52079143893) |
| Dependency security | [52055153949](https://github.com/sergteje/Arquitectura/actions/runs/52055153949) | [52077908627](https://github.com/sergteje/Arquitectura/actions/runs/52077908627) | [52079143909](https://github.com/sergteje/Arquitectura/actions/runs/52079143909) |
| Grid benchmark | [52055153962](https://github.com/sergteje/Arquitectura/actions/runs/52055153962) | [52077908600](https://github.com/sergteje/Arquitectura/actions/runs/52077908600) | [52079143885](https://github.com/sergteje/Arquitectura/actions/runs/52079143885) |

Logs exactos: [Build frontend 161031482429](https://github.com/sergteje/Arquitectura/actions/runs/52079143886/job/161031482429), [Build backend 161031482080](https://github.com/sergteje/Arquitectura/actions/runs/52079143886/job/161031482080), [Integration 161031956340](https://github.com/sergteje/Arquitectura/actions/runs/52079143890/job/161031956340). La partida tenía 310 Vitest / 40 archivos y 46 Playwright; se añaden 63 Vitest, 7 archivos de pruebas y 1 Playwright a la suite que sigue recorriendo las áreas existentes.
- Ejecución real con Chromium/SQL/Redis/AuthLive, no grabación simulada: autenticación/recovery, empresa y permisos, navegación móvil/es-en, ajustes/contexto/series, maestro-detalle/dirty, trazas, workflow y auditoría, import/export XLSX/CSV, PDF/jobs, notificaciones, grid/agrupación/selección/vistas y rowversion. No cambio de gates ni nuevos skips deliberados.
- SQL Grid benchmark comprueba fixtures de 100.000/250.000, cada uno 6 tests y capturas `Measure.sql` con planes/reads/CPU/elapsed. Partida: [100k](https://github.com/sergteje/Arquitectura/actions/runs/52055153962/artifacts/17954002195) y [250k](https://github.com/sergteje/Arquitectura/actions/runs/52055153962/artifacts/17954421496); master: [100k](https://github.com/sergteje/Arquitectura/actions/runs/52079143885/artifacts/17964196022) y [250k](https://github.com/sergteje/Arquitectura/actions/runs/52079143885/artifacts/17963078825). Ambos tamaños pasan 6/6 tanto en partida como en master. Los ZIP son publicados por CI y contienen `grid-benchmark.log`; el acceso disponible para esta revisión devuelve metadatos/huella, no los ZIP binarios, por lo que no se cotejan números de reads/planes/elapsed SQL en este informe. La comparación reproducible de esos datos queda disponible a partir de los artefactos, con el mismo script/fixture y sin cambios SQL. No inferir rendimiento en navegador o SLO de producción a partir de SQL ni de la duración total de los tests; si se necesita comparar coste browser, medir las mismas acciones/fixture/viewport/browser antes/después con la herramienta ya disponible y conservar trazas.

## Siguiente ola visual (#267)
Capturas de referencia desde el SHA final de implementación, mediante los Playwright existentes con backend SQL/Redis desechable y fixtures reales; sin nueva dependencia, sin vídeo intermedio.
- Usar chromium/viewport definido (1440×900 escritorio, 768×1024 tablet, 390×844 móvil, 1x), es-ES y en-US, claro/oscuro; misma versión de navegador, fixture, reloj de prueba cuando sea posible, fuentes y datos para antes/después. Capturar únicamente tras estados/elementos visibles y carga finalizada (no sleeps arbitrarios); excluir secretos y datos sensibles/personalizados.
- Mantener listado reproducible de rutas/acciones y PNGs: login/recovery, shell escritorio+móvil, sidebar y cambio empresa, pronósticos/DataGrid (overview, filtros, densidad, columnas, vista, export), solicitud maestro-detalle y formulario con errores/line pricing, workflow/historial/auditoría, contexto/administración/roles, series/ajustes, import preview, trabajos/PDF, notificaciones/dashboard; estados vacío/cargando/error, foco/teclado de botones y diálogos.
- Guardar capturas por SHA/theme/locale/viewport/escenario en artefactos CI; validar visualmente jerarquía, espacio, tipografía y contraste, consistencia de formularios/tablas/dialogs, navegación responsive, traducciones y accesibilidad sin cambiar autoridad backend.
- Reutilizar Tailwind y shadcn/Radix existentes, personalizarlos para una identidad reconocible. No adoptar componentes/paquetes adicionales automáticamente. El final de #267 tendrá un solo vídeo íntegro, a ritmo lento, con todas las funcionalidades reales. Ningún vídeo antes de esa aceptación.
