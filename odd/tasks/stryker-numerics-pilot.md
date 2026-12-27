# LAB-QA #251 — piloto de mutation testing (Stryker.NET)

## Objetivo
Medir la eficacia de las aserciones de numerics existentes sin alterar el comportamiento, las pruebas ordinarias, la cobertura ni los gates. Caso acotado, ejecución manual y efímera, exclusivamente CI/desarrollo.

## Decisión y límites
Tool oficial 5.2.0 firmado y fijado por digest; no dependencia de aplicación. Excepción temporal explícita de herramienta, exclusivamente para este fixture de fuente confiable en snapshot sin Git ni red externa, JSON fijo y sin credenciales. Expira el 27/01/2027 UTC y se bloquea si aparece otra release estable o cambia la auditoría. Inventario exacto, licencia, hashes, seguridad y ejecución en [tests/mutation/README.md](../../tests/mutation/README.md). La evaluación de fuente parcheada anterior se conserva en rama independiente y no se integra. No producción.

## Evidencia / aceptación
- Run [52100781879](https://github.com/sergteje/Arquitectura/actions/runs/52100781879), exacto `dbb2b066002a6aeefb00bf870bc7a94535967421`, job 161100962893 verde; SDK11 sin modificación global, 48/48 ScaledNumberTests y filtro MTP real 48/1429.
- Artefacto 17973025467 verificado CRC, digest y procedencia. 31 Killed, 2 Survived, 0 Timeout, 0 NoCoverage; 5 CompileError/1 Ignored fuera del denominador; 93,94% (31/33). Ambos supervivientes cambian guarda de longitud equivalente al parseo y formato canónico subsiguiente; preservar guarda de coste acotado. No umbral nuevo ni tests artificiales.
- Workflow final `.github/workflows/mutation-pilot.yml` sólo workflow_dispatch en master; sin uso en PR/push normal. Prueba real anterior ejecutada con trigger temporal de rama aislada, retirado tras validar. Ficheros de producción, pruebas de numerics y SDK/paquetes intactos. CI normal de PR/master permanece.
