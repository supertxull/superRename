# superRename

Renombrador de archivos por lotes para Windows 10/11, **portable** (un solo `.exe`, sin instalación). Sustituto moderno de Ken Rename, con interfaz Fluent de Windows 11, vista previa en directo, editor de etiquetas de audio y carátulas.

## Descargar

Ve a **[Releases](../../releases/latest)** y descarga `superRename-portable.zip`. Descomprímelo y ejecuta `superRename.exe`.

## Funciones

- **Reglas encadenadas** con vista previa en directo: Plantilla (macro con contador, fechas, EXIF y etiquetas MP3), Reemplazar (varias palabras, expresiones regulares), Mayúsculas/minúsculas, Eliminar e Insertar (por posición o junto a un texto), Codificar/decodificar (URL, HTTP, HTML) e Importar lista (txt, m3u, pls, wpl).
- **Conjuntos de reglas** guardados, con uno predeterminado.
- **Lista**: filtro y exclusión con comodines o regex, atributos, subcarpetas, orden natural, reordenar a mano, Auto Zero Fill, agrupar por nombre.
- **Validación**: caracteres no válidos, nombres reservados, duplicados, archivos existentes, sufijo automático.
- **Renombrar, copiar o mover** a otra carpeta, con **deshacer** de varios niveles que se conserva entre sesiones.
- **Etiquetas de audio** (MP3, FLAC, M4A, OGG, WMA…): edición de uno o varios archivos, **carátulas** (cambiar, extraer, quitar) y **nombre de archivo → etiquetas**.
- Árbol de carpetas, favoritos, visor de imágenes, atributos, exportar a CSV, atajos configurables, tema claro/oscuro e integración opcional con el menú del Explorador.

## Compilar

Lo hace GitHub Actions en cada cambio (`.github/workflows/build.yml`): ejecuta las pruebas del motor y publica el zip en Releases. En local, con el SDK de .NET 10:

```
dotnet test tests/SuperRename.Tests/SuperRename.Tests.csproj
dotnet publish src/SuperRename/SuperRename.csproj -c Release -o publish
```

## Estructura

- `src/SuperRename.Core` — motor (reglas, validación, operaciones de archivo, metadatos, etiquetas). Sin dependencias de interfaz.
- `src/SuperRename` — interfaz WPF.
- `tests/SuperRename.Tests` — pruebas automáticas del motor (xUnit).

Librerías: [TagLibSharp](https://github.com/mono/taglib-sharp) (etiquetas de audio) y [MetadataExtractor](https://github.com/drewnoakes/metadata-extractor-dotnet) (EXIF).
