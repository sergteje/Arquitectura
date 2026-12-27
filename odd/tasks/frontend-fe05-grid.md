# FE-05 — DataGrid: transiciones puras y reconciliación de preferencias

- Issue: [#262](https://github.com/sergteje/Arquitectura/issues/262), roadmap [#231](https://github.com/sergteje/Arquitectura/issues/231).
- Base evaluada: master `2bd89514e9ab03bb0175275bc7eea6640f320fb8`, árbol `4d4f041400e4bd4f5c7db8c5d1ed28fc37f5881a`.

## Decisión

- El hook `core/useDataGrid.ts` coordina React, fetch/cache, efectos y callbacks. `core/stateTransitions.ts` reúne reconciliación de estado, query (orden, agrupación y filtros), clave de selección y aplicación atómica de vistas parciales. Las transiciones reciben estado y configuración, devuelven estado sin efectos y reutilizan los motores existentes. `core/state.ts` comparte las copias de filtros/ordenación usadas al inicializar, aplicar vistas y construir requests. No se altera el contrato público ni se introduce un reducer/framework.
- `useDataGrid.ts` pasó de 873 a 666 líneas físicas (-207, -23,7%); se trasladó lógica, no se afirma una reducción igual del producto total ni una mejora temporal de rendimiento. La selección por ID, allMatching, restricciones de grupo, filtros/programación de búsqueda, columnas y preferencias mantienen semántica. Las vistas no se guardan automáticamente como preferencias: la revisión local se conserva.
- **Corrección de carrera preexistente**: durante la escritura asíncrona de una reconciliación remota, una edición local (o un registro recibido de otra pestaña) puede sustituir el registro en memoria. Al terminar la escritura antigua, publicar ese evento revertía la UI aunque el caché nuevo conservara la edición. Comprobar la identidad del registro inmediatamente después de la escritura evita publicar o cambiar el estado de sincronización a partir de un evento supersedido. Se conservan las guardas de generación, sesión y reset, la cola de escritura y las reconciliaciones legítimas.

## Validación reproducible

- En una copia aislada de la base exacta: `npm ci` de lock vigente sin dependencia nueva; Node 24.24.0 disponible localmente (el proyecto requiere Node >=26, por lo que se exige CI definitiva en Node 26). Vitest real: **318 pruebas / 40 archivos**, incluidas 52/52 focalizadas de hook/persistencia/sync/guardas. 8 regresiones nuevas: preferencias idénticas/cambiadas/reset, definición nueva, vista parcial con filtro anidado legado, selección entre páginas/criterios, debounce y tres carreras de caché (remoto con datos, local pendiente, respuesta vacía).
- Prueba negativa controlada: se restauró solamente `syncManager.ts` original de master y se ejecutaron los tres tests de carrera. Los tres fallaron en la densidad visible (esperaban `spacious`, recibieron `compact` o `comfortable`). Se restauró inmediatamente el arreglo; 318/318 pasan. Los casos existentes de reconciliación, reset, conflictos, revocación y disposal continúan pasando.
- ESLint pasó; TypeScript y Vite build pasaron (aviso de tamaño de chunk, sin silenciarlo). CI exacta del candidato con Node 26, benchmark, integración real Playwright (incluye agrupación, exportación, selección y rowversion), seguridad/backend y demás gates antes de integrar. No se afirma que la validación local sustituya SQL/Redis o e2e reales.

## Fuera de alcance

Sin cambiar adapters REST/query, módulos consumidores, backend, contratos HTTP, exportación, SQL, dependencias, floors de cobertura, límites arquitectónicos ni configuración de CI. Sin despliegue. Rama conservada.
