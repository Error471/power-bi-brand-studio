# Guía de usuario de Power BI Brand Studio

Power BI Brand Studio crea, a partir de un informe Power BI existente, una copia personalizada con los colores, logotipos y textos de un cliente. **El informe original nunca se modifica** y el modelo de datos se conserva intacto. Todo el proceso es local.

Las capturas son de la aplicación real con un informe de demostración de datos inventados. También está en HTML, con índice lateral: [como-funciona.html](como-funciona.html).

## 1. Inicio

![Inicio](images/01_inicio.png)

Con el menú lateral contraído solo se ven los iconos:

![Menú contraído](images/15_menu_contraido.png)

- **Nuevo informe** abre el asistente de siete pasos.
- **Arrastre** un `.pbix`/`.pbip` (o una carpeta) sobre la ventana para abrir el asistente. Los informes se personalizan de uno en uno: si suelta varios, se abre el primero.
- **Informes recientes**, **perfiles recientes** y **últimas operaciones** permiten retomar el trabajo con un clic.
- La tarjeta **Power BI Desktop** indica si está instalado y qué versión; la validación completa lo necesita.
- El botón de la parte superior del **menú lateral** lo contrae para dejar solo los iconos (con su nombre al pasar el ratón) o lo vuelve a expandir. La aplicación recuerda la elección.

## 2. Asistente de nuevo informe

Puede volver a cualquier paso anterior sin perder la configuración. El indicador superior muestra el paso actual; en ventanas estrechas solo se rotula el paso activo.

### Paso 1 · Importación

Seleccione un `.pbix` o un `.pbip` con **Examinar** o arrastrándolo. La aplicación valida el formato, los permisos y que el archivo no esté bloqueado, y crea una copia de trabajo aislada.

### Paso 2 · Análisis

![Análisis](images/02_analisis.png)

Resumen del informe: páginas (visibles, ocultas, tooltip, obtención de detalles), visuales, colores distintos, imágenes, textos estáticos, colores de formato condicional (protegidos) y marcadores. El panel **Advertencias del análisis** avisa de visuales personalizados o elementos que se conservarán intactos.

### Paso 3 · Cliente y perfil

![Cliente y perfil](images/03_cliente.png)

- Elija un **perfil corporativo** guardado o use **Configuración manual**.
- Escriba el **nombre del cliente** (se usa en el nombre de archivo, el historial y el informe de modificaciones).
- Configure la **carpeta de destino** y el **nombre del archivo** (automático con el patrón `{informe}_{cliente}`; marcadores disponibles: `{informe}`, `{cliente}`, `{perfil}`, `{fecha}`, `{hora}`, `{version}`). Si ya existe un archivo con ese nombre, se crea uno nuevo con sufijo (configurable).

### Paso 4 · Colores

![Colores](images/04_colores.png)

La tabla lista cada color con su muestra, código, **destino**, usos explícitos, referencias heredadas, páginas, **uso en visuales**, propiedades, **tipo** (Corporativo, Neutro, Semántico, Ambiguo) y **protección**. Puede buscar, ordenar, filtrar «Solo con destino», seleccionar varias filas (Ctrl/Mayús) y asignarles el mismo color, copiar códigos, proteger o desproteger y restablecer.

**Colores principales del informe.** La aplicación indica qué colores usa la mayoría de los visuales y qué función cumplen:

