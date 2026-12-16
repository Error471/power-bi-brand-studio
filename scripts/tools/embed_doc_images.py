"""Incrusta las capturas de docs/images en docs/como-funciona.html (data URI).

Así el HTML funciona aunque se descargue solo, sin la carpeta images/.
Cada <img> guarda su archivo de origen en data-file, de modo que el script
puede volver a ejecutarse tras actualizar las capturas.

Uso (desde la raíz del repositorio):
    python scripts/tools/embed_doc_images.py
"""
import base64
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parents[2]
HTML = ROOT / "docs" / "como-funciona.html"
IMG_TAG = re.compile(r"<img\b[^>]*>")
SRC = re.compile(r'\ssrc="([^"]*)"')
DATA_FILE = re.compile(r'\sdata-file="([^"]*)"')
MIME = {".png": "image/png", ".jpg": "image/jpeg", ".jpeg": "image/jpeg", ".svg": "image/svg+xml", ".webp": "image/webp"}


def embed(tag: str) -> str:
    file_match = DATA_FILE.search(tag)
    src_match = SRC.search(tag)
    rel = file_match.group(1) if file_match else (src_match.group(1) if src_match else None)
    if not rel or rel.startswith("data:"):
        return tag
    path = (HTML.parent / rel).resolve()
    if not path.is_file():
        sys.exit(f"No existe la imagen: {rel}")
    data = base64.b64encode(path.read_bytes()).decode("ascii")
    uri = f'data:{MIME[path.suffix.lower()]};base64,{data}'
    tag = SRC.sub(f' src="{uri}"', tag, count=1)
    if not file_match:
        tag = tag.replace("<img", f'<img data-file="{rel}"', 1)
    return tag


def main() -> None:
    text = HTML.read_text(encoding="utf-8")
    count = len(IMG_TAG.findall(text))
    HTML.write_text(IMG_TAG.sub(lambda m: embed(m.group(0)), text), encoding="utf-8", newline="\n")
    print(f"{count} imágenes incrustadas en {HTML.relative_to(ROOT)} ({HTML.stat().st_size / 1024:.0f} KB)")


if __name__ == "__main__":
    main()
