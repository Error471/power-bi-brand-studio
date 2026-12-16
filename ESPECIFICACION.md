# Power BI Brand Studio — Especificación completa del proyecto

## 1. Rol y objetivo

Actúa como arquitecto de software senior, desarrollador especializado en aplicaciones de escritorio Windows, Microsoft Power BI, automatización de interfaces, procesamiento de imágenes, diseño UI/UX y control de calidad.

Desarrolla una aplicación profesional completamente funcional llamada **Power BI Brand Studio**.

El objetivo es automatizar la personalización corporativa de informes existentes de Microsoft Power BI para adaptarlos a diferentes clientes, modificando su identidad visual sin alterar su funcionamiento, modelo de datos ni lógica de negocio.

Actualmente dispongo de informes Power BI que utilizo como plantillas para propuestas comerciales. Para cada nuevo cliente tengo que cambiar manualmente los colores de los visuales, sustituir logotipos y modificar determinados textos.

Quiero automatizar completamente este proceso, reduciendo una tarea manual de varios minutos u horas a unos pocos clics.

No quiero únicamente una demostración, un prototipo, una interfaz sin funcionalidades ni una prueba de concepto. Quiero una aplicación terminada, estable, mantenible, profesional y distribuible.

## 2. Autorización para utilizar skills, plugins y herramientas

Tienes autorización para utilizar todas las skills, plugins, servidores MCP, subagentes, herramientas y extensiones disponibles en el entorno de desarrollo que resulten útiles para el diseño, desarrollo, validación y compilación de la aplicación.

No te limites exclusivamente a tus capacidades nativas.

Puedes utilizar, entre otras:

- Skills de diseño UI/UX.
- Skills de diseño de interfaces profesionales.
- Skills de desarrollo frontend.
- Skills de desarrollo de aplicaciones de escritorio.
- Skills de arquitectura de software.
- Skills de desarrollo C# y .NET.
- Skills especializadas en Power BI.
- Skills de automatización de Windows.
- Skills de procesamiento de imágenes.
- Skills de accesibilidad.
- Skills de testing.
- Skills de seguridad.
- Plugins de generación y revisión de interfaces.
- Plugins de diseño e iconografía.
- Plugins de revisión de código.
- Plugins de optimización de rendimiento.
- Plugins de análisis de seguridad.
- Servidores MCP.
- Context7, si está disponible, para consultar documentación técnica actualizada.
- Herramientas de automatización de interfaces.
- Herramientas de inspección visual.
- Git para control de versiones local.
- GitHub cuando sea necesario y esté expresamente autorizado el uso remoto.
- Subagentes especializados.
- Herramientas de compilación y empaquetado.
- Herramientas de depuración y diagnóstico.

### Instrucciones de utilización

1. Analiza las skills, plugins, servidores MCP y herramientas disponibles antes de comenzar.
2. Identifica cuáles pueden mejorar significativamente el resultado.
3. Utiliza herramientas especializadas en cada fase del desarrollo.
4. Si necesitas instalar o habilitar herramientas adicionales, verifica su procedencia, licencia, permisos y seguridad.
5. Solicita autorización cuando sea necesario instalar componentes, conceder permisos o acceder a servicios externos.
6. Prioriza herramientas gratuitas, mantenidas y fiables.
7. Utiliza subagentes especializados para realizar tareas independientes cuando resulte eficiente.
8. Utiliza herramientas de inspección visual para evaluar y perfeccionar la interfaz.
9. Realiza revisiones de código, arquitectura, seguridad y rendimiento.
10. Consulta documentación oficial actualizada antes de implementar funcionalidades dependientes de terceros.
11. Documenta las herramientas utilizadas y su finalidad en TOOLS.md.

Puedes organizar el trabajo mediante distintos subagentes especializados en:

- Arquitectura.
- Motor de procesamiento de Power BI.
- Automatización de Windows.
- Diseño UI/UX.
- Procesamiento cromático.
- Procesamiento de imágenes.
- Seguridad.
- Testing.
- Compilación y distribución.

Las herramientas externas podrán utilizarse durante el desarrollo, pero la aplicación final deberá funcionar independientemente de asistentes de desarrollo, plugins, servidores MCP, APIs de inteligencia artificial y servicios externos.

No transmitas informes Power BI, datos empresariales, credenciales ni recursos confidenciales a servicios externos.

## 3. Requisitos generales

- Nombre comercial: Power BI Brand Studio.
- Ejecutable: PowerBIBrandStudio.exe.
- Plataforma: Windows 10 y Windows 11 de 64 bits.
- Aplicación de escritorio.
- Interfaz gráfica moderna y profesional.
- Tema visual siempre claro.
- Idioma predeterminado: español.
- Arquitectura preparada para incorporar otros idiomas.
- Distribución mediante un único EXE portable.
- Sin necesidad de instalación.
- Sin necesidad de instalar Python, runtimes o librerías adicionales.
- Funcionamiento completamente local.
- Sin conexión a Internet obligatoria.
- Sin APIs externas durante la ejecución.
- Sin servicios en la nube.
- Sin suscripciones.
- Sin dependencias comerciales de pago.
- Se permite requerir Microsoft Power BI Desktop instalado.
- Sin telemetría ni recopilación de información.
- Sin permisos de administrador, salvo necesidad técnica debidamente justificada.
- Compatible con pantallas de diferentes resoluciones y escalados DPI.
- Compatible con varios monitores.

La aplicación debe poder transferirse a otro usuario mediante correo electrónico, almacenamiento compartido o dispositivo USB y ejecutarse directamente en otro equipo compatible.

## 4. Investigación técnica obligatoria

Antes de implementar el proyecto, analiza y valida técnicamente:

- Estructura interna de archivos PBIX.
- Formato Power BI Project (PBIP).
- Formato Power BI Enhanced Report Format (PBIR).
- Formato PBIR-Legacy.
- Archivos JSON que definen páginas, visuales, temas y recursos.
- Almacenamiento y referencias de imágenes.
- Colores heredados de temas.
- Colores establecidos explícitamente en visuales.
- Formato condicional.
- Estilos y presets de visuales.
- Conversión entre PBIX y PBIP.
- Automatización local de Power BI Desktop.
- Diferencias entre versiones de Power BI Desktop.
- Compatibilidad con la instalación tradicional y Microsoft Store.
- Preservación del modelo semántico.
- Preservación de los datos importados.
- Comportamiento de conexiones en directo y DirectQuery.
- Posibles restricciones asociadas a etiquetas de confidencialidad.

Consulta prioritariamente la documentación oficial de Microsoft:

https://learn.microsoft.com/power-bi/developer/projects/projects-overview

https://learn.microsoft.com/power-bi/developer/projects/projects-report

https://learn.microsoft.com/power-bi/developer/projects/projects-external-editing

https://learn.microsoft.com/power-bi/developer/embedded/projects-enhanced-report-format

https://learn.microsoft.com/power-bi/create-reports/desktop-report-themes

Verifica que los enlaces y procedimientos continúan siendo válidos.

No inventes APIs, parámetros de línea de comandos ni mecanismos de conversión que no existan.

No des por hecho que modificar un PBIX como si fuera un ZIP garantiza que el archivo resultante sea válido.

Prioriza mecanismos oficialmente documentados y utiliza alternativas únicamente cuando estén justificadas, probadas y sean fiables.

El primer hito del desarrollo debe demostrar que es posible:

1. Abrir un PBIX.
2. Convertirlo a PBIP/PBIR.
3. Modificar un visual.
4. Sustituir un recurso gráfico.
5. Convertir nuevamente el proyecto a PBIX.
6. Abrir correctamente el archivo resultante.
7. Verificar que se han conservado el modelo semántico y los datos importados sin realizar una actualización de datos.

Presta especial atención al almacenamiento local de datos de los proyectos PBIP y a los archivos de caché necesarios para conservar los datos importados.

No des por hecho que conservar únicamente la definición TMDL o BIM del modelo garantiza conservar sus datos.

