"""Clara Studio — montador de personagem (aba 🧑‍🎨 Personagens). Roda só neste computador, com o Python do "montador"
(numpy, Pillow, SciPy), chamado pelo Studio:

    python montar_personagem.py <pedido.json>

O pedido diz onde estão as folhas (já no tamanho 1080x1920, fundo verde) e onde ficam os olhos e a boca na imagem parada.
O montador recorta o fundo verde, alinha cada gesto pelo rosto, tira os quadros do movimento, escolhe 4 bocas do vídeo
falando e grava o pacote (personagem.json + imagens) na pasta de saída. Andamento na saída padrão: "PASSO <texto>", "OK".

Pedido (JSON): { ffmpeg, saida, nome, descricao, altura, ordem, parado, boca_video, olhos: [[cx,cy,rx,ry],[…]],
                 boca: [x0,y0,x1,y1], gestos: [{ id, imagem, video?, semBoca? }] }
Mesma técnica de studio\\prova-bonequinhos\\preparar_folha.py (os personagens que vêm com o programa)."""
import json, shutil, subprocess, sys, tempfile
from pathlib import Path

# o Studio chama com "python -I", que ignora o PYTHONIOENCODING: sem isto o Windows manda o texto em cp1252
# e o Studio (que lê UTF-8) mostrava "…" e acentos como "�"
sys.stdout.reconfigure(encoding="utf-8"); sys.stderr.reconfigure(encoding="utf-8")

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

W, H = 1080, 1920
VERDE = (0, 177, 64)
QPS_MOV, ESC_MOV = 12, 0.75
FFMPEG = "ffmpeg"


def passo(t):
    print("PASSO " + t, flush=True)


