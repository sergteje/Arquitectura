# Laboratorio Nexara — segunda ola

## Propósito

Continuar el [laboratorio original](laboratorio-nexara.md) con capacidades transversales demostrables, antes de empezar Nexara. Base de referencia: `08fb7a847bd27cfd5b72fc894f50dfa297807317`. Epígrafe de seguimiento [#209](https://github.com/sergteje/Arquitectura/issues/209). No importar V3 ni implementar módulos ERP comerciales, fiscales, financieros o de inventario. Datos ficticios, solo desarrollo y CI desechable.

## Nueve capacidades

| Bloque | Issue | Resultado y aceptación | Dependencia |
|---|---|---|---|
| LAB2-01 | [#210](https://github.com/sergteje/Arquitectura/issues/210) | Contexto: delegación, centro, ejercicio, período; administración, selección y autorización actual; cierre y concurrencia comprobados. Solicitudes con ámbito explícito, compatibilidad legacy. | Base actual |
| LAB2-02 | [#211](https://github.com/sergteje/Arquitectura/issues/211) | Series de documento ficticio por empresa/ejercicio/tipo; número en transición confirmada, unívoco, idempotente y rollback atómico. | 01 |
| LAB2-03 | [#212](https://github.com/sergteje/Arquitectura/issues/212) | Parámetros tipados, defaults y override por delegación; RBAC, rev/rowversion, auditoría y feature aplicada servidor/cliente. | 01 |
| LAB2-04 | [#213](https://github.com/sergteje/Arquitectura/issues/213) | Relaciones y navegación de solicitudes, versiones acotadas, adjuntos autorizados y descarga real. | Base actual |
| LAB2-05 | [#214](https://github.com/sergteje/Arquitectura/issues/214) | Cantidad escala 3, importe minor units de moneda, strings canónicos Int64 y redondeo explícito, Result para incompatibilidad/overflow. Núcleo pequeño y testable. | Base actual |
| LAB2-06 | [#215](https://github.com/sergteje/Arquitectura/issues/215) | Shell de trabajo: menú autorizado, pestañas, favoritos por identidad/ámbito, búsqueda global limitada, teclado y guardas dirty. | Base actual |
| LAB2-07 | [#216](https://github.com/sergteje/Arquitectura/issues/216) | Editor de líneas con teclado, pegar TSV validado, duplicar/borrar/ordenar y calcular totales exactos cliente/servidor; concurrencia real. | 05 |
| LAB2-08 | [#217](https://github.com/sergteje/Arquitectura/issues/217) | Centro de auditoría con filtros allow-list, diferencias seguras, actor/fecha/recurso, permisos actuales y sin datos privados. | Base actual |
| LAB2-09 | [#218](https://github.com/sergteje/Arquitectura/issues/218) | Dashboard de solicitudes y actividad autorizada: métricas agregadas SQL y drill-down consistente al DataGrid. | 01, 06 |

## Secuencia de integración

- **Ola A:** 01, 05, 06, 04 y 08 pueden avanzar en paralelo. 03 inicia el núcleo con el contrato de delegación de 01, se integra después de 01.
- **Ola B:** 02 y 03 tras contexto, 07 tras núcleo exacto, 09 tras contexto y shell. Actualizar contratos y composición del host de forma secuencial. Revisión de cambios comunes (SQL, proyecto, permisos, traducciones, endpoint inventory, cobertura) con CI del estado candidato exacto; sin force-push.
- **Aceptación integral:** ejecutar regresión de primera ola y segunda ola, gates existentes, ROP, accesibilidad, aislamiento, versiones y locks. Cerrar #209 al verificar el master y entregar la demostración real extensa, capítulos ES, acciones a velocidad normal, datos ficticios y resultados de archivos; usar rama temporal sin merge.

## Aceptación técnica de la segunda ola

Master de referencia aceptado: `0933481044571a728ae8d640d6b15ab23516e0a5` (árbol `1c9411fc781ad1567f2378cfbfacf697049ccbe2`). Las nueve capacidades se han integrado, sus issues están cerradas y cada PR fue validada en su SHA candidato exacto. No se modificó Nexara, no se incorporaron nuevas dependencias y no se desplegó producción.

| Bloque | PR integrada |
|---|---|
| LAB2-01 — contexto operativo | [#222](https://github.com/sergteje/Arquitectura/pull/222) |
| LAB2-02 — numeración transaccional | [#228](https://github.com/sergteje/Arquitectura/pull/228) |
| LAB2-03 — configuración tipada | [#227](https://github.com/sergteje/Arquitectura/pull/227) |
| LAB2-04 — trazabilidad y adjuntos | [#224](https://github.com/sergteje/Arquitectura/pull/224) |
| LAB2-05 — cantidades e importes exactos | [#220](https://github.com/sergteje/Arquitectura/pull/220) |
| LAB2-06 — espacio de trabajo | [#223](https://github.com/sergteje/Arquitectura/pull/223) |
| LAB2-07 — editor de líneas | [#226](https://github.com/sergteje/Arquitectura/pull/226) |
| LAB2-08 — auditoría funcional | [#221](https://github.com/sergteje/Arquitectura/pull/221) |
| LAB2-09 — indicadores operativos | [#225](https://github.com/sergteje/Arquitectura/pull/225) |

La integración detectó y corrigió dos regresiones reproducibles: [#229](https://github.com/sergteje/Arquitectura/issues/229), autorización de vínculos y adjuntos en el contexto operativo ([PR #230](https://github.com/sergteje/Arquitectura/pull/230)); y [#232](https://github.com/sergteje/Arquitectura/issues/232), posible pérdida de borrador al pulsar Escape inmediatamente después de editar ([PR #228](https://github.com/sergteje/Arquitectura/pull/228)). La prueba negativa del guard falla con el código anterior y pasa con la corrección. No se relajaron comprobaciones, aserciones ni el rechazo de pruebas inestables.

### Evidencia de CI en master

- Seis workflows verdes: [Build](https://github.com/sergteje/Arquitectura/actions/runs/51957939928), [Integration](https://github.com/sergteje/Arquitectura/actions/runs/51957939902), [Auth lifecycle](https://github.com/sergteje/Arquitectura/actions/runs/51957939996), [Grid benchmark](https://github.com/sergteje/Arquitectura/actions/runs/51957939960), [Deployment smoke](https://github.com/sergteje/Arquitectura/actions/runs/51957939918) y [Dependency security](https://github.com/sergteje/Arquitectura/actions/runs/51957939982).
- Backend ordinario: 1.374 superadas, 0 fallos, 51 omisiones previstas de infraestructura; suite SQL/Redis real: 12/12; AuthLive: 33/33. Las suites con servicios se ejecutan por separado en infraestructura desechable.
- Frontend: 273/273 pruebas, 37/37 archivos; navegador real: 44/44, sin pruebas inestables.
- Cobertura combinada: 11.170 de 12.244 líneas (91,23 %); todos los umbrales por módulo satisfechos. En particular, los tres proyectos de solicitudes y los tres de organizaciones alcanzaron el 100 % de líneas medidas. Se verificaron también actualización del esquema conservando datos, procedencia de binarios y fixture negativo de cobertura.

### Demostración extensa de ambas olas

La grabación se verificó en la rama exclusiva de demostración [PR #233](https://github.com/sergteje/Arquitectura/pull/233) (SHA `350cec2fb85afc85b7c10878aeb02ec64c0b273f`), sin integrarla en master. La [CI de captura](https://github.com/sergteje/Arquitectura/actions/runs/51958119635) completó 44/44 casos normales y 31/31 escenarios de demostración con la aplicación real y datos ficticios; sin omisiones ni casos inestables. La captura incluye funcionalidades de las dos olas, acciones pausadas y validaciones reales. Sus seis workflows concluyeron correctamente.

**Estado de entrega:** vídeo final entregado de forma privada al propietario del proyecto. Duración 19:38, 14 capítulos, 31 escenarios reales a velocidad normal (1×), resolución 1440 × 960 y decodificación completa verificada. La documentación no publica vínculos al vídeo ni identificadores de los archivos privados. Se han satisfecho los criterios de aceptación técnica y de entrega de [#209](https://github.com/sergteje/Arquitectura/issues/209).

## Principios obligatorios

- Monolito modular, módulos con núcleo/API/infraestructura y contratos explícitos cuando la colaboración lo requiera; host sólo composición. Dapper + SP y SQL Server, sin EF. Reutilizar código existente; no construir motores genéricos especulativos.
- ResulTus Result y ROP para errores esperados: Ensure, Bind, Map, Tap, OnFailure, Match etc cuando aporten claridad. Conservar Result original y errores tipados, no excepciones para reglas/validación/ausencia/permisos/concurrencia; preservar cancelación, traducir fallos técnicos en la frontera sin ocultarlos. Registrar feedback reproducible del ecosistema.
- Seguridad fail-closed, RBAC y ámbitos resueltos/revalidados en servidor; no inferir concesión por selección UI, no cruzar datos por caché/tabs/exports/adjuntos, tests negativos reales.
- No nuevas librerías sin comunicar antes a Sergio el nombre, versión, motivo, licencia e impacto. No alterar producción, no credenciales reales, no eliminar ramas.
- Issue por incremento, PR enlazada con `Closes #N`, revisión y CI real del SHA exacto: Build/Test, Integration SQL/Redis/Hangfire, Auth, Grid, Deployment smoke, Dependency Security, locks y GitGuardian según apliquen. Sin reducir umbrales de cobertura. Master verificado tras merge.
