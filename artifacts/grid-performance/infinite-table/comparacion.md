# Comparación local de cinco grids con un millón de filas

Apple M5 Pro · macOS ARM64 · Chromium 149.0.7827.55 headless · Playwright 1.52.0 · 2026-12-10 00:48 UTC. Un millón de filas × 20 columnas, viewport de 1400 × 1000 y CPU 1×. Mediana de cinco muestras tras un calentamiento, alternando los grids en contextos nuevos.

## Memoria tras el montaje

| Grid | Total según el benchmark (MiB) | Heap JS (MiB) | ArrayBuffers¹ (MiB) | WASM (MiB) |
|---|---:|---:|---:|---:|
| Infinite Table 12.0.0 | 89,80 | 89,80 | 0,00 | 0,00 |
| NetWasm AOT `31a7232` | 275,71 | 0,46 | -75,44 | 350,69 |
| AG Grid 36.3.0 | 213,52 | 213,38 | 0,13 | 0,00 |
| MUI X 9.19.0 | 145,12 | 145,10 | 0,03 | 0,00 |
| TanStack 9.3.1 | 302,15 | 286,89 | 15,26 | 0,00 |

¹ El benchmark fuerza una recolección de basura antes y después del montaje. Suma el incremento de heap JS, el incremento de respaldos externos de V8 (incluidos ArrayBuffers) y toda la memoria lineal WASM existente tras montar. Descuenta la memoria WASM no compartida de los respaldos de V8 para evitar doble contabilización. Un MiB equivale a 1.048.576 bytes. El informe original usa la etiqueta «MB». Cada columna muestra su propia mediana.

NetWasm copia las filas a objetos .NET antes del montaje cronometrado. La medición incluye las páginas de memoria lineal que ya contenían esas filas. Es una medida de memoria atribuida por el benchmark. El RSS del proceso, el pico durante la carga y los bytes vivos de objetos .NET son métricas distintas.

**Control de memoria.** La fórmula de upstream informa de 275,71 MiB para NetWasm. Incluye 350,69 MiB de memoria lineal WASM y un ajuste de -75,44 MiB en los respaldos de V8. En esta versión de Chromium el contador bruto de respaldos permaneció estable al ampliar una memoria WASM en 8 MiB. En cinco controles independientes, la capacidad WASM final más los incrementos de heap JS y respaldos brutos dio una mediana de **351,16 MiB**. Son medidas tras GC. La memoria física residente del proceso requiere otra medición. [Datos de los controles](full-1666607-20261210/memory-diagnostics.json).

## Tiempos y scroll

| Medición | Infinite Table | NetWasm AOT | AG Grid | MUI X | TanStack |
|---|---:|---:|---:|---:|---:|
| Primer render visible (ms) | 172,3 | 64,7 | 570,1 | 279,8 | 212,4 |
| Orden ascendente por texto (ms) | 880,4 | 260,9 | 2.038,0 | 2.331,2 | 3.019,3 |
| Orden descendente por texto (ms) | 1.008,5 | 77,2 | 2.153,2 | 2.419,4 | 2.971,3 |
| Orden ascendente por salario (ms) | 244,0 | 167,8 | 1.789,7 | 1.048,0 | 2.336,7 |
| Orden descendente por salario (ms) | 247,5 | 52,4 | 1.781,9 | 1.276,0 | 2.358,1 |
| Salto a una posición lejana (ms) | 22,5 | 14,4 | 21,9 | 14,3 | 9,5 |
| Intervalo entre frames en scroll vertical, p95 (ms) | 9,8 | 9,9 | 9,8 | 9,7 | 9,8 |
| Intervalo entre frames en scroll horizontal, p95 (ms) | 10,0 | 9,7 | 10,1 | 10,0 | 9,9 |
| Fotogramas completos del compositor en scroll vertical (%) | 99,7 | 98,6 | 58,8 | 99,2 | 99,2 |
| Fotogramas descartados por el compositor en scroll vertical (%) | 0,0 | 0,0 | 0,1 | 0,0 | 0,0 |
| Capturas con filas en blanco en scroll rápido (%) | 0,0 | 0,0 | 0,0 | 1,8 | 0,0 |
| Actualización de 1.000 filas (ms) | 179,5 | 11,4 | 49,1 | 310,2 | 185,2 |
| Actualización de 1.000 filas, vista ordenada (ms) | 263,0 | 21,1 | 2.290,3 | 963,6 | 2.539,2 |
| Actualización de 1.000 filas, vista filtrada (ms) | 139,7 | 16,8 | 131,8 | 333,3 | 532,3 |
| Actualización de 1.000 filas, vista agrupada (ms) | 409,0 | 12,5 | — | — | 688,7 |
| Retraso al finalizar el flujo de 50 lotes/s (ms) | 211,5 | 10,9 | 47,5 | 428,7 | 221,1 |
| Fluidez durante el flujo, fotogramas por segundo enviados por el hilo principal | 13,6 | 120,0 | 29,0 | 6,5 | 5,3 |
| Retraso al finalizar el flujo, vista ordenada (ms) | 437,6 | 13,6 | 2.764,7 | 1.468,8 | 3.303,0 |
| Retraso al finalizar el flujo, vista filtrada (ms) | 147,6 | 11,0 | 163,0 | 425,1 | 623,6 |
| Retraso al finalizar el flujo, vista agrupada (ms) | 688,3 | 10,5 | — | — | 1.022,4 |
| Capturas con huecos / capturas totales en las cinco pasadas | 0 / 574 | 0 / 574 | 0 / 573 | 8 / 570 | 3 / 576 |
| Última fila alcanzable | 1.000.000 | 1.000.000 | 1.000.000 | 838.860 | 838.860 |

