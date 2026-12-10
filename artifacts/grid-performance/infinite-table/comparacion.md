# Comparación local de cinco grids con un millón de filas

Apple M5 Pro · macOS ARM64 · Chromium 149.0.7827.55 headless · Playwright 1.52.0 · 2026-12-09 22:57 UTC. Un millón de filas × 20 columnas, viewport de 1400 × 1000 y CPU 1×. Mediana de cinco muestras tras un calentamiento, alternando los grids en contextos nuevos.

## Actualizaciones agrupadas en NetWasm AOT

Chromium 149.0.7827.55 headless, Apple M5 Pro, 1.000.000 de filas × 20 columnas, diez departamentos contraídos.
El benchmark verifica el valor visible de cada suma salarial. Las dos ejecuciones usan el mismo binario de NetWasm (`31a7232`),
los mismos datos y un calentamiento seguido de cinco muestras por grid y escenario.

| Grid y API | Actualización mediana | Peor actualización¹ | Retraso final | Fotogramas confirmados/s | Tiempo bloqueado |
|---|---:|---:|---:|---:|---:|
| NetWasm AOT · por clave | 11,5 ms | 13,6 ms | 7,9 ms | 120,1 | 0,0 ms |
| NetWasm AOT · lista completa | 13,2 ms | 18,9 ms | 10,3 ms | 120,0 | 0,0 ms |
| Infinite Table | 426,7 ms | 434,5 ms | 805,0 ms | 4,1 | 4.155,9 ms |
| TanStack Table | 687,5 ms | 900,6 ms | 1.174,9 ms | 1,4 | 4.799,2 ms |

¹ Cada muestra contiene cinco actualizaciones de 1.000 filas. La tabla muestra la mediana de los cinco máximos.
El flujo envía 50 lotes de 100 filas por segundo durante cuatro segundos. El retraso final mide desde la llegada
del último lote hasta el primer fotograma confirmado con las sumas correctas.

Las referencias de Infinite Table y TanStack corresponden a la ejecución por clave. Ambas referencias también se
midieron en la ejecución con lista completa. El informe original de `4c69d30` carecía de las sumas por departamento
en NetWasm y no proporciona un tiempo anterior para estas dos pruebas.

[Informe por clave](grouped-31a7232/keyed.md) · [JSON por clave](grouped-31a7232/keyed.json) ·
[Informe con lista completa](grouped-31a7232/full.md) · [JSON con lista completa](grouped-31a7232/full.json).

## Memoria tras el montaje

| Grid | Total según el PR (MiB) | Heap JS (MiB) | ArrayBuffers¹ (MiB) | WASM (MiB) |
|---|---:|---:|---:|---:|
| Infinite Table 12.0.0 | 89,79 | 89,79 | 0,00 | 0,00 |
| NetWasm AOT `4c69d30` | 275,71 | 0,46 | -75,44 | 350,69 |
| AG Grid 36.3.0 | 213,52 | 213,39 | 0,13 | 0,00 |
| MUI X 9.19.0 | 145,12 | 145,10 | 0,03 | 0,00 |
| TanStack 9.3.1 | 302,15 | 286,88 | 15,26 | 0,00 |

¹ El benchmark fuerza una recolección de basura antes y después del montaje. Suma el incremento de heap JS, el incremento de respaldos externos de V8 (incluidos ArrayBuffers) y toda la memoria lineal WASM existente tras montar. Descuenta la memoria WASM no compartida de los respaldos de V8 para evitar doble contabilización. Un MiB equivale a 1.048.576 bytes. El informe original usa la etiqueta «MB». Cada columna muestra su propia mediana.

NetWasm copia las filas a objetos .NET antes del montaje cronometrado. La medición incluye las páginas de memoria lineal que ya contenían esas filas. Es una medida de memoria atribuida por el benchmark. El RSS del proceso, el pico durante la carga y los bytes vivos de objetos .NET son métricas distintas.

### Comprobación independiente en Chromium 149

**El total de 275,71 MiB que publica el PR infravalora a NetWasm en esta máquina.** En cinco controles independientes, su memoria lineal pasó de 275,25 MiB antes del montaje a 350,69 MiB después. El contador de respaldos de V8 apenas cambió. Al descontar de ese contador el crecimiento de WASM, la fórmula del PR introduce un ajuste de −75,44 MiB.

En cada control abrimos además una página vacía en el mismo Chromium. Al ampliar una memoria WASM no compartida de 16 a 24 MiB, el contador de respaldos permaneció estable. Al crear un ArrayBuffer de 16 MiB, el contador aumentó aproximadamente 16 MiB. Esta comprobación distingue los dos tipos de asignación para esta versión de Chromium.

**Estimación de NetWasm en los cinco controles: 351,16 MiB** (mediana). Para conservar el alcance de la métrica del PR en este navegador, sumamos la memoria WASM final, el cambio de heap JS y el cambio bruto de respaldos de V8. Esta estimación se presenta aparte de las 395 muestras oficiales. Mide capacidad lineal y deltas de memoria del grid tras GC. La RAM física residente de la pestaña requiere otra medición.

| Control | WASM antes (bytes) | WASM después (bytes) | Δ heap JS (bytes) | Δ respaldos V8 brutos (bytes) | Estimación (MiB) |
|---:|---:|---:|---:|---:|---:|
| 1 | 288620544 | 367722496 | 496220 | 759 | 351,16 |
| 2 | 288620544 | 367722496 | 496060 | 759 | 351,16 |
| 3 | 288620544 | 367722496 | 496116 | 759 | 351,16 |
| 4 | 288620544 | 367722496 | 496060 | 759 | 351,16 |
| 5 | 288620544 | 367722496 | 496220 | 759 | 351,16 |

