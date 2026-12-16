# Informes de ejemplo

| Archivo | Descripción |
|---|---|
| `Informe_Ejemplo.pbix` | Informe original de referencia (12 páginas, 315 visuales, 51 colores efectivos: 43 explícitos y 8 tonos derivados del tema). **No se modifica nunca**: las pruebas trabajan sobre copias y comprueban su SHA-256. |
| `Informe_Ejemplo_Unificado.pbix` | El mismo informe con la paleta unificada. Se genera con el propio motor de la aplicación y se valida en Power BI Desktop (abrir y guardar; modelo de datos idéntico por SHA-256). |

Los `.pbix` no se incluyen en el control de versiones (`.gitignore`).

## Reglas de la unificación

| Elemento | Color |
|---|---|
| **Datos**: barras, columnas, sectores, áreas, líneas y puntos (también los heredados del tema) | **Principal `#FE5B00`** para la serie con más valores del visual y **secundario `#FFBD99`** para la segunda. Las medidas siguen su orden en el visual (p. ej. «LL. Contestada» principal y «LL. No Contestada» secundario). Las series de una columna (estados, colas, notas…) siguen su volumen en el gráfico, medido una vez con Power BI Desktop sobre una copia del original (`tests/BrandStudio.Tests/Support/SampleSeriesRanking.json`, solo el orden). |
| **Tercera serie y siguientes** (p. ej. «Tickets Pendientes por Estado y Fecha de Creación») | **Gama de series**: colores de la familia del principal y el secundario (para el naranja, otros naranjas), que ocupan los colores de datos 3.º a 12.º del tema; las series se refieren a ellos. Al rebrandear en la app con otro principal y secundario, la gama se recalcula sola en la familia nueva (p. ej. con azul y verde, turquesas y cianes). |
| **Bordes** de visuales (KPI, tarjetas, tablas) y contornos oscuros de tablas y segmentadores | **Casi negro `#141414`**, exclusivo de los bordes. También se fija en los bordes visibles sin color propio, que Power BI pintaba con el primer plano del tema (el del texto). Así, cambiar el texto de los valores no cambia los bordes. La app lo muestra como **Bordes**. Los contornos claros (cuadrículas grises) no cambian. |
| **Segmentadores** (valor del desplegable, como «Todas», y elementos de la lista) | **Casi negro `#0A0A0A`** (el del texto de los valores), desde el tema y en cada segmentador sin color propio. |
| **Fondo translúcido de las tablas de detalle** (botón o forma sin datos que cubre la página y aparece al abrir un detalle) | **`#7C877C`** en todas las páginas. La app lo muestra como **Fondo translúcido de detalle** y lo **bloquea** por defecto. |
| **«Evolución por competencia»** (AUDITORIAS) | **Sin cambios**: conserva sus colores y queda marcado en el informe con los colores bloqueados (anotación `PowerBIBrandStudio.ColorLock`). La app no lo cambia salvo que se desbloquee su color. |
| **Valores y etiquetas**: etiquetas de datos, ejes, leyendas, títulos, tablas, tarjetas, segmentadores, cuadros de texto | **Casi negro `#0A0A0A`**: a la vista no se distingue del negro, pero es un código exclusivo del texto de los valores. Así un cliente puede cambiar ese texto (destino de `#0A0A0A`) sin afectar a ningún otro color. La app lo muestra como **Texto de los valores**. También se fija en las etiquetas que usaban el color automático de Power BI (blancas dentro de las barras), y el tema del informe incorpora texto negro por defecto. |
| Resto de elementos con color: encabezados de tabla, botones, contornos, fondos de formas, colores de serie del tema | El más cercano de los dos (los fondos grises oscuros pasan al principal para que el texto negro se lea). |
| Neutros: fondo blanco, cuadrículas y filas alternas grises, menú emergente del encabezado del visual | Sin cambios |
| **Formato condicional**: semáforo de prioridades de «Nº tickets por prioridad» | Sin cambios (6 niveles: `#D64550`, `#FE9102`, `#FEAC2F`, `#FDBC53`, `#EB895F`, `#D9B300`, más `#CCCCCC`). Por eso esos colores siguen en la tabla de colores, con el tipo «Condicional». |

Los formatos de series cuyo campo ya no está en el visual (se conservan en el archivo pero no se ven) también se recolorean, para que no quede ningún color suelto, pero no cuentan para las funciones de color.

`#FFBD99` es el tono que Power BI obtiene del principal aclarado un 60 % (`#FE5B00` +0,6). En el ejemplo unificado es un color fijo, para que siga al secundario y no al tema.

En la aplicación, el paso **Colores** del informe unificado muestra como colores principales: **Principal `#FE5B00`**, **Secundario `#FFBD99`**, **Fondo `#FFFFFF`**, **Texto de los valores `#0A0A0A`** y **Fondo translúcido de detalle `#7C877C`** (bloqueado). No hay acentos. Los tonos del principal aparecen en la tabla como «Tono del principal» y los colores de «Evolución por competencia» como «Bloqueado».

## Cómo se genera

La asignación se hace aparición por aparición (`BrandingConfiguration.OccurrenceColorTargets`): no es una sustitución por código de color. Las reglas están en `tests/BrandStudio.Tests/Support/SampleUnification.cs`. Las pruebas comprueban sobre copias que:

- los datos solo usan el principal, el secundario y tonos del principal; las series de un mismo visual nunca coinciden, y la serie con más valores es la principal;
- todos los valores y etiquetas usan `#0A0A0A`, incluidas las etiquetas antes automáticas; ningún otro elemento lo usa, no queda `#000000` y no hay texto oscuro sobre fondos oscuros;
- fuera del formato condicional no queda ningún otro color cromático;
- el formato condicional queda idéntico;
- la capa translúcida usa `#7C877C` y está bloqueada, y «Evolución por competencia» conserva sus colores con la marca de bloqueo.

Para regenerarlo, borre antes el archivo existente. Con Power BI Desktop instalado se valida en él.

```powershell
.\tests\BrandStudio.Tests\bin\Debug\net10.0-windows\BrandStudio.Tests.exe -explicit only -method "*GenerateUnifiedSample"
```

**Limitaciones:**
- Las series sin formato propio en el visual (valores que Power BI pinta con la paleta del tema) usan los colores de serie del tema, que alternan principal y secundario.
- El orden por volumen se midió con los filtros guardados en el informe; si se filtra en Desktop, el orden visible puede cambiar.
