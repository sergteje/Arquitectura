# LAB2-02 — numeración transaccional (#211)

Serie explícita para el tipo de documento `lab-request` por empresa y ejercicio fiscal. Prefix ASCII (1–12, comienza por letra mayúscula/dígito, puede incluir guiones). Contador de 1 a 999999, sin edición o reset por cliente. Formato `PREFIX-000001`, único en el ámbito de serie (empresa/ejercicio/tipo). No equivale a numeración fiscal legal.

Administración `GET/PUT /api/organizations/{org}/document-series/{fiscalYearId}`: RBAC vigente roles.manage, ejercicio de empresa, CAS rowversion (ceros para crear). Antes de emitir se puede editar prefijo; después queda inmutable. La respuesta muestra contador emitido, no reserva de número.

El envío definitivo de una solicitud **asignada a ámbito de trabajo** requiere una serie de su ejercicio. La SQL toma el mismo lock de empresa que autorización/cierre, comprueba ámbito vigente y período abierto, el CAS de borrador, aumenta contador, inserta número inmutable, auditoría, outbox y recibo en la misma transacción del UOW existente. Bloqueo, versión incorrecta, ausencia/agotamiento de serie o excepción revierten absolutamente todo. El replay autorizado verifica ámbito y permisos vigentes y conserva exactamente el recibo original, también después de cerrar período. Las solicitudes antiguas no asignadas conservan comportamiento (sin número de serie). Los borradores no consumen número.

UI muestra configuración y número real de la solicitud enviada. No nuevos paquetes, no ERP ni entorno productivo. AuthLive contra SQL: concurrencia entre dos usuarios, pérdida/replay, cierre, revocación, conflicto de edición, error tras incremento y ausencia de salto. 