Si no es posible validar este flujo en el entorno de desarrollo, documenta la limitación e implementa las pruebas necesarias para ejecutarlas posteriormente en Windows con Power BI Desktop.

No declares una compatibilidad que no hayas comprobado.

## 5. Arquitectura tecnológica

Selecciona la tecnología más adecuada teniendo en cuenta:

- Automatización nativa de Windows.
- Distribución mediante EXE portable.
- Estabilidad.
- Rendimiento.
- Facilidad de mantenimiento.
- Procesamiento de archivos JSON.
- Procesamiento de imágenes.
- Validación de esquemas.
- Experiencia de usuario.
- Ausencia de dependencias externas obligatorias.

Evalúa prioritariamente una arquitectura basada en:

- C#.
- Última versión LTS estable de .NET compatible con los requisitos.
- WPF con MVVM.
- System.Text.Json o una alternativa adecuada.
- Windows UI Automation.
- FlaUI u otra biblioteca fiable de automatización.
- SQLite para almacenamiento local.
- Librerías de procesamiento de imágenes con licencias compatibles.

Puedes elegir otra tecnología si ofrece ventajas objetivas.

La aplicación debe estar compilada como ejecutable autocontenido para Windows x64, incorporando las dependencias necesarias.

No utilices Electron salvo que exista una justificación técnica sólida.

Separa completamente la interfaz gráfica de la lógica de procesamiento de informes.

Aplica:

- Principios SOLID.
- Inyección de dependencias.
- Arquitectura modular.
- Separación de responsabilidades.
- Interfaces y contratos bien definidos.
- Código mantenible y testeable.
- Manejo centralizado de excepciones.
- Registro estructurado de eventos.

## 6. Formatos de entrada y salida

### Entrada

La aplicación debe admitir:

- Archivos .pbix.
- Proyectos .pbip.
- Arrastrar y soltar archivos.
- Selección mediante explorador de archivos.
- Selección de múltiples informes.
- Selección de carpetas que contengan proyectos PBIP.

Para los proyectos PBIP, detecta y copia todos los recursos y componentes necesarios, no únicamente el archivo principal.

Conserva las referencias relativas, los recursos y los componentes necesarios para abrir correctamente el proyecto.

### Salida

El formato final de los informes será exclusivamente .pbix.

Los archivos PBIP podrán utilizarse internamente como formato intermedio.

Permite:

- Seleccionar carpeta de destino.
- Configurar nombre del archivo.
- Generar nombres automáticamente.
- Incorporar nombre del cliente.
- Incorporar fecha.
- Incorporar versión.
- Evitar sobrescrituras accidentales.
- Abrir la carpeta de destino.
- Abrir el informe generado directamente en Power BI Desktop.

Ejemplos:

- Informe_SLA_Original.pbix.
- Informe_SLA_ClienteA.pbix.
- Informe_SLA_ClienteB.pbix.

Nunca modifiques el archivo original.

## 7. Flujo completo de procesamiento

Implementa el siguiente flujo:

1. Seleccionar informe original.
2. Validar formato, permisos y compatibilidad.
3. Crear una copia de trabajo aislada.
4. Detectar la versión instalada de Power BI Desktop.
5. Convertir el PBIX a PBIP/PBIR cuando corresponda.
6. Analizar la estructura del informe.
7. Inventariar páginas, visuales, colores, textos e imágenes.
8. Presentar los elementos detectados al usuario.
9. Seleccionar o configurar un perfil corporativo.
10. Definir los colores que se sustituirán.
11. Seleccionar los logotipos.
12. Configurar sustituciones de textos.
13. Seleccionar páginas y visuales afectados.
14. Configurar excepciones.
15. Generar una simulación de los cambios.
16. Mostrar advertencias y posibles problemas.
17. Aplicar las modificaciones autorizadas.
18. Validar los archivos modificados.
19. Comparar el modelo y los elementos protegidos con el original.
20. Convertir el proyecto a PBIX.
21. Validar el archivo generado.
22. Guardar el resultado.
23. Generar un informe de modificaciones.
24. Registrar la operación en el historial.
25. Limpiar los archivos temporales.

Utiliza un sistema transaccional que impida entregar informes parcialmente modificados como resultados válidos.

No publiques el archivo en la ruta definitiva hasta completar las validaciones exigidas.

## 8. Motor de análisis de informes

Implementa un analizador capaz de identificar:

- Nombre del informe.
- Formato y versión.
- Páginas visibles.
- Páginas ocultas.
- Páginas tooltip.
- Páginas drillthrough.
- Visuales por página.
- Tipos de visuales.
- Identificadores internos.
- Temas aplicados.
- Paletas de colores.
- Colores explícitos.
- Colores heredados.
- Colores semánticos.
- Colores condicionales.
- Imágenes incrustadas.
- Imágenes de fondo.
- Logotipos potenciales.
- Recursos gráficos.
- Cuadros de texto.
- Títulos y subtítulos.
- Botones.
- Formas.
- Configuración móvil.
- Visuales personalizados.
- Recursos compartidos entre páginas.

El análisis debe ser estructural y semántico, no una búsqueda y sustitución indiscriminada de cadenas dentro de los archivos.

Crea adaptadores específicos para los formatos y versiones soportados.

Cuando una propiedad no sea reconocida, consérvala intacta y registra una advertencia.

## 9. Detección y sustitución de colores

Detecta todos los colores identificables dentro de las propiedades visuales compatibles.

Admite, cuando el formato lo permita:

- HEX RGB.
- HEX con transparencia.
- RGB.
- RGBA.
- Referencias a colores del tema.
- Colores de series.
- Colores heredados.
- Colores almacenados en propiedades anidadas.

Muestra una tabla con:

- Muestra visual del color.
- Código HEX.
- Color de destino.
- Número de apariciones explícitas.
- Número de referencias heredadas detectadas.
- Páginas afectadas.
- Visuales afectados.
- Tipo de propiedad.
- Clasificación semántica.
- Estado protegido o modificable.

Permite:

- Ordenar por frecuencia.
- Buscar colores.
- Consultar su ubicación exacta.
- Agrupar colores similares.
- Seleccionar múltiples colores.
- Copiar códigos HEX.
- Introducir códigos HEX manualmente.
- Utilizar un selector visual de colores.
- Importar paletas.
- Restablecer cambios.

La aplicación debe admitir tres métodos de sustitución.

### Método 1. Sustitución directa

Permite configurar equivalencias individuales entre colores originales y nuevos.

Ejemplo:

- #005A9C → #692D35.
- #003366 → #421C24.
- #E6F2FA → #F6E8EB.

Cada equivalencia debe poder activarse o desactivarse.

Las sustituciones deben aplicarse simultáneamente sobre los valores originales, evitando sustituciones encadenadas accidentales.

### Método 2. Paleta corporativa

Permite definir:

- Color principal.
- Color secundario.
- Colores terciarios.
- Colores de acento.
- Color de fondo.
- Color de superficie.
- Color de texto principal.
- Color de texto secundario.
- Colores de series gráficas.

Incluye un generador de variantes más claras y oscuras que mantenga una coherencia cromática.

Propón correspondencias entre la paleta original y la nueva utilizando frecuencia, luminosidad, saturación y función visual.

Prioriza la comparación perceptual mediante espacios de color adecuados, como CIELAB u OKLab.

Toda correspondencia automática debe poder modificarse manualmente.

### Método 3. Extracción desde logotipo

Permite importar el logotipo corporativo y extraer automáticamente sus colores predominantes mediante técnicas locales de análisis de imágenes.

Debe:

- Ignorar píxeles transparentes.
- Permitir excluir blancos, negros y grises.
- Detectar colores predominantes.
- Agrupar colores similares.
- Proponer un color principal.
- Proponer colores secundarios.
- Generar variantes complementarias.
- Permitir editar los resultados.
- Permitir elegir el número de colores extraídos.

No utilizar APIs de inteligencia artificial ni servicios externos.

## 10. Elementos personalizables

