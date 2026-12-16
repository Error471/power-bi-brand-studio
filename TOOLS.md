# Herramientas utilizadas

La aplicación final **no depende** de ninguna de las herramientas de desarrollo listadas aquí: no usa plugins, asistentes ni servicios externos durante su ejecución.

## Herramientas de desarrollo

| Herramienta | Finalidad |
|---|---|
| Herramientas de archivos y terminal (Bash, PowerShell) | Compilación, ejecución de pruebas, scripts de inspección de paquetes y automatización. |
| Capturas de ventana (script PowerShell con `PrintWindow`) e inspección visual de las imágenes | Revisión de alineación, espaciado, recortes, solapamientos y legibilidad a 1360×860 y 1080×720. |
| Scripts de UI Automation propios (PowerShell) | Conducir la aplicación (navegación, campos, pasos del asistente) para pruebas visuales y funcionales, y estudiar los controles de Power BI Desktop. |
| Documentación oficial de Microsoft (lectura de páginas públicas) | Verificar que la documentación sobre PBIP/PBIR sigue vigente y confirmar limitaciones (conversión solo desde Desktop, PBIP sin etiquetas). No se envió ningún informe ni dato del proyecto. |
| aiforui.dev/prompts (consulta, v2.0.0) | Criterios de pulido visual aplicados: menos texto (sin lemas bajo los títulos, estados vacíos de una frase y una acción), escalas coherentes, sin degradados decorativos, cifras tabulares, foco visible. |
| dooicons (dooicons.vercel.app, v2.0.0) | Iconos de la interfaz (estilo de trazo, 24 × 24). Los SVG se convirtieron a geometría con `scripts/tools/dooicons2cs.py` y se dibujan con el control `Icon`. El sitio los ofrece gratis («copy it, ship it») pero no publica una licencia: revisar antes de distribuir comercialmente. |
| styles.refero.design (consulta, v2.0.0) | Referencia de estilos de producto claros (tipo «Linear-style SaaS»): fondo neutro, un único acento, bordes en lugar de sombras. |
| reactbits.dev (consulta, v2.0.0) | Ideas de microinteracción reimplementadas en WPF (`Motion`): contador animado («Count Up»), entrada de contenido («Fade/Animated Content») e información sobre herramientas «templada» («Warm Tooltip»). No se usa código React. |
| *Designing Fluid Interfaces* (Apple, WWDC 2018) | Criterios de animación: respuesta inmediata, curvas sin rebote, interrumpibles y desactivadas si Windows desactiva las animaciones. |
| Git | Control de versiones. |

## Herramientas de compilación

| Herramienta | Versión | Licencia | Uso |
|---|---|---|---|
| .NET SDK | 10.0.405 (instalación de usuario, sin administrador) | MIT | Compilación, pruebas y publicación |
| PowerShell | 5.1 | — | Scripts `build`, `test`, `publish`, `clean` |
| Python | 3.x | PSF | Solo en `scripts/feasibility` (sondas de viabilidad); no forma parte del producto |

## Dependencias incluidas en el ejecutable

| Paquete | Versión | Licencia | Finalidad |
|---|---|---|---|
| .NET runtime + WPF | 10.0 | MIT | Plataforma (autocontenida) |
| CommunityToolkit.Mvvm | 8.4.2 | MIT | MVVM |
| Microsoft.Extensions.DependencyInjection | 10.0.1 | MIT | Inyección de dependencias |
| Microsoft.Data.Sqlite | 10.0.1 | MIT | Historial |
| SQLitePCLRaw (bundle e_sqlite3) | 2.1.11 | Apache-2.0 (SQLite: dominio público) | Motor SQLite nativo |
| SharpVectors.Wpf | 1.8.6 | BSD-3-Clause | Renderizado local de SVG |

## Dependencias solo de pruebas

| Paquete | Versión | Licencia |
|---|---|---|
| xunit.v3 | 4.0.4 | Apache-2.0 |

## Power BI Desktop

Requisito externo opcional (validación real y conversión PBIP → PBIX). Probado con 2.160.1233.0 (Microsoft Store). No se distribuye con la aplicación.
