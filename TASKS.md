# Tareas y estado

Última actualización: 15/12/2026 · versión 2.2.0

## Estado de las pruebas

Suite automatizada (`.\scripts\test.ps1`): **415 pruebas, 408 superadas, 0 fallidas**; 7 explícitas que se ejecutan a petición (volcados de diagnóstico, generación y rebrandeo de prueba del ejemplo unificado y E2E con Power BI Desktop).

| Categoría | Pruebas | Resultado |
|---|---|---|
| Unit | 278 | 278 superadas (incluidas funciones de color, tonos derivados del tema y gama de series) |
| Security | 74 | 74 superadas (incluidas 3 que detectaron fallos reales, ya corregidos) |
| Integration | 48 | 45 superadas (incluidas colores por aparición, series visibles, elementos bloqueados, tonos del tema, bordes y correcciones de contraste) · 3 explícitas (volcados de diagnóstico) |
| Regression (copias del informe de ejemplo) | 13 | 11 superadas (incluidas 4 de la unificación cromática) · 2 explícitas (generación del ejemplo unificado y rebrandeo de prueba) |
| EndToEnd (Power BI Desktop real, `-EndToEnd`) | 2 | Ver abajo |

Pruebas extremo a extremo y manuales con Power BI Desktop 2.160.1233.0 (Store):

| Prueba | Resultado |
|---|---|
| E2E PBIX colores + textos, abrir y guardar en Desktop | ✅ Generado con advertencias, `DataModel` idéntico (SHA-256) |
| E2E PBIP → PBIX (organización con etiqueta obligatoria) | ✅ Intervención detectada; operación detenida sin publicar (omitida a propósito: la prueba no elige etiquetas) |
| Asistente completo desde la interfaz (paleta corporativa, 273 cambios) | ✅ Generado con advertencias en 0:55; sin instancias de Desktop huérfanas |
| Varios informes y clientes con el motor (validación estructural, prueba de integración) | ✅ 4 PBIX independientes generados |
| EXE publicado: `--self-test` y arranque con el informe de ejemplo | ✅ |
| Generación de `samples/Informe_Ejemplo_Unificado.pbix` (datos solo en `#FE5B00`/`#FFBD99`, valores en `#0A0A0A` exclusivo), abrir y guardar en Desktop | ✅ Generado con advertencias (solo informativas), 634 cambios, `DataModel` idéntico; revisado visualmente en Power BI Desktop (páginas ENTRANTES, REGISTRO, ENCUESTAS) |

## Criterios de aceptación (§36)