| Función | Cómo se determina |
|---|---|
| **Principal** y **Secundario** | Los dos colores cromáticos que **pintan los datos** (relleno de barras, columnas, sectores, áreas y puntos) en más visuales. No cuentan textos, bordes, sombras, fondos, barras de datos de tablas ni los formatos de series que ya no aparecen en su visual (Power BI los conserva en el archivo al quitar un campo, pero no se ven). Se tratan como colores de marca: no se protegen automáticamente aunque alguna serie tenga nombre de estado. |
| **Acento** | Otros colores cromáticos presentes en al menos el 5 % de los visuales (hasta tres). |
| **Fondo** | El neutro claro presente en más visuales. |
| **Texto de los valores** | El color de los números y etiquetas (etiquetas de datos, ejes, leyendas, títulos, tablas, tarjetas, cuadros de texto) en más visuales, siempre que se use sobre todo como texto. Asígnele un destino para cambiar solo esos textos. |
| **Bordes** | El color de los bordes de visuales y de los contornos de tablas y segmentadores, en al menos 3 visuales. Asígnele un destino para cambiar solo los bordes. |
| **Fondo translúcido de detalle** | El relleno de la capa que cubre la página detrás de una tabla de detalle (botón o forma sin datos de al menos el 90 % del ancho y del alto). Se **bloquea** por defecto. |
| **Gama de series** | Colores de datos del tema a partir del tercero, usados por la tercera serie y siguientes de los visuales. Al asignar destino al principal o al secundario se recalculan solos en la misma familia de colores. Se pueden cambiar a mano, y entonces dejan de recalcularse. |
| **Tono del principal / del secundario** | Series pintadas con un tono aclarado u oscurecido del principal o del secundario del tema. Cambian solas con su color, así que no admiten destino. |

**Opciones** (panel «Aplicar a»):
- **Serie principal de cada visual en el principal.** Si un visual no usa el color principal del informe, su serie en el secundario se considera la principal y recibe el principal del cliente. Requiere destino para el principal y el secundario.
- **Texto de los segmentadores en negro.** El valor del desplegable («Todas») y los elementos de la lista usan el color del texto de los valores (su destino, si lo tiene) o negro.

**Agrupación.** La tabla muestra siempre los colores principales (principal, secundario, fondo, texto de los valores, bordes, fondo translúcido…). La **gama de series** y los **otros colores del informe** están en listas desplegables. Al buscar o activar «Solo con destino» se muestran todos sin agrupar.

**Colores bloqueados.** Se marcan con un candado y «Prot.» activado:
- La capa translúcida de las tablas de detalle.
- Los visuales que el informe marca con los colores bloqueados (anotación de PBIR `PowerBIBrandStudio.ColorLock`). En el paso «Páginas y visuales» aparecen como «colores bloqueados».

Para cambiar un color bloqueado, desmarque «Prot.» en su fila. Escriba «bloqueado» o «tono» en el buscador para ver solo esas filas.

El formato condicional no cuenta para estas funciones. Los colores heredados del tema con un tono aclarado u oscurecido (por ejemplo, el principal aclarado un 60 %) se muestran con su color real. La función aparece bajo el código de cada color, la columna **Visuales** muestra cuántos visuales lo usan y qué porcentaje del informe representan, y el panel **Colores principales del informe** los resume: pulse uno para localizarlo en la tabla. La tabla se ordena por defecto **por uso en visuales**. El selector de color (al elegir un destino) incluye también estos colores con su función y porcentaje, para poder asignar con un clic un color secundario al principal del informe, por ejemplo.

Si aparecen varios colores casi iguales (por ejemplo dos naranjas que solo difieren en un tono), ordene por **Similares juntos** y asígneles el mismo destino.

Tres métodos:

1. **Sustitución directa**: indique el color de destino de cada color original (selector visual o código HEX). Todas las equivalencias se aplican a la vez sobre los valores originales, sin sustituciones encadenadas.
2. **Paleta corporativa**: defina color principal, secundario, terciarios, acentos, fondo, superficie, textos y series. El generador crea variantes claras y oscuras coherentes y **Proponer correspondencias** asigna cada color original según frecuencia, luminosidad, saturación y función visual (comparación perceptual OKLab). Puede cambiar cualquier propuesta.
3. **Desde logotipo**: cargue el logotipo del cliente; se extraen localmente sus colores predominantes (ignorando transparencias y, si lo desea, blancos, negros y grises), con número de colores configurable, y se proponen principal, secundarios y variantes.