Permite seleccionar individualmente qué categorías de elementos se modificarán:

- Gráficos de barras.
- Gráficos de columnas.
- Gráficos circulares.
- Gráficos de líneas.
- Gráficos de áreas.
- Gráficos combinados.
- Tablas.
- Matrices.
- Tarjetas.
- KPI.
- Medidores.
- Segmentadores.
- Botones.
- Formas.
- Títulos.
- Subtítulos.
- Etiquetas de datos.
- Ejes.
- Leyendas.
- Bordes.
- Sombras.
- Fondos de visuales.
- Fondos de página.
- Fondos del lienzo.
- Encabezados.
- Iconos.
- Cuadros de texto.
- Líneas divisorias.
- Panel de filtros.
- Visuales personalizados compatibles.

Cada categoría debe disponer de controles de selección.

Permite excluir un visual concreto, una propiedad concreta o una página completa.

No declares compatibilidad universal con visuales personalizados. Los visuales no reconocidos deben conservarse intactos y generar una advertencia.

## 11. Protección de colores semánticos

Esta funcionalidad es especialmente importante porque los informes pueden contener indicadores de SLA, cumplimiento, alertas, incidencias, disponibilidad y rendimiento.

Por defecto, conserva los colores asociados a:

- Cumplimiento.
- Incumplimiento.
- Advertencias.
- Éxito.
- Error.
- Riesgo.
- Estados de servicio.
- SLA.
- KPI.
- Semáforos.
- Tendencias positivas y negativas.

Permite:

- Proteger colores concretos.
- Proteger propiedades específicas.
- Proteger visuales completos.
- Definir excepciones globales.
- Definir excepciones por cliente.
- Definir excepciones por página.
- Definir excepciones por tipo de visual.
- Desactivar la protección de forma explícita.

No clasifiques un color exclusivamente por su tonalidad. Un rojo puede ser corporativo o representar un incumplimiento.

Utiliza el contexto de la propiedad y del visual para proponer una clasificación, solicitando confirmación cuando sea ambigua.

La protección debe tener prioridad sobre las sustituciones generales.

## 12. Protección del formato condicional

Conserva por defecto todas las configuraciones de formato condicional.

Esto incluye:

- Reglas.
- Umbrales.
- Escalas cromáticas.
- Gradientes.
- Barras de datos.
- Iconos.
- Colores calculados mediante medidas DAX.
- Colores basados en campos.
- Expresiones dinámicas.
- Referencias a valores.

No modifiques expresiones DAX, aunque contengan códigos HEX.

Si una regla condicional depende indirectamente de un color del tema, detecta el posible impacto y bloquea la modificación o conserva su apariencia mediante un mecanismo validado.

Cuando no sea posible garantizar su conservación, informa al usuario antes de generar el archivo.

## 13. Gestión de logotipos e imágenes

Admite:

- PNG.
- JPEG.
- JPG.
- SVG.
- BMP.
- WebP.

Convierte internamente las imágenes a formatos compatibles con Power BI cuando sea necesario.

### Detección automática

Detecta recursos gráficos que puedan corresponder a logotipos mediante:

- Nombre del recurso.
- Ubicación dentro del informe.
- Dimensiones.
- Relación de aspecto.
- Transparencia.
- Repetición en distintas páginas.
- Posición habitual de encabezados.
- Similitud visual.
- Hash exacto y perceptual.

La detección automática debe presentar candidatos con su correspondiente nivel de confianza.

No sustituir automáticamente imágenes ambiguas sin confirmación.

### Selección manual

Muestra una galería de las imágenes detectadas con:

- Miniatura.
- Nombre.
- Dimensiones.
- Formato.
- Páginas donde aparece.
- Número de referencias.
- Tamaño del recurso.
- Imagen de sustitución.

Permite seleccionar individualmente las imágenes que se reemplazarán.

### Sustitución masiva

Permite sustituir un mismo logotipo en todas las páginas del informe.

Si un recurso está compartido por varios visuales y alguno está excluido, crea una copia independiente del recurso y actualiza únicamente las referencias autorizadas.

### Tamaño y posición

Incluye:

- Mantener posición original.
- Mantener dimensiones originales.
- Mantener relación de aspecto.
- Ajustar proporcionalmente.
- Centrar dentro del espacio disponible.
- Ajustar al ancho.
- Ajustar al alto.
- Añadir espacio transparente.
- Modificar posición X e Y.
- Modificar ancho y alto.
- Aplicar márgenes.

Por defecto, nunca deformar el logotipo.

Conserva la transparencia y evita pérdidas de calidad innecesarias.

Permite previsualizar la imagen original y la nueva.

## 14. Sustitución de nombres y textos

Permite definir reglas de sustitución de textos estáticos.

Ejemplo:

- Cliente original: Empresa ABC.
- Nuevo cliente: Empresa XYZ.

Busca coincidencias dentro de:

- Títulos de informes.
- Títulos de visuales.
- Subtítulos.
- Cuadros de texto.
- Encabezados.
- Etiquetas estáticas.
- Textos de botones.
- Textos informativos.
- Nombres visibles de páginas, opcionalmente.

Incluye:

- Coincidencia exacta.
- Coincidencia parcial.
- Distinción entre mayúsculas y minúsculas.
- Sustituciones múltiples.
- Previsualización de coincidencias.
- Selección individual de resultados.
- Exclusiones.
- Detección de posibles desbordamientos de texto.

Nunca modifiques automáticamente:

- Nombres de tablas.
- Nombres de columnas.
- Nombres de medidas.
- Expresiones DAX.
- Consultas Power Query.
- Identificadores internos.
- Orígenes de datos.
- Valores almacenados en el modelo.
- Referencias utilizadas por marcadores o navegación.

Si se modifica el nombre visible de una página, conserva su identificador interno y verifica sus referencias.

## 15. Gestión de páginas y visuales

Implementa un árbol jerárquico:

    Informe
    ├── Página 1
    │   ├── Visual 1
    │   ├── Visual 2
    │   └── Visual 3
    └── Página 2
        ├── Visual 1
        └── Visual 2

Cada elemento debe disponer de una casilla de selección con estado parcial cuando corresponda.

Permite:

- Seleccionar todas las páginas.
- Deseleccionar todas.
- Seleccionar páginas individuales.
- Incluir páginas ocultas.
- Excluir páginas ocultas.
- Seleccionar visuales concretos.
- Excluir visuales concretos.
- Buscar por nombre o identificador.
- Filtrar por tipo de visual.
- Filtrar por presencia de colores o imágenes.
- Identificar visuales protegidos.
- Mostrar el número de elementos seleccionados.

Las modificaciones globales de un tema no deben alterar visuales excluidos.

Si es necesario, conserva su apariencia original mediante overrides compatibles o bloquea el cambio global.

## 16. Perfiles corporativos

Crea un gestor de perfiles reutilizables por cliente.

Cada perfil debe almacenar:

- Nombre del cliente.
- Identificador único.
- Nombre comercial.
- Logotipo principal.
- Logotipos alternativos.
- Paleta corporativa.
- Color principal.
- Colores secundarios.
- Colores de acento.
- Colores protegidos.
- Reglas de sustitución.
- Excepciones.
- Preferencias de imágenes.
- Sustituciones de texto.
- Tema JSON.
- Preferencias de generación.
- Fecha de creación.
- Fecha de modificación.
- Observaciones.

Permite:

- Crear perfiles.
- Editarlos.
- Duplicarlos.
- Eliminarlos.
- Buscar clientes.
- Importarlos.
- Exportarlos.
- Aplicarlos a un informe.
- Aplicarlos a múltiples informes.

Los perfiles exportados deben incluir sus imágenes y demás recursos para poder compartirlos entre usuarios sin referencias absolutas al equipo original.

Utiliza un formato de perfil versionado y documentado, por ejemplo un paquete .pbbrand.

Valida los perfiles importados antes de utilizarlos.

## 17. Gestión de temas JSON de Power BI

Implementa un apartado dedicado a temas.

Debe permitir:

