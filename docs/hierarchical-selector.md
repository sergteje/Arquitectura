# Selector jerárquico del laboratorio

`HierarchicalSelector` es un control de selección local y controlada (el consumidor
conserva los IDs como cadenas; no convierte BIGINT a `number`). Hasta 500 nodos
y 12 niveles; los IDs deben ser únicos, no vacíos y estables. Una jerarquía fuera
de estos límites, cíclica o inválida produce un aviso, nunca un árbol truncado.
No es un API ni una implementación de contabilidad o almacén.

Las hojas pueden seleccionarse por defecto. Las ramas son agrupaciones salvo
`selectable: true`; elegir una rama no elige sus descendientes. En modo múltiple
las elecciones son independientes. Una rama deshabilitada bloquea todo su
subárbol. Solo lectura permite navegar, nunca modificar; deshabilitado impide
interactuar. Si algún ID seleccionado deja de ser elegible, el aviso bloquea
nuevas selecciones hasta que el consumidor o usuario lo resuelva explícitamente.
La búsqueda por nombre, ruta o ID no altera las selecciones ni la expansión
original; los seleccionados aparecen por ruta completa aunque estén ocultos.

El árbol utiliza foco en el contenedor con `aria-activedescendant` y niveles,
posiciones, selección, expansión y estados accesibles. Flechas, Inicio/Fin,
Intro/Espacio y Escape permiten navegar sin ratón. El filtro conserva ancestros
y normaliza acentos; es intencionalmente local. Si el ámbito de empresa o
fuente cambia, el consumidor debe desmontar/recrear con una clave de ámbito
y limpiar o recargar su selección. El control no concede permisos: el servidor
debe validar cualquier ID seleccionado.

Para jerarquías reales que excedan los límites, se diseñará un contrato de
carga paginada por rama, con permisos y cancelación por organización; no debe
descargarse una jerarquía arbitrariamente grande al navegador.
