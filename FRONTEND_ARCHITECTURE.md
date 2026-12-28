# FRONTEND_ARCHITECTURE — Arquitectura

> **Estado:** guía de arquitectura objetivo de LAB3 ([#231](https://github.com/sergteje/Arquitectura/issues/231), [FE-00A/B/C/E #241](https://github.com/sergteje/Arquitectura/issues/241)), aprobada el 27/12/2026 y contrastada con la implementación real de `Arquitectura.Client` en `master` `f4a6a99065474bd47e3b6c7a0e8fb97044fd6c4f`. No representa una reestructuración ya implantada. La arquitectura backend permanece en [ARCHITECTURE.md](ARCHITECTURE.md); [AGENTS.md](AGENTS.md) enlaza esta guía.

## 1. Propósito y principios

El frontend sigue la filosofía del backend: **monolito modular, Vertical Slice Architecture (VSA), responsabilidades cohesionadas, encapsulación, SOLID, DRY, KISS y composición**. Una pantalla nueva debe centrarse en su caso de uso y reutilizar las capacidades transversales que ya están probadas. No se replica la arquitectura .NET capa por capa en TypeScript.

- Una aplicación React desplegable, un cliente web y una API; no microfrontends.
- Módulos funcionales con APIs públicas explícitas y casos de uso verticales.
- Dependencias unidireccionales y comprobables, sin ciclos ni acceso a detalles privados ajenos.
- Reutilización por necesidad real; evitar tanto componentes gigantes como fragmentación artificial.
- El servidor sigue siendo autoridad sobre reglas de negocio, permisos, concurrencia, transacciones y validación definitiva.
- Arquitectura es un laboratorio para el futuro ERP (nombre aún pendiente). No implementar ventas, compras, facturación, contabilidad ni otros módulos ERP en LAB3. Datos ficticios, solo desarrollo y CI. No incorporar una dependencia nueva sin comunicar previamente su necesidad, versión, licencia y dependencias.

## 2. Estado actual verificado

El cliente se encuentra en `Arquitectura.Client`. Usa React 19, TypeScript, Vite, React Router, TanStack Query, TanStack Table y Virtual, Zustand, React Hook Form, Zod, Tailwind, shadcn/Radix, SignalR, Vitest y Playwright. Las versiones concretas se consultan en `package.json` y `package-lock.json`; no se duplican aquí.

```text
Arquitectura.Client/src/
├── main.tsx                   # Providers de tema y sesión/query
├── App.tsx                    # Router, shell, guarda de navegación, composición
├── pages/                     # Login, WeatherList, WeatherForm
├── components/
│   ├── auth/
│   ├── common/
│   ├── data-grid/
│   ├── jobs/
│   ├── notifications/
│   ├── organizations/
│   ├── requests/
│   ├── ui/
│   ├── weather/
│   └── workspace/
├── services/                  # APIs y contratos/decodificadores
├── lib/                       # ProblemDetails, localización, utilidades
├── stores/authStore.ts
└── test/
```

La estructura agrupa ya muchos componentes por funcionalidad, pero parte de la implementación está repartida entre `pages`, `components`, `services` y `lib`. Hay mecanismos reutilizables valiosos: `SessionQueryProvider`, `OrganizationScope`, `runInOrganization`, `useOrganizationQuery`, las primitivas UI, `RemoteRecordLookup`, `useFormLeaveGuard`, el motor DataGrid y sus adapters. LAB3 parte de ellos, no los reemplaza por un framework propio.

Referencia de partida: #235 está integrada. En este master las 18 referencias directas de ResulTus estaban al día, su CI fue 7/7 y la cobertura combinada 91,24%. Las versiones se consultan en [Directory.Packages.props](Directory.Packages.props), no en una cifra mantenida a mano. El frontend no ha sido migrado aún a la estructura objetivo.

### Navegación FE-NAV (#240)

La evolución de navegación usa el router de datos existente y un registry tipado de destinos. Inicio (`/`) es neutral; Pronósticos (`/laboratory/weather`) queda global y autenticado; el selector y aceptación de invitación se pueden usar en `/organizations`; las páginas empresariales están bajo `/organizations/:organizationId` y se agrupan por operaciones, administración y seguimiento. Solo se monta el destino activo y autorizado; los favoritos guardan identificadores de navegación, no datos del módulo. No se crean áreas ficticias del ERP.

El identificador de empresa en la URL es una intención, nunca una autorización: se exige BIGINT canónico, pertenencia vigente y resolución fresca de permisos, antes de montar el scope y su outlet. Dentro de la misma empresa se conserva el lease y QueryClient existente; cambiar de empresa o salir de scope desmonta el contenido, invalida el lease anterior y rechaza resultados tardíos. Un rechazo no se reactiva automáticamente al recuperar una pertenencia. El servidor sigue siendo autoridad.

El shell mantiene una sola guarda de edición para navegación de router, Back/Forward y formularios sucios; los diálogos locales usan la guarda manual existente. Los enlaces a solicitudes contienen únicamente el identificador canónico, incluidos Ctrl/Cmd+K y desgloses de indicadores. En la primera apertura sin sesión se puede conservar una única intención interna reconocida en memoria hasta autenticar y verificar el destino, nunca tokens, datos, persistencia de auth ni selección heredada de otra cuenta. Registro, logout o reemplazo de cuenta vuelven a Inicio.

FE-00D (#245) ya ejecuta la comprobación de dependencias y ciclos con el parser/resolutor TypeScript en Vitest. FE-NAV retira las excepciones exactas extinguidas por la nueva composición, sin añadir permisos globales.

La línea base FE-00A que sigue es histórica: refleja el estado de referencia previo a FE-NAV, no una comparación artificial de esta implementación. Las referencias a la ausencia de guard y las rutas antiguas pertenecen a ese commit de partida.

### Línea base FE-00A

Medición de los ficheros `.ts`/`.tsx` de `Arquitectura.Client/src` en el commit indicado (se excluyen `src/test` y `*.test.ts[x]`; líneas físicas, no LOC lógico):

| Métrica | Valor |
|---|---:|
| Ficheros de aplicación | 181 |
| Líneas físicas de aplicación | 17.417 |
| `.tsx` dentro de `components/` | 82 |
| Mediana de líneas de estos `.tsx` | 73 |
| Componentes `.tsx` con ≤100 / >200 líneas | 54 / 7 |
| DataGrid, ficheros / líneas | 89 / 8.302 |
| Ficheros en `components/ui` / `components/common` | 13 / 8 |
| `useDataGrid.ts` / `OrganizationAdmin.tsx` | 873 / 332 líneas |

Las cifras de #231 (39a77d8) quedan como referencia histórica. Este tamaño no es un objetivo de reducción por sí solo: interesa la responsabilidad, testabilidad y reutilización real.

- En el commit de referencia, `App.tsx` concentraba dos rutas: `/login` y `/*` protegido. La sección de organización y Pronósticos se componen en un `WorkspaceShell` global; bajo `OrganizationWorkspace` hay otro shell compacto con destinos por permisos. Son estados de selección locales, no rutas independientes. FE-NAV (#240) evolucionará esta composición existente.
- `tsconfig.json`, `vite.config.ts` y `vitest.config.ts` resuelven `@/` a `src/`. ESLint plano usa `typescript-eslint`, reglas de hooks y react-refresh. No hay un guard específico de dependencias de módulos.
- Inventario textual preliminar de imports/exports locales (alias, relativos y literales): 726 aristas TS/TSX distintas resueltas; la única ruta no TS/TSX detectada fue `./index.css` de `main.tsx`. Dos componentes fuertemente conexos de dos archivos (dependencias de tipo en una dirección): `uiText.ts` ↔ `uiText.en.ts` y `linePricing.ts` ↔ `labRequestsApi.ts`. Es deuda estructural de tipos, no prueba de ciclo de ejecución. La medición es diagnóstica, no un parser ni un gate de CI; FE-00D utilizará el resolutor TypeScript. No se diagnostica ausencia global de ciclos dinámicos a partir de esta búsqueda.


### LAB5: catálogo de componentes

La **Suite de componentes** (`/laboratory/components`, menú Laboratorio) es una ruta global autenticada, sin empresa ni datos de negocio. Vive en `modules/laboratory/features/component-suite` y consume las mismas primitivas que la aplicación, no una copia de ellas. Los ejemplos son ficticios, deterministas y locales; pueden simular carga, error y vacío, pero no hacen peticiones de ejemplo ni guardan datos. Tema e idioma son los globales del shell. DataGrid conserva su laboratorio propio; no se importa en Suite.

Al añadir una primitiva o componente transversal reutilizable, actualizar la sección de Suite que demuestra su API real, incluir estados aplicables (normal, deshabilitado, pendiente, error, vacío, éxito), comprobar ES/EN, claro/oscuro, teclado y viewport estrecho. No catalogar componentes privados de dominio por defecto, no extraer abstracciones sólo para una demo y no crear un framework de registro. Los ejemplos compuestos nuevos deben reutilizar componentes existentes; los datos de muestra no pueden convertirse en lógica de negocio.

## 3. Organización modular objetivo

Se propone evolucionar progresivamente hacia esta distribución (nombres orientativos, no obligación de mover todos los archivos de golpe):

```text
Arquitectura.Client/src/
├── app/
│   ├── providers/            # Tema, sesión, query client
│   ├── routing/              # Router y guards de navegación
│   └── shell/                # Composición de workspace y secciones
├── modules/
│   ├── auth/
│   ├── organizations/
│   │   ├── features/
│   │   │   ├── manage-members/
│   │   │   ├── work-context/
│   │   │   └── organization-settings/
│   │   ├── shared/           # Contratos/composición propios del módulo
│   │   └── index.ts          # Superficie pública explícita
│   ├── requests/
│   ├── notifications/
│   ├── jobs/
│   └── weather/
└── shared/
    ├── ui/                  # Primitivas visuales
    ├── components/          # Componentes transversales reales
    ├── datagrid/            # Motor, estado, contratos, renderers, adapters
    ├── forms/               # Campos y estados reutilizables
    ├── hooks/               # Mecánica transversal probada
    ├── api/                 # Transporte y ProblemDetails
    ├── security/            # Contratos técnicos de sesión/scope, no permisos de dominio
    ├── contracts/           # Tipos técnicos y Result discriminado
    └── utils/
```

Esta organización es un destino, no un árbol que deba crearse vacío. Migrar un caso de uso cuando se toque por un motivo probado, manteniendo rutas, API, tests y comportamiento del usuario. Mantener colocalización de casos de uso que evolucionan juntos. Los contratos de dominio permanecen en su módulo; `shared` no es un cajón para entidades o reglas de negocio.

### Correspondencia conceptual backend/frontend

| Backend .NET | Frontend React |
|---|---|
| `Arquitectura.Host` (composition root) | App, router, providers y shell |
| Módulo de negocio | Módulo funcional |
| Vertical Slice (Command/Query/Handler) | Feature slice: mutation/query y hook de caso de uso cuando procede |
| ResulTus y ROP | Result discriminado TypeScript para fallos esperados |
| ResulTus.Contracts / validación | Zod para validar entrada y contratos; servidor autoridad definitiva |
| DTO y Result HTTP RFC 9457 | Contrato TypeScript, decoder y ProblemDetails |
| RBAC y alcance organizativo | Guards, composición de UI, lease de scope; no autorización sustitutiva |
| BuildingBlocks | Shared técnico libre de reglas de negocio |
| xUnit / tests de arquitectura | Vitest, Playwright, ESLint y pruebas de límites |

## 4. Vertical Slice Architecture

Agrupar por caso de uso, no por tipo de archivo global. Una feature sencilla puede ser un único componente y su test; una feature compleja puede separar presentación, contrato, consulta/mutación y lógica pura.

**Ejemplo de destino**, partiendo del `OrganizationSettingsPanel.tsx` y `organizationSettingsApi.ts` actuales:

```text
modules/organizations/features/organization-settings/
├── OrganizationSettingsPanel.tsx
├── SettingsForm.tsx                 # Si tiene responsabilidad diferenciada
├── useOrganizationSettings.ts       # Consulta/mutación y coordinación de estado
├── organizationSettings.api.ts      # Operaciones del caso de uso
├── organizationSettings.schema.ts   # Decoder/validación si aporta claridad
└── OrganizationSettingsPanel.test.tsx
```

No se exige este número de archivos ni un hook por pantalla. Evitar una capa artificial `repository/service/handler` para cada componente. La lógica sin React (validación de cantidades, cálculo de precios, transiciones de selección) debe poder probarse como función pura.

## 5. Límites y dependencias

```mermaid
flowchart TD
  A[App / Shell / Providers] --> O[Organizations — API pública]
  A --> R[Requests — API pública]
  A --> I[Auth / Inbox / Jobs / Weather — API pública]
  O --> S[Shared técnico]
  R --> S
  I --> S
```

| Origen | Puede depender de | No debe depender de |
|---|---|---|
| `app` | superficies públicas de módulos y shared | detalles internos de una feature |
| módulo / feature | shared, contratos propios, API pública ajena cuando una colaboración esté justificada y documentada | internals de otro módulo/slice; composition root |
| `shared` | primitives y utilidades técnicas de shared, librerías ya aprobadas | módulos, pages, App o reglas de negocio |

- Composición preferente desde App/Shell; pasar callbacks, contratos o componentes por parámetros cuando se necesite colaboración. No resolver ciclos con barrels.
- Las APIs públicas se exportan explícitamente (no `export *` indiscriminados). Los imports dentro del mismo slice pueden ser relativos; los cruces usan alias y superficie pública acordada. Imports `type` ayudan a no crear dependencias runtime, pero siguen siendo una dependencia arquitectónica.
- `shared` puede conocer un contrato técnico de scope, no el módulo de organizaciones, RBAC de dominio ni las reglas de negocio.

**Deuda actual observada, no acusación de defecto funcional:** `OrganizationSettingsPanel.tsx` importa `ImportRequestsPanel` de `components/requests`; deberá componerse desde App/Shell o una API pública declarada. DataGrid importa `organizationScope` (por ejemplo `components/data-grid/adapters/query/gridQueryKeys.ts`, el adapter REST y los módulos de persistencia); al promover DataGrid a shared se separará el contrato técnico mínimo o se inyectará el scope, manteniendo el aislamiento. `LabRequestsGrid.tsx` utiliza `useGeneratePdfJob` de jobs; exigir una superficie pública o composición explícita sin cambiar semántica. Los dos ciclos de tipos detectados se resolverán colocalizando el contrato apropiado, no copiando tipos ni desactivando paridad de idiomas. No cortar estos imports a ciegas: primero tests de comportamiento, luego migración, sin cambiar permisos.

### Comprobación automática

FE-00D implementa las reglas verificables con TypeScript/Vitest existentes. La comprobación Vitest en entorno Node lee archivos de producción y utiliza la API del compilador TypeScript instalado (`createSourceFile` y `resolveModuleName` con las opciones de `tsconfig.json`): incluir imports, reexports e imports dinámicos literales, tanto de tipos como de valores, resolver alias/relativos y seguir barrels. Detectar imports privados entre módulos/slices de destino, dependencias de shared a módulos/app y ciclos de producción. Identificar dinámicos no resolubles y clasificarlos expresamente, sin afirmar garantías sobre código que no puede analizarse. Usar ESLint existente para restricciones simples si evita duplicar la regla; no sumar plugins ni otro workflow. El test se ejecuta en el `npm run test:run` de CI.

La implementación inicial ([FE-00D #245](https://github.com/sergteje/Arquitectura/issues/245)) está en `Arquitectura.Client/src/test/frontendArchitecture.test.ts`. El baseline del parser en master `b55ed2b` es de 181 archivos y 733 aristas distintas identificadas por origen, destino y si son de tipo o de valor. El fichero `frontendArchitectureBaseline.ts` registra 94 aristas históricas con motivo y las 4 aristas que forman los dos ciclos de tipos/valores conocidos. No autoriza cruces nuevos de carpetas. El gate falla ante nuevas infracciones, ciclos, rutas locales sin resolver, imports dinámicos no literales y excepciones obsoletas; las colaboraciones públicas entre módulos/slices requieren una arista explícita justificada. Las APIs públicas del árbol objetivo solo pueden exportar miembros nombrados propios, no ocultar imports privados ajenos mediante barrels ni importar el barrel propio desde una feature.

Una comprobación negativa deliberada debe fallar ante una infracción, y una positiva debe permitir la colaboración pública. Probar alias, relativo, import de tipo, reexport, ciclo y acceso permitido; separar aristas de tipo y valor para diagnosticar. La transición admite excepciones **exactas origen → destino y razón**, inicialmente solo las detectadas por el parser para el código histórico, no un permiso para toda una carpeta. Ningún nuevo cruce prohibido, ningún ciclo adicional; al migrar, quitar la excepción extinguida. Aplicar reglas de destino desde la primera feature migrada aunque aún no exista el árbol completo, no mover ficheros solo para superar el test. No convertir la lista de excepciones en un bypass permanente ni añadir una librería para comprobar dependencias si las herramientas actuales bastan.

## 6. Granularidad, composición y UI

**Jerarquía:** página/feature → componente de negocio → componente compuesto → primitiva UI. Extraer cuando mejora responsabilidad, reutilización, testabilidad o complejidad; no por un número de líneas. Preferir componentes controlados, composición por children/slots solo cuando sea natural, props pequeñas y tipadas. Un componente de negocio conserva sus reglas; una primitiva UI es agnóstica al negocio.

- Aprovechar `components/ui` (shadcn/Radix) y tokens existentes. No construir otra librería de botones, modales ni selects.
- `components/common` ya contiene `PageHeader`, `StatsGrid`, `RemoteRecordLookup`, `FormStatusMessage`, `ConfirmDialog`, `FormLeaveConfirmation` y `useFormLeaveGuard`. Reusar primero; consolidar después cuando exista un segundo consumidor o una necesidad transversal clara.
- Formularios: compartir `Field`/`TextField`/`SelectField`/`DateField`/`DecimalField` para etiqueta, ayuda, requerido, error, foco, accesibilidad y estados cuando sean útiles. No construir un megaformulario configurable que replique el código de los casos de uso.
- Componentes de negocio candidatos (FE-06): selector de empresa/delegación/ejercicio, moneda/cantidad exacta, editor de cabecera y líneas, historial/auditoría, acciones de estado y descarga. Demostrar con consumidores reales del laboratorio; no anticipar reglas del ERP.
- **Accesibilidad y UX:** etiquetas y aria-describedby, navegación por teclado, foco tras diálogos, no comunicar un estado solo por color, diseño responsive, loading/error/empty/disabled consistentes y sin acciones que prometan permisos no disponibles.
- **Localización:** ampliar `lib/uiText.ts` y `uiText.en.ts` (catálogo tipado). Texto visible localizado en ES/EN; códigos técnicos y IDs estables sin traducir. Intl para fecha/número de presentación; no confundir formato visible con dato persistido.

### 6.1. Normas de diseño visual empresarial — FE-RULES (#454)

Estas 25 normas son obligatorias en nuevas superficies y cambios visuales, manteniendo el estilo del
laboratorio ya aprobado. Usar primero las primitivas, Tailwind y el tema de
[`Arquitectura.Client/src/index.css`](Arquitectura.Client/src/index.css): colores semánticos
(background, foreground, card, primary, muted, accent, border, ring y estados) y radios
`--radius-sm/md/lg` (0,25/0,375/0,5 rem). Conservar los temas claro y oscuro; una excepción
visual debe responder a una necesidad real, no a una preferencia arbitraria de una pantalla.
No crear una segunda librería ni rediseñar globalmente el laboratorio por aplicar estas reglas.

#### I. Bordes redondeados y formas

1. Usar radios de borde diferenciados según el tamaño y la función del componente: aplicar los tokens de radio del tema antes de añadir otro valor.
2. Ajustar los radios de elementos interiores respecto a su contenedor exterior y al padding, para que las curvas anidadas resulten coherentes.
3. No hacer que todos los botones y etiquetas tengan forma de cápsula. Reservarla para casos semánticos en que aporte valor.
4. Mantener el mismo radio para componentes del mismo tipo y variante, evitando excepciones por pantalla.

#### II. Espaciado y márgenes

5. Priorizar la escala **4, 8, 12, 16, 24, 32, 48 px** (equivalentes en rem y utilidades Tailwind del tema: `1, 2, 3, 4, 6, 8, 12` según la escala ordinaria). Evitar valores arbitrarios; justificar excepciones por un caso real.
6. La separación dentro de un grupo debe ser menor que la separación entre grupos, para hacer visible su relación.
7. El texto y los controles no deben quedar pegados a los bordes de las tarjetas: usar padding coherente, suficiente para leer e interactuar.
8. Evitar grandes espacios en blanco sin sentido; ajustar a la densidad de una herramienta de trabajo, sin sacrificar legibilidad.

#### III. Alineación y diseño

9. Alinear estrictamente títulos, texto, iconos y botones mediante filas, columnas y líneas base coherentes.
10. Unificar tamaño y grosor de iconos del mismo nivel, así como el espaciado entre letras; variar solo cuando exista una jerarquía intencionada.
11. Distinguir niveles del menú mediante sangrías coherentes, preservando estados de navegación, foco y legibilidad.
12. No convertir todo el contenido en tarjetas iguales: usar tablas, listas, secciones, paneles o composición abierta según la función y la jerarquía.

#### IV. Tipografía y jerarquía de la información

13. Cada zona debe tener un punto de atención visual claro (título, cifra, estado o acción principal según el caso).
14. Evitar poner todo el texto en negrita; utilizar peso tipográfico intencionadamente.
15. Atenuar la información secundaria sin perder legibilidad ni contraste, también en tema oscuro y estados deshabilitados.
16. Destacar las cifras clave y unificar su alineación. Usar cifras tabulares y alineación a la derecha para comparaciones numéricas cuando proceda, sin alterar la precisión del dato.

#### V. Color y decoración

17. No usar por defecto degradados azul-violeta ni efectos de resplandor.
18. No añadir fondos de color a todos los iconos; emplear color de forma semántica y contenida.
19. Reducir las tarjetas dentro de tarjetas y los bordes repetidos. Usar separación y jerarquía antes de sumar contenedores.
20. Usar sombras suaves y naturales para expresar elevación, evitando sombras pesadas y decoración innecesaria.
21. Nunca distinguir estados únicamente por el color. Complementar con texto, icono o patrón y semántica accesible; verificar contraste de texto, controles, estados y foco.

#### VI. Identidad del producto

22. Evitar plantillas genéricas de landing o páginas de inicio todas iguales. Priorizar navegación, información y acciones propias de una aplicación de gestión.
23. Decidir el estilo según el uso del producto: operaciones ERP, formularios, tablas y flujos intensivos requieren densidad útil, legibilidad, consistencia y orientación al trabajo.
24. Usar contenido y funcionalidades reales. No inventar KPI, acciones, menús ni módulos inexistentes; los datos sintéticos legítimos de fixtures y demos se identifican como tales y deben ejercitar capacidades reales, no simular funcionalidad inexistente.
25. Mantener coherencia de marca, tipografía e interacción entre módulos, navegaciones, estados y dispositivos. Reusar componentes y patrones aceptados; no introducir estilos inconexos por cada feature.

La estética no sustituye la funcionalidad, los permisos, la exactitud de los datos ni la accesibilidad:
los controles deben conservar etiquetas, estados, foco visible, teclado y comportamiento real.
La aceptación de estas reglas se comprueba en un navegador mediante el
[gate visual obligatorio de la sección 11.1](#111-gate-visual-obligatorio--fe-rules-454).

## 7. Estado, consultas, hooks y formularios

| Necesidad | Solución por defecto |
|---|---|
| Estado de una interacción local | Estado React local |
| Datos del servidor, cache y refetch | TanStack Query |
| Estado global de sesión/cliente justificado | Zustand `authStore` y proveedores actuales |
| Estado lógico reutilizable | Funciones puras primero; hook si coordina React |
| Formulario y validación de entrada | React Hook Form/Zod cuando reduzcan código y mantengan semántica |

**Patrón actual que hay que conservar:** `SessionQueryProvider` crea el QueryClient por `sessionEpoch`; al cambiar sesión cancela y limpia la caché. `organizationQueryKey` incluye sesión, usuario, organización, revisión, permisos y locale. `runInOrganization` combina señales de cancelación, valida scope antes/después, invalida grants obsoletos y evita mostrar errores de otra organización. `useOrganizationQuery` usa esa mecánica. No crear un segundo query client ni rebajar esa clave a `['resource', organizationId]`.

**Ejemplo existente:** `useOrganizationQuery(['work-context'], ...)` en `WorkContextPanel.tsx` es una operación scoped. La extracción de hooks debe reutilizar esta frontera. `useScopedAction` ya existe privado en `OrganizationAdmin.tsx`; estudiar su extracción antes de reinventarlo.

`SettingsForm` en `OrganizationSettingsPanel.tsx` evita doble submit con `AbortController`/ref, controla scope y descarta resultados tardíos. Un piloto puede compartir esa mecánica con otro formulario, manteniendo su payload, version, estado de error y regla de guardado local. No generalizar a ciegas todas las operaciones asíncronas: el import, aprobación y edición tienen idempotencia, respuestas inciertas y efectos distintos.

No duplicar caché de TanStack Query en Zustand. Preferir invalidación exacta; si se necesitan todas las variantes de idioma, preservar los otros elementos del scope como hace `scopeGridFilters`. Probar dos envíos en el mismo tick, cambio de organización, revocación, unmount, transporte que ignora AbortSignal, resultado tardío y limpieza de Blob. Los formularios conservan dirty guard, versionado/CAS, idempotencia, errores por campo y los recibos de operaciones inciertas.

## 8. Transporte, Result y contratos

`services/organizationsApi.ts` define `OrganizationResult<T>` como unión discriminada y `organizationSuccess`/`organizationFailure`. Sus funciones `requestSessionResult` y `requestSessionBlob` devuelven fallos HTTP/validación esperados como datos. `lib/problem.ts` resuelve mensajes visibles. Evolucionar la mecánica existente para JSON, Blob, ProblemDetails RFC 9457, sesión, validación de entradas/salidas y cancelación, sin perder inyección de adapters ni introducir otro contrato Result incompatible.

```typescript
// Ejemplo conceptual sobre el contrato existente: éxito o fallo explícito.
const result = await load(signal)
if (!result.ok) {
  // Mostrar el error estable en la pantalla actual; no tratarlo como éxito.
  return result
}
return organizationSuccess(normalize(result.value))
```

Los errores esperados no se lanzan como excepción para decidir reglas de negocio. Cancelación, fallo de red y errores inesperados tienen tratamiento técnico explícito; no convertirlos mecánicamente en fallo de validación. Un `if` que discrimina una unión es correcto; no imponer un ROP de TypeScript artificial si empeora la lectura. Validar `unknown` en la frontera con decoders pequeños o Zod existente donde beneficie; evitar `as SomeDto` para saltarse validación. Conservar código de error y estado HTTP; no acoplar la lógica a textos localizados.

**Precisión:** `parsePositiveBigintText` valida el SQL BIGINT positivo canónico y `OrganizationId` es string tipado. IDs grandes y cantidades/importes exactos mantienen string/BigInt según contrato (incluidos cálculos, comparaciones y exportaciones). `Number` sí puede usarse para valores acotados, como tamaño de página 10–100; no para cantidades o IDs exactos.

**Seguridad:** las guards frontend y lease de `OrganizationScope` mejoran UX, pero jamás autorizan en nombre del servidor. No guardar datos de otra empresa al cambiar scope, no aceptar filas de importación inventadas por cliente, no registrar credenciales ni datos sensibles. Mantener separación entre fallo de RBAC y denegación de negocio específica (por ejemplo separación de funciones), evitando invalidar una sesión por un fallo esperado que no implica revocación.

## 9. DataGrid como capacidad transversal

Preservar `components/data-grid` (motor, estado, context/provider, tipos y adapters). Ya se usa en varios módulos; debe seguir siendo un componente técnico configurable, no incorporar reglas de Weather, solicitudes o trabajos. Las columnas, comandos de negocio, tipos de filtro y callbacks se declaran en el consumidor adecuado. No recrear el motor ni sustituir virtualización.

- Revisar `core/useDataGrid.ts` y extraer transiciones puras en torno a `core/state.ts`: query, filtros, agrupación, paging, selección, preferencias. Mantener comportamiento remoto/local, selección por ID estable y allMatching.
- Conservar los adapters `adapters/rest/dataTableRestAdapter.ts` y `adapters/query/gridQueryKeys.ts`, inyección y separación de datos/sesión; aplicar abstracciones de transporte solo después de comprobar el contrato.
- Validar estado y carreras de persistencia, respuestas obsoletas, maestros-detalle, agrupación, columnas fijas, filtros AND/OR y exportaciones exactas CSV/XLSX. No disminuir accesibilidad, virtualización o rendimiento.
- Usar benchmark existente y pruebas E2E; memoización, carga diferida y subdivisión de componentes solo cuando sean útiles y medibles. No optimizar por LOC a ciegas.

## 10. App Shell y navegación empresarial — FE-NAV

[FE-NAV #240](https://github.com/sergteje/Arquitectura/issues/240) es la primera entrega visual tras FE-00 y sus guardas. El propósito es que el laboratorio tenga navegación propia de una aplicación empresarial, no que aparezcan módulos ERP todavía inexistentes. Pronósticos mantiene su CRUD/DataGrid, pero deja de ser la superficie desde la que se percibe todo el laboratorio.

### Composición y destinos

- App/Shell persistente tras autenticar: barra lateral agrupada y plegable en escritorio, menú móvil accesible (foco, teclado, Escape y restauración del foco), cabecera con organización/scope verificado, usuario/sesión, título y breadcrumbs por ruta. Tema claro/oscuro y ES/EN, reutilizando componentes Radix/shadcn y tokens actuales.
- Una única fuente tipada para metadatos de navegación (identificador, labelKey, ruta y predicado de permisos existente). App compone superficies públicas de módulos; no generar un framework de navegación ni un segundo árbol independiente de menú/rutas.
- React Router con destinos reales, rutas directas, recarga y atrás/adelante. La página Inicio es neutra y muestra accesos autorizados; no inventa KPI, ni sustituye el Dashboard real. Los nombres/path definitivos se contrastarán con los contratos existentes de cada pantalla.

| Grupo | Destinos existentes a organizar |
|---|---|
| Inicio | Resumen y accesos autorizados |
| Operaciones | Solicitudes, importaciones |
| Administración | Organizaciones, usuarios/roles/invitaciones, contexto de trabajo, configuración, series |
| Seguimiento | Dashboard, trabajos, notificaciones, auditoría |
| Laboratorio | Pronósticos |

Cada entrada corresponde a una funcionalidad existente y conserva su permiso real. Por ejemplo, el shell actual muestra solicitudes si hay lectura amplia/propia o gestión de campos personalizados; importaciones, dashboard, auditoría, trabajos y notificaciones usan sus funciones `can…` actuales; configuración/series exigen gestión de roles, y administración de roles y miembros utiliza sus grants específicos. El menú no introduce grants. Como propuesta de rutas iniciales, `/` es Inicio autenticado neutro (sin auto-scope ni consultas de módulos), `/laboratory/weather` aloja Pronósticos global autenticado fuera de `OrganizationScopeBoundary`, `/organizations` ofrece selección/invitaciones y `/organizations/:orgId` el resumen solo después de comprobar membership y establecer el scope mediante la selección verificada existente (no auto-seleccionar por URL). La administración se muestra con `organizations.roles.manage` o `organizations.members.manage`, manteniendo sus gates internos; el contexto de trabajo se ofrece con membership verificada sin inventar un grant adicional. Estas rutas son contrato objetivo de FE-NAV, no rutas implantadas. No crear entradas vacías de compras, ventas, stock, contabilidad ni otros módulos del futuro ERP.

### Navegación, scope y estado

El shell actual monta sus secciones una vez y las muestra/oculta; el nuevo shell **solo monta el destino activo y autorizado**, no deja otras áreas en DOM oculto ni ejecutando sus consultas o efectos. Los providers transversales necesarios (sesión/tema/scope, y notificaciones del shell con permiso explícito) se mantienen independientes de las pantallas. Conservar persistencia explícita de grids, preferencias y estado de edición cuando proceda mediante mecanismos existentes y el guard de salida; no retener una pantalla oculta como sustituto de persistencia ni perder datos de un editor o escritura por una navegación imprevista. El estado activo sigue a la ruta (incluido histórico) y no a una selección opaca duplicada. Reaprovechar favoritos y búsqueda de solicitudes Ctrl+K en contexto autorizado; filtrarlos tras cambio de usuario/grants/scope, sin hacer visibles permisos obsoletos. La navegación a la solicitud desde el Dashboard o búsqueda conserva su destino y abre el registro únicamente tras pasar los guards.

El servidor conserva la autoridad. Un deep link no autorizado se deniega o lleva a Inicio sin montar el área, solicitar datos ni filtrar títulos/datos de otra empresa. Selección de organización y lease siguen validados por `OrganizationScopeBoundary` y mecanismos actuales: no aceptar una organización por venir en URL o localStorage. En recarga la SPA dispone de fallback a `index.html` en la configuración existente de nginx y Caddy, pero **las credenciales viven en memoria y la recarga exige iniciar sesión**; no introducir persistencia de credenciales para facilitar deep links. Tras identificar usuario/organización y rehacer guards, solo restaurar destinos internos verificados si procede; mientras falta scope, mostrar selección/estado sin contenido protegido.

Reutilizar `useFormLeaveGuard` (bloqueo de React Router, beforeunload y acciones de salida). El menú, breadcrumbs, navegación atrás/adelante, búsqueda y cambio de organización no eluden el guard; durante guardado no descartar una escritura en vuelo. Las salidas forzosas de seguridad tienen prioridad: revocar/grants obsoletos no dejan DOM, caches ni acciones de la empresa anterior aunque exista un editor sucio. Mantener el aislamiento sesión/usuario/organización/revisión/permisos/locale, abortar pendientes y descartar respuestas tardías.

### Aceptación FE-NAV

- Vitest para registro tipado, filtrado de permisos, guarda de ruta y deep links permitidos/denegados; verificar que nunca monta una pantalla no autorizada o inactiva. Prueba negativa: un destino autorizado pero inactivo no tiene DOM ni inicia consultas/efectos; navegar al destino activo monta una sola pantalla y al volver conserva el estado explícitamente persistido o protegido por el dirty guard. Probar scope ausente, cambio de organización/sesión, revocación y favoritos filtrados.
- Playwright real para acceso desde Inicio, menú escritorio plegado y móvil, foco/teclado, recarga (incluida la seguridad de autenticación), acceso directo, atrás/adelante, guard de formularios sucios y guardado, idioma/tema, usuario sin permisos y los módulos de las olas previas. Mantener edición, grid, filtros, selección, import/export y permisos. Sin rebajar gates ni nuevas dependencias, sin cambios de contrato o SQL. Demostración visual tras aceptación.

## 11. Testing y criterios de aceptación

- Vitest para lógica pura, decoders, hooks y componentes, incluyendo errores/empty/loading, teclado/foco y límites arquitectónicos. Mantener tests actuales y añadir regresión por cambio concreto.
- Playwright para flujos completos con datos ficticios: sesión/roles, cambios de organización, scope y permisos, dirty guard, solicitudes, import/export, documentos, jobs, dashboard y DataGrid. No reemplazar pruebas reales por mocks solo para pasar CI.
- Mantener todos los gates existentes: `npm ci`, `npm run lint`, `npm run test:run`, `npm run build`, pruebas E2E/integración, seguridad, benchmark y cobertura. Aceptación por CI exacta del SHA, no por versión de PR anterior. No rebajar mínimos ni esconder warnings.
- Comparar duplicación, complejidad y legibilidad contra base FE-00A, no imponer límites de líneas ni perseguir un porcentaje de reutilización artificial. Verificar al menos dos consumidores cuando se proclame un componente reutilizable.
- No cambiar API/contrato JSON, seguridad, reglas de negocio o comportamiento de primera/segunda ola durante la reorganización; documentar una excepción solo con justificación y pruebas.

### 11.1. Gate visual obligatorio — FE-RULES (#454)

Antes de declarar terminado un cambio de UI, abrir la aplicación en un navegador real
(Playwright/Chromium o sesión local) sobre el candidato exacto, ejecutar sus interacciones reales
con fixtures ficticios seguros y revisar capturas representativas de escritorio, tableta y móvil.
Los tamaños orientativos son **1440×900, 768×1024 y 390×844**, adaptados a los breakpoints del caso
de uso; no basta con reducir una captura de escritorio. Los grids densos pueden conservar scroll
interno intencional, pero no provocar overflow horizontal global de la página.

Revisar individualmente los siguientes aspectos en cada dispositivo:

| Aspecto | Comprobación visual y funcional |
|---|---|
| Bordes y formas | Radios coherentes por componente y en elementos anidados; cápsulas justificadas. |
| Espaciado | Escala, padding, agrupación y ausencia de huecos arbitrarios. |
| Alineación | Títulos, texto, iconos, botones, cifras y niveles de menú. |
| Punto de atención | Jerarquía, peso tipográfico, legibilidad y acción principal clara. |
| Decoración | Número de contenedores, bordes, fondos, sombras y ausencia de efectos gratuitos. |
| Densidad de información | Datos útiles, agrupación, espacio de interacción y contenido sin saturación. |
| Color y contraste | Tokens semánticos, estados no dependientes solo del color, contraste en ambos temas cuando corresponda. |
| Adaptación | Reflow, ausencia de recortes u overflow global, scroll interno intencional; controles táctiles y overlays utilizables. |
| Identidad | Coherencia con el producto empresarial y con los componentes ya aceptados; contenido real. |
| Accesibilidad | Etiquetas y nombres accesibles, foco visible y restaurado, orden de tabulación, teclado y estados comprensibles. |

Capturar los estados afectados según el caso: normal, loading, empty, error/validación,
disabled/sin permiso, foco/selección y overlays abiertos, con tema claro/oscuro e idioma ES/EN
cuando sean relevantes. No es necesario producir todas las combinaciones cartesianas si no
aportan evidencia; justificar las no aplicables y comprobar las relevantes con interacciones y
capturas legibles, sin saltarse un dispositivo.

Si hay un problema, **corregirlo y volver a capturar y revisar** las superficies/estados afectados.
No vale revisar exclusivamente código, tests o una CI verde y declarar que el resultado visual
está terminado. Conservar evidencia de capturas reales y enlazarla en la PR cuando proceda,
identificando SHA exacto, ruta/escenario, viewport, estado y resultado de la revisión. Proteger
privacidad: no capturar ni publicar credenciales, tokens, PII o datos reales sensibles; usar
fixtures ficticios etiquetados. Cumplir estas comprobaciones no equivale por sí solo a una
certificación de accesibilidad.

Un cambio documental sin modificación de UI no exige revisar ni rediseñar toda la aplicación.
Las siguientes entregas visuales sí quedan sujetas a este gate además de los tests y CI existentes.

## 12. Convenciones y documentación

[ARCHITECTURE.md](ARCHITECTURE.md) permanece como referencia de backend y visión conjunta y enlaza esta guía raíz. Las versiones de ResulTus se consultan en [Directory.Packages.props](Directory.Packages.props), sin duplicarlas en documentos. [AGENTS.md](AGENTS.md) enlaza esta guía como lectura obligatoria para desarrollos frontend. Un `Arquitectura.Client/AGENTS.md` solo se añade si aporta reglas específicas no duplicadas (no es necesario en FE-00). Registrar ADR cuando una decisión importante tenga alternativas, no un ADR nuevo por cada componente.

- Nombre de componentes visuales PascalCase; hooks `use...`, funciones/utilidades con intención explícita; evitar nombres genéricos `Utils`, `Helpers`, `Manager`, `CommonService` para responsabilidades distintas.
- Tipos de frontera y exports explícitos, imports privados prohibidos, sin barrels circulares. No crear alias o carpetas globales únicamente para estética del árbol.
- Cada issue define propósito, alcance, casos de aceptación y no alcance; PRs vinculadas `Closes #issue`, pruebas, CI exacta, evidencia de cambios y conservación de ramas. Documentar estado actual frente a objetivo; no llamar «implantado» a un diseño pendiente.

## 13. Hoja de ruta LAB3 — issue #231

| Etapa | Entregable |
|---|---|
| FE-00A | Inventario real y métricas de base sobre master actual |
| FE-00B | Diseño de módulos/slices, contratos y dependencias |
| FE-00C | FRONTEND_ARCHITECTURE.md definitivo con ejemplos reales |
| FE-00D | Guardas automáticas con pruebas negativa/positiva |
| FE-00E | Referencias en ARCHITECTURE.md y AGENTS.md |
| FE-NAV | Shell/menu empresarial, rutas y guards reales (#240) |
| FE-01 | Contratos y transporte compartido, decoders y RFC 9457 |
| FE-02 | Hooks scoped, query keys, cancelación, operaciones y blobs |
| FE-03 | Campos, formularios, componentes UI, accesibilidad e idiomas |
| FE-04 | Organización modular/slices y responsabilidades |
| FE-05 | DataGrid engine, estado puro y adaptadores |
| FE-06 | Componentes de negocio reutilizables con consumidores reales |
| FE-07 | Aceptación, métricas comparadas, seguridad, rendimiento, E2E |

Primero FE-00 completo; después FE-NAV (#240) como primera entrega visual. FE-01 y FE-03 pueden ir en paralelo si no interfieren en el shell. FE-02 se apoya en el transporte, FE-04 en contratos y formularios; FE-05 puede avanzar independientemente con contratos estables; FE-06 requiere reutilización demostrada. FE-07 es transversal. Evitar un gran PR de mudanza; hacer slices independientes y revisar el conjunto tras cada integración. LAB3 no cambia dependencias backend; la adopción de APIs ResulTus tras #206 es una línea separada.

**Aceptación LAB3 (FE-07):** el conjunto funcional se ha integrado y validado en `master` `7d2c44aab793509cc3ecfc33e787dfb4ef3028f5`. Véase el [informe de aceptación](docs/frontend-lab3-acceptance.md) con comparativa, consumidores reales, regresiones y CI exacta. La organización modular sigue siendo incremental (72 excepciones legacy exactas, sin ciclos registrados); el [rediseño visual LAB4 #267](https://github.com/sergteje/Arquitectura/issues/267) es una ola posterior con un único vídeo integral al terminar.

**Aceptación LAB4 (UI-05):** [informe de aceptación visual y demo integral](docs/frontend-lab4-acceptance.md), fuente funcional `651dfdaedcca5194d09451906677473c6710ff8f`, correcciones #305/#306, comparación BEFORE/AFTER de fixtures reales y entrega privada de la única demo solicitada. Evidencia acotada, no certificación WCAG ni SLO de producción.

## 14. Resultado esperado para el futuro ERP

Cuando se diseñe el ERP definitivo, las nuevas áreas deberán construir sus casos de uso sobre una base técnica predecible: permisos con autoridad del servidor, formularios y selectores reutilizables, operaciones asíncronas seguras, datos exactos, tablas avanzadas, localización, contratos Result/ROP y observabilidad. Así evitamos repetir infraestructura de pantalla en cada módulo sin convertir el laboratorio en una copia prematura del ERP.

**Referencias:** [LAB3 #231](https://github.com/sergteje/Arquitectura/issues/231) · [FE-00A/B/C/E #241](https://github.com/sergteje/Arquitectura/issues/241) · [FE-NAV #240](https://github.com/sergteje/Arquitectura/issues/240) · [Actualización ResulTus #206](https://github.com/sergteje/Arquitectura/issues/206) · [CI de la PR #235](https://github.com/sergteje/Arquitectura/pull/235) · [ARCHITECTURE.md](ARCHITECTURE.md) · [MODULE_BOUNDARIES.md](MODULE_BOUNDARIES.md) · [AGENTS.md](AGENTS.md).