- Importar temas JSON.
- Exportar temas JSON.
- Crear temas desde cero.
- Crear temas desde perfiles corporativos.
- Crear temas desde logotipos.
- Extraer temas existentes cuando sea técnicamente posible.
- Editar temas.
- Validar su estructura.
- Comparar dos temas.
- Combinar temas.
- Mantener las propiedades originales no modificadas.

Incluye un editor visual de colores y un editor JSON avanzado.

Integra los esquemas JSON necesarios localmente para no depender de Internet durante la ejecución.

La aplicación debe distinguir entre modificar el tema general y modificar el formato explícito de cada visual.

## 18. Previsualización de cambios

Antes de generar el informe, muestra:

- Paleta original.
- Paleta nueva.
- Correspondencia entre colores.
- Logotipos originales y nuevos.
- Textos originales y nuevos.
- Páginas afectadas.
- Visuales afectados.
- Elementos excluidos.
- Elementos protegidos.
- Número estimado de modificaciones.
- Advertencias de compatibilidad.

Incluye un modo de simulación o dry run que no modifique archivos.

Genera un plan de cambios detallado y permite revisar cada operación.

La interfaz debe distinguir claramente entre una previsualización esquemática y una representación real de Power BI.

No simules resultados visuales exactos si no existe un motor de renderizado fiable.

Cuando sea posible, permite abrir una copia temporal del informe modificado en Power BI Desktop para revisar el resultado real antes de exportarlo.

## 19. Análisis de contraste y legibilidad

Implementa un analizador de contraste basado en WCAG 2.2.

Detecta, cuando puedan determinarse los colores efectivos:

- Texto con contraste insuficiente.
- Etiquetas difíciles de leer.
- Fondos demasiado similares al texto.
- Colores de series excesivamente parecidos.
- Pérdida de diferenciación visual.
- Logotipos poco visibles sobre el fondo.
- Problemas de contraste en botones e indicadores.

Aplica como referencia:

- Texto normal: contraste mínimo 4,5:1.
- Texto grande: contraste mínimo 3:1.
- Componentes gráficos relevantes: contraste de 3:1 cuando corresponda.

Muestra:

- Color de primer plano.
- Color de fondo.
- Ratio calculado.
- Resultado.
- Recomendación.
- Propuesta de color alternativo.

Permite aplicar correcciones sugeridas únicamente con autorización del usuario.

Cuando el color efectivo dependa de expresiones dinámicas o fondos desconocidos, marca el análisis como indeterminado.

## 20. Procesamiento por lotes

Implementa tres modalidades.

### Individual

Un informe original y un perfil corporativo.

### Múltiples informes

Varios informes originales y un mismo perfil corporativo.

### Múltiples clientes

Uno o varios informes originales combinados con distintos perfiles corporativos.

Ejemplo:

- Tres informes originales.
- Cinco clientes.
- Quince archivos PBIX personalizados.

La interfaz debe mostrar:

- Cola de trabajos.
- Informe de origen.
- Cliente.
- Archivo de destino.
- Estado.
- Progreso.
- Fase actual.
- Duración.
- Advertencias.
- Errores.

Permite:

- Cancelar trabajos.
- Omitir trabajos pendientes.
- Reordenar la cola.
- Reintentar operaciones fallidas.
- Continuar con los trabajos restantes.
- Exportar resultados.
- Consultar el detalle de cada operación.

No ejecutes simultáneamente operaciones de Power BI Desktop que puedan interferir entre sí.

Paraleliza únicamente las tareas que puedan realizarse de forma segura, como el análisis de archivos independientes.

## 21. Automatización de Power BI Desktop

Implementa un módulo independiente encargado de interactuar con Power BI Desktop.

Debe:

- Detectar si está instalado.
- Detectar su versión.
- Detectar su ubicación.
- Diferenciar instalación tradicional y Microsoft Store.
- Permitir seleccionar manualmente su ubicación cuando proceda.
- Abrir informes.
- Abrir proyectos.
- Automatizar las conversiones disponibles.
- Gestionar ventanas.
- Gestionar cuadros de diálogo.
- Detectar operaciones de guardado.
- Identificar errores.
- Gestionar tiempos de espera.
- Detectar archivos bloqueados.
- Verificar la creación de los archivos.
- Cerrar únicamente las instancias controladas por la aplicación cuando sea seguro.

Prioriza Windows UI Automation y controles accesibles.

Evita automatizaciones basadas exclusivamente en coordenadas, posiciones absolutas del ratón, resolución de pantalla o secuencias de pulsaciones frágiles.

Admite, como mínimo, Power BI Desktop en español e inglés mediante adaptadores de interfaz.

No interfieras con informes que el usuario tenga abiertos previamente.

No cierres procesos ajenos a la aplicación.

No guardes cambios involuntariamente en informes abiertos por el usuario.

Si Power BI Desktop muestra una solicitud de credenciales, permisos, configuración o una ventana que requiera intervención, pausa el trabajo y explica qué debe hacer el usuario.

Si la automatización no es compatible con una versión concreta, ofrece un modo asistido para completar la conversión mediante Power BI Desktop.

El objetivo principal es maximizar la automatización, pero nunca comprometer la integridad del informe.

No prometas funcionamiento desatendido si la versión de Power BI Desktop no lo permite.

## 22. Preservación de la integridad del informe

El motor debe preservar estrictamente:

- Modelo semántico.
- Tablas.
- Columnas.
- Relaciones.
- Jerarquías.
- Medidas DAX.
- Columnas calculadas.
- Tablas calculadas.
- Consultas Power Query.
- Parámetros.
- Particiones.
- Orígenes de datos.
- Datos importados.
- Configuración DirectQuery.
- Conexiones existentes.
- Roles de seguridad RLS.
- Seguridad OLS cuando corresponda.
- Filtros.
- Segmentadores.
- Interacciones.
- Marcadores.
- Navegación.
- Drillthrough.
- Tooltips.
- Orden de páginas.
- Visibilidad de páginas.
- Identificadores internos.
- Posiciones de visuales.
- Dimensiones de visuales.
- Orden de capas.
- Visuales personalizados.
- Configuración móvil.
- Formato condicional.

Las únicas excepciones serán las modificaciones visuales expresamente seleccionadas por el usuario.

No realizar actualizaciones de datos ni cambiar orígenes de conexión.

Los archivos con protección, cifrado, restricciones de acceso o características no compatibles deberán rechazarse de forma segura cuando no puedan procesarse correctamente.

No intentes eludir etiquetas de confidencialidad, restricciones de seguridad ni controles de acceso.

## 23. Validación de integridad

Implementa varios niveles de validación.

### Validación estructural

- Comprobar la estructura del proyecto.
- Validar JSON.
- Validar esquemas compatibles.
- Comprobar referencias.
- Detectar recursos inexistentes.
- Detectar identificadores duplicados.
- Comprobar archivos incompletos.

### Validación de modificaciones

- Comparar estructuras originales y modificadas.
- Verificar que únicamente se modificaron propiedades autorizadas.
- Detectar modificaciones inesperadas.
- Verificar exclusiones.
- Verificar colores protegidos.
- Verificar formato condicional.
- Comprobar la integridad de las imágenes.

### Validación del modelo

- Comparar los archivos del modelo semántico.
- Utilizar hashes cuando resulte apropiado.
- Comparar semánticamente los elementos que Power BI pueda serializar de forma diferente.
- Detectar cambios en medidas, tablas, consultas, relaciones y configuraciones.
- Verificar la conservación de los datos importados mediante mecanismos locales fiables.

No considerar automáticamente cualquier diferencia binaria como corrupción, ya que Power BI Desktop puede modificar metadatos durante la serialización.

No considerar una comparación de metadatos suficiente para demostrar que los datos importados se han conservado.

### Validación del PBIX final

- Comprobar que el archivo existe.
- Comprobar tamaño y estructura básica.
- Abrir el informe generado en Power BI Desktop.
- Detectar errores de apertura.
- Comprobar páginas y visuales.
- Verificar que se han aplicado las modificaciones.
- Registrar las comprobaciones realizadas.

