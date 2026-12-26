# Arquitectura — Laboratorio tecnológico de Nexara

**Objetivo:** construir, comprobar y evolucionar piezas transversales que puedan reutilizarse en el futuro ERP Nexara. Arquitectura sigue siendo una aplicación de referencia y zona de experimentación; no es el ERP. ResulTus sigue siendo un ecosistema de paquetes .NET independiente, con feedback basado en consumidores reales.

## Límites firmes
- No desarrollar ventas, compras, facturación, contabilidad, inventario ni fiscalidad; no importar las 205 tablas del esquema V3. Nexara conserva su diseño y futuro repositorio independiente.
- Monolito modular, .NET/React, Dapper y stored procedures sobre SQL Server, ResulTus; sin Entity Framework. Reutilizar código probado antes de introducir abstracciones o dependencias.
- Solo desarrollo e infraestructura desechable de CI; no despliegues reales, credenciales reales, envíos de correo a usuarios ni uso de datos del empleador. Conservar ramas.
- Demostración neutral: dos organizaciones ficticias y un módulo de **Solicitudes** (cabecera/líneas, estados simples), que no modela operaciones ERP.

## Siete bloques de trabajo
1. Seguridad multiempresa/RBAC: ámbito resuelto en servidor, pertenencias, roles/permisos por acción, selector de organización, aislamiento en DataGrid y todas las vías de datos (filtrado, agrupación, detalle, exportación, preferencias/vistas, caché y jobs). Weather se mantiene como ejemplo global explícito hasta una migración deliberada; no confundirlo con una tabla tenant-aware.
2. Identidad: evolucionar Auth existente, cambio y recuperación de contraseña, verificación de correo, sesiones revocables y administración de roles/usuarios de la organización. No rehacer JWT o SMTP existentes.
3. Transacciones, concurrencia, idempotencia, auditoría y outbox: solicitudes ficticias con FK de ámbito y rowversion, reglas y atomicidad junto con entregas fiables tras commit. No reintentar escrituras a ciegas.
4. Documentos/impresión/importación: storage con ownership, descarga autenticada, PDF QuestPDF (validar licencia para desarrollo/CI y condiciones antes de un uso comercial), CSV/XLSX existentes e importación secuencial con vista previa y errores/advertencias. Sin datos empresariales reales.
5. SignalR, notificaciones y jobs: bandeja de usuario/empresa, eventos persistentes, progreso, panel React autorizado. No entregar claves de jobs, payload ni trazas privadas al navegador.
6. Frontend reutilizable: formularios con cambios sin guardar, lookup remoto, maestro-detalle de solicitudes, edición en línea autorizada, campos personalizados declarativos y localización real; accesibilidad y códigos técnicos conservados.
7. Flujos de aprobación: demostrar ResulTus.Workflow de borrador, envío, aprobación/rechazo a ejecución, con permisos y recuperación, no motor de ERP genérico especulativo.

