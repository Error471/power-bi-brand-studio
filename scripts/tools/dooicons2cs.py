# Convierte iconos SVG de dooicons (estilo stroke, descargados de https://dooicons.vercel.app/svg/stroke/<nombre>.svg)
# en la tabla src/BrandStudio.App/Controls/IconGeometries.cs.
# Uso: python scripts/tools/dooicons2cs.py <carpeta con los .svg> src/BrandStudio.App/Controls/IconGeometries.cs
import re,sys,os
src=sys.argv[1]; out=sys.argv[2]
MAP={ # glifo Segoe MDL2/Fluent -> dooicons (stroke)
'E710':'plus-default','E72C':'refresh','E711':'multiple-cross-cancel-default','E7BA':'alert-triangle','E8B5':'download-down',
'E74D':'delete-dustbin-01','E946':'information-circle','E8A5':'file-default','E838':'folder-open','EB9F':'photo-image-default',
'E790':'color-palette','E72E':'lock-close','E72A':'arrow-right','E716':'user-three','EDE1':'upload-up','EA39':'alert-circle',
'E8E5':'file-arrow-up','E73E':'check-tick-single','E8C8':'copy-default','E70D':'chevron-down','E9D9':'activity','E8FD':'list-default',
'E8DA':'folder-open','E8B7':'folder-default','E74E':'floppy-default','E9F9':'file-bar-graph','E930':'check-tick-circle',
'E8AB':'swap-arrow-horizontal','E898':'upload-up','E81C':'clock-default','E70E':'chevron-up','E945':'lightning-thunder-electric-on',
'E8F1':'library','E785':'lock-open','E76C':'chevron-right','E768':'play-circle','E72B':'arrow-left','E713':'settings-01',
'E9D5':'list-check','E8D2':'text','E8B3':'list-check-box','E8A7':'external-link-square','E80F':'home-default','E7B3':'eye-on',
'E774':'globe','E734':'star','E721':'search-default','E70F':'pencil-edit','E8F4':'file-plus','E771':'paint-brush','E8D4':'layer-two','E700':'sidebar-left-close','E701':'sidebar-left-open',
}
num=re.compile(r'[-+]?(?:\d*\.\d+|\d+\.?\d*)(?:[eE][-+]?\d+)?')
ARGS={'m':2,'l':2,'h':1,'v':1,'c':6,'s':4,'q':4,'t':2,'a':7,'z':0}
def norm(d):
    out=[]; i=0; cmd=None
    toks=re.findall(r'[MmLlHhVvCcSsQqTtAaZz]|[^MmLlHhVvCcSsQqTtAaZz]+',d)
    for t in toks:
        if t.isalpha():
            cmd=t; out.append(t)
            if t in 'Zz': continue
            continue
        s=t.strip().replace(',',' ')
        if cmd.lower()=='a':
            # rx ry rot flag flag x y, con banderas que pueden ir pegadas
            vals=[]; p=0; k=0
            while p<len(s):
                if s[p] in ' \t\n': p+=1; continue
                if k%7 in (3,4):
                    vals.append(s[p]); p+=1
                else:
                    m=num.match(s,p); vals.append(m.group()); p=m.end()
                k+=1
            out.append(' '.join(vals))
        else:
            out.append(' '.join(num.findall(s)))
    return ' '.join(x for x in out if x)
paths={}
for g,n in MAP.items():
    f=os.path.join(src,n+'.svg')
    if not os.path.exists(f): print('falta',n); continue
    svg=open(f,encoding='utf-8').read()
    ds=re.findall(r'<path[^>]*\sd="([^"]+)"',svg)
    if re.search(r'<(circle|rect|line|polyline|ellipse|polygon)\b',svg): print('elemento no path en',n)
    if re.search(r'fill="currentColor"',svg): print('relleno en',n)
    paths[g]=(n,' '.join(norm(d) for d in ds))
with open(out,'w',encoding='utf-8-sig') as fo:
    fo.write('''namespace BrandStudio.App.Controls;

/// <summary>
/// Geometrías de iconos de dooicons (https://dooicons.vercel.app, estilo «stroke», rejilla de 24 × 24 y trazo de 2), asociadas
/// a los glifos de Segoe Fluent Icons / MDL2 que usaba la interfaz. Se dibujan con <see cref="Icon"/>; los glifos sin
/// equivalente se siguen mostrando con la fuente del sistema. Generado con scripts/tools/dooicons2cs.py a partir de los SVG descargados de dooicons.
/// </summary>
internal static class IconGeometries
{
    public static readonly IReadOnlyDictionary<char, (string Name, string Data)> ByGlyph = new Dictionary<char, (string, string)>
    {
''')
    for g,(n,d) in sorted(paths.items()):
        fo.write(f'        [\'\\u{g}\'] = ("{n}", "{d}"),\n')
    fo.write('    };\n}\n')
print(len(paths))