Los controles usaron procesos Chromium nuevos, el mismo ejecutable, la página NetWasm de producción, el tamaño del viewport de la suite y una recolección de basura en ambos extremos. El tiempo de estas comprobaciones queda fuera del benchmark.

## Tiempos y scroll

| Medición | Infinite Table | NetWasm AOT | AG Grid | MUI X | TanStack |
|---|---:|---:|---:|---:|---:|
| Primer render visible (ms) | 169,0 | 63,0 | 566,2 | 265,9 | 211,2 |
| Orden ascendente por texto (ms) | 869,5 | 261,8 | 2.004,7 | 2.078,3 | 2.959,5 |
| Orden descendente por texto (ms) | 948,6 | 60,9 | 2.125,8 | 2.188,4 | 2.960,8 |
| Orden ascendente por salario (ms) | 223,4 | 171,8 | 1.567,8 | 780,6 | 1.979,7 |
| Orden descendente por salario (ms) | 226,2 | 89,7 | 1.576,5 | 1.050,6 | 1.947,6 |
| Salto a una posición lejana (ms) | 23,8 | 10,3 | 20,9 | 13,6 | 10,4 |
| Intervalo entre frames en scroll vertical, p95 (ms) | 16,7 | 16,7 | 16,7 | 16,8 | 16,7 |
| Intervalo entre frames en scroll horizontal, p95 (ms) | 16,7 | 16,7 | 16,8 | 16,8 | 16,7 |
| Fotogramas completos del compositor en scroll vertical (%) | 99,7 | 99,4 | 58,6 | 99,5 | 99,7 |
| Fotogramas descartados por el compositor en scroll vertical (%) | 0,0 | 0,0 | 0,0 | 0,0 | 0,0 |
| Capturas con filas en blanco en scroll rápido (%) | 0,0 | 0,0 | 5,4 | 66,2 | 62,2 |
| Actualización de 1.000 filas (ms) | 147,4 | 12,0 | 63,6 | 229,1 | 177,9 |
| Actualización de 1.000 filas, vista ordenada (ms) | 238,1 | 20,4 | 2.054,7 | 891,5 | 2.327,5 |
| Actualización de 1.000 filas, vista filtrada (ms) | 131,4 | 17,7 | 128,5 | 335,2 | 498,4 |
| Actualización de 1.000 filas, vista agrupada (ms) | 371,6 | — | — | — | 648,8 |
| Retraso al finalizar el flujo de 50 lotes/s (ms) | 268,6 | 19,7 | 46,8 | 355,9 | 349,1 |
| Fluidez durante el flujo, fotogramas por segundo enviados por el hilo principal | 13,7 | 60,0 | 29,7 | 7,8 | 5,5 |
| Retraso al finalizar el flujo, vista ordenada (ms) | 298,6 | 18,9 | 2.281,0 | 1.240,7 | 2.688,2 |
| Retraso al finalizar el flujo, vista filtrada (ms) | 206,3 | 19,6 | 134,3 | 597,8 | 761,8 |
| Retraso al finalizar el flujo, vista agrupada (ms) | 612,1 | — | — | — | 1.159,7 |
| Capturas con huecos / capturas totales en las cinco pasadas | 0 / 370 | 3 / 370 | 24 / 370 | 241 / 370 | 228 / 369 |
| Última fila alcanzable | 1.000.000 | 1.000.000 | 1.000.000 | 838.860 | 838.860 |

Checksum verificado en los cinco grids: `1000000:19e5eebe`. El montaje comienza con las filas preparadas. El filtro conserva salarios ≥ 115.000. La agrupación exige una suma actualizada de salarios por departamento y se ejecuta en Infinite Table y TanStack. Las capturas con huecos se cuentan sobre los fotogramas entregados por el compositor durante la rueda a 20.000 px/s. El porcentaje de la tabla es la mediana de cinco pasadas; la penúltima fila suma capturas de las cinco.

## Comparación con la pasada anterior

| Medición de NetWasm AOT | Pasada anterior | Pasada actual |
|---|---:|---:|
| Primer render visible (ms) | 63,4 | 63,0 |
| Orden ascendente por texto (ms) | 267,0 | 261,8 |
| Orden ascendente por salario (ms) | 164,4 | 171,8 |
| Actualización de 1.000 filas (ms) | 16,7 | 12,0 |
| Heap JS retenido (MiB) | 0,46 | 0,46 |
| Memoria total según el PR (MiB) | Sin medir | 275,71 |

La referencia anterior usó NetWasm `b81c367` e Infinite Table 11.1.0; la actual usa NetWasm `4c69d30` e Infinite Table 12.0.0. La única serie histórica comparable de memoria es el heap JS. En el scroll vertical, las medianas de callbacks de animación de los cinco grids rondaron 60/s en esta pasada y 120/s en la anterior, con el mismo Chromium y los mismos parámetros. La cadencia observada condiciona las comparaciones de scroll, FPS y latencia hasta el siguiente fotograma entre pasadas.

Pasada `main-4c69d30-pr1` · 17 escenarios · 395 muestras medidas. [PR de memoria](https://github.com/infinite-table/react-datagrid-performance-comparison/pull/1) · [Revisión del benchmark](https://github.com/infinite-table/react-datagrid-performance-comparison/tree/1e5e92efd850c1b2d0eb06bd0f887345ec6abe1a) · [NetWasm compilado](https://github.com/ValdtechSSO/DnetNetWasmUI/tree/4c69d30bd0dd6e92463816a02f4f64dceedd72af) · [Informe por escenario](report.md) · [Muestras originales](results.json)