## Backlog y dependencias
| LAB-00 | [#148](https://github.com/sergteje/Arquitectura/issues/148) | Laboratorio Nexara: plan incremental y criterios de integración | — |
| LAB-01 | [#149](https://github.com/sergteje/Arquitectura/issues/149) | Fundamentos multiempresa: organizaciones, pertenencias y contexto autorizado | — |
| LAB-02 | [#150](https://github.com/sergteje/Arquitectura/issues/150) | RBAC por organización: roles, permisos y administración autorizada | LAB-01 |
| LAB-03 | [#151](https://github.com/sergteje/Arquitectura/issues/151) | Selector de organización y aislamiento de sesión/cliente | LAB-01, LAB-02 |
| LAB-04 | [#152](https://github.com/sergteje/Arquitectura/issues/152) | Identidad: cambio seguro de contraseña y gestión de sesiones | — |
| LAB-05 | [#153](https://github.com/sergteje/Arquitectura/issues/153) | Identidad: recuperación de contraseña y verificación de correo | LAB-04 |
| LAB-06 | [#154](https://github.com/sergteje/Arquitectura/issues/154) | Solicitudes ficticias: agregado cabecera/líneas con rowversion y transacciones | LAB-01, LAB-02 |
| LAB-07 | [#155](https://github.com/sergteje/Arquitectura/issues/155) | DataGrid multiempresa: autorización de filas/columnas, vistas y exportación | LAB-02, LAB-03, LAB-06 |
| LAB-08 | [#156](https://github.com/sergteje/Arquitectura/issues/156) | Transacciones e idempotencia para comandos sensibles | LAB-06 |
| LAB-09 | [#157](https://github.com/sergteje/Arquitectura/issues/157) | Auditoría de cambios funcionales y outbox fiable | LAB-06, LAB-08 |
| LAB-10 | [#158](https://github.com/sergteje/Arquitectura/issues/158) | Documentos: almacenamiento autorizado y ciclo de vida | LAB-01, LAB-02 |
| LAB-11 | [#159](https://github.com/sergteje/Arquitectura/issues/159) | Informes PDF con QuestPDF y generación en streaming/jobs | LAB-10, LAB-06 |
| LAB-12 | [#160](https://github.com/sergteje/Arquitectura/issues/160) | Importación CSV/XLSX acotada con vista previa y validación por fila | LAB-10, LAB-06 |
| LAB-13 | [#161](https://github.com/sergteje/Arquitectura/issues/161) | Notificaciones persistentes y SignalR con ámbito seguro | LAB-01, LAB-02, LAB-09 |
| LAB-14 | [#162](https://github.com/sergteje/Arquitectura/issues/162) | Panel de jobs React: progreso, estado y acciones autorizadas | LAB-02, LAB-09, LAB-13 |
| LAB-15 | [#163](https://github.com/sergteje/Arquitectura/issues/163) | Frontend: controles reutilizables para formularios y selectores remotos | — |
| LAB-16 | [#164](https://github.com/sergteje/Arquitectura/issues/164) | Frontend: maestro-detalle de solicitudes, edición en línea y campos personalizados | LAB-06, LAB-07, LAB-15 |
| LAB-17 | [#165](https://github.com/sergteje/Arquitectura/issues/165) | Internacionalización completa de plataforma y metadatos | LAB-03 |
| LAB-18 | [#166](https://github.com/sergteje/Arquitectura/issues/166) | Flujo de aprobación de solicitudes con ResulTus.Workflow | LAB-06, LAB-08, LAB-09, LAB-13, LAB-16 |

## Orden de ejecución
- **Ola 1 (en paralelo):** LAB-01 (organizaciones/contexto), LAB-04 (contraseña/sesiones), LAB-15 (controles de frontend). Se mantienen contratos y módulos existentes; los cambios comunes del Host, SQL project, solución y docs se integran de manera secuencial sin force-push.
- **Ola 2:** LAB-02 (RBAC), LAB-05 (identidad por correo). Luego LAB-03 (selector), LAB-06 (solicitudes), LAB-10 (storage).
- **Ola 3:** LAB-07 (DataGrid con ámbito), LAB-08 (idempotencia), LAB-11 (PDF), LAB-12 (importación), LAB-17 (idioma). Sólo en paralelo las PR que no compartan superficie de seguridad/contratos.
- **Ola 4:** LAB-09 (outbox/auditoría), LAB-13 (notificaciones/SignalR), LAB-16 (maestro-detalle). Después LAB-14 (jobs), LAB-18 (flujo demostrativo y verificación integral).
- Si en una ola se encuentra un defecto real, corregirlo con una issue y una regresión reproducible. Una PR implementa un incremento usable y probado, no una futura arquitectura vacía.

## Criterios de salida y feedback
- Dapper/SP con parámetros; contratos de módulo sin acoplarse a infraestructura o persistencia ajena. Host compone módulos, no contiene lógica de negocio.
- Toda autorización es server-side y fail-closed. Verificar de forma explícita dos usuarios/empresas, acceso cruzado denegado, revocación, permisos de columna/fila, cambios de sesión/ámbito, descarga de exportación/documento y jobs. Pruebas positivas y negativas; no bastan controles ocultos en React.
- Concurrencia y transacciones reproducidas con SQL Server real: la escritura fallida revierte todo, no hay duplicados ni resultados cruzados. Idempotencia y outbox con pruebas de recuperación y reintentos limitados.
- Validación de archivos y tipos, cancelación, límites y protección contra fórmulas, no cargar grandes hojas en memoria. Pruebas del contenido real de PDF/XLSX/CSV cuando corresponda.
- Por cada issue, PR vinculada (Closes #…), revisión del diff, pruebas específicas y CI de SHA exacto (Build/Integration/Auth/Grid/Deployment/Dependency y lockfile cuando cambie el grafo); GitGuardian activo. Merge solo si verde y compatible, comprobar push en master. Sin borrar ramas.
- ResulTus: registrar el caso concreto, paquete y versión afectados, reproducirlo de forma mínima y distinguir un defecto de consumidor de una limitación del paquete. Crear issue en ResulTus si la limitación está demostrada, corregir/publicar allí y actualizar NuGets de Arquitectura en PR independiente. No añadir APIs por intuición ni depender de versiones no publicadas.

**Resultado esperado:** una plataforma de referencia con evidencia real de las siete capas, documentación, pruebas y componentes portables; Nexara aún no se implementa.

### Subentregas y dependencias externas

El núcleo de generación PDF verificable con QuestPDF se sigue en [#168](https://github.com/sergteje/Arquitectura/issues/168), antes de la integración con documentos/solicitudes de LAB-11; el núcleo de importación acotada CSV/XLSX se sigue en [#169](https://github.com/sergteje/Arquitectura/issues/169), antes de LAB-12. Tras RBAC y selector, [#175](https://github.com/sergteje/Arquitectura/issues/175) aborda la admisión explícita y segura y su administración React, sin exponer directorios globales ni conceder membresía al registrar. [#176](https://github.com/sergteje/Arquitectura/issues/176) sigue la administración de las propias sesiones tras LAB-04. Estas subentregas no amplían el alcance hacia ERP ni despliegue real.

Antes de añadir una librería nueva, comunicar al mantenedor cuál es, por qué se necesita y el impacto de licencia/dependencias; reutilizar las librerías existentes cuando satisfagan el caso.

**Result + ROP:** validaciones, ausencia, permisos, conflictos, revocaciones y reglas de negocio deben ser resultados/errores tipados y componerse por Railway Oriented Programming (ResulTus), nunca excepciones como control de flujo. En contratos asíncronos, streaming y adaptadores, los errores esperables se devuelven tipados; los fallos de I/O o del parser/librería externa se traducen en la frontera mediante Result cuando proceda, sin disfrazar la cancelación ni los fallos verdaderamente excepcionales. En SQL, los rechazos funcionales son datos y rollback; `THROW` se reserva para fallos inesperados de infraestructura.

## Mapa de entrega de las siete capas

Las PRs indicadas en los seis primeros bloques están integradas en el historial de `master`. LAB-18 contiene la implementación final; su aceptación requiere la CI de su SHA exacto y el push posterior en master, sin darla por superada de antemano.

| Bloque | Entregas vinculadas | Criterio de aceptación |
|---|---|---|
| 1. Seguridad multiempresa | [#173](https://github.com/sergteje/Arquitectura/pull/173), [#177](https://github.com/sergteje/Arquitectura/pull/177), [#183](https://github.com/sergteje/Arquitectura/pull/183), [#189](https://github.com/sergteje/Arquitectura/pull/189), [#191](https://github.com/sergteje/Arquitectura/pull/191) | Pertenencia y permisos vigentes en servidor, selector autorizado, filas/columnas/vistas/exportaciones aisladas, pruebas cruzadas negativas. |
| 2. Identidad | [#182](https://github.com/sergteje/Arquitectura/pull/182), [#186](https://github.com/sergteje/Arquitectura/pull/186), [#193](https://github.com/sergteje/Arquitectura/pull/193), [#196](https://github.com/sergteje/Arquitectura/pull/196) | Contraseña, recuperación y verificación simulando correo, sesiones revocables; credenciales expiradas durante bloqueos no admitidas. |
| 3. Transacciones y eventos | [#184](https://github.com/sergteje/Arquitectura/pull/184), [#190](https://github.com/sergteje/Arquitectura/pull/190), [#194](https://github.com/sergteje/Arquitectura/pull/194) | Agregado atómico con rowversion, recibos idempotentes, auditoría y outbox; rollback, duplicados y recuperación bajo SQL real. |
| 4. Documentos e importación | [#172](https://github.com/sergteje/Arquitectura/pull/172), [#174](https://github.com/sergteje/Arquitectura/pull/174), [#180](https://github.com/sergteje/Arquitectura/pull/180), [#181](https://github.com/sergteje/Arquitectura/pull/181), [#185](https://github.com/sergteje/Arquitectura/pull/185), [#192](https://github.com/sergteje/Arquitectura/pull/192), [#197](https://github.com/sergteje/Arquitectura/pull/197) | Archivos privados, PDF de revisión autorizada, vista previa inmutable CSV/XLSX y confirmación idempotente/atómica. |
| 5. Notificaciones y trabajos | [#198](https://github.com/sergteje/Arquitectura/pull/198), [#200](https://github.com/sergteje/Arquitectura/pull/200) | Bandeja propia persistente, aviso genérico SignalR y estados reales de trabajos, permisos y descargas privadas revalidados. |
| 6. Frontend reutilizable | [#170](https://github.com/sergteje/Arquitectura/pull/170), [#187](https://github.com/sergteje/Arquitectura/pull/187), [#199](https://github.com/sergteje/Arquitectura/pull/199) | Guardas de cambios pendientes, lookup, maestro/detalle y valores personalizados tipados; idiomas y permisos coherentes. |
| 7. Aprobaciones | [LAB-18 #166](https://github.com/sergteje/Arquitectura/issues/166), [contrato](lab-request-workflow.md), [UI](workflow-frontend.md) | Envío, aprobación/rechazo separados del solicitante, ejecución independiente, recibo recuperable y versión exacta, historial seguro, notificación y PDF real. |

**Restricciones deliberadas del laboratorio:** no ERP, datos empresariales reales ni despliegue productivo; panel de trabajos propios sin ofrecer reintentos manuales que el servicio no soporte; SignalR solo transmite avisos genéricos en una instancia (REST sigue siendo autoridad); QuestPDF Community se limita a este entorno de desarrollo/CI y cualquier futura licencia se revisará antes del uso comercial. La plantilla neutra de importación rechaza una creación nueva si existen campos personalizados obligatorios que no puede representar; no simula valores ni invalida recibos ya confirmados. Los hallazgos de consumo de ResulTus se registran por separado (p. ej. [ResulTus #224](https://github.com/sergteje/ResulTus/issues/224)).
