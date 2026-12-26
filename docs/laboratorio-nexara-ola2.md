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

## Principios obligatorios

- Monolito modular, módulos con núcleo/API/infraestructura y contratos explícitos cuando la colaboración lo requiera; host sólo composición. Dapper + SP y SQL Server, sin EF. Reutilizar código existente; no construir motores genéricos especulativos.
- ResulTus Result y ROP para errores esperados: Ensure, Bind, Map, Tap, OnFailure, Match etc cuando aporten claridad. Conservar Result original y errores tipados, no excepciones para reglas/validación/ausencia/permisos/concurrencia; preservar cancelación, traducir fallos técnicos en la frontera sin ocultarlos. Registrar feedback reproducible del ecosistema.
- Seguridad fail-closed, RBAC y ámbitos resueltos/revalidados en servidor; no inferir concesión por selección UI, no cruzar datos por caché/tabs/exports/adjuntos, tests negativos reales.
- No nuevas librerías sin comunicar antes a Sergio el nombre, versión, motivo, licencia e impacto. No alterar producción, no credenciales reales, no eliminar ramas.
- Issue por incremento, PR enlazada con `Closes #N`, revisión y CI real del SHA exacto: Build/Test, Integration SQL/Redis/Hangfire, Auth, Grid, Deployment smoke, Dependency Security, locks y GitGuardian según apliquen. Sin reducir umbrales de cobertura. Master verificado tras merge.
