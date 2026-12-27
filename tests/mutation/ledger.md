# Ledger de mutación backend (#310)

Inventario inicial auditado por #310 sobre `b4498113`: 313 archivos C# productivos en 27 proyectos, 168 test C# en Arquitectura.Tests; no confundir archivos contabilizados ni declaraciones con cobertura o score global. Mutaciones ejecutadas sólo por shards cerrados de lógica real; no inventar score para límites/forwarders sin mutantes. Los límites de servicios y composición se incorporarán conforme a las olas #310, con prueba real o razón específica. No ejecutar mutación pesada indiscriminada en cada PR.

| Proyecto / riesgo | Ruta productiva | Tipos / responsabilidad | Test(s) reales | Estado / evidencia |
|---|---|---|---|---|
| BuildingBlocks.Abstractions / precisión | Numerics/Currency.cs | Currency | ScaledNumberTests | Mutado: 10 killed / 0 survived |
| BuildingBlocks.Abstractions / precisión | Numerics/Money.cs | Money | ScaledNumberTests | Mutado: 6 / 0 |
| BuildingBlocks.Abstractions / precisión | Numerics/Quantity.cs | Quantity | ScaledNumberTests | Mutado: 1 / 0 |
| BuildingBlocks.Abstractions / precisión | Numerics/ScaledInteger.cs | representación Int64 exacta | ScaledNumberTests | Mutado: 14 / 2 equivalentes observables; 5 compile-invalid, 1 ignored |
| BuildingBlocks.AspNetCore / contrato HTTP | ResultStatus.cs | mapeo legacy/error type/status | ResultHttpResultsTests, RequestResultHttpResultsTests | Mutado: 8 killed / 0 survived |
| BuildingBlocks.AspNetCore / contrato HTTP | ResultHttpResults.cs | proyección single-error | ResultHttpResultsTests | Revisado; 0 mutantes generados (forwarding); 201/202/204 success probados, no score |
| BuildingBlocks.AspNetCore / contrato HTTP | RequestResultHttpResults.cs | proyección RequestError + validation errors | RequestResultHttpResultsTests | Mutado: 1 killed / 0 survived, 3 compile-invalid, 1 ignored |

Numerics: [#251, ejecución 52100781879](https://github.com/sergteje/Arquitectura/actions/runs/52100781879), commit dbb2b066002a6aeefb00bf870bc7a94535967421, SDK 11.0.101 / Stryker 5.2.0, ZIP 17973025467 SHA256 84521efa2f38095a86e6bff9fa13198ddf3574bca61aea81d2516e170c8413bb, 48 baseline/48 seleccionados de 1429; 31 killed / 2 survived equivalentes / 0 timeout / 0 no coverage / 5 compile-invalid / 1 ignored, score 93,94% 31/33, 38,5s de mutación. Ver [README](README.md) para detalle de equivalencia y procedencia. No afecta al gate de cobertura normal.

MUT-01a final: [run 52110423321](https://github.com/sergteje/Arquitectura/actions/runs/52110423321), SHA 634545c11fc548cc75afeebe0dc9140721bb55bb, ZIP 17976970694 SHA256 35ef76b0acb52d2b0f4b78b6ed4bf0fcc54d9258e7ea0abab5873789ce6f4cd0; SDK11 / Stryker5.2.0, exactos 30 baseline/30 seleccionados de1440, 9 killed/0 survived/0 timeout/0 no coverage/3 compile-invalid/1 ignored, 9/9 de mutantes válidos, 42,22s mutación. 201 body+Location y 202 body éxito explícitos y 204 preservado (todos Pass). V2 52110005895 exact28/28, mismo desglose, 31,29s. Run anterior 52109521852 rojo por 27 baseline/19 descubiertos: teoría Error no serializable; se corrige descubrimiento y se detectan dos mutantes supervivientes de contrato real (legacy precedence y guarda null excepcional), ver README. No rebajar validación ni reclamar 100% de todo el backend.

Contabilizados 7/313 archivos del inventario de partida: 6 con mutantes válidos y 1 revisado sin mutantes generados. Restan 306 por contabilizar (revisar inventario al cambiar código productivo). MUT-01b #312 sigue pendiente.
