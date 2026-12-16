# Power BI Brand Studio

Aplicación de escritorio para Windows que adapta informes de Microsoft Power BI existentes a la identidad corporativa de cada cliente (colores, logotipos y textos) **sin alterar el modelo semántico, los datos importados ni la lógica del informe**. Funciona de forma completamente local, sin conexión a Internet, sin telemetría y sin servicios externos.

![Pantalla de inicio](docs/images/01_inicio.png)

## Funcionalidades

- **Importación** de `.pbix` (formato PBIR y PBIR-Legacy) y proyectos `.pbip` (archivo o carpeta), con arrastrar y soltar y selección múltiple.
- **Análisis estructural**: páginas (visibles, ocultas, tooltip, obtención de detalles), visuales por tipo, temas, colores explícitos, heredados, semánticos y de formato condicional, imágenes y logotipos candidatos, textos estáticos, visuales personalizados y recursos compartidos.
- **Colores** con tres métodos: sustitución directa (simultánea, sin cambios encadenados), paleta corporativa con variantes OKLCH y propuesta perceptual (OKLab/ΔE2000) por frecuencia y función visual, y extracción desde logotipo (k-means local, sin IA).
- **Protección** por defecto de colores semánticos (SLA, KPI, semáforos, estados, tendencias) y del formato condicional; clasificación por contexto de propiedad y visual, con estado «ambiguo» que exige confirmación.
- **Logotipos**: detección con nivel de confianza, galería, sustitución individual o masiva, composición sobre el lienzo original sin deformar (ajustar, centrar, ancho, alto, márgenes transparentes), PNG/JPEG/SVG/BMP/WebP con validación segura de SVG y copia independiente cuando el recurso lo comparten elementos excluidos.
- **Textos**: reglas exacta/parcial, mayúsculas, palabra completa, previsualización de coincidencias con selección individual y aviso de posibles desbordamientos. Nunca toca tablas, columnas, medidas, DAX, Power Query ni identificadores.
- **Selección** jerárquica Informe › Página › Visual con estado parcial, búsqueda, filtros por tipo y contenido, exclusiones y protección de visuales.
- **Revisión y simulación (dry run)**: plan de cambios detallado, contraste WCAG 2.2 con propuestas, advertencias, y apertura opcional de una copia temporal en Power BI Desktop.
- **Generación transaccional**: copia aislada, validación estructural, de modificaciones y del modelo (SHA-256 del `DataModel`), validación real en Power BI Desktop y publicación atómica. Estados: *Validado correctamente*, *Generado con advertencias*, *Generado pendiente de validación manual* y *Fallido*.
- **Perfiles corporativos** reutilizables (paquetes `.pbbrand` portables con logotipos), **temas JSON** (editor visual y JSON, validación, comparación y combinación), **historial** SQLite e **informes de modificaciones** en HTML, JSON, CSV y TXT sin datos de negocio.

## Requisitos

- Windows 10 u 11 de 64 bits.
- Power BI Desktop (Microsoft Store o instalación tradicional) para la validación real del resultado y para convertir proyectos PBIP en PBIX. Sin Power BI Desktop la aplicación genera el PBIX y lo marca como *pendiente de validación manual*.
- No requiere instalación, permisos de administrador, .NET, Python ni otras dependencias.

## Ejecución

