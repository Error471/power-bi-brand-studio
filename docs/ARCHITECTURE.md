# Arquitectura

## Visión general

Power BI Brand Studio es una aplicación WPF (.NET 10, C#) con patrón MVVM, publicada como un único ejecutable autocontenido win-x64. La interfaz está completamente separada del motor de procesamiento: la lógica de informes vive en bibliotecas sin dependencias de UI y se prueba de forma aislada.

```
src/
├── BrandStudio.Core            Motor: formatos Power BI, análisis, colores, imágenes, textos, plan,
│                               validación, perfiles, temas, informes de modificaciones y pipeline.
├── BrandStudio.Automation      Power BI Desktop: detección, sesiones controladas, UI Automation, modo asistido.
├── BrandStudio.Infrastructure  Rutas (portable/local), configuración JSON versionada, registro JSONL,
│                               historial SQLite y biblioteca de temas.
└── BrandStudio.App             WPF/MVVM: sistema de diseño, shell, asistente, clientes, temas,
                                historial, configuración, diagnóstico; inyección de dependencias.
tests/BrandStudio.Tests         xUnit v3: Unit, Integration, Regression, Security, EndToEnd.
```

Dependencias entre proyectos: `App → Core, Automation, Infrastructure`; `Automation → Core`; `Infrastructure → Core`. `Core` no depende de ninguno.

## Componentes del núcleo (`BrandStudio.Core`)

| Área | Componentes | Responsabilidad |
|---|---|---|
| `PowerBI/Pbix` | `ZipPackage`, `PbixInspector`, `PbixWriter` | Lectura del paquete OPC; reescritura que copia en bruto (cabecera local + datos comprimidos) las entradas no modificadas, de modo que `DataModel` conserva exactamente sus bytes; elimina `SecurityBindings` y su *override* en `[Content_Types].xml` cuando cambia la definición; detección de etiqueta de confidencialidad (`docProps/custom.xml`), versión y modo de conexión. |
| `PowerBI/Pbir` | `PbirAdapter`, `LegacyLayoutAdapter` | Adaptadores de formato: PBIR (`Report/definition/**`) y PBIR-Legacy (`Report/Layout` con cadenas JSON incrustadas). Exponen un `ReportModel` común (páginas, visuales, recursos, temas). |
| `PowerBI/Pbip` | `PbipProject` | Proyecto `.pbip`: carpeta del informe, modelo semántico por `byPath` (solo dentro del proyecto), caché `.pbi/cache.abf`, copia aislada y hash del modelo. |
| `PowerBI/Json` | `JsonUnit`, `PbiExpr` | Unidades JSON editables con ruta estable y literales de expresión Power BI (`'#RRGGBB'`, `ThemeDataColor{ColorId,Percent}`). |
| `ColorEngine` | `ColorValue`, `ColorMath`, `ColorScanner`, `ColorInventory`, `SemanticClassifier`, `PaletteTools`, `ContrastAnalyzer` | RGBA/HEX, OKLab/OKLCH, CIEDE2000, WCAG; inventario de colores explícitos, heredados y de formato condicional; clasificación semántica por contexto; variantes, propuesta de correspondencias y extracción k-means en OKLab; análisis de contraste con fondos locales e indeterminados. |
| `ImageEngine` | `ImageInspector`, `SvgSanitizer`, `ImageAssets`, `LogoComposer` | Validación y decodificación de imágenes, SVG seguro (sin scripts, eventos, DTD ni referencias externas, incluidos estilos), hash exacto y perceptual, puntuación de logotipos y composición sin deformar sobre el lienzo original (PNG o SVG). |
| `TextEngine` | `TextEngine` | Localización de textos estáticos (títulos, cuadros de texto, botones, etiquetas, nombres de página opcionales) y aplicación de reglas, con estimación de desbordamiento. |
| `Processing` | `ReportAnalysis`, `PlanBuilder`, `ChangePlan`, `BrandingConfiguration`, `OutputNaming`, `BrandingPipeline` | Análisis completo, construcción del plan de cambios autorizado (simulación), nombres de salida y flujo transaccional. |
| `Validation` | `ModificationValidator` | Comparación semántica original/modificado (JSON a JSON, incluidas cadenas JSON incrustadas): solo rutas autorizadas, JSON válido, identificadores únicos, recursos referenciados, protecciones; integridad del paquete de salida (CRC y SHA-256 de partes protegidas). |
| `Profiles` | `BrandProfile`, `ProfileStore` | Perfiles versionados y paquetes `.pbbrand` validados (ver [PROFILE_FORMAT.md](PROFILE_FORMAT.md)). |
| `Themes` | `ThemeDocument`, `ThemeValidator` | Temas JSON: edición conservando propiedades desconocidas, validación, comparación y combinación. |
| `Reporting` | `ModificationReportWriter` | Informe de modificaciones HTML/JSON/CSV/TXT sin datos de negocio. |
| `Common` | `PathSafety`, `Hashing`, `Errors` | Rutas seguras (ZIP Slip, contención por segmentos), SHA-256, códigos de error tipados. |

## Flujo de procesamiento (`BrandingPipeline`)

```
 Origen (.pbix / .pbip)  ──►  1 Validar entrada (formato, permisos, bloqueo, espacio en disco)
                              2 Copia de trabajo aislada (Temp\job_xxx)        ◄── el original nunca se abre en escritura
                              3 Detectar Power BI Desktop
                              4 Leer estructura (adaptador PBIR / Legacy / PBIP)
                              5 Analizar (páginas, visuales, colores, imágenes, textos)
                              6 Plan de cambios (solo operaciones autorizadas)
                              7 Aplicar sobre la copia en memoria
                              8 Validar modificaciones (diff semántico: solo rutas del plan)
       PBIX ─────────────────┐                                         PBIP ──────────────────┐
  9 Hash de partes protegidas │                         9 Hash del modelo (TMDL + cache.abf)  │
 10 Reescribir PBIX           │                        10 Escribir cambios en la copia        │
    (DataModel byte a byte)   │                        11 Power BI Desktop: Guardar como PBIX │
 11 Validar paquete (CRC,     │                           (UI Automation)                     │
    SHA-256, reanálisis)      │                        12 Validar paquete y reanálisis        │
 12 Power BI Desktop: abrir y │                                                               │
    guardar una copia; DataModel idéntico                                                    │
       └──────────────────────┴──────────────────────────┬────────────────────────────────────┘
                                                         ▼
                              13 Publicación atómica en la ruta final (política de sobrescritura)
                              14 Comprobar que el original no ha cambiado (SHA-256)
                              15 Informe de modificaciones + historial
                              16 Limpieza de temporales (se conservan si falla y así se configura)
```

Cualquier comprobación fallida lanza `BrandStudioException` con un código tipado y el resultado no se publica. Los estados finales son:

- **Validado correctamente**: todas las comprobaciones y la validación en Power BI Desktop superadas, sin advertencias.
- **Generado con advertencias**: validado, con advertencias que revisar (etiqueta conservada, visuales personalizados, posibles desbordamientos…).
- **Generado pendiente de validación manual**: validación estructural correcta pero sin validación en Power BI Desktop (nivel estructural o Desktop no disponible).
- **Fallido** / **Cancelado**: no se publica ningún archivo.

## Motor de conversión

No existe API ni línea de comandos para convertir PBIX ↔ PBIP; Microsoft lo documenta como posible solo desde *Archivo › Guardar como* en Power BI Desktop. Por eso:

- **PBIX con informe PBIR o PBIR-Legacy** (camino principal): se edita la definición del informe dentro del paquete. El `DataModel` y el resto de partes del modelo se copian byte a byte, así que los datos importados se conservan sin actualizar. Como Power BI Desktop rechaza un paquete cuya definición no coincide con `SecurityBindings`, esta parte se omite y Power BI Desktop la regenera al guardar. La validación en Desktop abre una copia, la guarda y verifica que el `DataModel` sigue idéntico por SHA-256 antes de aceptar la versión normalizada.
- **PBIP**: los cambios se escriben en una copia completa del proyecto y Power BI Desktop la guarda como PBIX. Power BI Desktop vuelve a serializar el modelo desde `cache.abf`, por lo que se compara el modelo del proyecto (SHA-256 de TMDL y caché) antes y después de aplicar cambios, y el PBIX resultante se valida estructuralmente.

Detalles y resultados de la validación: [FEASIBILITY.md](FEASIBILITY.md).

## Motor de personalización

- **Colores**: `ColorScanner` recorre únicamente propiedades de formato conocidas de visuales, páginas, lienzo, filtros y tema. Las sustituciones se aplican en un único paso sobre los valores originales (mapa origen → destino), por lo que nunca se encadenan. El formato condicional (reglas, gradientes, `FillRule`, medidas, campos, expresiones) se detecta y se protege; los colores de tema con `Percent` se resuelven a su tono real y, si su base cambia, se advierte. Además del mapa por código, `OccurrenceColorTargets` asigna un color a apariciones concretas, identificadas por archivo y ruta JSON (`ColorOccurrence.StableKey`). Así se puede pintar cada serie por separado o sustituir una referencia `ThemeDataColor` por un literal. El cambio se autoriza sobre la expresión completa, así que el validador lo acepta. `OccurrenceThemeTargets` hace lo contrario: convierte un valor en referencia `ThemeDataColor` con `Percent`, como tono de un color del tema. Cada aparición conoce su serie (`SeriesField`, `SeriesValue` y `SeriesOrder`): un campo calificado por tabla o una medida con su posición en el visual. **Elementos bloqueados:**
- `IsOverlayBackground` marca el relleno de un botón o forma sin datos que cubre la página, es decir, la capa de las tablas de detalle.
- `IsInLockedVisual` marca los visuales con la anotación de PBIR `PowerBIBrandStudio.ColorLock`, que `LockVisualColors` escribe con una operación autorizada sobre `annotations`.
- El planificador protege ambos salvo que el color esté en `UnlockedColors`, o que `ProtectLockedElements` sea falso al preparar plantillas.
- **Funciones de color**: `ColorInventory.AssignRoles` deduce principal y secundario de los rellenos de datos (`IsDataFill`), y acentos, fondo y texto del uso por visual, sin contar el formato condicional.
- **Protección**: los colores protegidos, semánticos, ambiguos sin confirmar, visuales excluidos y propiedades excluidas tienen prioridad sobre cualquier sustitución. Cuando el tema cambia y un visual excluido hereda de él, se advierte.
- **Imágenes**: un logotipo nuevo se compone sobre un lienzo transparente del tamaño del recurso original (nunca se deforma). Si un recurso lo usan también elementos excluidos, se registra una copia nueva y solo se actualizan las referencias autorizadas.
- **Textos**: se sustituye en *runs* de texto estático y propiedades de título; los identificadores, `queryRef`, expresiones y nombres internos de página no se tocan.

## Automatización de Power BI Desktop (`BrandStudio.Automation`)

- `DesktopLocator` detecta la edición Microsoft Store (alias `PBIDesktopStore.exe`, versión del paquete) y la tradicional (registro y rutas de Program Files), o una ruta manual.
- `DesktopSession` inicia **su propia instancia** e identifica el proceso por comparación con los procesos previos y por título, de modo que nunca actúa sobre informes que el usuario tenga abiertos. Al cerrar usa «No guardar» y solo termina su propio proceso si no responde.
- `PowerBIDesktopService` usa Windows UI Automation (AutomationId estables `Ribbon-file`, `save`, `okButton` y nombres es/en de `DesktopUiStrings`) y mensajes Win32 para el diálogo común «Guardar como». No usa coordenadas ni pulsaciones de teclado. Las operaciones se serializan con un semáforo global.
- Si aparece un diálogo de etiqueta de confidencialidad (incluido el diálogo web sin título) o de credenciales, la sesión se pausa y la interfaz muestra al usuario qué hacer. La aplicación no elige etiquetas ni introduce credenciales.
- `AssistedMode` espera a que el usuario complete manualmente la operación en Power BI Desktop cuando la automatización no está disponible.

## Interfaz (`BrandStudio.App`)

- **Sistema de diseño** (`Theme/Tokens.xaml`, `Theme/Controls.xaml`): paleta clara (#F7F8FA, #FFFFFF, #1F2937, #64748B, #E2E8F0, acento #EAB308, éxito #16A34A, error #DC2626, advertencia #D97706), Segoe UI, iconos Segoe Fluent/MDL2, radios y sombras suaves, foco visible.
- **Shell** con navegación lateral (9 secciones, accesible por teclado y UI Automation), notificaciones, superposición de arrastrar y soltar.
- **ViewModels** con CommunityToolkit.Mvvm; servicios registrados con Microsoft.Extensions.DependencyInjection. Todo el trabajo intensivo se ejecuta en segundo plano con `CancellationToken`.
- **Localización**: diccionarios de recursos (`Localization/Strings.es-ES.xaml`, con `Strings.en-US.xaml` de base) preparados para nuevos idiomas.
- **DPI**: manifiesto PerMonitorV2; diseño adaptable (asistente compacto y columnas secundarias ocultables por debajo de ~1100 px).
- **Autodiagnóstico**: `PowerBIBrandStudio.exe --self-test <json>` valida recursos, icono, SQLite nativo, SVG y motor de color sin interfaz.

## Infraestructura

- `AppPaths`: modo portable (`PowerBIBrandStudio.Data` junto al EXE, si es escribible) o `%LOCALAPPDATA%\PowerBIBrandStudio\` con `Profiles`, `Themes`, `Logs`, `Temp`, `Reports`, `Cache`, `Config`, `History`. `BRANDSTUDIO_DATA` permite otra raíz (pruebas).
- `SettingsStore`: `Config/settings.json` versionado, escritura atómica, importación/exportación.
- `AppLog`: JSON Lines diario, niveles, sin contenido de informes; sustituye la carpeta del perfil de Windows por `%USERPROFILE%`.
- `HistoryStore`: SQLite (`History/history.db`) con búsqueda, filtros y exportación CSV.

## Dependencias

| Paquete | Uso | Licencia |
|---|---|---|
| .NET 10 / WPF (autocontenido) | Plataforma e interfaz | MIT |
| CommunityToolkit.Mvvm 8.4.2 | MVVM | MIT |
| Microsoft.Extensions.DependencyInjection 10.0.1 | Inyección de dependencias | MIT |
| Microsoft.Data.Sqlite 10.0.1 (+ SQLitePCLRaw) | Historial | MIT (SQLitePCLRaw: Apache-2.0; SQLite: dominio público) |
| SharpVectors.Wpf 1.8.6 | Renderizado local de SVG para miniaturas y rasterizado | BSD-3-Clause |
| xunit.v3 4.0.4 (solo pruebas) | Pruebas | Apache-2.0 |

`System.Text.Json`, `System.IO.Compression`, `System.Windows.Automation` y WIC (WPF) cubren JSON, ZIP, automatización e imágenes sin bibliotecas adicionales.

## Estrategia de validación

1. **Estructural**: JSON válido en todos los archivos modificados, identificadores únicos de páginas y visuales, recursos referenciados existentes y registrados, CRC de todas las entradas.
2. **Modificaciones**: diff semántico original/modificado; cualquier diferencia fuera de las rutas del plan bloquea la entrega. Se verifican protecciones, exclusiones y formato condicional.
3. **Modelo**: SHA-256 de `DataModel`, `DiagramLayout`, `Connections`, `Settings`, `Metadata`, `Version` y `docProps/custom.xml` (PBIX); SHA-256 de TMDL y `cache.abf` (PBIP).
4. **Resultado**: reanálisis del PBIX generado (las modificaciones están presentes), apertura y guardado en Power BI Desktop con verificación posterior del `DataModel`.
5. **Original**: SHA-256 antes y después.
