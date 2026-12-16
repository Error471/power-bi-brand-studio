# Decisiones arquitectónicas

Formato: contexto, decisión, alternativas evaluadas, justificación y riesgos.

## D1. C# / .NET 10 / WPF con MVVM

- **Decisión**: .NET 10 (LTS), WPF, CommunityToolkit.Mvvm y Microsoft.Extensions.DependencyInjection.
- **Alternativas**: WinUI 3 (empaquetado MSIX y publicación de un solo archivo menos madura), Avalonia (sin ventaja real en un producto solo para Windows), Electron (tamaño, consumo y descartado por la especificación).
- **Justificación**: UI Automation nativa (`System.Windows.Automation`), WIC para imágenes, publicación autocontenida de un solo archivo probada, control total del estilo visual.
- **Riesgo**: el EXE autocontenido ocupa ~61 MB (sin trimming, incompatible con WPF).

## D2. Editar la definición PBIR dentro del PBIX en lugar de convertir a PBIP

- **Contexto**: la especificación propone PBIX → PBIP → personalización → PBIX. Microsoft documenta que la conversión solo es posible desde *Archivo › Guardar como* de Power BI Desktop (no hay API ni CLI) y que **PBIP no admite etiquetas de confidencialidad**. Además, al guardar un PBIP como PBIX, Power BI Desktop reserializa el modelo.
- **Decisión**: para PBIX, modificar directamente la definición del informe (PBIR o PBIR-Legacy) dentro del paquete, copiando byte a byte el `DataModel` y demás partes del modelo, y validar en Power BI Desktop abriendo y guardando una copia (que regenera `SecurityBindings`). PBIP solo se usa cuando la entrada ya es un proyecto.
- **Justificación** (validada, ver [docs/FEASIBILITY.md](docs/FEASIBILITY.md)): datos importados idénticos por SHA-256, etiqueta conservada, sin intervención del usuario y mucho más rápido (≈1 min frente a varios).
- **Riesgo**: depende de que Power BI Desktop siga aceptando un PBIX sin `SecurityBindings` y la regenere. Mitigación: la validación en Desktop detecta cualquier fallo de apertura; si falla, el informe no se marca como validado. Documentado en COMPATIBILITY.

## D3. Lector/escritor ZIP propio (`ZipPackage`)

- **Alternativas**: `System.IO.Compression.ZipArchive` (recomprime todas las entradas al reescribir).
- **Decisión**: reescritura que copia en bruto los datos comprimidos de las entradas no modificadas.
- **Justificación**: garantiza que `DataModel` no cambia ni un byte y evita recomprimir decenas de MB.
- **Riesgo**: sin ZIP64 en escritura (paquetes > 4 GB se rechazan con mensaje explícito).

## D4. Edición estructural, nunca búsqueda y sustitución de texto

- Los cambios se expresan como operaciones sobre rutas JSON concretas de un plan (`ChangePlan`). Un validador compara semánticamente original y resultado y **bloquea** la entrega si cambia algo fuera del plan. Las propiedades desconocidas se conservan.

## D5. Sustitución simultánea de colores

- Un único mapa origen → destino aplicado sobre los valores originales, de modo que `A→B` y `B→C` nunca producen `A→C`.

## D6. Clasificación semántica por contexto

- La tonalidad no basta. `SemanticClassifier` combina propiedad y objeto de formato (por ejemplo, reglas condicionales, `goodColor`/`badColor`, indicadores, KPI), tipo de visual, selector y título del visual, y palabras clave (SLA, cumplimiento, alerta…). Los casos dudosos quedan como **Ambiguo** y no se sustituyen sin confirmación.

## D7. Espacio de color OKLab/OKLCH y CIEDE2000

- OKLab para propuestas y agrupación (más uniforme que HSL); CIEDE2000 para distancias; OKLCH para generar variantes claras y oscuras sin desplazar el tono. En la propuesta automática, los colores oscuros usados sobre todo en texto o de croma bajo se asignan al color de texto de la paleta (evita convertir un marrón de texto en el rojo corporativo).

## D8. Logotipos compuestos sobre el lienzo original

- El nuevo logotipo se escala (contener, ancho, alto) y se centra con márgenes sobre un lienzo transparente con las dimensiones de la imagen original. El visual conserva posición y tamaño y el logotipo nunca se deforma. SVG se compone como SVG; el resto como PNG.

## D9. SVG: validación estricta y renderizado con SharpVectors

- Validación propia (sin DTD, scripts, manejadores, `foreignObject`, referencias externas en atributos o estilos) antes de cualquier uso. SharpVectors (BSD-3) solo rasteriza SVG ya validados para miniaturas y extracción de color.

## D10. Automatización de Power BI Desktop con UI Automation + Win32

- AutomationId estables y nombres es/en; el diálogo común «Guardar como» se maneja con mensajes Win32 (`CB_SETCURSEL`, `WM_SETTEXT`, `BM_CLICK`) verificando el texto escrito. Sin coordenadas ni pulsaciones. Instancia propia identificada por diferencia de procesos; serialización global. Diálogos de etiqueta y credenciales: pausa y explicación al usuario.
- **Riesgo**: cambios de interfaz en futuras versiones de Power BI Desktop. Mitigación: textos agrupados en `DesktopUiStrings`, modo asistido y validación estructural como alternativa.

