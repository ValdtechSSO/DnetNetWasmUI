import { t } from "./locale.mjs";
import { targetMs, minimumMs, maxBlockMs } from "./benchmark.mjs";

// run_simd.py also renders the two controls in its temporary, local copy.
export const photonBuild = {
    simd: { label: "Rust · SIMD128", name: "Photon 0.3.3 +simd128" },
    control: { label: "Rust · scalar", name: "Photon 0.3.3 -simd128" },
    npm: { label: "Rust · npm", name: "Photon 0.3.3 npm" }
}[document.documentElement.dataset.photonBuild];

export function methodology(container) {
    const sections = [
        [t("Qué se compara", "What we compare"),
            t(`${photonBuild.name} en Rust/WASM y Dnet.Image en C# con NetWasm AOT 0.16.1 reciben los mismos bytes RGBA. Los algoritmos, la memoria y la interoperabilidad pueden diferir. Los resultados describen estas implementaciones y el navegador utilizado. No permiten generalizar a los lenguajes ni al editor completo.`,
              `${photonBuild.name} in Rust/WASM and Dnet.Image in C# with NetWasm AOT 0.16.1 receive the same RGBA bytes. Algorithms, memory use and bindings can differ. These results describe the two implementations in this browser. They cannot establish language superiority or predict editor performance.`)],
        [t("Compilación y SIMD", "Builds and SIMD"),
            document.documentElement.dataset.photonBuild === "simd"
                ? t("Ambas compilaciones usan SIMD. Recompilamos photon-rs 0.3.3 sin modificar su código ni su Cargo.lock, con rustc nightly del 04/01/2025, +simd128 y wasm-bindgen 0.2.95. El módulo de npm no usa SIMD. El compilador decide qué partes vectorizar. El CSV identifica la compilación de Photon.",
                    "Both builds use SIMD. We rebuilt photon-rs 0.3.3 from unchanged source and Cargo.lock with rustc nightly 2025-01-04, +simd128 and wasm-bindgen 0.2.95. The npm module has no SIMD. The compiler decides which code to vectorize. The CSV identifies the Photon build.")
                : t("Prueba de control local. Solo Dnet.Image usa SIMD.", "Local control run. Only Dnet.Image uses SIMD.")],
        [t("148 funciones", "148 functions"),
            t("La serie recorre las exportaciones en orden fijo con un ajuste por función. Algunos nombres comparten algoritmos. Los métodos PNG, JPEG y WebP se prueban aparte. Dolomitas se utilizó durante la optimización. Repite la prueba con tus propias imágenes. Se ejecutan 140 funciones en un worker y 8 en la página.",
              "The suite visits exports in fixed order with one setting per function. Some names share algorithms. PNG, JPEG and WebP encoders are separate. Dolomitas was used during optimisation. Try your own images too. A worker runs 140 functions and the page runs eight.")],
        [t("Rondas y bloques", "Rounds and blocks"),
            t(`Un calentamiento por motor estima cuántas llamadas caben en ${targetMs} ms para el más rápido. Ambos usan el mismo número, hasta 64, con un presupuesto estimado de 64 MiB para las salidas por pareja. El límite estimado es de ${maxBlockMs} ms para el más lento, con un mínimo de una llamada. Cada llamada parte de la entrada original. Las diez rondas predeterminadas alternan el orden, primero Rust en las impares. El mensaje de inicio, to_image_data, gris selectivo y ruido usan una llamada por ronda.`,
              `One warm-up per engine estimates how many calls the faster engine needs for ${targetMs} ms. Both use the same count, up to 64, targeting at most 64 MiB of retained outputs per pair. The slower block has an estimated ${maxBlockMs} ms limit with a minimum of one call. Every call starts from the original input. The default ten rounds alternate order, Rust first in odd rounds. Startup, to_image_data, selective greyscale and noise use one call per round.`)],
        [t("Dos cronómetros", "Two timers"),
            t("Con transferencias mide el bloque continuo, incluidas preparación, llamada, lectura del resultado y liberación explícita. Solo operación suma los intervalos internos con la entrada cargada e incluye la interoperabilidad necesaria. Ambos tiempos se dividen por las llamadas del bloque. Quedan fuera el arranque, la decodificación inicial, la mensajería, las comprobaciones y la vista previa. Para Base64, Rust prepara antes el mismo archivo para ambos.",
              "With transfers measures the continuous block including setup, calls, output readback and explicit cleanup. Operation only sums the inner intervals with input loaded, including required interop. Both times are divided by calls per block. Startup, initial decoding, messaging, verification and preview rendering are outside. Rust prepares the same Base64 input for both before timing.")],
        [t("Memoria lineal WASM", "Wasm linear memory"),
            t("En los filtros de imagen, C# reutiliza el destino si las dimensiones coinciden. Cada llamada copia todos los píxeles de entrada y devuelve una salida independiente. Mostramos la capacidad al final de la prueba y su crecimiento desde antes del calentamiento. Las instancias se reutilizan por separado en la página y en el worker. La capacidad incluye páginas reservadas de pruebas anteriores. Un crecimiento cero no significa cero asignaciones. No se incluyen JavaScript, Canvas ni la memoria total del navegador. El CSV indica el contexto y los bytes antes y después del calentamiento y tras cada bloque. Las lecturas quedan fuera del cronómetro y no puntúan.",
              "For image filters, C# reuses the destination when dimensions match. Every call copies all input pixels and returns independent output. We show final capacity and growth since before warm-up. The page and worker reuse separate instances. Capacity includes pages reserved by earlier tests. Zero growth does not mean zero allocations. JavaScript, Canvas and browser process memory are excluded. The CSV records context and bytes before and after warm-up and after each block. Readings are outside the timer and do not affect scoring.")],
        [t("Paridad antes de velocidad", "Parity before speed"),
            t("Comparamos dimensiones y bytes en cada llamada medida. La vista conserva el primer fallo o el último resultado y amplifica las diferencias 8×. Se validan aparte los empates de intensidad en óleo, el gris selectivo sin salida Rust y el ruido con semilla fija en C#. Solo cuentan resultados exactos. Excluimos también run (texto) y to_image_data, donde Rust puede devolver una vista de memoria reutilizable y C# mantiene copias independientes.",
              "We check dimensions and bytes for every measured call. The preview keeps the first failure or the last result and amplifies differences 8×. Oil intensity ties, selective greyscale without Rust output and seeded C# noise are checked separately. Only exact results qualify. We also exclude run (text) and to_image_data, where Rust can return a view into reusable memory while C# owns independent copies.")],
        [t("Decodificación JPEG", "JPEG decoding"),
            t("La serie usa PNG para Base64. Si eliges JPEG en base64_to_image, la ruta SIMD del decodificador de Photon puede producir píxeles distintos. El laboratorio muestra esas diferencias y excluye la medición del ranking.",
              "The suite uses PNG for Base64. If you select JPEG for base64_to_image, Photon's SIMD decoder can produce different pixels. The lab displays any differences and excludes that measurement from the ranking.")],
        [t("Cómo se decide", "How results are classified"),
            t(`Cada motor necesita una mediana de bloque de al menos ${minimumMs} ms en la métrica elegida. Agrupamos las diferencias por llamada de hasta 0,1 ms o el 5 % del tiempo menor, lo que sea mayor. Es un margen descriptivo. La cifra global es la mediana de los cocientes Rust/C# de todas las funciones admitidas, incluidas las cercanas. Un valor mayor que 1 favorece a C#.`,
              `Both engines need a median block of at least ${minimumMs} ms for the selected metric. Differences up to 0.1 ms per call or 5% of the faster median, whichever is larger, count as close. This is a descriptive margin. The overall figure is the median of Rust/C# ratios across all eligible functions, including close results. Above 1 favours C#.`)],
        [t("Cómo reproducirlo", "How to reproduce"),
            t("Borra el historial, elige diez rondas, ejecuta la serie y exporta el CSV. Guarda la versión del navegador y el equipo. Los campos en ns son tiempos de bloque convertidos de performance.now(). La precisión depende del navegador. La carga, la memoria y la temperatura pueden cambiar los resultados. El CSV usa nombres de campo estables en inglés.",
              "Clear history, select ten rounds, run the suite and export CSV. Record the browser version and hardware. Fields in ns are block times converted from performance.now(). Precision depends on the browser. Load, memory and temperature can change results. CSV field names are stable in English.")]
    ];
    container.replaceChildren();
    for (const [title, body] of sections) {
        const heading = document.createElement("h3"), paragraph = document.createElement("p");
        heading.textContent = title;
        paragraph.textContent = body;
        container.append(heading, paragraph);
    }
    for (const [name, path] of [[t("Cronómetro", "Timer"), "benchmark.mjs"], [t("Verificación", "Verification"), "compare.mjs"],
        [t("Adaptadores", "Adapters"), "measure.mjs"], [t("Catálogo", "Catalogue"), "operations.mjs"],
        [t("Reproducir la prueba SIMD", "Reproduce the SIMD comparison"),
            "https://github.com/ValdtechSSO/DnetNetWasmUI/blob/main/samples/DnetImageLab/SIMD.md"]]) {
        const link = document.createElement("a");
        link.href = path;
        link.textContent = name;
        link.target = "_blank";
        link.rel = "noopener";
        container.append(link, "  ");
    }
}