Checksum verificado en los cinco grids: `1000000:19e5eebe`. El montaje comienza con las filas preparadas. El filtro conserva salarios ≥ 115.000. La agrupación exige una suma actualizada de salarios por departamento y se ejecuta en NetWasm AOT, Infinite Table y TanStack. Las capturas con huecos se cuentan sobre los fotogramas entregados por el compositor durante la rueda a 20.000 px/s. El porcentaje de la tabla es la mediana de cinco pasadas; la penúltima fila suma capturas de las cinco.

## Comparación con la pasada anterior

| Medición de NetWasm AOT | Pasada anterior | Pasada actual |
|---|---:|---:|
| Montaje visible (ms) | 63,0 | 64,7 |
| Orden ascendente por texto (ms) | 261,8 | 260,9 |
| Orden ascendente por salario (ms) | 171,8 | 167,8 |
| Salto de scroll (ms) | 10,3 | 14,4 |
| Scroll vertical (callbacks/s) | 60,0 | 119,0 |
| Actualización de 1.000 filas (ms) | 12,0 | 11,4 |
| Flujo plano (retraso final en ms) | 19,7 | 10,9 |
| Memoria según el PR (MiB) | 275,7 | 275,7 |
| Memoria lineal WASM (MiB) | 350,7 | 350,7 |

La pasada completa de referencia usó la revisión 4c69d30 y la misma versión de Chromium e Infinite Table. Las condiciones del monitor pueden cambiar la cadencia y los tiempos hasta el siguiente fotograma.

## Actualizaciones agrupadas en NetWasm AOT

| NetWasm por clave | Pasada agrupada anterior | Pasada completa actual |
|---|---:|---:|
| Actualización de 1.000 filas (ms) | 11,5 | 12,5 |
| Peor actualización por pasada (ms) | 13,6 | 13,1 |
| Retraso final (ms) | 7,9 | 10,5 |
| Fotogramas confirmados/s | 120,1 | 120,0 |
| Bloqueo (ms) | 0,0 | 0,0 |

Ambas series agrupadas usan el mismo binario (31a7232) y actualizaciones por clave. El control de lista completa de la sesión anterior se conserva en [su informe](grouped-31a7232/full.md).

Pasada `full-1666607-20261210` · 17 escenarios · 405 muestras. La revisión de la rama es 1666607. El binario y el adaptador proceden de 31a7232. [Informe completo](report.md) · [Muestras originales](results.json) · [Pasada completa anterior](main-4c69d30-pr1/results.json) · [Referencia agrupada anterior](grouped-31a7232/keyed.json).
