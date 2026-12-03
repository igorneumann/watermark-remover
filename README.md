# WatermarkRemover

Un `.exe` portable (~40 KB, sin instalación y sin Python) que quita la "marca de agua" de IA que ChatGPT incrusta en sus imágenes: el manifiesto **C2PA / Content Credentials** y la metadata de IA que lo acompaña.

Es un port a C# de la lógica de imágenes de [guillaumemeyer/watermarks-remover](https://github.com/guillaumemeyer/watermarks-remover) (`service/scripts/image_meta.py`).

## Uso

Copia `dist\WatermarkRemover.exe` donde quieras y ejecútalo. Usa el .NET Framework 4.x que ya viene con Windows 10/11.

- **Interfaz:** arrastra imágenes o carpetas a la ventana (o encima del exe) y pulsa **Quitar marcas**. Haz doble clic en un archivo para ver lo que se encontró.
- **Línea de comandos:**

```powershell
WatermarkRemover.exe --cli --check C:\imagenes          # solo analiza
WatermarkRemover.exe --cli C:\imagenes                  # guarda nombre.sin-marca.ext
WatermarkRemover.exe --cli -o C:\limpias C:\imagenes    # guarda en una carpeta de salida
WatermarkRemover.exe --cli --in-place foto.png          # sobrescribe (deja un .bak)
```

## Qué elimina

| Formato | Qué se quita |
| --- | --- |
| PNG | chunk `caBX` (C2PA), `eXIf`, textos `tEXt/zTXt/iTXt` (p. ej. `Software=ChatGPT`) |
| JPEG | APP11 (JUMBF/C2PA), APP1 (EXIF/XMP), los demás APPn y los comentarios |
| WebP | chunks `C2PA`, `XMP ` y `EXIF` (y corrige los flags de VP8X) |

Los datos de la imagen se copian byte a byte, sin recomprimir, así que la calidad no cambia. Se conservan la cabecera JFIF y el perfil de color ICC para que los colores sigan iguales.
Con la opción "Conservar la metadata que no sea de IA" (`-k`) solo se quitan los bloques que llevan marcas de IA o C2PA.

**Límite:** quita la metadata, no las marcas escondidas en los propios píxeles (p. ej. SynthID). Para eso el proyecto original necesita modelos de difusión con GPU y Python.

## Compilar

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1 -Test
```
