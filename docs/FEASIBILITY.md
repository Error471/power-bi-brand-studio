# Viabilidad técnica: PBIX → PBIR → personalización → PBIX

Fecha de validación: 15/12/2026. Entorno: Windows 10 Pro 22H2 (19045) x64, Power BI Desktop **2.160.1233.0 (Microsoft Store)** en español, organización con directiva de etiquetas de confidencialidad. Informe de ejemplo: `samples/Informe_Ejemplo.pbix` (~69,5 MB, informe PBIR, 12 páginas, 315 visuales, modelo con datos importados, etiqueta «Corporate No Footer»). Todas las pruebas se hicieron sobre **copias**; el original no se modificó (SHA-256 comprobado).

## Documentación oficial consultada (vigente el 15/12/2026)

- [Power BI Desktop projects (PBIP)](https://learn.microsoft.com/power-bi/developer/projects/projects-overview): la conversión PBIX ↔ PBIP solo es posible desde *Archivo › Guardar como* en Power BI Desktop; no hay conversión programática. Los proyectos **no admiten etiquetas de confidencialidad**. `cache.abf` contiene los datos importados del modelo. Límite de 260 caracteres de ruta.
- [Project report folder](https://learn.microsoft.com/power-bi/developer/projects/projects-report) y [PBIR](https://learn.microsoft.com/power-bi/developer/embedded/projects-enhanced-report-format): estructura `definition/pages/<id>/visuals/<id>/visual.json`, `report.json`, `StaticResources/RegisteredResources`.
- [Edición externa](https://learn.microsoft.com/power-bi/developer/projects/projects-external-editing): no todos los archivos admiten edición externa; Power BI Desktop detecta cambios y los aplica.
- [Temas de informe](https://learn.microsoft.com/power-bi/create-reports/desktop-report-themes).

## Hito 1: los siete pasos exigidos

| Paso | Resultado | Cómo se comprobó |
|---|---|---|
| 1. Abrir un PBIX | ✅ | Lectura del paquete OPC (515 entradas, CRC válido) y apertura en Power BI Desktop. |
| 2. Convertir a PBIP/PBIR | ✅ | Automatizado con Power BI Desktop: *Archivo › Guardar como › Examinar este dispositivo* + tipo `*.pbip` (UI Automation + Win32). Proyecto completo con TMDL y `cache.abf` (71 006 287 bytes). El informe interno del PBIX ya es PBIR, así que la aplicación puede editarlo directamente sin conversión. |
| 3. Modificar un visual | ✅ | Color `#FE5B00 → #692D35` en `visual.json`. |
| 4. Sustituir un recurso gráfico | ✅ | `Logo_corporativo….png` sustituido en `RegisteredResources`. |
| 5. Volver a PBIX | ✅ | (a) PBIX reescrito por la aplicación; (b) PBIP guardado como PBIX por Power BI Desktop. |
| 6. Abrir el resultado | ✅ | Power BI Desktop abre el PBIX con datos, sin errores, etiqueta conservada. |
| 7. Modelo y datos sin actualizar | ✅ | `DataModel` idéntico por SHA-256 (`023877f5c4bd9167…`) en el PBIX reescrito y tras abrirlo y guardarlo en Power BI Desktop; sin actualización de datos. |

## Hallazgos clave

1. **`SecurityBindings`**: si se modifica la definición del informe y se conserva esta parte (protegida con DPAPI), Power BI Desktop **no abre** el archivo. Si se elimina la parte y su *override* en `[Content_Types].xml`, Power BI Desktop lo abre con datos y la etiqueta, y la **regenera al guardar**. Los cambios que solo afectan a recursos no la invalidan.
2. **`DataModel` intacto**: la reescritura copia en bruto las entradas no modificadas (cabecera local y datos comprimidos), así que `DataModel` mantiene bytes y método de compresión. Al abrir y guardar en Power BI Desktop se mantiene idéntico.
3. **Etiqueta de confidencialidad**: vive en `docProps/custom.xml` y se conserva. En PBIX con etiqueta, «Guardar» no pide etiqueta nueva.
4. **PBIP → PBIX**: Power BI Desktop vuelve a serializar el `DataModel` desde `cache.abf` (no es comparable byte a byte). Como los PBIP no admiten etiquetas, en una organización que las exige Power BI Desktop **pide elegir una etiqueta** al guardar como PBIX (diálogo web «Seleccionar una etiqueta de confidencialidad»). La aplicación lo detecta, se detiene y pide al usuario que la elija; nunca la elige por él.
5. **Literales PBIR**: los colores aparecen como literales `'#RRGGBB'` en expresiones y como `ThemeDataColor { ColorId, Percent }`; el formato condicional usa `FillRule`, `Conditional`, medidas y campos.

## Decisión resultante

El camino principal para PBIX es **editar la definición PBIR o PBIR-Legacy dentro del paquete**, conservar el modelo byte a byte y usar Power BI Desktop para abrir y guardar el resultado (regenera `SecurityBindings` y valida la apertura). Evita convertir a PBIP, que perdería la etiqueta, reserializaría el modelo y requeriría intervención. El camino PBIP se usa cuando la entrada ya es un proyecto. Ver [DECISIONS.md](../DECISIONS.md).

## Pruebas reproducibles

- `scripts/feasibility/pbix_roundtrip_probe.py`: variantes A/B/C del paquete (con y sin `SecurityBindings`, control).
- `scripts/feasibility/open_in_desktop.ps1`: abre una variante en Power BI Desktop.
- `tests/BrandStudio.Tests/EndToEnd/DesktopPipelineTests.cs`: flujo completo PBIX con Power BI Desktop (`.\scripts\test.ps1 -EndToEnd`).
- `tests/BrandStudio.Tests/EndToEnd/PbipPipelineTests.cs`: flujo PBIP → PBIX (variable `BRANDSTUDIO_TEST_PBIP`).

## Resultados de extremo a extremo (15/12/2026)

| Flujo | Resultado |
|---|---|
| PBIX: colores + textos, validación «Abrir y guardar en Desktop» (prueba E2E) | **Generado con advertencias**: 211 operaciones, ~56 s; `DataModel` idéntico tras guardar en Desktop. |
| PBIX: asistente completo desde la interfaz (paleta corporativa, 273 modificaciones) | **Generado con advertencias**: 72 888 456 bytes, 0:55; todas las comprobaciones correctas; ninguna instancia de Desktop abierta al terminar. |
| PBIP → PBIX en organización con etiqueta obligatoria | **Intervención requerida detectada** («Seleccionar una etiqueta de confidencialidad»); la operación se detiene sin publicar nada. La continuación tras elegir la etiqueta **no se ha probado** (requiere que el usuario elija la etiqueta). |