En **Aplicar a** elija si se modifica el tema del informe, el formato explícito de los visuales o ambos. En **Protección**, los colores semánticos (SLA, KPI, estados) y el formato condicional se conservan por defecto. Los colores **Ambiguos** (p. ej. un rojo que puede ser corporativo o de alerta) no se sustituyen hasta que los confirme.

### Paso 5 · Logotipos y textos

![Logotipos](images/05_logotipos.png)

**Logotipos e imágenes**: galería con miniatura, nombre, formato, dimensiones, referencias y, en el detalle, páginas donde aparece y confianza de logotipo. Pulse **Elegir imagen…** para indicar la sustitución (PNG, JPG, SVG, BMP, WebP) y marque **Sustituir esta imagen**; **Sustituir todos…** aplica el mismo logotipo a todas las imágenes candidatas. El **ajuste** (proporcional y centrado, al ancho, al alto…) y el **margen transparente** se previsualizan junto al original. El logotipo nunca se deforma: se compone sobre un lienzo con las dimensiones de la imagen original, conservando posición y tamaño del visual.


**Textos**: añada reglas «buscar → reemplazar» (mayúsculas/minúsculas, palabra completa, texto exacto). La tabla de coincidencias muestra ubicación, texto original y texto nuevo; desmarque las que no quiera cambiar. El icono de advertencia señala posibles desbordamientos. Los nombres visibles de página solo se cambian si lo activa; nunca se tocan tablas, columnas, medidas, DAX ni identificadores.

### Paso 6 · Páginas, visuales y excepciones

![Selección](images/07_seleccion.png)

Árbol Informe › Página › Visual con casillas de estado parcial. **Todo** / **Nada**, expandir y contraer, búsqueda por nombre o identificador, filtros por tipo y por contenido (colores, imágenes). Desde el menú contextual puede proteger un visual completo. A la derecha: incluir páginas ocultas y el formato del lienzo, categorías de visuales y elementos de formato (títulos, etiquetas, ejes, leyendas, fondos…). Los visuales excluidos tampoco se ven alterados por los cambios globales del tema.

### Paso 7 · Revisión y generación

![Revisión](images/08_revision.png)

Simulación (*dry run*) sin modificar ningún archivo: número de modificaciones, páginas y visuales afectados, protegidos, excluidos y problemas de contraste. Pestañas:

- **Resumen**: correspondencia de colores, logotipos, textos, destino y tipo de validación.
- **Operaciones**: cada cambio previsto (ubicación, propiedad, antes, después).
- **Contraste**: análisis WCAG 2.2 (texto normal 4,5:1, texto grande 3:1, componentes gráficos 3:1) con color de primer plano, fondo, ratio, resultado, recomendación y propuesta. Marque **Corregir** en las filas con propuesta y pulse **Aplicar correcciones marcadas**. Para series demasiado parecidas se propone, para la segunda serie, el mismo tono con otra luminosidad; solo cambia en ese visual, aunque la serie tenga nombre de estado. Los casos indeterminados (colores dinámicos o fondos desconocidos) muestran «—» en lugar de la casilla: revíselos en Power BI Desktop.
- **Advertencias**: compatibilidad y elementos que se conservarán.


**Abrir copia temporal en Power BI Desktop** permite ver el resultado real antes de generar. **Guardar como perfil** guarda la configuración para reutilizarla. Pulse **Generar informe**.

## 3. Procesamiento


Muestra fase, progreso, tiempo y registro de eventos. **Cancelar de forma segura** detiene el trabajo sin dejar archivos a medias. Si Power BI Desktop pide algo que requiere a una persona (una **etiqueta de confidencialidad**, credenciales o permisos), la aplicación **se pausa y explica qué hacer**: complételo en Power BI Desktop y pulse **Continuar**. La aplicación nunca elige etiquetas ni introduce credenciales.

