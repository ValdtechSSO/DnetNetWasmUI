# Comparación local de cinco grids con un millón de filas

Apple M5 Pro · macOS ARM64 · Chromium 149.0.7827.55 headless · Playwright 1.52.0 · NetWasm AOT `b81c367 AOT` · datos íntegramente en el navegador. Mediana de cinco muestras tras un calentamiento, alternando el orden de los grids.

| Medición | Infinite Table | NetWasm AOT | AG Grid | MUI X | TanStack |
|---|---:|---:|---:|---:|---:|
| Primer render visible (ms) | 165,0 | 63,4 | 563,3 | 263,6 | 220,3 |
| Orden ascendente por texto (ms) | 1.019,9 | 267,0 | 2.221,0 | 2.628,6 | 3.489,8 |
| Orden descendente por texto (ms) | 1.034,9 | 56,8 | 2.558,2 | 2.656,2 | 3.358,9 |
| Orden ascendente por salario (ms) | 243,4 | 164,4 | 1.940,4 | 1.036,4 | 2.524,4 |
| Orden descendente por salario (ms) | 232,4 | 50,9 | 1.914,1 | 1.341,6 | 2.470,4 |
| Salto a una posición lejana (ms) | 13,0 | 7,2 | 11,9 | 7,1 | 4,6 |
| Intervalo entre frames en scroll vertical, p95 (ms) | 8,8 | 8,7 | 8,7 | 8,7 | 8,9 |
| Intervalo entre frames en scroll horizontal, p95 (ms) | 9,0 | 8,7 | 9,2 | 9,1 | 13,8 |
| Fotogramas completos del compositor en scroll vertical (%) | 99,9 | 98,9 | 59,2 | 99,4 | 99,3 |
| Fotogramas descartados por el compositor en scroll vertical (%) | 0,0 | 0,0 | 0,0 | 0,0 | 0,0 |
| Capturas con filas en blanco en scroll rápido (%) | 0,0 | 0,0 | 0,0 | 0,0 | 0,9 |
| Actualización de 1.000 filas (ms) | 146,8 | 16,7 | 63,3 | 218,1 | 183,0 |
| Actualización de 1.000 filas, vista ordenada (ms) | 232,0 | 23,8 | 2.066,5 | 867,4 | 2.197,0 |
| Actualización de 1.000 filas, vista filtrada (ms) | 131,4 | 17,7 | 129,3 | 317,9 | 520,4 |
| Actualización de 1.000 filas, vista agrupada (ms) | 361,4 | — | — | — | 650,4 |
| Retraso al finalizar el flujo de 50 lotes/s (ms) | 166,3 | 10,4 | 57,1 | 329,4 | 341,8 |
| Fluidez durante el flujo, fotogramas por segundo enviados por el hilo principal | 15,8 | 120,0 | 29,9 | 7,9 | 5,6 |
| Retraso al finalizar el flujo, vista ordenada (ms) | 276,6 | 11,4 | 2.304,8 | 1.182,5 | 2.597,3 |
| Retraso al finalizar el flujo, vista filtrada (ms) | 144,3 | 10,4 | 138,7 | 571,4 | 966,9 |
| Retraso al finalizar el flujo, vista agrupada (ms) | 370,4 | — | — | — | 821,9 |
| Capturas con huecos / capturas totales en las cinco pasadas | 0 / 570 | 0 / 571 | 2 / 575 | 2 / 572 | 4 / 568 |
| Última fila alcanzable | 1.000.000 | 1.000.000 | 1.000.000 | 838.860 | 838.860 |

El checksum sobre los 20 millones de valores ha coincidido en todos los grids (`1000000:19e5eebe`). El montaje comienza con la aplicación y las filas preparadas. La tabla distingue la acción de ordenar inicialmente del coste de mantener una vista ordenada, filtrada o agrupada mientras llegan cambios. El filtro por salario conserva aproximadamente la mitad del millón (`salary >= 115000`). El agrupamiento exige mostrar y actualizar la suma de salarios en diez departamentos.

El scroll rápido usa una rueda a 20.000 px/s. La métrica de capturas con blancos inspecciona el fotograma que entregó el compositor y puede detectar huecos entre dos muestras del hilo principal. La rueda recorre la misma distancia física, aunque cada grid traduce esa distancia a un número de filas distinto.

Los cinco grids superan la validación en los 15 escenarios comunes (incluidos los dos escenarios filtrados con salarios decimales). Solo Infinite Table y TanStack participan en los dos escenarios de agrupamiento con suma agregada por departamento (395 mediciones válidas en 17 escenarios).

El heap JavaScript que publica el informe completo no incluye la memoria lineal de WebAssembly. Para NetWasm, la entrada se copia desde los datos compartidos a objetos .NET antes del montaje. El tiempo de montaje excluye esa copia.

[Código y metodología de Infinite Table](https://github.com/infinite-table/datagrid-performance-comparison/tree/743e496aae56aeacdac13fe3409a9586fafd8f98) · [Informe por escenario](report.md) · [Muestras originales](results.json)
