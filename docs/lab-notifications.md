# LAB-13: buzón personal de notificaciones

Desarrollo/CI. No ERP, correos reales, datos reales ni cambios en producción. El outbox LAB-09 describe
cambios neutrales en solicitudes. El receptor `lab-notifications` usa únicamente EventId y LeaseId
para releer el origen persistido y la concesión vigente bajo el mismo bloqueo de organización.
La identidad del destinatario viene de LabRequests.CreatedByUserId, nunca de los parámetros del
emisor. No interpreta argumentos de trabajos Hangfire ni asigna destinatarios por heurística.

- Permiso explícito `notifications.read.own` y alcance vigente de lectura de solicitudes. Solo se
  devuelven notificaciones propias de la organización en la sesión firmada. Marcar leída es un
  estado de presentación, no una operación de negocio sobre la solicitud.
- La recepción y el recibo (creado/omitido) se graban atómicamente. Un reintento con nuevo lease
  no duplica el efecto; el recibo omitido no repesca eventos tras una concesión posterior. El receptor
  consume eventos elegibles pendientes/futuros, sin repescar eventos ya completados.
  Las FK compuestas obligan al ámbito y al destinatario persistidos de origen; no se purgan
  eventos que aún referencian notificaciones/recibos (retención futura explícita). El contador
  no leído usa un índice normal cubriente por organización/destinatario/ReadAtUtc (seek al
  rango NULL); el proyecto declara ANSI_NULLS y QUOTED_IDENTIFIER ON en los nuevos objetos
  sin exigir opciones SET de índices filtrados para las operaciones.
- Revocación o desactivación vuelve inaccesible el buzón; el cliente vuelve a consultar autorización
  vigente al reconectar. No se usa un grant cacheado ni se incluye actor, Notes, asunto, correlación,
  estado previo/detalles de excepción o argumentos de trabajos en la respuesta.
- Identificadores BIGINT y contador se devuelven como cadenas decimales. GET
  `/api/organizations/{orgId}/notifications?limit=30` (omitir cursor en primera página; añadir `beforeId` en la siguiente), límite máximo 100, paginación
  descendente estable, `nextBeforeId` nulo al terminar, `unreadCount` abarca todo el buzón visible.
  PUT `/api/organizations/{orgId}/notifications/{notificationId}/read`, 204 idempotente.
- SignalR `/api/organizations/notifications-hub`: solo LongPolling, bearer en Authorization
  en todas las peticiones; nunca aceptar `access_token` de la URL. El cliente conecta tras
  seleccionar y verificar organización; llama a Subscribe con identificador canónico, que devuelve
  `{ ok, code }`. El servidor elimina grupo anterior incluso si el cambio falla; un solo grupo
  por conexión, derivado del identificador firmado y organización autorizada. Unsubscribe o
  desconectar al salir/cambiar sesión. CloseOnAuthenticationExpiration habilitado.
- Señal `InboxChanged` sin argumentos tras commit, únicamente si el destinatario conserva
  la autorización vigente. La señal nunca da acceso a un recurso; el cliente vuelve a leer REST
  bajo su lease de organización activo, ignora callbacks tardíos y refetch al reconectar. Si se
  cae SignalR o falla una señal, el efecto duradero sigue disponible. El wake permite como máximo
  tres segundos de I/O cooperativo; cancelar el worker no significa entregar ni fallar el recibo ya persistido. El transporte no tiene
  backplane ni garantías de entrega; no se reintenta el efecto ya confirmado para enviar wake.
- Nula información de conexión/consulta/token en logs de cuerpos ni observabilidad HTTP; excluir
  exclusivamente la ruta del transporte SignalR de trazas que pudieran incluir el parámetro
  de protocolo `id`. Mantener métricas generales de transporte y auditoría método/ruta/resultado
  sin query. JWT de cabecera y sesión activa, no habilitar tokens de query para WebSocket/SSE.
- Fallos de validación, permisos, ausencia y lease vencido como Result/ROP. Cancelación y fallo
  excepcional de infraestructura no se convierten en éxito. Una señal best-effort no puede hacer
  retroceder un commit del receptor.
