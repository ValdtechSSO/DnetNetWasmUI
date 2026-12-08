# Comparación local de cinco grids con un millón de filas

Apple M5 Pro · macOS ARM64 · Chromium 149.0.7827.55 headless · Playwright 1.52.0 · datos íntegramente en el navegador. Mediana de cinco muestras tras un calentamiento, alternando el orden de los grids.

| Medición | Infinite Table | NetWasm AOT | AG Grid | MUI X | TanStack |
|---|---:|---:|---:|---:|---:|
| Primer render visible (ms) | 174,9 | 666,6 | 571,9 | 278,1 | 221,4 |
| Orden ascendente por texto (ms) | 928,8 | 1.788,3 | 2.231,8 | 2.236,8 | 3.069,6 |
| Orden ascendente por salario (ms) | 245,1 | 1.289,8 | 1.816,4 | 950,3 | 2.329,4 |
| Salto a una posición lejana (ms) | 21,0 | 33,5 | 20,2 | 12,7 | 8,9 |
| Intervalo entre frames en scroll vertical, p95 (ms) | 9,0 | 16,7 | 9,0 | 8,9 | 9,0 |
| Intervalo entre frames en scroll horizontal, p95 (ms) | 9,0 | 16,7 | 9,0 | 9,0 | 9,0 |
| Fotogramas completos del compositor en scroll vertical (%) | 99,9 | 71,5 | 58,8 | 99,6 | 99,9 |
| Fotogramas descartados por el compositor en scroll vertical (%) | 0,0 | 0,0 | 0,0 | 0,0 | 0,0 |
| Capturas con filas en blanco en scroll rápido (%) | 0,0 | 0,0 | 0,0 | 0,0 | 0,0 |
| Actualización de 1.000 filas (ms) | 203,9 | 418,8 | 47,8 | 316,0 | 200,5 |
| Actualización de 1.000 filas, vista ordenada (ms) | 322,7 | 1.725,2 | 2.768,1 | 1.146,9 | 3.098,2 |
| Actualización de 1.000 filas, vista filtrada (ms) | 134,8 | Fallo de filtro | 131,0 | 330,0 | 538,3 |
| Actualización de 1.000 filas, vista agrupada (ms) | 487,1 | — | — | — | 820,1 |
| Retraso al finalizar el flujo de 50 lotes/s (ms) | 325,9 | 580,5 | 64,7 | 518,7 | 339,9 |
| Fluidez durante el flujo, fotogramas por segundo enviados por el hilo principal | 8,8 | 1,1 | 25,9 | 4,7 | 4,6 |
| Retraso al finalizar el flujo, vista ordenada (ms) | 341,7 | 2.949,2 | 3.396,3 | 1.889,8 | 4.434,7 |
| Retraso al finalizar el flujo, vista filtrada (ms) | 144,8 | Fallo de filtro | 138,0 | 419,5 | 695,1 |
| Retraso al finalizar el flujo, vista agrupada (ms) | 614,6 | — | — | — | 994,0 |
| Capturas con huecos / capturas totales en las cinco pasadas | 0 / 577 | 0 / 578 | 0 / 580 | 2 / 581 | 1 / 576 |
| Última fila alcanzable | 1.000.000 | 1.000.000 | 1.000.000 | 838.860 | 838.860 |

El checksum sobre los 20 millones de valores ha coincidido en todos los grids (`1000000:19e5eebe`). El montaje comienza con la aplicación y las filas preparadas. La tabla distingue la acción de ordenar inicialmente del coste de mantener una vista ordenada, filtrada o agrupada mientras llegan cambios. El filtro por salario conserva aproximadamente la mitad del millón. El agrupamiento exige mostrar y actualizar la suma de salarios en diez departamentos.

El scroll rápido usa una rueda a 20.000 px/s. La métrica de capturas con blancos inspecciona el fotograma que entregó el compositor y puede detectar huecos entre dos muestras del hilo principal. La rueda recorre la misma distancia física, aunque cada grid traduce esa distancia a un número de filas distinto.

En los dos escenarios con salarios filtrados, NetWasm no supera la validación del contenido. Su filtro numérico avanzado usa `int.TryParse` y descarta salarios decimales. La fila 1 (133.805,55) debe pasar el filtro. La primera fila que mostró NetWasm fue la 80 (124.979). Se conservan las mediciones de los cuatro grids que pasaron la comprobación. Solo Infinite Table y TanStack participan en el caso de agrupamiento con suma.

El heap JavaScript que publica el informe completo no incluye la memoria lineal de WebAssembly. Para NetWasm, la entrada se copia desde los datos compartidos a objetos .NET antes del montaje. El tiempo de montaje excluye esa copia.

[Código y metodología de Infinite Table](https://github.com/infinite-table/datagrid-performance-comparison/tree/743e496aae56aeacdac13fe3409a9586fafd8f98) · [Informe por escenario](report.md) · [Muestras originales](results.json)
