# Laboratorio HTTP con k6 (solo desarrollo/CI)

PR vinculada a [#252](https://github.com/sergteje/Arquitectura/issues/252). La prueba es opt-in mediante **Actions → k6 disposable HTTP pilot → Run workflow**; no se ejecuta en cada PR ni despliega un entorno. Usa una instancia efímera de SQL Server 2025, Redis y Host .NET 11 en el runner; URL fija `http://127.0.0.1:8080`. Sin Grafana Cloud, credenciales externas, servicios de producción ni dependencias runtime nuevas. Las cuentas, organizaciones y documentos son sintéticos y se destruyen con el runner.

## Herramienta y procedencia

No se usa el binario publicado de k6 OSS v2.4.0: la auditoría previa encontró dependencias con avisos conocidos. Se usa una compilación del código fuente oficial (AGPL-3.0 como herramienta ejecutable independiente), no una publicación oficial nueva.

- [Commit upstream](https://github.com/grafana/k6/commit/3c139175135bee559c5131f55a8bbfe30bb01129) `3c139175135bee559c5131f55a8bbfe30bb01129`, árbol `26c70fea7006969d248313578402d81288b37be6`. Firma verificada por GitHub; 27 commits por delante de v2.4.0, ninguno por detrás. OTel 1.48.0 en el vendor auditado.
- Toolchain oficial Go 1.26.12 linux/amd64, [descarga de Go](https://go.dev/dl/); SHA256 `625e6b3f7170876645a980a9c5813c1bba8b3182ba2d06f002b8dcbb599b9f1f`. Se verifica el archivo antes de extraerlo; build con `CGO_ENABLED=0 GOTOOLCHAIN=local GOPROXY=off GOSUMDB=off go build -mod=vendor -trimpath`, sin descargar módulos Go.
- Se auditan los 92 módulos vendorizados + stdlib/toolchain (94 consultas OSV) **antes** de compilar. Después se comprueban la revisión exacta y `vcs.modified=false`, y los 84 módulos realmente enlazados + stdlib/toolchain (86 consultas). Sin reemplazos de módulos, sin resultados paginados no comprobados. Se consulta también el paquete fuente en v2.4.0 y el commit exacto; el control positivo vulnerable de OTel 1.46.0 debe ser detectado. Si la auditoría falla o aparece un aviso, no se ejecuta el binario.
- El 27/12/2026 las tres comprobaciones (vendor 94, binario 86, fuente 2) devolvieron cero avisos. La información es puntual, no garantiza ausencia de vulnerabilidades futuras. El workflow repite la auditoría en cada ejecución.
- Dos compilaciones independientes de este pin generaron el mismo SHA256 de ejecutable: `9917c8cca6c50dffdd372b5db98c2ddc652ce3831bc881566ae7d10b9e466206`. El propio ejecutable reporta `k6 v2.0.0-20261215180121-3c139175135b (commit/3c13917513, go1.26.12, linux/amd64)`, una pseudoversión de build desde fuente, **no** v2.4.0 publicada. Se conserva el pin hasta verificar una futura publicación upstream segura.

El ejecutable es temporal; no se sube ni distribuye. El artefacto conserva solamente su digest, `go version -m`, consultas/respuestas OSV y resúmenes filtrados de pruebas.

## Fixture, corrección y límites

El DACPAC se publica en una base desechable y se aplica explícitamente `DataTable_Metadata_Seed.sql` y `Benchmarks/Fixture.sql` para **100.000 registros Weather**. El setup verifica el total y los 4.000 que tienen TemperatureC=0. Este dataset HTTP no es el [laboratorio SQL de 10 millones](partition-lab.md).

- Smoke: 3 iteraciones y 1 VU; login, definición de grid, 401 sin sesión, pertenencia permitida y 404 para empresa ajena real. Se crea un pronóstico para mañana UTC, se lanzan dos PUT en `http.batch` con la misma rowversion, se exige exactamente un 200 y un 409 `WEATHERFORECAST_CONFLICT`, versión nueva y GET fresh coherente; se borra el fixture con la versión ganadora. Después se validan páginas Weather, orden y filtro del grid.
- Carga: 70 s de rampa 1→2→5→10→0 (máximo 10 VUs, graceful stop 5 s). Cada iteración lee una de cinco páginas Weather, otra Grid ordenada y otra Grid filtrada, con pausa de 0,5 s. Se verifican HTTP 200, página, tamaño, total, IDs únicos, orden y filtro real. No se realizan escrituras, exportaciones ni trabajos durante la rampa.
- Gates de corrección: todos los checks=100%, cero respuesta inesperada, cero 429. El 409 esperado de CAS, 401 y 404 negativos se contabilizan aparte; los 4xx/5xx inesperados son métricas explícitas. No se fija un SLO de latencia ni se extrapola a producción, a 10 millones HTTP, a concurrencia ilimitada o a cache fría. Es un baseline de una sola ejecución en el runner, con páginas repetidas y SQL/Redis reales.

## Evidencia reproducible del 27/12/2026

[Run 52069196916](https://github.com/sergteje/Arquitectura/actions/runs/52069196916), head `6f7bbbd0d874039383de8c3deaa935531fe99455`, árbol `7091450359ff1a213e3f5124c05c54035bf373b1`. Jobs database y http en verde. Tras la prueba se elimina el trigger temporal de la rama; los scripts y la configuración efectiva del job permanecen idénticos.

Artefacto GitHub Actions `17959064139`, 9.782 bytes, SHA256 `73ae55d039025d7f10641a006d2e3deabc113c1bb4b1b3d4cb5d91be65e2a193`: ZIP descargado y hash/CRC comprobados. Retención 7 días; estos valores documentan la evidencia si caduca. Los JSON sólo contienen `root_group`, `metrics` y `durationMs`; se comprobó que no contienen claves de sesión ni cadenas con estructura JWT. Nunca se publica el `setup_data` de k6.

| Smoke | Resultado |
| --- | ---: |
| Duración | 1,43 s |
| Iteraciones / peticiones HTTP | 3 / 19 |
| Checks | 29/29 |
| Conflictos rowversion esperados | 1 |
| 429 / 4xx inesperados / 5xx | 0 / 0 / 0 |

| Carga | Resultado observado |
| --- | ---: |
| Duración efectiva | 70,52 s |
| Máximo VUs | 10 |
| Iteraciones / peticiones HTTP (incl. setup) | 423 / 1.271 |
| Ritmo medio de esta rampa (no capacidad máxima) | 18,02 peticiones/s |
| Checks | 2.540/2.540 |
| Respuestas inesperadas | 0/1.271 |
| 429 / 4xx inesperados / 5xx | 0 / 0 / 0 |

Latencias HTTP en ms (423 muestras por destino; ~6 peticiones/s de media por destino):

| Destino | p50 | p95 | p99 | Máx. |
| --- | ---: | ---: | ---: | ---: |
| Weather página | 3,71 | 9,86 | 12,16 | 27,44 |
| DataGrid orden | 173,98 | 329,41 | 475,58 | 517,82 |
| DataGrid filtro TemperatureC=0 | 20,55 | 48,91 | 99,48 | 255,08 |

Estas cifras incluyen respuestas HTTP reales de esta combinación concreta de dataset, caché y runner. Úselas para comparar futuras ejecuciones equivalentes; no son un benchmark de capacidad máxima ni una garantía de latencia. El ordenamiento merece medirse de nuevo frente al mismo fixture antes de decidir optimizaciones.

Antecedentes transparentes: el [run 52068660226](https://github.com/sergteje/Arquitectura/actions/runs/52068660226) también verificó y compiló el mismo binario (artefacto `17959656548`, SHA256 `97e68dd93b61953e8ca0dab7425b7739c80643a047ec9adf2a225c457353291b`), pero el smoke abortó 5/6 al intentar crear un fixture con fecha pasada. La corrección fue elegir mañana UTC conforme al contrato existente, sin tocar backend ni gates. No se obtuvo ni se atribuye ninguna métrica de carga a aquel intento.
