# Ledger de mutación backend (#310)

Inventario inicial auditado por #310 sobre `b4498113`: 313 archivos C# productivos en 27 proyectos, 168 test C# en Arquitectura.Tests; no confundir archivos contabilizados ni declaraciones con cobertura o score global. Mutaciones ejecutadas sólo por shards cerrados de lógica real; no inventar score para límites/forwarders sin mutantes. Los límites de servicios y composición se incorporarán conforme a las olas #310, con prueba real o razón específica. No ejecutar mutación pesada indiscriminada en cada PR.

| Proyecto / riesgo | Ruta productiva | Tipos / responsabilidad | Test(s) reales | Estado / evidencia |
|---|---|---|---|---|
| BuildingBlocks.Abstractions / precisión | Numerics/Currency.cs | Currency | ScaledNumberTests | Mutado: 10 killed / 0 survived |
| BuildingBlocks.Abstractions / precisión | Numerics/Money.cs | Money | ScaledNumberTests | Mutado: 6 / 0 |
| BuildingBlocks.Abstractions / precisión | Numerics/Quantity.cs | Quantity | ScaledNumberTests | Mutado: 1 / 0 |
| BuildingBlocks.Abstractions / precisión | Numerics/ScaledInteger.cs | representación Int64 exacta | ScaledNumberTests | Mutado: 14 / 2 equivalentes observables; 5 compile-invalid, 1 ignored |
| BuildingBlocks.AspNetCore / contrato HTTP | ResultStatus.cs | mapeo legacy/error type/status | ResultHttpResultsTests, RequestResultHttpResultsTests | Pendiente de prueba real #311 |
| BuildingBlocks.AspNetCore / contrato HTTP | ResultHttpResults.cs | proyección single-error | ResultHttpResultsTests | Pendiente de prueba real #311 |
| BuildingBlocks.AspNetCore / contrato HTTP | RequestResultHttpResults.cs | proyección RequestError + validation errors | RequestResultHttpResultsTests | Pendiente de prueba real #311 |

Numerics: [#251, ejecución 52100781879](https://github.com/sergteje/Arquitectura/actions/runs/52100781879), commit dbb2b066002a6aeefb00bf870bc7a94535967421, SDK 11.0.101 / Stryker 5.2.0, ZIP 17973025467 SHA256 84521efa2f38095a86e6bff9fa13198ddf3574bca61aea81d2516e170c8413bb, 48 baseline/48 seleccionados de 1429; 31 killed / 2 survived equivalentes / 0 timeout / 0 no coverage / 5 compile-invalid / 1 ignored, score 93,94% 31/33, 38,5s de mutación. Ver [README](README.md) para detalle de equivalencia y procedencia. No afecta al gate de cobertura normal.

MUT-01a todavía no ejecutada en este checkpoint. No reclamar como mutados los otros 309 archivos de backend ni elevar este score a todo el backend.
