# Historial de cambios

El formato sigue [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/) y el versionado [SemVer](https://semver.org/lang/es/).

## [2.2.0] - 2026-12-17

### Corregido
- Rebrandeo de informes cuyos visuales no usan el color principal, como el original del ejemplo: en «Evolutivo Promotores y Detractores» y «Nº de encuestas por Nota», «Promotor» y la nota 5 usaban el secundario del informe (#FE9102) y recibían el secundario del cliente. Ahora esa serie es la principal del visual y recibe el principal del cliente (`PromoteMainSeries`, opción «Serie principal de cada visual en el principal»). Solo se aplica cuando el principal y el secundario tienen destino.
- La gama de series solo se trata como color de marca si es la que genera la aplicación. La paleta original de un informe puede tener colores de estado, como el rojo de «Detractor», y estos vuelven a protegerse.
- El clasificador semántico reconoce los estados de las encuestas NPS: detractor, pasivo y promotor.

### Añadido
- **Texto de los segmentadores** (`SlicerTextColor`, opción «Texto de los segmentadores en negro», activa por defecto): el valor del desplegable («Todas») y los elementos de la lista usan el color de destino del texto de los valores, o casi negro si no tiene. Los segmentadores con color propio no cambian.
- Ejemplo unificado: «Todas» y los elementos de los segmentadores en `#0A0A0A`, tanto desde el tema como en cada segmentador.

## [2.1.0] - 2026-12-16

### Corregido
- **Revisión › Contraste**: no se podía marcar ninguna corrección.
  - Los fallos de «Diferenciación de series» no traían propuesta. Ahora proponen, para la segunda serie, el mismo tono con otra luminosidad, aplicado solo en ese visual (color por aparición). Marcarla autoriza el cambio aunque la serie tenga nombre de estado.
  - Los casos indeterminados mostraban una casilla desactivada. Ahora muestran «—» con la explicación.
  - Tras aplicar, el análisis ya tiene en cuenta los colores asignados a apariciones concretas y a referencias del tema.
- El análisis de diferenciación de series ignora las series ocultas y los visuales con los colores bloqueados.

### Añadido
- **Menú lateral contraíble**: solo iconos, con el nombre al pasar el ratón. La transición es animada e interrumpible, y el estado se recuerda entre sesiones.
- **Efectos visuales**:
  - entrada escalonada de tarjetas y secciones (Inicio, Revisión, Configuración, Diagnóstico);
  - elevación con sombra de la zona de arrastre y contorno animado al pasar el ratón;
  - destello en los botones principales;
  - aparición suave de notificaciones e icono de resultado;
  - barra de selección y subrayado del paso que crecen al cambiar;
  - cifras de la revisión que cuentan hasta su valor;
  - tarjeta principal de Inicio con resplandor cálido, icono con sombra y título en fuente de presentación.

## [2.0.0] - 2026-12-16

### Eliminado
- **Procesamiento por lotes**: pantalla, entrada del menú y botón de Inicio. Si se sueltan o eligen varios informes, se abre el primero y se avisa de que se personalizan de uno en uno.

### Cambiado
- **Iconos** de dooicons (trazo vectorial, 24 × 24) en toda la interfaz mediante el nuevo control `Icon`, en lugar de la fuente Segoe Fluent Icons. Los botones de la barra de título conservan los glifos de Windows.
- **Menos texto** (criterios de aiforui.dev):
  - sin lemas bajo los títulos de página;
  - estados vacíos de una frase con una sola acción, sin botones duplicados con la cabecera;
  - Inicio sin la tarjeta de privacidad repetida;
  - textos más cortos en el inicio y en la importación;
  - sin el aviso fijo del pie del asistente.
- Los botones recortan los textos largos con «…» en lugar de cortarlos sin aviso.

### Añadido
- **Microinteracciones** inspiradas en React Bits y reimplementadas en WPF; se desactivan si Windows tiene desactivadas las animaciones:
  - contador animado en las cifras de Inicio;
  - entrada suave de páginas y pasos del asistente;
  - leve hundimiento al pulsar un botón;
  - información sobre herramientas a medio segundo e inmediata entre elementos vecinos.
- Cifras tabulares en las tablas, para que las columnas numéricas queden alineadas.

## [1.5.0] - 2026-12-15

### Añadido
- **Gama de series** (`PaletteTools.SeriesRange`): colores para la tercera serie y siguientes de la misma familia que el principal y el secundario.
  - Se recorre el tono del principal al secundario con varias luminosidades, y primero se eligen los más centrales que se distinguen bien.
  - Con colores opuestos (p. ej. azul `#0A08EA` y verde `#08EA54`) salen turquesas y cianes; con dos tonos del mismo color, variantes de ese color.
  - Ocupan los colores de datos 3.º a 12.º del tema, con la función **Gama de series**.
  - En el paso «Colores», al asignar destino al principal o al secundario se recalculan solos, salvo los fijados a mano.
  - Se tratan como colores de marca: no se protegen como colores de estado aunque una serie se llame «Cancelado» o «Escalado».
- Paso «Colores»: la tabla agrupa los colores. Los principales (principal, secundario, fondo, texto, bordes, fondo de detalle…) están siempre a la vista; la gama de series y el resto de colores van en listas desplegables. Al buscar o filtrar se muestran todos sin agrupar.

### Corregido
- Ejemplo unificado: los gráficos «Evolutivo» de Encuestas (NPS, nota media, índice de participación) salían en secundario. La medida de la información sobre herramientas contaba como primera serie y la del gráfico pasaba a la segunda posición; ahora esa información no cuenta como serie.
- Botón Cerrar de la ventana: al pasar el ratón el icono quedaba blanco sobre fondo gris claro. El color de estado de la plantilla tenía prioridad sobre el rojo del botón; ahora muestra fondo rojo con el icono blanco.
- Indicador de pasos del asistente: la marca de los pasos completados era pequeña y salía descentrada, y el número del paso actual no quedaba centrado. Ahora el círculo es de 26 px, la marca se dibuja centrada y lleva un anillo de color.

### Cambiado
- Ejemplo unificado: la tercera serie y siguientes usan la gama de series del tema en lugar de tonos aclarados u oscurecidos del principal.

## [1.4.1] - 2026-12-15

### Corregido
- Ejemplo unificado: algunos bordes, como los de la tabla «Nº TICKETS POR PRIORIDAD» y varios KPI, salían en naranja. Usaban el color de primer plano del tema, que en el original es el marrón `#3B1F14`, y la unificación lo llevaba al principal. Ahora todos los bordes visibles y los contornos oscuros de tablas y segmentadores usan el casi negro exclusivo `#141414`.

### Añadido
- `BorderColor`: fija un color en los bordes visibles sin color propio. Power BI los pinta con el primer plano del tema, el mismo color que el texto.
- Función **Bordes**: el color usado sobre todo en bordes de visuales y contornos de tablas, en al menos 3 visuales.

## [1.4.0] - 2026-12-15

### Añadido
- **Elementos bloqueados**, protegidos por defecto y marcados con un candado en el paso «Colores»:
  - La capa translúcida de las tablas de detalle (botón o forma sin datos que cubre la página), con la función **Fondo translúcido de detalle**.
  - Los visuales marcados en el informe con la anotación de PBIR `PowerBIBrandStudio.ColorLock`; Power BI Desktop la conserva al guardar.
  - Para cambiarlos, desmarque «Prot.» en la fila (`UnlockedColors`). `LockVisualColors` marca visuales en el informe generado.
- Colores de serie como **tonos del tema** (`OccurrenceThemeTargets`: `ThemeDataColor` con `Percent`), que siguen al principal si este cambia. Funciones nuevas **Tono del principal** y **Tono del secundario**, sin destino propio.
- Cada aparición de color sabe a qué serie pertenece (`SeriesField`, `SeriesValue` y `SeriesOrder`): campo calificado por tabla, o medida con su posición en el visual.
- El buscador de colores encuentra también por función y por «bloqueado».

### Corregido
- Una serie solo se considera visible si coinciden tabla y columna: «Estado» de otra tabla ya no cuenta como el «Estado» del visual.
- Una asignación de color concreta sobre una referencia al tema la convierte en color fijo aunque hoy coincida, para que siga al color asignado y no al tema.

### Cambiado
- Ejemplo unificado:
  - Cada serie se pinta según su volumen en el gráfico. La primera va en principal, la segunda en secundario y el resto en tonos del principal.
  - Las medidas siguen su orden en el visual, así que «LL. No Contestada» ya no comparte color con «LL. Contestada».
  - Las capas de detalle usan `#7C877C`, bloqueado.
  - «Evolución por competencia» conserva sus colores y queda bloqueado.

## [1.3.0] - 2026-12-15

### Añadido
- Función **Texto de los valores**: el color de los números y etiquetas de los visuales, que se identifica en la tabla de colores, en el panel de colores principales y en el selector de color.
- Ejemplo unificado: el texto de los valores usa `#0A0A0A`, casi negro y exclusivo, para poder cambiarlo sin afectar a otros colores.

## [1.2.0] - 2026-12-15

### Corregido
- Selector de color: al hacer clic en la barra de tono o en el área de color, la ventana iniciaba un arrastre que robaba el ratón al selector, y el color saltaba al rojo (posición superior). Ahora el clic lo gestiona el selector y la ventana solo se arrastra desde zonas libres.

### Cambiado
- El **principal y el secundario** se deducen solo de los colores que pintan los datos: relleno de barras, columnas, sectores, áreas y puntos. Antes contaban también textos y encabezados, y un marrón casi negro aparecía como secundario.
- Solo cuentan las **series visibles**: los formatos de series cuyo campo ya no está en la consulta del visual (`IsLiveSeries`) no deciden el principal ni el secundario. En el ejemplo original, el secundario pasa a ser `#FE9102`, que pinta las barras, en lugar del marrón `#3B1F14`, usado sobre todo en títulos y encabezados.
- El principal y el secundario no se protegen automáticamente como colores de estado aunque alguna serie tenga nombre de estado («Abandonada», «Cancelado»…). El usuario puede protegerlos a mano.
- Los colores heredados del tema con tono derivado (`ThemeDataColor` con `Percent`) se resuelven a su color real, como en Power BI. Ahora aparecen en la tabla de colores y cuentan en el uso por visual. Ejemplo: `#FE5B00` +0,6 = `#FFBD99`.

### Añadido
- `DataLabelColor`: fija un color en las etiquetas de datos que usaban el color automático de Power BI (p. ej. blancas dentro de las barras), como cambio autorizado.
- Colores asignados a **apariciones concretas** (`OccurrenceColorTargets`), con prioridad sobre las correspondencias por código. Permite pintar cada serie de cada visual por separado y sustituir una referencia al tema por un color fijo, validado como cambio autorizado.
- Nuevo `Informe_Ejemplo_Unificado.pbix`:
  - Datos solo en principal `#FE5B00` y secundario `#FFBD99`, alternos por serie.
  - Valores y etiquetas en negro.
  - Formato condicional intacto.
  - Pruebas de regresión para todas estas reglas.

## [1.1.0] - 2026-12-15

### Añadido
- **Colores principales del informe**: la aplicación deduce la función de cada color (principal, secundario, acento, fondo, texto) según los visuales que lo usan, sin contar el formato condicional.
- Paso «Colores»: panel «Colores principales del informe» con porcentaje de visuales, función bajo cada código y columna «Uso en visuales» con barra. Nueva ordenación «Por uso en visuales», que es la predeterminada.
- Selector de color: sección «Colores principales del informe» con función y porcentaje.
- `samples/Informe_Ejemplo_Unificado.pbix`: informe de ejemplo con la paleta unificada (43 → 16 colores), generado con el motor de la aplicación y validado en Power BI Desktop. Pruebas de regresión de la unificación (sin fusionar series distintas de un mismo visual).

### Corregido
- Selector de color: los campos R/G/B recortaban el tercer dígito y la vista previa se salía del cuadro.

## [1.0.0] - 2026-12-15

### Añadido
- Personalización de informes Power BI (`.pbix` PBIR y PBIR-Legacy, proyectos `.pbip`) con copia de trabajo aislada y publicación atómica; el original nunca se modifica.
- Análisis estructural de páginas, visuales, temas, colores (explícitos, heredados, semánticos y condicionales), imágenes, logotipos candidatos y textos.
- Colores: sustitución directa simultánea, paleta corporativa con variantes OKLCH y propuesta perceptual, extracción desde logotipo (k-means en OKLab, PNG/JPEG/SVG/BMP/WebP).
- Protección de colores semánticos y formato condicional; clasificación por contexto con estado «ambiguo».
- Sustitución de logotipos sin deformar (composición sobre el lienzo original), copia independiente de recursos compartidos, validación segura de SVG.
- Reglas de texto con previsualización, selección individual y aviso de desbordamiento.
- Árbol de páginas y visuales con estado parcial, filtros, exclusiones y protecciones.
- Simulación (dry run), plan de operaciones, análisis de contraste WCAG 2.2 con correcciones opcionales y apertura de copia temporal en Power BI Desktop.
- Validación estructural, de modificaciones, del modelo (SHA-256 del `DataModel`) y en Power BI Desktop (abrir y guardar); estados Validado, Con advertencias, Pendiente de validación manual y Fallido.
- Automatización de Power BI Desktop (UI Automation + Win32, instancia propia, es/en) con pausa ante etiquetas de confidencialidad o credenciales y modo asistido.
- Perfiles corporativos `.pbbrand`, biblioteca y editor de temas JSON, procesamiento por lotes (individual, varios informes, varios clientes), historial SQLite, informes de modificaciones HTML/JSON/CSV/TXT.
- Interfaz WPF clara con navegación lateral, inicio, asistente de 7 pasos, procesamiento, resultado, configuración, diagnóstico y acerca de; diseño adaptable y navegación por teclado.
- Modo portable (`PowerBIBrandStudio.Data`) o `%LOCALAPPDATA%\PowerBIBrandStudio`.
- Scripts `build`, `test`, `publish` y `clean`; EXE autocontenido win-x64 de un solo archivo con autodiagnóstico `--self-test` y SHA-256.
- 375 pruebas automatizadas (unitarias, seguridad, integración, regresión) y pruebas E2E con Power BI Desktop.

### Seguridad
- Protección contra ZIP Slip, bombas ZIP, rutas fuera del proyecto PBIP, SVG con scripts/eventos/DTD/referencias externas (incluidas hojas de estilo), JSON malformado y perfiles manipulados.
- Registro sin contenido de informes; la carpeta del perfil de Windows se sustituye por `%USERPROFILE%`.