Distingue claramente los resultados:

- Validado correctamente.
- Generado con advertencias.
- Generado pendiente de validación manual.
- Fallido.

No marcar un informe como validado si únicamente se ha comprobado su existencia.

Si se detectan modificaciones críticas no autorizadas, bloquear la entrega como informe válido.

## 24. Informe de modificaciones

Genera un informe detallado para cada operación.

Incluye:

- Fecha y hora.
- Informe original.
- Informe generado.
- Cliente.
- Perfil aplicado.
- Versión de la aplicación.
- Versión de Power BI Desktop.
- Duración.
- Páginas analizadas.
- Páginas modificadas.
- Visuales analizados.
- Visuales modificados.
- Colores sustituidos.
- Imágenes sustituidas.
- Textos sustituidos.
- Elementos protegidos.
- Elementos excluidos.
- Advertencias.
- Errores.
- Resultados de validación.
- Resultado final.

Admite exportación en:

- HTML.
- JSON.
- CSV.
- TXT.

Los informes de modificaciones no deben incluir datos de negocio, registros del modelo ni credenciales.

## 25. Historial

Implementa un historial persistente local.

Debe mostrar:

- Fecha.
- Cliente.
- Informe original.
- Informe generado.
- Perfil utilizado.
- Duración.
- Estado.
- Número de modificaciones.
- Resultado de validación.

Permite:

- Buscar.
- Filtrar.
- Ordenar.
- Abrir informe generado.
- Abrir carpeta de destino.
- Consultar el informe de modificaciones.
- Repetir una operación anterior.
- Eliminar registros.
- Limpiar el historial.
- Exportar el historial.

Eliminar una entrada del historial no debe eliminar automáticamente el PBIX generado.

## 26. Diseño de interfaz gráfica

Quiero una interfaz moderna, limpia y profesional, inspirada en la calidad visual de las aplicaciones nativas de iOS y macOS, adaptada a una aplicación empresarial de escritorio Windows 11.

Debe utilizar siempre un tema claro.

Utiliza todas las skills, plugins y herramientas de diseño UI/UX disponibles para conseguir una interfaz de calidad comercial.

No quiero que parezca una aplicación genérica creada mediante inteligencia artificial ni un programa basado en controles predeterminados sin personalización visual.

### Principios de diseño

- Minimalismo.
- Jerarquía visual clara.
- Excelente legibilidad.
- Espaciado generoso.
- Alineación precisa.
- Consistencia visual.
- Controles intuitivos.
- Microinteracciones discretas.
- Animaciones suaves cuando aporten valor.
- Sombras ligeras.
- Bordes delicados.
- Superficies limpias.
- Iconografía coherente.
- Estados visuales claramente identificables.
- Diseño adaptable.
- Accesibilidad.

Evita:

- Interfaces anticuadas.
- Degradados excesivos.
- Efectos visuales innecesarios.
- Saturación de información.
- Emojis como iconos de interfaz.
- Colores excesivamente intensos.
- Botones gigantes.
- Tarjetas innecesarias.
- Apariencia de página web genérica.

### Identidad visual

Utiliza como referencia:

- Fondo principal: #F7F8FA.
- Superficies: #FFFFFF.
- Texto principal: #1F2937.
- Texto secundario: #64748B.
- Bordes: #E2E8F0.
- Color de acento: #EAB308.
- Color de éxito: #16A34A.
- Color de error: #DC2626.
- Color de advertencia: #D97706.

Puedes perfeccionar esta paleta utilizando las herramientas de diseño disponibles, manteniendo el tema claro y una estética coherente con el icono proporcionado.

Garantiza contraste suficiente en textos y botones.

Utiliza tipografía Segoe UI o Segoe UI Variable, iconografía vectorial consistente, esquinas ligeramente redondeadas y espaciado uniforme.

No utilices el logotipo oficial de Microsoft o Power BI como si la aplicación fuera un producto oficial.

### Navegación lateral

Incluye:

- Inicio.
- Nuevo informe.
- Procesamiento por lotes.
- Clientes.
- Temas.
- Historial.
- Configuración.
- Diagnóstico.
- Acerca de.

### Pantalla de inicio

Incluye:

- Botón destacado de nuevo informe.
- Zona de arrastrar y soltar.
- Informes recientes.
- Perfiles corporativos recientes.
- Últimas operaciones.
- Estado de Power BI Desktop.
- Acceso a procesamiento por lotes.

### Asistente de nuevo informe

Organiza el proceso en siete pasos:

1. Importación.
2. Análisis.
3. Cliente y perfil.
4. Colores.
5. Logotipos y textos.
6. Selección de páginas, visuales y excepciones.
7. Revisión y generación.

Permite volver a pasos anteriores sin perder la configuración.

### Pantalla de procesamiento

Muestra:

- Barra de progreso.
- Fase actual.
- Operación en curso.
- Tiempo transcurrido.
- Número de archivos procesados.
- Advertencias.
- Registro de eventos.
- Botón de cancelación segura.

La interfaz debe permanecer siempre responsive.

Todas las operaciones intensivas deben ejecutarse fuera del hilo principal de la interfaz.

### Estados de interfaz

Diseña correctamente:

- Estado inicial.
- Estado vacío.
- Estado de carga.
- Estado de análisis.
- Estado de procesamiento.
- Estado de éxito.
- Estado de advertencia.
- Estado de error.
- Estado sin Power BI Desktop instalado.
- Estado de incompatibilidad.
- Estado de intervención manual necesaria.

No muestres pantallas vacías sin información contextual.

### Revisión visual

Utiliza las herramientas de inspección visual disponibles para revisar las pantallas implementadas.

Cuando sea posible:

- Genera capturas de la aplicación.
- Evalúa alineaciones.
- Evalúa espaciados.
- Evalúa legibilidad.
- Comprueba resoluciones y escalados.
- Detecta elementos cortados.
- Detecta incoherencias visuales.
- Corrige los problemas identificados.

Itera sobre el diseño hasta obtener un resultado profesional.

## 27. Identidad gráfica e icono proporcionado

Se proporciona un icono original para Power BI Brand Studio.

El recurso gráfico representa la personalización visual de informes mediante un gráfico ascendente de color amarillo, una cinta cromática y un pincel, sobre una superficie clara con esquinas redondeadas.

El icono definitivo tiene una estética inspirada en las aplicaciones nativas de iOS, no contiene texto y presenta el logotipo centrado.

### Ubicación del recurso

El icono original estará ubicado en:

    assets/icons/application.png

Si el archivo todavía conserva su nombre original generado por la herramienta de imágenes, localízalo dentro de la carpeta del proyecto y cópialo a la ubicación indicada.

Utiliza este recurso como identidad gráfica principal de la aplicación.

No lo sustituyas por un diseño genérico ni por el logotipo oficial de Microsoft Power BI.

Respeta:

- Diseño original.
- Colores.
- Composición.
- Proporciones.
- Logotipo centrado.
- Ausencia de texto.
- Estética moderna.

### Generación de recursos

Genera a partir del recurso original:

- application.ico multirresolución.
- application.png optimizado.
- Variantes PNG de diferentes tamaños.
- Versiones simplificadas para tamaños pequeños, cuando sea necesario.
- Recursos gráficos para la interfaz.

Si creas una versión vectorial SVG, asegúrate de que sea fiel al diseño. No utilices un PNG incrustado dentro de un SVG como falsa vectorización.

El archivo ICO debe incorporar las siguientes resoluciones:

- 16 × 16 px.
- 20 × 20 px.
- 24 × 24 px.
- 32 × 32 px.
- 40 × 40 px.
- 48 × 48 px.
- 64 × 64 px.
- 128 × 128 px.
- 256 × 256 px.

Presta especial atención a los tamaños de 16, 24 y 32 píxeles.

Cuando sea necesario, ajusta los detalles de las variantes pequeñas para conservar su legibilidad.