## D11. Persistencia

- Configuración en JSON versionado con escritura atómica; historial en SQLite (Microsoft.Data.Sqlite); perfiles en carpetas con `profile.json` + logotipos; registro JSONL. Sin registro de Windows. Modo portable si existe `PowerBIBrandStudio.Data` escribible junto al EXE.

## D12. Publicación

- `PublishSingleFile`, `SelfContained`, `IncludeNativeLibrariesForSelfExtract`, compresión, sin trimming ni ReadyToRun, sin empaquetadores ni ofuscadores (reducen falsos positivos de antivirus). Validación del EXE con `--self-test` (recursos, icono, SQLite nativo, SVG, motor de color).
- **Sin firma digital**: no se dispone de certificado; no se simula firma. Implicaciones documentadas en el README.

## D13. Pruebas

- xUnit v3 con ejecutor propio (`BrandStudio.Tests.exe`). Informes sintéticos generados en las pruebas (PBIR, PBIR-Legacy, PBIP) más regresión sobre **copias** del informe de ejemplo con verificación del SHA-256 del original. Las pruebas con Power BI Desktop real son explícitas (`test.ps1 -EndToEnd`).

## D14. Retirada del procesamiento por lotes (v2.0.0)

- **Decisión**: a petición del usuario se elimina la pantalla de procesamiento por lotes (§20 de la especificación). Los informes se personalizan de uno en uno desde el asistente; si se sueltan o eligen varios, se abre el primero y se avisa.
- **Alcance**: solo la interfaz (vista, modelo de vista, navegación y accesos). El motor (`BrandingPipeline`) sigue generando informes independientes y conserva su prueba de integración.
- **Consecuencia**: los criterios de aceptación 17 y 18 (varios informes, varios clientes) quedan retirados, no pendientes.

## D15. Iconos vectoriales propios y microinteracciones (v2.0.0)

- **Iconos**: dooicons (trazo, 24 × 24) en lugar de Segoe Fluent Icons. Control `Icon` con las mismas propiedades `Text`/`FontSize`/`Foreground` que los antiguos `TextBlock` de icono, para cambiar toda la interfaz sin tocar disparadores; los glifos sin equivalente (botones de la barra de título) siguen con la fuente del sistema.
- **Movimiento**: contador animado (900 ms), entrada de páginas y pasos (220 ms, fundido y 8 px), pulsación de botones (escala 0,98), información sobre herramientas a 500 ms y al instante entre vecinas. Se desactiva si Windows tiene desactivadas las animaciones.
- **Alternativa descartada**: usar componentes de React Bits directamente (son React/web, incompatibles con WPF).

## D16. Menú contraíble y efectos visuales (v2.1.0)

- **Menú lateral contraíble**: 240 ↔ 68 px. La animación parte del ancho que se ve, así que se puede invertir a mitad sin saltos; dura 280 ms, con salida quíntica y sin rebote. El modo compacto se propaga con la propiedad heredable `ui:Ui.Compact` y el estado se guarda en `AppSettings.NavCollapsed`.
- **Efectos**, con criterios de *Designing Fluid Interfaces* (guía de diseño de Apple) e ideas de React Bits; todos se desactivan si Windows tiene desactivadas las animaciones:
  - entrada escalonada de tarjetas (`Motion.Stagger`: 55 ms de desfase, 380 ms, fundido + 12 px + escala 0,985);
  - elevación al pasar el ratón (`Motion.Lift`: 3 px y sombra suave en 180 ms, reversible desde el valor presentado);
  - aparición de notificaciones e icono de resultado (`Motion.Appear`);
  - destello en los botones principales;
  - barra de selección del menú y subrayado del paso actual que crecen desde el centro;
  - contorno animado de la zona de arrastre mientras el ratón está encima;
  - resplandor cálido en la tarjeta principal de Inicio.
- **Contraste**: las series demasiado parecidas reciben una propuesta (mismo tono, otra luminosidad) que se aplica solo a ese visual como color por aparición; marcarla autoriza cambiar esa serie aunque tenga nombre de estado. Los casos indeterminados no muestran casilla.

## Riesgos técnicos abiertos

| Riesgo | Impacto | Mitigación |
|---|---|---|
| Cambios en el formato PBIR o en la interfaz de Power BI Desktop | Análisis o automatización incompletos | Adaptadores por formato, propiedades desconocidas conservadas, validación estricta, modo asistido |
| Directivas de etiquetas obligatorias | Conversión PBIP → PBIX requiere intervención | Detección y pausa; camino PBIX directo sin conversión |
| Visuales personalizados | Colores no reconocidos sin cambiar | Advertencia por visual, sin declarar compatibilidad |
| EXE sin firmar | Avisos de SmartScreen / bloqueo corporativo | SHA-256 publicado; recomendación de firma con certificado propio |
