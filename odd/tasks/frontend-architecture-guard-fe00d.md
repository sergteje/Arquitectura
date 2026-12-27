# FE-00D — Frontend architecture guard

- Issue: [#245](https://github.com/sergteje/Arquitectura/issues/245); refs #231, #241, #240.
- Baseline: master `b55ed2bbb8e12e50640148b22547faa8cff1d141`, árbol `9b46713bfbd8be0aafc5b3ba293c574b1968724b`.
- Objetivo del propietario: incorporar FRONTEND_ARCHITECTURE.md al roadmap y empezar a ERPizar la navegación del laboratorio, conservando el monolito modular / vertical slice, ResulTus/ROP backend, sin implementar negocio ERP ni añadir librerías sin comunicación previa. Esta entrega es exclusivamente el gate previo a navegación.

## Decisión y límites

- Una prueba Vitest Node bajo `src/test`, ejecutada por el comando test:run actual, usando TypeScript 6.0.3 instalado y su configuración real para parsear/resolver imports, imports de tipo (incluido import type expression), exports e import() literal. No hay plugin, workflow, dependencia ni migración de funcionalidad.
- Mapa de ownership explícito para el código histórico y clasificación de destino app/modules/shared. Cruces privados, dependencia de shared de módulos/app, acceso al root desde módulos, barrel público con wildcard/namespace o reexport ajeno, imports locales sin resolver/fuera de producción y dinámicos no literales se detectan. El árbol de producción no incluye tests; CSS y paquetes externos quedan fuera del grafo. No se afirma que se detecten dependencias runtime arbitrarias.
- Superficies públicas con exports nombrados, alias @/ para cruce de módulos/slices; colaboración pública entre features/módulos registrada como arista exacta con motivo. La feature no importa su propio barrel de módulo.
- Ciclos: una arista pertenece a un ciclo si su destino alcanza su origen. Se conserva distinción type/value; se detectan nuevas aristas cíclicas y se exige retirar excepciones obsoletas. No son dos ciclos runtime demostrados.
- Deuda: 181 archivos .ts/.tsx de producción, 734 ocurrencias resueltas / 733 aristas únicas (origen, destino, tipo/valor). 94 aristas prohibidas históricas: 27 composición→privado, 13 shared→dominio y 54 cross-module privadas. Se registran motivos por arista, sin comodines de carpeta. Cuatro aristas cíclicas en dos ciclos existentes: catálogo i18n y pricing/API. Colaboraciones públicas nuevas inicialmente vacías.
- Para FE-NAV, declarar superficies públicas explícitas de cada módulo necesarias para la nueva composición; pueden reexportar símbolos propios del árbol histórico, no hace falta mover todos los ficheros. Eliminar las excepciones exactamente cuando desaparezca su import histórico; no añadir nuevas para eludir el gate. Separar posteriormente scope/session técnico, transporte y contratos conforme al roadmap.

## Validación

- El checkout de lectura del frontend se contrastó con el tree exacto f4a6a99 (257 archivos de frontend y docs de referencia); el compare f4a6a99→b55ed2b confirma cero cambios en Arquitectura.Client. El árbol local con node_modules contiene los mismos 221 archivos src, y package/lock, tsconfig, ESLint y Vitest idénticos.
- Preflight in-memory con TypeScript 6.0.3 y Node: 16 cuerpos de tests ejecutados con asserts equivalentes (15 fixtures y 1 gate del repo), todos pasan; no se presenta como ejecución oficial Vitest. TypeScript strict/unused sin diagnósticos; ESLint real contra configuración exacta 0 errores/advertencias.
- Mutación deliberada solo en memoria: import type de OrganizationScope desde lib/utils.ts. El gate de producción devuelve «Shared cannot depend on module: type lib/utils.ts -> components/organizations/organizationScope.ts» y la aserción de cero infracciones falla como se esperaba. No se dejó mutación en ningún fichero.
- La prueba Node requiere que los mocks DOM de setup Vitest se apliquen solo cuando exista window; el comportamiento de tests jsdom permanece idéntico.
- Validación final: CI real del head exacto con test:run/lint/build, backend, integración, seguridad, benchmark y GitGuardian antes del merge. Sin reducción de pisos ni tests existentes.

## Fuera de alcance

No FE-NAV todavía, no cambio de rutas/DOM, lógica de negocio, permisos, contrato API, package-lock, NuGet o producción. La rama se conserva.