Elimina únicamente los márgenes exteriores innecesarios y adapta la transparencia del icono para que se integre correctamente en Windows.

No deformes el diseño.

### Integración del icono

Integra el icono en:

- Ejecutable de Windows.
- Explorador de archivos.
- Barra de tareas.
- Barra de título.
- Selector de aplicaciones.
- Pantalla de inicio.
- Ventana Acerca de.
- Accesos directos.
- Documentación de usuario.

Utiliza recursos incrustados en la compilación, evitando depender de archivos de iconos externos para ejecutar el programa.

## 28. Configuración de la aplicación

Incluye:

- Carpeta de salida predeterminada.
- Carpeta temporal.
- Ubicación de Power BI Desktop.
- Patrón de nombres.
- Nivel de validación.
- Protección de colores semánticos.
- Protección del formato condicional.
- Política de sobrescritura.
- Conservación de archivos temporales en caso de error.
- Limpieza automática.
- Nivel de registro.
- Idioma.
- Gestión del historial.
- Importación y exportación de configuración.
- Restaurar valores predeterminados.

## 29. Almacenamiento y modo portable

La aplicación debe funcionar mediante un único EXE distribuible.

Implementa dos modos de almacenamiento.

### Modo portable

Si existe una carpeta de datos portable habilitada junto al ejecutable y dispone de permisos de escritura, utiliza dicha ubicación.

### Modo local

Como alternativa, utiliza:

    %LOCALAPPDATA%\PowerBIBrandStudio\

Organiza el almacenamiento en:

    PowerBIBrandStudio/
    ├── Profiles/
    ├── Themes/
    ├── Logs/
    ├── Temp/
    ├── Reports/
    ├── Cache/
    ├── Config/
    └── History/

Guarda la configuración mediante archivos JSON versionados.

Utiliza SQLite o un sistema equivalente para gestionar el historial y los perfiles cuando resulte conveniente.

No dependas de claves de registro de Windows para el almacenamiento principal.

La aplicación podrá crear archivos de datos al ejecutarse, pero su distribución inicial debe requerir únicamente el EXE.

## 30. Seguridad y confidencialidad

Los informes pueden contener información empresarial confidencial.

Implementa:

- Procesamiento exclusivamente local.
- Ausencia de telemetría.
- Ausencia de conexiones externas realizadas por la aplicación.
- Ausencia de subida de informes.
- Ausencia de servicios de IA externos durante la ejecución.
- Protección contra rutas maliciosas.
- Protección contra ZIP Slip y archivos comprimidos problemáticos.
- Validación de imágenes.
- Validación segura de SVG.
- Validación de perfiles importados.
- Protección frente a archivos JSON malformados.
- Aislamiento de archivos temporales.
- Prevención de sobrescrituras.
- Limpieza de temporales.
- Registro sin datos sensibles.
- Manejo seguro de permisos.
- Cancelación segura.
- Recuperación ante cierres inesperados.

No solicites ni almacenes credenciales de los orígenes de datos.

No envíes informes ni información empresarial a herramientas de desarrollo externas sin autorización expresa.

Power BI Desktop puede tener comportamientos de red propios. No afirmes que controlas su tráfico si no existe un mecanismo fiable para hacerlo.

## 31. Estructura del proyecto

Organiza el código en módulos independientes, siguiendo principios SOLID y separación de responsabilidades.

Estructura orientativa:

    PowerBIBrandStudio/
    ├── src/
    │   ├── App/
    │   ├── Core/
    │   ├── Domain/
    │   ├── Infrastructure/
    │   ├── PowerBI/
    │   │   ├── Pbix/
    │   │   ├── Pbip/
    │   │   ├── Pbir/
    │   │   ├── Themes/
    │   │   ├── Visuals/
    │   │   ├── Resources/
    │   │   └── Automation/
    │   ├── ColorEngine/
    │   ├── ImageEngine/
    │   ├── TextEngine/
    │   ├── Validation/
    │   ├── Profiles/
    │   ├── BatchProcessing/
    │   ├── Reporting/
    │   └── Persistence/
    ├── assets/
    │   ├── icons/
    │   │   ├── application.png
    │   │   └── application.ico
    │   ├── schemas/
    │   └── themes/
    ├── tests/
    │   ├── Unit/
    │   ├── Integration/
    │   ├── Regression/
    │   ├── Security/
    │   └── EndToEnd/
    ├── samples/
    ├── docs/
    ├── scripts/
    ├── dist/
    ├── README.md
    ├── ESPECIFICACION.md
    ├── TASKS.md
    ├── DECISIONS.md
    ├── TOOLS.md
    ├── CHANGELOG.md
    └── LICENSE

Adapta la estructura si la arquitectura elegida lo requiere.

## 32. Pruebas obligatorias

Implementa pruebas unitarias, de integración, regresión, seguridad y extremo a extremo.

Incluye como mínimo casos para:

- Importación PBIX.
- Importación PBIP.
- Conversión PBIX → PBIP.
- Conversión PBIP → PBIX.
- Detección de colores.
- Sustitución de colores.
- Sustitución sin cambios encadenados.
- Extracción de paletas.
- Modificación de temas.
- Protección semántica.
- Protección de formato condicional.
- Exclusión de visuales.
- Exclusión de páginas.
- Sustitución de logotipos.
- Recursos gráficos compartidos.
- Preservación de transparencia.
- Sustitución de textos.
- Conservación de identificadores.
- Conservación de medidas DAX.
- Conservación de consultas Power Query.
- Conservación de relaciones.
- Conservación de datos importados.
- Perfiles corporativos.
- Importación y exportación.
- Procesamiento por lotes.
- Cancelación de operaciones.
- Recuperación de errores.
- Archivos corruptos.
- Archivos bloqueados.
- Rutas con espacios y caracteres especiales.
- Nombres duplicados.
- Falta de espacio en disco.
- Power BI Desktop no instalado.
- Versiones no compatibles.
- Errores de automatización.
- Validación de PBIX generado.
- Correcta integración del icono.
- Ejecución del EXE en otro equipo.
- Escalados de pantalla.
- Navegación mediante teclado.
- Accesibilidad.
- Funcionamiento sin conexión a Internet cuando Power BI Desktop lo permita.

Utiliza informes de prueba con datos sintéticos, sin información empresarial real.

Si proporciono un informe PBIX de ejemplo en la carpeta del proyecto, utilízalo exclusivamente sobre copias de trabajo para realizar pruebas de regresión.

No sobrescribas ni alteres el archivo original.

## 33. Rendimiento y estabilidad

La aplicación debe:

- Analizar archivos grandes sin bloquear la interfaz.
- Evitar duplicaciones innecesarias en memoria.
- Procesar imágenes eficientemente.
- Utilizar operaciones asíncronas.
- Permitir cancelación mediante tokens.
- Gestionar correctamente recursos y procesos.
- Liberar archivos bloqueados.
- Limpiar trabajos temporales.
- Evitar condiciones de carrera.
- Evitar bloqueos de la interfaz.
- Gestionar correctamente excepciones.
- Recuperarse de fallos parciales.

No establezcas límites artificiales de tamaño sin justificación técnica.

Antes de procesar informes grandes, estima el espacio temporal necesario y comprueba su disponibilidad.

Utiliza cachés de análisis cuando sea seguro y verifica la identidad del archivo antes de reutilizarlas.

## 34. Compilación y distribución

Crea scripts automatizados:

- build.ps1.
- test.ps1.
- publish.ps1.
- clean.ps1.

El proceso de publicación debe:

1. Restaurar dependencias.
2. Compilar en Release.
3. Ejecutar las pruebas disponibles.
4. Generar el ejecutable autocontenido.
5. Incorporar el icono proporcionado.
6. Incorporar metadatos de versión.
7. Incorporar recursos necesarios.
8. Validar el ejecutable.
9. Generar un hash SHA-256.
10. Copiar el resultado a la carpeta dist.

Resultado principal:

    dist/
    └── PowerBIBrandStudio.exe

