# Property-based testing (CsCheck — #478)

Complementa los ejemplos xUnit y Stryker con propiedades sobre entradas generadas; no es una medida de cobertura ni sustituye los tests SQL, de concurrencia o de integración. CsCheck 5.0.2 (Apache-2.0, net11.0, sin dependencias transitivas) está referenciado únicamente desde Arquitectura.Tests con PrivateAssets=all.

Los cuatro Facts de `Arquitectura.Tests.Properties.DomainPropertyTests` ejecutan 512 casos por propiedad (2.048 casos generados) en CI ordinaria, sin servicios externos:
- Multiplicación monetaria con signo, redondeo por mitad alejándose de cero y overflow tipado, frente a una referencia decimal independiente.
- Precio de líneas de solicitud: redondeo individual, suma, permutación y detección de proyección alterada.
- Paginación: cociente/resto entero, navegación y desplazamientos de 64 bits.
- Validación del token de versión Weather: 8 bytes en hex, mayúsculas/minúsculas y rechazo de nibble/longitud alterados en update/delete. No prueba la concurrencia SQL.

## Reproducción

`PropertyCorpus` usa PCG, semilla base `0x478C5C4E`, streams 1–4 y corpus fijo de 512 casos. En un fallo conserva el estado PCG exacto anterior al caso y llama a CsCheck Sample con presupuesto de 512 iteraciones, un hilo y sin presupuesto temporal. Sample reproduce primero esa semilla; las iteraciones restantes buscan contraejemplos más pequeños aleatoriamente. No se afirma que toda la fase de reducción sea determinista.

Ejecutar el bloque (desde raíz, sin variable de reproducción):

```bash
dotnet test Arquitectura.Tests/Arquitectura.Tests.csproj -c Release --filter-class Arquitectura.Tests.Properties.DomainPropertyTests
```

Para reproducir **una única propiedad** con el valor comunicado por CsCheck, sustituir el método y la semilla por los del error:

```bash
ARQUITECTURA_CSCHECK_REPLAY_SEED='<seed>' dotnet test Arquitectura.Tests/Arquitectura.Tests.csproj -c Release --filter-method 'Arquitectura.Tests.Properties.DomainPropertyTests.SignedMoneyMultiplicationMatchesIndependentDecimalOracle'
```

En PowerShell, establecer temporalmente `$env:ARQUITECTURA_CSCHECK_REPLAY_SEED` y eliminarlo tras la ejecución. No configurar esa variable para CI o para toda la suite. Tras diagnosticar un contraejemplo, añadir un caso explícito a los tests ordinarios cuando aporte documentación del límite. Ampliar propiedades sólo sobre comportamiento real; mantener las clases seleccionadas por los shards Stryker sin cambios hasta coordinar sus revalidaciones.

## Evidencia del piloto

[Run 52438438398](https://github.com/sergteje/Arquitectura/actions/runs/52438438398), SHA `1356471e27369a7c32018e17332b686674f1a93f`, artefacto 18110575692, SHA256 `49ddb3001a2b502f24af764b258041c7636a4741fa2bad25fa8502af50663a63`. Restore SDK 11.0.101 y auditoría pasaron; grafo Tests de 173 a 174 entradas (sólo CsCheck), los otros tres locks sin cambios y el intento de drift falló con NU1004. MTP: 1.721 passes, 55 skips gated preexistentes y 0 fallos; 4 propiedades pasaron. En un test deliberadamente incorrecto creado y retirado únicamente en el checkout aislado, CsCheck redujo en 3 pasos el contraejemplo de truncamiento (precio 57, cantidad 0,5, esperado incorrectamente 28, real 29) e hizo replay exacto con semilla `aAWLwvmkV5B1`. No quedó ningún test fallido en el repositorio. La prueba es histórica, no una afirmación de ejecución sobre otro commit.

Fuente: [NuGet CsCheck 5.0.2](https://www.nuget.org/packages/CsCheck/5.0.2), [código fuente exacto](https://github.com/AnthonyLloyd/CsCheck/tree/d32f57134bf24ad86cee1bdc13262def8de62764).
