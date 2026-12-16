# Compatibilidad

Este documento distingue lo **probado** (con el resultado indicado) de lo **implementado pero no probado** en un entorno real. No se declara compatibilidad no comprobada.

## Sistema operativo

| Plataforma | Estado |
|---|---|
| Windows 10 Pro 22H2 (19045) x64 | ✅ Probado: desarrollo, pruebas automatizadas, EXE publicado, flujos con Power BI Desktop. |
| Windows 11 x64 | ⚠️ No probado. Mismas API (WPF, UI Automation, WIC); se espera compatibilidad. |
| Otro equipo sin herramientas de desarrollo | ⚠️ No probado en un segundo equipo. El EXE es autocontenido y su autodiagnóstico (`--self-test`) pasa en el equipo de compilación. |
| Windows de 32 bits / ARM64 | ❌ No compatible (solo se publica win-x64). |

Escalado: manifiesto PerMonitorV2. Probado visualmente a 100 % (1360×860 y 1080×720). Otros escalados: no probados en pantalla real.

## Power BI Desktop

| Versión / edición | Idioma | Estado |
|---|---|---|
| 2.160.1233.0 · Microsoft Store | Español | ✅ Detección, apertura, *Guardar*, *Guardar como* PBIX/PBIP, cierre sin guardar, detección de etiqueta de confidencialidad. |
| Instalación tradicional (MSI/EXE) | — | ⚠️ Detección implementada (registro y Program Files) pero no probada: no hay instalación tradicional en el equipo de pruebas. |
| Interfaz en inglés | — | ⚠️ Adaptadores implementados (AutomationId estables y textos en inglés en `DesktopUiStrings`), no probados. |
| Power BI Desktop para Report Server | — | ❌ No compatible con PBIP según Microsoft; no probado. |

Requisitos del **modo automatizado**: Power BI Desktop instalado para el usuario actual, sesión de escritorio interactiva (no servicio ni sesión bloqueada), sin otras ventanas modales de Power BI Desktop pendientes. La aplicación lanza su propia instancia y no interactúa con instancias abiertas por el usuario.

Requisitos del **modo asistido**: Power BI Desktop instalado; el usuario completa en Power BI Desktop la acción indicada (por ejemplo, elegir etiqueta de confidencialidad o *Guardar como* PBIX) y la aplicación detecta el archivo resultante.

Sin Power BI Desktop: los PBIX se generan y validan estructuralmente y quedan como **Generado pendiente de validación manual**. La conversión PBIP → PBIX no es posible sin Power BI Desktop.

## Formatos de entrada

| Formato | Estado |
|---|---|
| PBIX con informe **PBIR** (`Report/definition/**`) | ✅ Probado con el informe de ejemplo real y con informes sintéticos. |
| PBIX con informe **PBIR-Legacy** (`Report/Layout`) | ⚠️ Probado solo con informes sintéticos generados por las pruebas; no con un PBIX real de Power BI Desktop. |
| Proyecto **PBIP** (PBIR + TMDL + `cache.abf`) | ✅ Análisis, aplicación y verificación del modelo probados; la conversión a PBIX en Desktop se detiene correctamente cuando la organización exige etiqueta (no probado tras elegir la etiqueta). |
| PBIP con modelo fuera de la carpeta del proyecto | ❌ Rechazado de forma segura (no se puede copiar aisladamente). |
| PBIP sin `cache.abf` | ⚠️ Se procesa y se advierte que el PBIX no contendrá datos importados hasta actualizar. |
| PBIT, PBIDS, archivos de Report Server | ❌ No admitidos. |
| PBIX > 4 GB (ZIP64) | ❌ Rechazado con mensaje explícito (la reescritura no admite ZIP64). |
| PBIX cifrado o con protección que impida su lectura | ❌ Rechazado de forma segura. |

Conexiones: el inspector distingue informes con modelo importado e informes «thin» (conexión en directo / DirectQuery sin `DataModel`). La personalización solo afecta a la definición del informe; las conexiones no se tocan. **No probado** con informes reales de conexión en directo ni DirectQuery.

Etiquetas de confidencialidad: se detectan y se conservan (probado con «Corporate No Footer»). No se eluden ni se modifican.

## Salida

Siempre `.pbix`. Nunca se sobrescribe el original (comprobado por SHA-256 en todas las pruebas).

## Visuales

Catálogo reconocido (categorías seleccionables en el paso 6): barras, columnas, circular/anillo, líneas, áreas, combinados, tabla, matriz, tarjeta (clásica, nueva y multifila), KPI, medidor, segmentadores (clásico, avanzado, lista, texto), botones y navegadores, formas, cuadro de texto, imagen, mapas (mapa, coropleta, forma, Azure), dispersión, embudo, mapa de árbol, cascada, cinta, árbol de descomposición, influenciadores clave, P+R y grupos.

Probados con el informe real: botones, segmentadores, tarjetas, cuadros de texto, barras, tablas, columnas, imágenes, combinados, áreas, formas, líneas, circulares, dispersión, mapas y 2 visuales personalizados.

**Visuales personalizados**: solo se modifican propiedades de color reconocidas; el resto se conserva intacto y se genera una advertencia por visual. No se declara compatibilidad general.

Partes de formato: colores de datos, títulos, subtítulos, etiquetas de datos, ejes, leyendas, bordes, sombras, fondos de visual, página y lienzo, encabezados, iconos, textos, divisores y panel de filtros.

## Imágenes

PNG, JPEG, BMP, WebP (decodificador WIC de Windows) y SVG (validación segura y renderizado local). El soporte de WebP depende del códec WebP de Windows (incluido en Windows 10 1809+ y Windows 11).

## Limitaciones conocidas

- La conversión PBIX ↔ PBIP no tiene API: siempre requiere Power BI Desktop. La aplicación no la necesita para PBIX porque edita la definición PBIR interna.
- `SecurityBindings` se regenera solo cuando Power BI Desktop guarda el archivo; un PBIX generado con nivel «estructural» la omite y queda pendiente de validación manual (se abre correctamente en Desktop, que la vuelve a crear al guardar).
- Los colores de tema con `Percent` (tonos derivados) cambian si cambia su color base; no se pueden conservar automáticamente y se advierten.
- El análisis de contraste es indeterminado cuando el fondo efectivo depende de expresiones, del tema de un visual personalizado o no se puede determinar.
- La previsualización es esquemática; la representación real requiere abrir la copia temporal en Power BI Desktop.
- La estimación de desbordamiento de texto es aproximada (métricas de Segoe UI, no del motor de Power BI).
- No se embeben los esquemas JSON oficiales de temas; la validación de temas es estructural (claves de color, tipos y `dataColors`) y conserva propiedades desconocidas.
- Rutas de más de 260 caracteres en proyectos PBIP pueden fallar al guardar en Power BI Desktop (limitación documentada por Microsoft); se recomienda una carpeta temporal corta.
