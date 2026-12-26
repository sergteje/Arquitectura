# LAB-13: bandeja de notificaciones privadas

Issue #161. Solo desarrollo y CI. Receptor idempotente del outbox LAB-09, destinatario derivado de solicitud persistida y revalidación de lease y permisos actuales en SQL. Código explícito `notifications.read.own` y alcance vigente de lectura de solicitudes. Sin envío de correos reales, datos reales, ni contenido de solicitudes o argumentos de trabajos en señales.

- SQL compuesto por organización, origen auditado y destinatario; receipt creado/omitido atómico; no backfill de eventos completados.
- REST paginado con BIGINT decimal, unreadCount y marcado propio idempotente; Result/ROP para errores esperables.
- SignalR integrado en ASP.NET, cliente oficial @microsoft/signalr 11.0.0 informado antes de introducirlo; LongPolling bearer header, no query token, grupo único derivado y fresh authorization. Solo InboxChanged sin argumentos. Refetch REST y cierre de scope/sesión, fallback visible.
- Pruebas de arquitectura, contratos, SQL/API reales, concurrencia, revocación, expiración de lease, dos organizaciones/usuarios, Playwright real y guardas de cobertura existentes.
- Docs [contrato backend](../../docs/lab-notifications.md), [cliente](../../docs/inbox-frontend.md).
