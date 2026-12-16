# Formato de perfil corporativo (`.pbbrand`) — versión de esquema 1

Un perfil reúne la identidad de un cliente para reutilizarla en cualquier informe. Se guarda localmente en `Profiles/<id>/` y se comparte como paquete `.pbbrand`, autocontenido y sin rutas absolutas del equipo de origen.

## Paquete

Archivo ZIP con esta estructura:

```
Cliente_A.pbbrand
├── profile.json        Definición del perfil (UTF-8, JSON camelCase)
└── logos/
    ├── logo_principal.png
    └── logo_blanco.svg
```

## `profile.json`

```json
{
  "schemaVersion": 1,
  "id": "3f0c…",                          // identificador único (sin separadores ni "..", ≤ 64)
  "clientName": "ClienteA",               // se usa en nombres de archivo ({cliente})
  "commercialName": "Cliente A, S.L.",    // nombre visible
  "notes": "",
  "createdAt": "2026-12-15T12:35:00+01:00",
  "modifiedAt": "2026-12-15T12:35:00+01:00",
  "logos": [ { "id": "a1b2c3d4e5", "name": "Principal", "fileName": "logo_principal.png", "usage": "Principal" } ],
  "primaryLogoId": "a1b2c3d4e5",
  "palette": {
    "primary": "#692D35", "secondary": "#421C24", "tertiary": [], "accents": [],
    "background": "#FFFFFF", "surface": "#F6E8EB", "textPrimary": "#1F2937", "textSecondary": "#64748B",
    "series": ["#692D35", "#A8505D"]
  },
  "colorMethod": "Direct",                // Direct | CorporatePalette | FromLogo
  "colorMappings": [ { "source": "#005A9C", "target": "#692D35", "enabled": true } ],
  "protectedColors": ["#16A34A"],
  "protectSemanticColors": true,
  "protectConditionalFormatting": true,
  "textRules": [ { "find": "Empresa ABC", "replace": "Empresa XYZ", "matchCase": false, "wholeWord": false, "exactMatch": false, "enabled": true } ],
  "includePageNamesInText": false,
  "logoRules": [ { "resourceName": "Logo.png", "originalPHash": "…", "originalSha256": "…", "logoId": "a1b2c3d4e5", "placement": { } } ],
  "exceptions": {
    "excludedPageNames": [], "excludedVisualTypes": [], "excludedCategories": [],
    "excludedParts": [], "excludedProperties": [], "includeHiddenPages": true
  },
  "themeJson": null,                      // tema JSON de Power BI asociado (opcional)
  "generation": {
    "namingPattern": "{informe}_{cliente}",
    "validationLevel": "OpenAndSaveInDesktop",   // Structural | OpenInDesktop | OpenAndSaveInDesktop
    "applyColorsToTheme": true, "applyColorsToVisuals": true, "replaceHighConfidenceLogos": false
  }
}
```

Las reglas de logotipo identifican la imagen original por nombre de recurso, hash exacto (SHA-256) y hash perceptual, de modo que el perfil puede aplicarse a otros informes que usen el mismo logotipo aunque cambie el nombre interno.

## Validación al importar

Antes de usar un paquete se comprueba:

- Tamaño del paquete ≤ 100 MB, como máximo 200 entradas y expansión total limitada (protección ante «bombas ZIP»).
- Rutas internas seguras (sin `..`, rutas absolutas ni separadores no permitidos: protección ZIP Slip).
- `profile.json` presente (≤ 5 MB) y con `schemaVersion` admitida.
- Nombre de cliente e identificador válidos.
- Cada logotipo declarado existe en `logos/`, tiene extensión admitida (PNG, JPG, JPEG, SVG, BMP, WebP), ocupa ≤ 50 MB y supera la validación de imagen (SVG: sin scripts, eventos, DTD ni referencias externas).
- Colores de correspondencias y protegidos válidos; tema incluido sin errores de validación; reglas de texto de longitud razonable.

Un paquete que no supera la validación se rechaza sin modificar la biblioteca local.

## Versionado

`schemaVersion` se incrementa ante cambios incompatibles. La aplicación rechaza versiones superiores a la que conoce, con un mensaje que invita a actualizarla.
