"""
Prueba de viabilidad (Fase 1) — Power BI Brand Studio.

Genera variantes modificadas de un PBIX con informe PBIR interno, SIN tocar el original:
  A) Reescritura del paquete conservando todas las partes (incluida SecurityBindings),
     modificando un color de un visual y sustituyendo un recurso de imagen.
  B) Igual que A pero sin la parte SecurityBindings (para comparar el comportamiento de Desktop).
  C) Copia idéntica re-empaquetada sin cambios (control).

Verifica que la parte DataModel se conserva byte a byte (SHA-256).
Uso:  python pbix_roundtrip_probe.py <origen.pbix> <carpeta_salida> <png_sustituto>
"""
import hashlib
import io
import json
import sys
import zipfile
from pathlib import Path

VISUAL = "Report/definition/pages/ReportSection5f65600b51ecc2e97b26/visuals/a346d4092335630dfefa/visual.json"
LOGO = "Report/StaticResources/RegisteredResources/Logo_corporativo4821930576120384.png"


def sha(b: bytes) -> str:
    return hashlib.sha256(b).hexdigest()


def rewrite(src: Path, dst: Path, mutate, drop=()):
    with zipfile.ZipFile(src) as zin, zipfile.ZipFile(dst, "w") as zout:
        for info in zin.infolist():
            if info.filename in drop:
                continue
            data = zin.read(info.filename)
            data = mutate(info.filename, data)
            ni = zipfile.ZipInfo(info.filename, date_time=info.date_time)
            ni.compress_type = info.compress_type
            ni.external_attr = info.external_attr
            zout.writestr(ni, data)


def main():
    src, out, png = Path(sys.argv[1]), Path(sys.argv[2]), Path(sys.argv[3])
    out.mkdir(parents=True, exist_ok=True)
    new_logo = png.read_bytes()

    def mutate(name, data):
        if name == VISUAL:
            j = json.loads(data.decode("utf-8"))
            dp = j["visual"]["objects"]["dataPoint"][0]["properties"]["fill"]["solid"]["color"]["expr"]["Literal"]
            assert dp["Value"] == "'#D11E00'", dp
            dp["Value"] = "'#692D35'"
            return json.dumps(j, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
        if name == LOGO:
            return new_logo
        return data

    rewrite(src, out / "probe_A_modificado.pbix", mutate)
    rewrite(src, out / "probe_B_sin_securitybindings.pbix", mutate, drop=("SecurityBindings",))
    rewrite(src, out / "probe_C_control.pbix", lambda n, d: d)

    with zipfile.ZipFile(src) as z:
        orig_dm = sha(z.read("DataModel"))
    report = {"original_datamodel_sha256": orig_dm}
    for f in sorted(out.glob("probe_*.pbix")):
        with zipfile.ZipFile(f) as z:
            report[f.name] = {
                "datamodel_identical": sha(z.read("DataModel")) == orig_dm,
                "entries": len(z.infolist()),
                "testzip": z.testzip(),
            }
    print(json.dumps(report, indent=2))


if __name__ == "__main__":
    main()