Incluye la documentación y el archivo de checksum como entregables adicionales, sin que sean necesarios para ejecutar la aplicación.

Configura correctamente, si utilizas .NET:

- Self-contained.
- Single-file publishing.
- Runtime Windows x64.
- Inclusión de dependencias nativas cuando corresponda.
- Recursos incrustados.
- Metadatos de producto.
- Información de versión.
- Icono del ejecutable.

No apliques optimizaciones de trimming incompatibles con WPF, reflexión o dependencias utilizadas.

No obligues al usuario final a descargar dependencias adicionales, excepto Power BI Desktop cuando resulte necesario.

No utilices empaquetadores u ofuscadores que incrementen innecesariamente las alertas de antivirus.

Documenta las implicaciones de distribuir un ejecutable sin firma digital. Si no se dispone de certificado, no simules ni falsifiques una firma.

## 35. Documentación

Genera los siguientes archivos.

### README.md

- Descripción.
- Funcionalidades.
- Requisitos.
- Instalación y ejecución.
- Uso.
- Limitaciones.
- Compatibilidad.
- Compilación.
- Distribución.

### ESPECIFICACION.md

- Contexto del proyecto.
- Arquitectura.
- Decisiones técnicas.
- Convenciones.
- Restricciones.
- Estructura.
- Procedimientos de desarrollo.
- Procedimientos de pruebas.
- Procedimientos de compilación.
- Reglas de protección de informes.

Mantén y actualiza esta especificación sin eliminar requisitos originales.

### ARCHITECTURE.md

- Arquitectura detallada.
- Componentes.
- Flujo de procesamiento.
- Dependencias.
- Motor de conversión.
- Motor de personalización.
- Estrategia de validación.

### USER_GUIDE.md

Manual de usuario paso a paso en español, incluyendo capturas reales de la aplicación cuando estén disponibles.

### COMPATIBILITY.md

- Versiones de Power BI probadas.
- Formatos soportados.
- Visuales soportados.
- Limitaciones conocidas.
- Requisitos del modo automatizado.
- Requisitos del modo asistido.
- Casos no compatibles.

### TOOLS.md

- Skills utilizadas.
- Plugins utilizados.
- Servidores MCP utilizados.
- Subagentes utilizados.
- Herramientas de desarrollo.
- Finalidad de cada herramienta.
- Licencias y dependencias relevantes.

### DECISIONS.md

- Decisiones arquitectónicas.
- Alternativas evaluadas.
- Justificaciones.
- Riesgos técnicos.
- Limitaciones.

### TASKS.md

- Tareas pendientes.
- Tareas en curso.
- Tareas completadas.
- Tareas bloqueadas.
- Criterios de aceptación.
- Estado de las pruebas.

### CHANGELOG.md

Historial de versiones y cambios.

## 36. Criterios de aceptación

La aplicación solo podrá considerarse terminada cuando permita demostrar, en un entorno compatible, que:

1. Puede abrir un PBIX existente.
2. Puede importar un proyecto PBIP.
3. Detecta colores, imágenes, textos, páginas y visuales.
4. Permite configurar equivalencias de colores.
5. Permite generar una paleta corporativa.
6. Permite extraer colores de un logotipo.
7. Permite sustituir logotipos sin deformarlos.
8. Permite seleccionar páginas y visuales.
9. Conserva colores protegidos.
10. Conserva formato condicional.
11. Permite sustituir textos estáticos.
12. Permite guardar perfiles de clientes.
13. Permite reutilizar perfiles.
14. Permite importar y exportar temas.
15. Permite previsualizar cambios.
16. Detecta problemas de contraste evaluables.
17. Permite procesar varios informes.
18. Permite generar variantes para varios clientes.
19. Genera un PBIX nuevo.
20. El PBIX generado se abre correctamente.
21. El modelo semántico permanece intacto.
22. Los datos importados permanecen intactos.
23. El informe original permanece intacto.
24. Genera un informe de modificaciones.
25. Registra las operaciones en el historial.
26. Gestiona errores sin comprometer los informes.
27. Funciona localmente.
28. Se distribuye mediante un EXE portable.
29. Funciona en otro equipo compatible sin instalar dependencias adicionales, salvo Power BI Desktop.
30. Utiliza el icono proporcionado.
31. Dispone de una interfaz moderna, profesional y consistente.
32. Todos los botones y acciones anunciados funcionan.
33. No depende de skills, plugins, servidores MCP ni servicios externos durante su ejecución.

No marques como completados criterios que no hayan sido probados.

## 37. Metodología de desarrollo

Ejecuta el desarrollo por fases.

### Fase 0. Preparación

- Analizar el entorno.
- Inspeccionar los archivos existentes.
- Localizar el icono proporcionado.
- Identificar informes de ejemplo.
- Inventariar skills y plugins disponibles.
- Seleccionar herramientas especializadas.
- Crear el plan de desarrollo.
- Inicializar el control de versiones local.

### Fase 1. Viabilidad

- Investigar formatos.
- Evaluar tecnologías.
- Validar conversiones.
- Probar modificaciones reales.
- Verificar la conservación de datos importados.
- Identificar riesgos.
- Documentar compatibilidad.

### Fase 2. Núcleo de procesamiento

- Analizador.
- Motor de colores.
- Motor de imágenes.
- Motor de textos.
- Sistema de excepciones.
- Validación estructural.

### Fase 3. Automatización

- Detección de Power BI Desktop.
- Automatización de conversiones.
- Gestión de procesos.
- Manejo de errores.
- Modo asistido.

### Fase 4. Diseño e interfaz

- Diseño visual.
- Sistema de diseño.
- Componentes reutilizables.
- Integración del icono.
- Navegación.
- Asistente.
- Editores.
- Previsualizaciones.
- Selección de elementos.
- Revisión visual mediante capturas cuando sea posible.

### Fase 5. Funciones avanzadas

- Perfiles.
- Temas.
- Procesamiento por lotes.
- Contraste.
- Historial.
- Informes de modificaciones.

### Fase 6. Calidad

- Pruebas.
- Seguridad.
- Rendimiento.
- Accesibilidad.
- Corrección de errores.
- Validación de integridad.
- Revisión de código.
- Refinamiento de interfaz.

### Fase 7. Distribución

- Compilación.
- Empaquetado.
- Documentación.
- Pruebas del ejecutable.
- Entrega.

Mantén TASKS.md actualizado durante todo el desarrollo.

Mantén DECISIONS.md con las decisiones arquitectónicas y sus justificaciones.

Realiza commits locales coherentes al completar funcionalidades relevantes.

No elimines ni sobrescribas trabajo previo sin justificación.

## 38. Autonomía durante el desarrollo

Tienes autorización para tomar las decisiones técnicas necesarias para conseguir el mejor resultado, siempre respetando los requisitos funcionales y las restricciones establecidas.

Trabaja directamente sobre la carpeta del proyecto.

No te limites a explicarme cómo desarrollar la aplicación: debes implementarla.

- Crea los archivos necesarios.
- Implementa las funcionalidades reales.
- Selecciona dependencias compatibles.
- Utiliza skills, plugins y herramientas especializadas.
- Ejecuta las pruebas disponibles.
- Corrige los errores encontrados.
- Refactoriza cuando sea necesario.
- Documenta las decisiones.
- Compila el ejecutable cuando el entorno lo permita.
- Verifica los resultados.
- Evita código incompleto, pseudocódigo y funcionalidades simuladas.
- No dejes botones sin implementar.
- No introduzcas funcionalidades de pago.
- No inventes resultados de pruebas.

No solicites mi aprobación para cada decisión menor de implementación, estructura, diseño o selección de bibliotecas.

Solicita intervención cuando:

- Exista una decisión funcional importante no especificada.
- Sea necesaria una autorización de seguridad.
- Se necesiten credenciales.
- Se requiera instalar una herramienta con permisos adicionales.
- Exista riesgo de pérdida de datos.
- Una limitación técnica impida cumplir un requisito fundamental.
- Sea necesaria mi intervención en Power BI Desktop.

