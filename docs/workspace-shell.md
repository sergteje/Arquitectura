# Shell de trabajo del laboratorio (LAB2-06)

La vista inicial conserva el resumen del laboratorio. El menú lateral abre vistas reales (contexto de empresa y Weather); bajo la empresa verificada hay un menú de las capacidades permitidas (solicitudes, notificaciones, importaciones y trabajos). No se muestran módulos futuros de ERP.

Las pestañas de trabajo mantienen los paneles montados mientras el usuario conserva una sesión/ámbito válido; el resumen y las pestañas no duplican consultas ni guardas. Las flechas, Inicio/Fin y Enter/Espacio navegan/activan pestañas; Suprimir cierra una pestaña. Las pestañas de documento de solicitudes conservan sólo identificadores exactos dentro del ámbito vigente, permiten reabrir el detalle real y cambiar entre los últimos ocho documentos con confirmación de descarte cuando haya cambios pendientes. Nunca se persisten borradores ni datos de documentos en almacenamiento local. Los nuevos documentos todavía se guardan por el flujo real del editor existente.

Los favoritos sólo contienen identificadores de vistas; almacenamiento local por usuario/empresa, filtrado por los módulos actualmente permitidos. No se guarda ningún dato de registro ni credencial. La frontera de ámbito existente elimina pestañas/estado y cancela las consultas al cambiar empresa, sesión o permisos. Los cambios de vista y documento se someten a `useFormLeaveGuard`; revocaciones forzosas mantienen prioridad sobre el guardado.

Ctrl+K/Cmd+K centra la búsqueda global de solicitudes del ámbito verificado (excepto cuando un diálogo está abierto). Se consulta el DataGrid **LabRequests** real, mediante su ruta scoped autorizada en servidor, página 1 limitada a diez, sin acceso a rutas globales ni búsqueda de otras empresas. Se presentan sólo asunto e ID exacto, y se abre el detalle mediante su API real, que autoriza nuevamente. Se requiere la búsqueda explícita de al menos dos caracteres y como máximo cien. No se almacena el historial ni se reutilizan resultados de otro ámbito.

## Integración de otros bloques

`WorkspaceShell` recibe un arreglo de `WorkspaceSection`: `id`, clave de traducción `label` y `content`. Los módulos scoped se declaran en `ScopedModules` de App y deben comprobar sus permisos antes de incluir su descriptor; consultar APIs con las autorizaciones server-side de cada módulo. El toolbar recibe `navigate(id, after?)` y ejecuta la acción (por ejemplo abrir detalle) únicamente tras la guarda. No existe un registro global de rutas mágicas ni un nuevo router.

Sin dependencias nuevas. Pruebas React de favoritos, guardas, vistas y parser de identidades. Pruebas Playwright existentes de cuadrícula scoped/master-detail extendidas con búsqueda, aislamiento y reapertura de documento, ejecutadas sobre SQL Server real por Integration.