## 4. Resultado


Estados posibles:

| Estado | Significado |
|---|---|
| **Validado correctamente** | Todas las comprobaciones superadas y abierto y guardado en Power BI Desktop sin errores. |
| **Generado con advertencias** | Validado, con avisos que conviene revisar antes de entregarlo. |
| **Generado pendiente de validación manual** | Comprobaciones estructurales correctas, pero sin validación en Power BI Desktop: ábralo y revíselo. |
| **Fallido** | No se ha generado ningún archivo; el motivo aparece en el detalle. |

Acciones: **Abrir en Power BI Desktop**, **Abrir carpeta**, **Informe de modificaciones** (HTML) y **Exportar** (HTML, JSON, CSV, TXT), **Generar para otro cliente** (mantiene el informe y cambia de cliente), **Volver a la revisión** o **Nuevo informe**.

## 5. Clientes (perfiles corporativos)

![Clientes](images/12_clientes.png)

Cree, edite, duplique, elimine, busque, importe y exporte perfiles (`.pbbrand`, incluyen los logotipos). Cada perfil guarda datos generales, logotipos, paleta (con variantes y extracción desde logotipo), equivalencias y colores protegidos, reglas de texto, excepciones, preferencias de generación y tema asociado. **Usar en nuevo informe** abre el asistente con el perfil aplicado.

## 6. Temas

![Temas](images/13_temas.png)

Biblioteca de temas JSON de Power BI: importar, exportar, crear desde cero, desde un perfil, desde un logotipo o extraerlo de un informe. Editor visual (colores de datos reordenables y claves de color) sincronizado con el editor JSON avanzado, validación, comparación y combinación. Las propiedades que no edite se conservan intactas.

## 7. Historial


Fecha, cliente, informe original y generado, perfil, duración, estado, cambios y validación. Busque, filtre por estado y ordene. Abra el informe o su carpeta, consulte el informe de modificaciones, **repita** una operación, elimine registros (no borra el PBIX), limpie el historial o expórtelo a CSV.

## 8. Configuración y diagnóstico

- **Configuración**: carpeta de salida, patrón de nombres, política si el archivo existe, nivel de validación (estructural; abrir en Power BI Desktop; abrir y guardar en Power BI Desktop, recomendado), protección semántica y de formato condicional, ubicación de Power BI Desktop y tiempo máximo, carpeta temporal, conservación de temporales en caso de error, limpieza automática, nivel de registro, idioma, retención del historial, modo portable, importar/exportar y restaurar valores.
- **Diagnóstico**: entorno, Power BI Desktop detectado, uso del almacenamiento local, limpieza de temporales, visor del registro y copia de un resumen anonimizado.

## 9. Privacidad

- Todo el procesamiento es local; la aplicación no realiza conexiones de red ni envía telemetría.
- Los informes de modificaciones y el registro no contienen datos de negocio, registros del modelo ni credenciales.
- Power BI Desktop puede tener su propio comportamiento de red, que Brand Studio no controla.

## 10. Preguntas frecuentes

**¿Por qué el resultado queda «pendiente de validación manual»?** Porque no se validó en Power BI Desktop (no está instalado o el nivel de validación es estructural). Ábralo en Power BI Desktop, revíselo y guárdelo.

**Power BI Desktop pide una etiqueta de confidencialidad.** Es una directiva de su organización. Elija la etiqueta adecuada en Power BI Desktop, pulse **Aplicar** y después **Continuar** en Brand Studio.

**Un color no cambia.** Compruebe si está protegido, si es semántico o ambiguo sin confirmar, si el visual o la página están excluidos o si procede de formato condicional (que se conserva).

**Windows SmartScreen bloquea el ejecutable.** El EXE no está firmado digitalmente. Compruebe su SHA-256 con el archivo `.sha256` entregado y, si coincide, use *Más información › Ejecutar de todas formas*.