| # | Criterio | Estado |
|---|---|---|
| 1 | Abrir un PBIX existente | ✅ Probado |
| 2 | Importar un proyecto PBIP | ✅ Probado (análisis, aplicación, verificación del modelo) |
| 3 | Detectar colores, imágenes, textos, páginas y visuales | ✅ Probado (43 colores, 14 imágenes, 231 textos, 12 páginas, 315 visuales) |
| 4 | Equivalencias de colores | ✅ Probado |
| 5 | Generar paleta corporativa | ✅ Probado |
| 6 | Extraer colores de un logotipo | ✅ Probado (PNG y SVG) |
| 7 | Sustituir logotipos sin deformar | ✅ Probado en pruebas automatizadas (composición, transparencia, recursos compartidos); sustitución desde la interfaz con diálogo de archivo no automatizada |
| 8 | Seleccionar páginas y visuales | ✅ Probado |
| 9 | Conservar colores protegidos | ✅ Probado (validador: 122 protegidos sin cambios) |
| 10 | Conservar formato condicional | ✅ Probado |
| 11 | Sustituir textos estáticos | ✅ Probado |
| 12 | Guardar perfiles | ✅ Probado |
| 13 | Reutilizar perfiles | ✅ Probado |
| 14 | Importar y exportar temas | ✅ Probado en pruebas (ida y vuelta conserva propiedades desconocidas); diálogos de archivo no automatizados |
| 15 | Previsualizar cambios | ✅ Probado (simulación) |
| 16 | Detectar problemas de contraste evaluables | ✅ Probado |
| 17 | Procesar varios informes | ⛔ Retirado a petición del usuario (v2.0.0): la interfaz de lotes se eliminó; el motor sigue generando informes independientes |
| 18 | Variantes para varios clientes | ⛔ Retirado con el procesamiento por lotes (v2.0.0): se genera una variante por operación desde el asistente |
| 19 | Generar un PBIX nuevo | ✅ Probado |
| 20 | El PBIX generado se abre correctamente | ✅ Probado en Power BI Desktop |
| 21 | Modelo semántico intacto | ✅ Probado (SHA-256) |
| 22 | Datos importados intactos | ✅ Probado (`DataModel` idéntico) |
| 23 | Original intacto | ✅ Probado (SHA-256 en todas las pruebas) |
| 24 | Informe de modificaciones | ✅ Probado (HTML/JSON/CSV/TXT) |
| 25 | Historial | ✅ Probado |
| 26 | Errores sin comprometer informes | ✅ Probado (corruptos, bloqueados, cancelación, espacio en disco) |
| 27 | Funciona localmente | ✅ Sin conexiones de red en el código; no auditado con captura de tráfico |
| 28 | EXE portable | ✅ `dist\PowerBIBrandStudio.exe`, único archivo |
| 29 | Funciona en otro equipo sin dependencias | ⏳ **Pendiente**: no probado en un segundo equipo |
| 30 | Usa el icono proporcionado | ✅ ICO multirresolución incrustado (16–256 px), comprobado en el EXE |
| 31 | Interfaz moderna y consistente | ✅ Revisada con capturas en todas las pantallas |
| 32 | Todos los botones funcionan | ⚠️ Revisados los flujos principales; los diálogos de archivo del sistema y algunas acciones secundarias solo se probaron indirectamente |
| 33 | Sin dependencias de herramientas de desarrollo ni servicios externos | ✅ |

## Completadas

- Fase 0–1: entorno, inventario, viabilidad PBIX ↔ PBIR/PBIP con Power BI Desktop real.
- Fase 2: análisis PBIR/PBIR-Legacy/PBIP, motor de color, imágenes, textos, plan, validación, pipeline transaccional.
- Fase 3: detección y automatización de Power BI Desktop (Store, es), sesiones aisladas, intervención, modo asistido.
- Fase 4: sistema de diseño, shell, asistente de 7 pasos, procesamiento y resultado, diseño adaptable, navegación por teclado.
- Fase 5: perfiles `.pbbrand`, temas, lotes (retirados en v2.0.0), contraste WCAG 2.2, historial, informes de modificaciones, configuración, diagnóstico.
- Fase 6: 375 pruebas; corrección de fallos detectados (CSS externo en SVG, `dataColors` no textuales, contención de rutas PBIP, nombres con comas, ruta de usuario en el registro, diálogo web de etiqueta no detectado).
- Fase 7: scripts `build/test/publish/clean`, EXE autocontenido validado con SHA-256, documentación.

## Pendientes y bloqueadas

| Tarea | Estado | Motivo / procedimiento |
|---|---|---|
| Ejecutar el EXE en un segundo equipo Windows 10/11 sin herramientas de desarrollo | Pendiente | Copiar `dist\PowerBIBrandStudio.exe`, ejecutar `PowerBIBrandStudio.exe --self-test r.json` y un flujo completo |
| Power BI Desktop instalación tradicional y en inglés | Pendiente | Requiere esos entornos; adaptadores ya implementados |
| PBIP → PBIX tras elegir etiqueta | Bloqueada (requiere persona) | La directiva exige que el usuario elija la etiqueta; ejecutar `test.ps1 -EndToEnd` con `BRANDSTUDIO_TEST_PBIP` y completar el diálogo |
| PBIX reales en formato PBIR-Legacy, DirectQuery y conexión en directo | Pendiente | No hay informes de ese tipo disponibles; probados con sintéticos |
| Escalados 125–200 % y varios monitores en pantalla real | Pendiente | PerMonitorV2 activo; revisión visual solo al 100 % |
| Lector de pantalla (Narrador) | Pendiente | Nombres de automatización definidos; no probado con Narrador |
| Firma digital del EXE | Bloqueada | Requiere certificado de firma de código de la organización |
| Esquemas JSON oficiales de temas integrados | Pendiente (mejora) | Validación estructural propia activa |
