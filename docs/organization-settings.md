# LAB2-03 — Configuración empresarial tipada (#212)

Catálogo deliberadamente reducido: `ImportEnabled` booleano (por defecto sí) y `DefaultPageSize` entero 10–100 (por defecto 20). NULL significa heredar. Precedencia: delegación > empresa > valor de plataforma. No admite secretos, claves arbitrarias, reglas ejecutables ni permisos.

GET/PUT `/api/organizations/{organizationId}/settings?branchId={id}` (branchId opcional, BIGINT decimal canónico); GET devuelve valores efectivos a miembros activos; requiere pertenencia explícita vigente a delegación cuando se especifica. Solo `organizations.roles.manage` ve valores locales y rowversion y puede modificar. PUT lleva version (16 hex, ceros si no existe), importEnabled y defaultPageSize. SQL serializa por el mismo lock de empresa que RBAC/ámbito. Una versión obsoleta devuelve 409; cambio y auditoría tipada de valores permitidos son atómicos. No se cachean permisos ni configuración en servidor.

Importación de solicitudes actual = operación **de empresa**, no delegación. La bandera empresarial se consulta antes de abrir o parsear el documento, y se revalida dentro del lock SQL al almacenar la vista previa y confirmar trabajo nuevo; la confirmación ya comprometida conserva recibo idempotente sujeto a permisos vigentes. Override de delegación se aplica solamente al resolver ese ámbito, no puede habilitar una importación general deshabilitada. La interfaz oculta las acciones de importación cuando el valor de empresa es falso; servidor sigue siendo autoridad. El tamaño de página empresarial se aplica a la definición de DataGrid de solicitudes, sin sobrescribir preferencias personales existentes. La definición de delegación se resolverá cuando un grid tenga ese ámbito explícito.

SQL Server real: defaults, precedencia, concurrencia, aislamiento, revocación, conflicto, auditoría y flag en preview/commit. E2E administrativo con empresa y delegación desechables.

No hay nuevos paquetes, ni cambios a producción.