def abrir(arq):
    """Imagem RGB 1080x1920; PNG com transparência ganha o fundo verde (o recorte é pelo verde)."""
    im = arq if isinstance(arq, Image.Image) else Image.open(arq)
    if im.mode in ("RGBA", "LA") or (im.mode == "P" and "transparency" in im.info):
        im = im.convert("RGBA")
        fundo = Image.new("RGBA", im.size, VERDE + (255,))
        im = Image.alpha_composite(fundo, im)
    im = im.convert("RGB")
    if im.size != (W, H):
        s = min(W / im.width, H / im.height)
        r = im.resize((round(im.width * s), round(im.height * s)), Image.LANCZOS)
        im = Image.new("RGB", (W, H), VERDE)
        im.paste(r, ((W - r.width) // 2, (H - r.height) // 2))
    return im


def recortar(arq):
    """Fundo verde → transparente, sem a franja verde nas bordas. Devolve RGBA."""
    a = np.asarray(abrir(arq)).astype(np.float32)
    r, g, b = a[..., 0], a[..., 1], a[..., 2]
    verdor = g - np.maximum(r, b)
    alfa = np.clip((70 - verdor) / (70 - 22), 0, 1)
    solido = alfa > 0.5
    lab, n = ndi.label(solido)
    if n > 1:
        tam = ndi.sum(solido, lab, range(1, n + 1))
        solido = lab == (1 + int(np.argmax(tam)))
    solido = ndi.binary_fill_holes(solido)
    perto = ndi.binary_dilation(solido, iterations=3)
    alfa = np.where(perto, alfa, 0)
    alfa = np.where(ndi.binary_erosion(solido, iterations=2), 1, alfa)
    g2 = np.where(verdor > 0, np.maximum(r, b) + np.minimum(verdor, 0), g)
    rgb = np.stack([r, g2, b], -1)
    alfa = ndi.gaussian_filter(alfa, 0.6)
    return np.dstack([np.clip(rgb, 0, 255), np.clip(alfa * 255, 0, 255)]).astype(np.uint8)


def _cinza(img):
    return np.asarray(img.convert("L")).astype(np.float32)


def _ncc(busca, tpl):
    from numpy.lib.stride_tricks import sliding_window_view
    th, tw = tpl.shape
    t = tpl - tpl.mean(); tn = np.sqrt((t * t).sum()) + 1e-6
    jan = sliding_window_view(busca, (th, tw))
    m = jan.mean(axis=(2, 3), keepdims=True)
    num = ((jan - m) * t).sum(axis=(2, 3))
    den = np.sqrt(((jan - m) ** 2).sum(axis=(2, 3))) * tn + 1e-6
    return num / den


def alinhar(base, pose, olhos, inicio=None):
    """Põe a pose com o rosto onde está o rosto da imagem base (escala + deslocamento pela cabeça, sem a boca).
    Devolve (imagem alinhada, (escala, dx, dy), nota)."""
    ex0 = min(o[0] - o[2] for o in olhos); ex1 = max(o[0] + o[2] for o in olhos)
    ey = sum(o[1] for o in olhos) / len(olhos); ry = max(o[3] for o in olhos)
    larg = ex1 - ex0
    x0, x1 = int(max(0, ex0 - larg * 0.35)), int(min(W, ex1 + larg * 0.35))
    y0, y1 = int(max(0, ey - ry * 3.2)), int(min(H, ey + ry * 1.3))
    s_ok, dx_ok, dy_ok = inicio or (1.0, 0, 0)
    fases = [(2, 0.004, 16), (1, 0.0015, 4)] if inicio else [(4, np.arange(0.86, 1.2001, 0.01), 90), (2, 0.004, 10), (1, 0.0015, 4)]
    nota = (-2, s_ok, dx_ok, dy_ok)
    for fator, escalas, raio in fases:
        if not isinstance(escalas, np.ndarray):
            escalas = np.arange(s_ok - 3 * escalas, s_ok + 3.01 * escalas, escalas)
        bt = _cinza(base.resize((base.width // fator, base.height // fator), Image.BILINEAR))
        tpl = bt[y0 // fator:y1 // fator, x0 // fator:x1 // fator]
        r = raio // fator
        nota = (-2, s_ok, dx_ok, dy_ok)
        for s in escalas:
            w, h = round(pose.width * s), round(pose.height * s)
            ps = _cinza(pose.resize((w // fator, h // fator), Image.BILINEAR))
            cx, cy = (x0 + dx_ok) // fator, (y0 + dy_ok) // fator
            ax, ay = max(0, cx - r), max(0, cy - r)
            area = ps[ay:cy + r + tpl.shape[0], ax:cx + r + tpl.shape[1]]
            if area.shape[0] < tpl.shape[0] or area.shape[1] < tpl.shape[1]:
                continue
            mapa = _ncc(area, tpl)
            iy, ix = np.unravel_index(np.argmax(mapa), mapa.shape)
            if mapa[iy, ix] > nota[0]:
                nota = (float(mapa[iy, ix]), float(s), int((ax + ix) * fator - x0), int((ay + iy) * fator - y0))
        _, s_ok, dx_ok, dy_ok = nota
    _, s, dx, dy = nota
    grande = pose.resize((round(pose.width * s), round(pose.height * s)), Image.LANCZOS)
    tela = Image.new("RGB", base.size, VERDE)
    tela.paste(grande, (-dx, -dy))
    return tela, (s, dx, dy), nota[0]


def quadros(video, fps=None):
    tmp = Path(tempfile.mkdtemp(prefix="clara_"))
    vf = (f"fps={fps}," if fps else "") + f"scale={W}:{H}:force_original_aspect_ratio=decrease:flags=lanczos,pad={W}:{H}:(ow-iw)/2:(oh-ih)/2:color=0x00B140"
    subprocess.run([FFMPEG, "-hide_banner", "-loglevel", "error", "-i", str(video), "-map", "0:v:0", "-vf", vf, str(tmp / "q%04d.png")],
                   check=True, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
    fr = [Image.open(p).convert("RGB") for p in sorted(tmp.glob("q*.png"))]
    for f in fr:
        f.load()
    shutil.rmtree(tmp, ignore_errors=True)
    if not fr:
        raise SystemExit(f"não deu para ler o vídeo {Path(video).name}")
    return fr


def movimento(base, video, olhos):
    """Quadros do movimento (parado → gesto, até parar), cada um alinhado ao rosto da base e recortado."""
    fr = quadros(video, QPS_MOV)[:120]
    peq = [np.asarray(f.resize((135, 240), Image.BILINEAR)).astype(np.float32) for f in fr]
    dif = np.array([np.abs(peq[i + 1] - peq[i]).mean() for i in range(len(peq) - 1)]) if len(peq) > 1 else np.zeros(1)
    lim = max(0.6, 0.22 * dif.max())
    mexe = np.nonzero(dif > lim)[0]
    fim = int(min(len(fr) - 1, (mexe.max() + 2) if len(mexe) else len(fr) - 1))
    res, conta = [], None
    for i in range(fim + 1):
        tela, conta, _ = alinhar(base, fr[i], olhos, inicio=conta)
        res.append(recortar(tela))
    return res


def gravar_movimento(pasta, nome, quadros_rgba, cx):
    X0, Y0, X1, Y1 = cx
    d = pasta / nome
    d.mkdir(exist_ok=True)
    for velho in d.glob("*"):
        velho.unlink()
    w, h = round((X1 - X0) * ESC_MOV), round((Y1 - Y0) * ESC_MOV)
    for i, q in enumerate(quadros_rgba):
        im = Image.fromarray(q[Y0:Y1, X0:X1]).resize((w, h), Image.LANCZOS)
        a = np.asarray(im).astype(np.float32)
        al = a[..., 3:] / 255.0
        num = np.dstack([ndi.gaussian_filter(a[..., c] * al[..., 0], 10) for c in range(3)])
        den = ndi.gaussian_filter(al[..., 0], 10)[..., None] + 1e-4
        rgb = np.where(al > 0.02, a[..., :3], num / den)
        Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8)).save(d / f"{i:02d}.jpg", quality=88)
        Image.fromarray(a[..., 3].astype(np.uint8), "L").save(d / f"{i:02d}_a.png", optimize=True)
    return dict(pasta=nome, quadros=len(quadros_rgba), qps=QPS_MOV, escala=ESC_MOV)


def caixa(rgba, margem=12):
    ys, xs = np.nonzero(rgba[..., 3] > 8)
    if not len(xs):
        raise SystemExit("não achei o personagem na imagem (o fundo precisa ser verde, ou a imagem precisa ter fundo transparente)")
    return int(max(0, xs.min() - margem)), int(max(0, ys.min() - margem)), int(min(rgba.shape[1], xs.max() + margem + 1)), int(min(rgba.shape[0], ys.max() + margem + 1))


def bocas(video, boca, parado):
    """4 bocas (fechada → bem aberta) tiradas do vídeo falando, com a cor acertada pela imagem parada."""
    x0, y0, x1, y1 = boca
    fr = [np.asarray(f).astype(np.float32) for f in quadros(video)[:900]]
    ref = parado[y0:y1, x0:x1]
    lum = lambda p: 0.3 * p[..., 0] + 0.59 * p[..., 1] + 0.11 * p[..., 2]
    ab = np.array([(lum(f[y0:y1, x0:x1]) < 95).sum() for f in fr], np.float32)
    lo, hi = ab.min(), ab.max()
    alvo = [lo, lo + (hi - lo) * 0.33, lo + (hi - lo) * 0.66, hi]
    usados, res = set(), []
    for a in alvo:
        livres = [i for i in range(len(fr)) if i not in usados] or list(range(len(fr)))
        k = min(livres, key=lambda i: abs(ab[i] - a))
        usados.add(k)
        p = fr[k][y0:y1, x0:x1].copy()
        borda = np.ones(p.shape[:2], bool); borda[6:-6, 6:-6] = False
        p += (ref[borda].mean(0) - p[borda].mean(0))
        res.append(np.clip(p, 0, 255).astype(np.uint8))
    return res


def main(arq):
    global FFMPEG
    p = json.loads(Path(arq).read_text(encoding="utf-8"))
    FFMPEG = p["ffmpeg"]
    pasta = Path(p["saida"])
    pasta.mkdir(parents=True, exist_ok=True)
    olhos = [tuple(o) for o in p["olhos"]]
    boca = [int(v) for v in p["boca"]]
    gestos = p.get("gestos") or []

    passo("Recortando a imagem parada…")
    base = abrir(p["parado"])
    rgba = recortar(base)
    poses, movs = {}, {}
    for i, g in enumerate(gestos, 1):
        passo(f"Gesto {i} de {len(gestos)} ({g['id']}): alinhando pelo rosto…")
        tela, _, nota = alinhar(base, abrir(g["imagem"]), olhos)
        if nota < 0.5:
            print(f"AVISO o gesto {g['id']} não encaixou bem no rosto (nota {nota:.2f}): confira se é o mesmo personagem, do mesmo tamanho", flush=True)
        poses[g["id"]] = recortar(tela)
        if g.get("video"):
            passo(f"Gesto {i} de {len(gestos)} ({g['id']}): tirando o movimento do vídeo…")
            movs[g["id"]] = movimento(base, g["video"], olhos)

    bx = [caixa(rgba)] + [caixa(q) for q in poses.values()] + [caixa(q) for m in movs.values() for q in m]
    X0, Y0, X1, Y1 = min(b[0] for b in bx), min(b[1] for b in bx), max(b[2] for b in bx), max(b[3] for b in bx)
    passo("Gravando as imagens…")
    for velho in list(pasta.glob("corpo*.png")) + list(pasta.glob("boca*.png")):
        velho.unlink()
    for velho in pasta.glob("mov_*"):
        shutil.rmtree(velho, ignore_errors=True)
    Image.fromarray(rgba[Y0:Y1, X0:X1]).save(pasta / "corpo.png", optimize=True)
    for k, q in poses.items():
        Image.fromarray(q[Y0:Y1, X0:X1]).save(pasta / f"corpo_{k}.png", optimize=True)
    movimentos = {k: gravar_movimento(pasta, f"mov_{k}", m, (X0, Y0, X1, Y1)) for k, m in movs.items()}
    passo("Escolhendo as bocas no vídeo falando…")
    parado = np.asarray(base).astype(np.float32)
    for i, b in enumerate(bocas(p["boca_video"], boca, parado)):
        Image.fromarray(b).save(pasta / f"boca{i}.png")
    ox = [(o[0] - X0, o[1] - Y0, o[2], o[3]) for o in olhos]
    rosto = (sum(o[0] for o in ox) / len(ox), sum(o[1] for o in ox) / len(ox))
    j = dict(nome=p["nome"], descricao=p.get("descricao", ""), tipo="camadas", corpo="corpo.png",
             poses={k: f"corpo_{k}.png" for k in poses}, posesSemBoca=[g["id"] for g in gestos if g.get("semBoca")],
             movimentos=movimentos, bocas=[f"boca{i}.png" for i in range(4)],
             boca=[boca[0] - X0, boca[1] - Y0], olhos=[list(o) for o in ox], rosto=[round(rosto[0]), round(rosto[1])],
             pes=caixa(rgba)[3] - Y0 - 12, altura=int(p.get("altura", 1090)), ordem=int(p.get("ordem", 5)), criado="Personagens")
    (pasta / "personagem.json").write_text(json.dumps(j, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print("OK", flush=True)


if __name__ == "__main__":
    main(sys.argv[1])