Si alguna funcionalidad no es técnicamente viable, investiga alternativas fiables antes de descartarla.

Si una prueba requiere Power BI Desktop o un entorno Windows que no está disponible, deja preparado el procedimiento reproducible y registra claramente la validación pendiente.

## 39. Prioridades del proyecto

Prioriza siempre, por este orden:

1. Integridad del informe.
2. Seguridad y confidencialidad.
3. Fiabilidad.
4. Automatización.
5. Facilidad de uso.
6. Calidad visual.
7. Rendimiento.
8. Mantenibilidad.

No sacrifiques la integridad del PBIX por conseguir una automatización aparentemente completa.

No sacrifiques la calidad visual de la interfaz por utilizar componentes genéricos cuando existan alternativas mejores.

## 40. Entrega final

Al finalizar, entrega un resumen con:

- Funcionalidades implementadas.
- Arquitectura utilizada.
- Dependencias.
- Skills utilizadas.
- Plugins utilizados.
- Herramientas utilizadas.
- Pruebas realizadas.
- Resultados de las pruebas.
- Pruebas pendientes.
- Limitaciones conocidas.
- Versiones compatibles.
- Ubicación del ejecutable.
- Tamaño del ejecutable.
- Hash SHA-256.
- Instrucciones de uso.
- Instrucciones de compilación.
- Ubicación de la documentación.

El objetivo final es disponer de una herramienta profesional llamada Power BI Brand Studio, capaz de convertir informes Power BI existentes en propuestas corporativas para diferentes clientes de forma rápida, segura, reutilizable y con la mínima intervención manual posible.

El producto debe tener una calidad visual y funcional propia de una aplicación comercial terminada.

Comienza por analizar el entorno, identificar todas las skills y herramientas disponibles y validar la viabilidad técnica del flujo:

PBIX → PBIP/PBIR → Personalización → PBIX.

A continuación, desarrolla la aplicación siguiendo todos los requisitos anteriores hasta obtener el ejecutable final:

dist/PowerBIBrandStudio.exe

## 41. Ubicación del proyecto y rutas de trabajo

La carpeta raíz del proyecto se encuentra en:

la raíz del repositorio (`PowerBIBrandStudio/`)

Realiza todo el desarrollo dentro de este directorio.

- Archivo de instrucciones: `ESPECIFICACION.md` (raíz del repositorio)
- Icono original: `assets\icons\application.png`
- Código fuente: `src`
- Informes de ejemplo: `samples`
- Logotipos de ejemplo: `logos`
- Pruebas: `tests`
- Documentación: `docs`
- Scripts: `scripts`
- Ejecutable final: `dist\PowerBIBrandStudio.exe`

Inspecciona todos los archivos existentes antes de comenzar y crea automáticamente los directorios necesarios.

No elimines ni sobrescribas los informes originales ni los recursos gráficos proporcionados.

Utiliza rutas relativas dentro del código fuente y los scripts de compilación. No introduzcas dependencias de rutas absolutas en el ejecutable final, ya que debe funcionar en cualquier equipo Windows compatible, independientemente de su ubicación o unidad de almacenamiento.
---

## 42. Estado del proyecto y guía de desarrollo (añadido durante la implementación)

Esta sección complementa la especificación anterior, que se mantiene íntegra. Versión implementada: **1.0.0** (15/12/2026).

### Contexto y arquitectura

- C# / .NET 10 / WPF + MVVM (CommunityToolkit.Mvvm, Microsoft.Extensions.DependencyInjection). Detalle en `docs/ARCHITECTURE.md`.
- Proyectos: `src/BrandStudio.Core` (motor, sin UI), `src/BrandStudio.Automation` (Power BI Desktop), `src/BrandStudio.Infrastructure` (rutas, configuración, registro, SQLite), `src/BrandStudio.App` (WPF), `tests/BrandStudio.Tests` (xUnit v3).
- La estructura orientativa del §31 se ha adaptado a cuatro proyectos .NET: cada área del §31 (Pbix, Pbir, Pbip, ColorEngine, ImageEngine, TextEngine, Validation, Profiles, Reporting…) es una carpeta/espacio de nombres de `BrandStudio.Core`.

### Decisiones técnicas clave (ver `DECISIONS.md`)

- **PBIX**: se edita la definición PBIR/PBIR-Legacy dentro del paquete; `DataModel` y demás partes del modelo se copian byte a byte; `SecurityBindings` se omite y Power BI Desktop la regenera al guardar. Validado con Power BI Desktop 2.160.1233.0 (`docs/FEASIBILITY.md`).
- **PBIP**: cambios en una copia del proyecto y Power BI Desktop la guarda como PBIX. Los PBIP no admiten etiquetas de confidencialidad: si la organización la exige, la aplicación se detiene para que el usuario la elija.
- La conversión PBIX ↔ PBIP no tiene API ni CLI (solo *Guardar como* en Desktop): no inventarla.

### Convenciones

- Interfaz y mensajes en español (recursos en `src/BrandStudio.App/Localization`); código y comentarios XML en español.
- Ninguna ruta absoluta en el código ni en los scripts: rutas relativas a la raíz del repositorio o a `AppContext.BaseDirectory`. Las pruebas localizan el ejemplo en `samples/` o en `BRANDSTUDIO_SAMPLE`.
- Toda edición de informes pasa por `PlanBuilder` → `ChangePlan` → `ModificationValidator`; nunca búsqueda y sustitución de texto sobre archivos.
- Errores de dominio como `BrandStudioException` con `ErrorCode`; operaciones largas fuera del hilo de UI con `CancellationToken`.
- Estilos solo desde `Theme/Tokens.xaml` y `Theme/Controls.xaml`; las subclases de `Button` deben llamar a `SetResourceReference(StyleProperty, typeof(Button))`.

### Procedimientos

```powershell
.\scripts\build.ps1 [-Configuration Release]
.\scripts\test.ps1                 # Unit, Security, Integration, Regression
.\scripts\test.ps1 -EndToEnd       # + Power BI Desktop real (abre y guarda copias)
.\scripts\publish.ps1              # dist\PowerBIBrandStudio.exe + .sha256 + docs
.\scripts\clean.ps1 [-Dist]
```

- SDK: .NET 10 (`%LOCALAPPDATA%\Microsoft\dotnet` si no está en PATH).
- Datos de desarrollo aislados: variable `BRANDSTUDIO_DATA=<carpeta>`.
- E2E PBIP: `BRANDSTUDIO_TEST_PBIP=<ruta .pbip>`.
- Autodiagnóstico del EXE: `PowerBIBrandStudio.exe --self-test resultado.json`.

### Reglas de protección de informes (obligatorias)

1. Nunca abrir el original en escritura; trabajar siempre en `Temp\job_*` y publicar de forma atómica tras validar.
2. Comprobar el SHA-256 del original antes y después.
3. Bloquear la entrega si el validador detecta cambios fuera del plan o si cambian las partes protegidas del modelo.
4. No marcar «Validado» sin validación en Power BI Desktop; sin ella el estado es «Pendiente de validación manual».
5. Power BI Desktop: solo instancias propias; cerrar con «No guardar»; terminar únicamente el proceso propio si no responde; pausar ante etiquetas o credenciales sin elegirlas ni introducirlas.
6. Las pruebas trabajan sobre copias del informe de ejemplo; nunca modificar `samples/`, `logos/` ni `assets/icons/application.png`.

### Cambios de alcance pedidos por el usuario

- **v2.0.0**: se retira el procesamiento por lotes (§20); el requisito original se mantiene en este documento como referencia histórica, pero no está implementado (ver `DECISIONS.md`, D14).
- **v2.0.0**: iconos de dooicons mediante el control `ui:Icon` (no usar `TextBlock` con la fuente de iconos) y microinteracciones de `ui:Motion` (ver D15).

### Estado

Criterios de aceptación, pruebas y pendientes: `TASKS.md`. Limitaciones: `docs/COMPATIBILITY.md`.