1. Copie `PowerBIBrandStudio.exe` a cualquier carpeta (disco local, USB o recurso compartido).
2. Ejecútelo. Los datos se guardan en `%LOCALAPPDATA%\PowerBIBrandStudio\`.
3. **Modo portable**: cree una carpeta `PowerBIBrandStudio.Data` junto al ejecutable (o actívelo en *Configuración*); si tiene permisos de escritura, los datos se guardan allí.

El ejecutable comprueba su integridad con `PowerBIBrandStudio.exe --self-test resultado.json` (sin interfaz).

## Uso rápido

1. **Inicio › Nuevo informe** (o arrastre un `.pbix`).
2. Revise el **análisis** y elija **cliente y perfil**.
3. Configure **colores**, **logotipos y textos** y la **selección** de páginas y visuales.
4. En **Revisión** compruebe el plan, el contraste y las advertencias, y pulse **Generar informe**.

Guía completa con capturas: [docs/USER_GUIDE.md](docs/USER_GUIDE.md).

## Limitaciones principales

- La conversión PBIX ↔ PBIP solo existe en Power BI Desktop (*Archivo › Guardar como*); no hay API ni línea de comandos. Por eso los PBIX se personalizan editando directamente su definición PBIR interna y Power BI Desktop regenera las partes de seguridad al guardar (validado; ver [docs/FEASIBILITY.md](docs/FEASIBILITY.md)).
- Los proyectos PBIP no admiten etiquetas de confidencialidad (documentación oficial de Microsoft). Si la organización exige etiqueta al guardar, Power BI Desktop la solicita al convertir PBIP → PBIX y la aplicación se detiene para que el usuario la elija.
- Los informes en formato PBIR-Legacy (`Report/Layout`) se analizan y personalizan, pero solo se han probado con informes sintéticos.
- Los visuales personalizados solo se modifican en propiedades de color reconocidas; el resto se conserva y se advierte.
- La previsualización es esquemática; el resultado real se comprueba en Power BI Desktop.

Detalle: [docs/COMPATIBILITY.md](docs/COMPATIBILITY.md) y [TASKS.md](TASKS.md).

## Compilación

Requiere el SDK de .NET 10 (instalación de usuario, sin administrador).

```powershell
.\scripts\build.ps1                 # restaurar y compilar (Debug)
.\scripts\test.ps1                  # pruebas automatizadas
.\scripts\test.ps1 -EndToEnd        # incluye pruebas con Power BI Desktop real
.\scripts\publish.ps1               # EXE autocontenido en dist\ con SHA-256
.\scripts\clean.ps1                 # elimina bin, obj y artifacts
```

`publish.ps1` restaura, compila en Release, ejecuta las pruebas, publica un único EXE autocontenido win-x64 (sin trimming, sin empaquetadores), incorpora icono y versión, valida el ejecutable (metadatos, arquitectura, icono y autodiagnóstico) y copia a `dist\` el EXE, su `.sha256` y la documentación.

## Distribución

`dist\PowerBIBrandStudio.exe` es el único archivo necesario. También se puede descargar ya compilado, con su `.sha256`, desde la sección **Releases** del repositorio. **El ejecutable no está firmado digitalmente**: Windows SmartScreen puede mostrar «Windows protegió su equipo» la primera vez (*Más información › Ejecutar de todas formas*) y algunas políticas corporativas o antivirus pueden bloquear ejecutables sin firma descargados de Internet o recibidos por correo. Verifique la integridad comparando el SHA-256 con `PowerBIBrandStudio.exe.sha256` (`Get-FileHash .\PowerBIBrandStudio.exe`). Para una distribución amplia se recomienda firmarlo con un certificado de firma de código de la organización (`signtool sign /fd SHA256 /tr <TSA> /td SHA256 PowerBIBrandStudio.exe`).

## Documentación

| Documento | Contenido |
|---|---|
| [docs/como-funciona.html](docs/como-funciona.html) | Guía de usuario en HTML, con índice y capturas (abrir en el navegador) |
| [docs/USER_GUIDE.md](docs/USER_GUIDE.md) | Manual de usuario con capturas |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | Arquitectura, componentes y flujo |
| [docs/COMPATIBILITY.md](docs/COMPATIBILITY.md) | Versiones probadas, formatos y limitaciones |
| [docs/FEASIBILITY.md](docs/FEASIBILITY.md) | Validación técnica PBIX → PBIR → PBIX |
| [docs/PROFILE_FORMAT.md](docs/PROFILE_FORMAT.md) | Formato de perfiles `.pbbrand` |
| [DECISIONS.md](DECISIONS.md) · [TOOLS.md](TOOLS.md) · [TASKS.md](TASKS.md) · [CHANGELOG.md](CHANGELOG.md) | Decisiones, herramientas, tareas e historial |

Power BI Brand Studio no es un producto de Microsoft. Power BI es una marca de Microsoft Corporation.
