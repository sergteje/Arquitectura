# Planificador visual de recursos del laboratorio

`ResourcePlanner` es un control de presentación y edición local. Recibe una
ventana de hasta 31 días, 1–8 recursos y hasta 100 citas identificadas por
cadenas estables. El consumidor conserva la identidad y los datos; no existe
API, persistencia, SQL, ni autoridad del cliente sobre permisos. Se rechazan
datos duplicados, fechas inválidas, solapamientos y excesos; nunca se truncan
silenciosamente. Al cambiar de ámbito se desmonta/recrea el control, con los
datos ya autorizados correspondientes a ese ámbito.

- Vista día/semana (lunes como primer día, recortada a los límites), filtro
  de recursos y selección de fechas mediante el DatePicker del laboratorio.
- Tabla de recursos en escritorio; lista de días/recursos con tarjetas
  accesibles y controles táctiles en móvil. Ambas muestran el mismo conjunto
  de citas en orden de inicio. El formulario es la acción de reprogramación
  también para teclado o usuario sin ratón. No hay un modo drag-only ni se
  incorpora una biblioteca de calendario adicional.
- Días ISO `YYYY-MM-DD` y minutos enteros locales 0–1439 del mismo día: no
  se interpreta el minuto como timestamp ni se calcula una zona horaria
  productiva. Intervalos semiabiertos `[inicio, fin)`, inicio < fin; una
  cita 09:00–10:00 y otra 10:00–11:00 son contiguas y válidas. Las citas de
  un recurso y día diferentes no se bloquean. La edición excluye únicamente
  su propio ID. No se admiten citas nocturnas que crucen medianoche,
  recurrencias ni optimización.
- Las mutaciones se bloquean si no hay permiso, hay solo lectura, se
  está cargando o existe error de datos. Solo lectura conserva consulta
  y navegación; cancelación exige confirmación explícita. El servidor de
  una futura integración debe revalidar permisos e intervalos bajo
  concurrencia; el laboratorio no simula esas garantías.
- Se reutilizan DatePicker, Dialog, campos estándar, StatusBadge,
  InlineFeedback y Skeleton. Ejemplos ficticios A/B, ES/EN, claro/oscuro,
  sin transferencia de datos.
