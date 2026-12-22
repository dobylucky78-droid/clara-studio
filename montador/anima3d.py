# Clara Studio — 🧊 3-D (1ª geração, "2,5D"): o personagem é a imagem parada do Grok com profundidade inventada pela
# silhueta (o corpo "estufa", a cabeça é uma esfera), e a cada quadro a imagem é entortada na placa de vídeo: a cabeça
# vira e acena, o corpo respira, a câmera passeia com paralaxe. A boca abre pelo volume da voz, com as bocas tiradas
# do próprio vídeo do personagem falando (só a região da boca muda; o nariz fica parado).
# Prova aprovada pelo Marcio em 12/12/2026 (cena da Pastoral da Animação Infantil, 3º Domingo do Advento).
#
#   preparar <pedido.json>  → grava o pacote 3-D (boca0..4.png, fechado0..4.png, mov_<gesto>\NNN.png, personagem3d.json)
#       pedido: ffmpeg, saida, parado, boca_video, olhos [[cx,cy,rx,ry],[…]], boca [x0,y0,x1,y1],
#               gestos [{id, imagem, video}], fechados (imagem de olhos fechados, opcional), piscar (bool)
#   cena <pedido.json>      → grava o vídeo (precisa de torch; roda no Python do motor de voz)
#       pedido: ffmpeg, saida, largura, altura, qps, fundo, trilha (wav), falas [{quem, ini, fim, gesto}],
#               personagens {id: {pasta, x, alturaTela, chao, camada}}, legendas [{ini, fim, png}], marca (png ou null)
#
# Andamento na saída padrão: "PASSO <texto>", "QUADRO i n", "AVISO <texto>". Erros na saída de erro.
import sys, os, json, glob, shutil, subprocess, tempfile
import numpy as np
from PIL import Image
from scipy import ndimage as nd

# (17/12/2026) o Studio roda com "python -I", que ignora PYTHONIOENCODING: sem isto a saída sai no padrão antigo do
# Windows e o Studio (que lê UTF-8) mostrava "v�deo falando�" no andamento do 3-D
sys.stdout.reconfigure(encoding="utf-8"); sys.stderr.reconfigure(encoding="utf-8")

NIV = 5


def passo(t): print('PASSO ' + t, flush=True)


# ====================================================================== preparar
def chave(rgb):
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    a = 1 - np.clip((g - np.maximum(r, b) - 0.03) / 0.15, 0, 1)
    a = nd.gaussian_filter(nd.grey_erosion(a, size=(3, 3)), 0.7)
    return np.dstack([r, np.minimum(g, np.maximum(r, b)), b, a]).astype(np.float32)


def abrir_rgb(p): return np.asarray(Image.open(p).convert('RGB')).astype(np.float32) / 255
def salvar(a, p): Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8), 'RGBA').save(p)
def caixa(a):
    ys, xs = np.nonzero(a > 0.5); return xs.min(), ys.min(), xs.max(), ys.max()


def preparar(ped):
    ff, sai = ped['ffmpeg'], ped['saida']
    tmp_sai = sai + '.novo'
    if os.path.isdir(tmp_sai): shutil.rmtree(tmp_sai)
    os.makedirs(tmp_sai)
    passo('3-D: lendo a imagem parada…')
    base = chave(abrir_rgb(ped['parado'])); H, W = base.shape[:2]
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)

    def quadros(video):
        t = tempfile.mkdtemp()
        try:
            subprocess.run([ff, '-nostdin', '-loglevel', 'error', '-i', video, '-t', '8', os.path.join(t, '%03d.png')], check=True)
            return [abrir_rgb(f) for f in sorted(glob.glob(os.path.join(t, '*.png')))]
        finally: shutil.rmtree(t, ignore_errors=True)

    def alinhar(q0):
        k = chave(q0); bx0, by0, bx1, by1 = caixa(base[..., 3]); vx0, vy0, vx1, vy1 = caixa(k[..., 3])
        s = (by1 - by0) / max(1, vy1 - vy0)
        return s, (bx0 + bx1) / 2 - s * (vx0 + vx1) / 2, by1 - s * vy1

    def no_espaco(q, s, ox, oy):
        im = Image.fromarray((chave(q) * 255).astype(np.uint8), 'RGBA')
        im = im.resize((max(1, int(round(im.width * s))), max(1, int(round(im.height * s)))), Image.LANCZOS)
        tela = Image.new('RGBA', (W, H), (0, 0, 0, 0)); tela.paste(im, (int(round(ox)), int(round(oy))))
        return np.asarray(tela).astype(np.float32) / 255

    def deslocamento(a, b):
        R = np.abs(np.fft.ifft2(np.fft.fft2(b - b.mean()) * np.conj(np.fft.fft2(a - a.mean()))))
        py, px = np.unravel_index(np.argmax(R), R.shape)
        if py > R.shape[0] // 2: py -= R.shape[0]
        if px > R.shape[1] // 2: px -= R.shape[1]
        return py, px

    (ex0, ey0, erx0, ery0), (ex1, ey1, erx1, ery1) = ped['olhos']
    ed = max(30.0, abs(ex1 - ex0))
    x0, y0, x1, y1 = ped['boca']
    mcx, mcy = (x0 + x1) / 2, (y0 + y1) / 2
    mrx, mry = max(20.0, (x1 - x0) / 2 * 1.4), max(14.0, (y1 - y0) / 2 * 1.3)   # mais larga: os cantos da boca fechada não sobram quando ela abre
    teto = y0 - 0.12 * (y1 - y0)   # acima disso nada muda (o nariz fica parado)

    # o rosto de cada quadro no lugar do rosto da imagem parada, pelos olhos e o nariz (o que não mexe quando fala).
    # (12/12/2026) antes a janela pegava também a boca e o queixo: nos fantoches de queixo grande (a Luna) o queixo
    # descendo puxava o alinhamento e a boca colada saía mais para baixo.
    olhoY = (ey0 + ey1) / 2
    def alinhar_rosto(q):
        ya, yb = int(max(0, olhoY - 0.8 * ed)), int(min(H, max(olhoY + 0.5 * ed, teto)))
        xa, xb = int(max(0, min(ex0, ex1) - 0.7 * ed)), int(min(W, max(ex0, ex1) + 0.7 * ed))
        py, px = deslocamento(base[ya:yb, xa:xb, :3].mean(-1), q[ya:yb, xa:xb, :3].mean(-1))
        return nd.shift(q, (-py, -px, 0), order=1, mode='nearest')

    def rosto_desl(q):
        # deslocamento do rosto do quadro em relação ao da imagem parada (janela larga: aguenta pulo e inclinação)
        ya, yb = int(max(0, olhoY - 1.3 * ed)), int(min(H, teto + 0.4 * ed))
        xa, xb = int(max(0, min(ex0, ex1) - 1.3 * ed)), int(min(W, max(ex0, ex1) + 1.3 * ed))
        a = base[ya:yb, xa:xb]; b = q[ya:yb, xa:xb]
        py, px = deslocamento(a[..., :3].mean(-1) * a[..., 3], b[..., :3].mean(-1) * b[..., 3])
        return [int(py), int(px)]

    # ---------- bocas pelo vídeo falando ----------
    passo('3-D: tirando as bocas do vídeo falando…')
    qb = quadros(ped['boca_video'])
    if len(qb) < 3: raise SystemExit('o vídeo falando é curto demais')
    s, ox, oy = alinhar(qb[0])
    qb = [alinhar_rosto(no_espaco(q, s, ox, oy)) for q in qb]
    mask = np.clip(1.15 - np.hypot((xx - mcx) / mrx, (yy - mcy) / mry), 0, 1)
    mask = nd.gaussian_filter(np.clip(mask * 4, 0, 1), 6) * np.clip((yy - teto) / 10, 0, 1)
    mask = mask[..., None].astype(np.float32)
    dentro = np.hypot((xx - mcx) / (mrx * 0.8), (yy - mcy) / (mry * 0.8)) <= 1
    X = np.stack([q[..., :3][dentro].reshape(-1) for q in qb]); X = X - X.mean(0)
    u, sv, _ = np.linalg.svd(X, full_matrices=False); abertura = u[:, 0] * sv[0]
    escuro = np.array([q[..., :3][dentro].mean() for q in qb])
    if np.corrcoef(abertura, -escuro)[0, 1] < 0: abertura = -abertura
    ordem = np.argsort(abertura)
    # (12/12/2026) o vídeo do Grok nem sempre tem a boca na mesma altura dos olhos que a imagem parada: acerta todas
    # pela boca fechada (o quadro mais fechado contra a imagem parada, só em volta da boca), para não sobrar degrau
    qc = qb[int(ordem[0])]
    ya, yb = int(max(0, teto)), int(min(H, mcy + mry * 1.3))
    xa, xb = int(max(0, mcx - mrx * 1.15)), int(min(W, mcx + mrx * 1.15))
    cy_, cx_ = deslocamento(base[ya:yb, xa:xb, :3].mean(-1), qc[ya:yb, xa:xb, :3].mean(-1))
    if 0 < (cy_ * cy_ + cx_ * cx_) ** 0.5 < 0.25 * ed:
        qb = [nd.shift(q, (-cy_, -cx_, 0), order=1, mode='nearest') for q in qb]
    alvos = np.linspace(abertura.min(), abertura.max(), NIV)
    escolhidos = [int(ordem[np.argmin(np.abs(abertura[ordem] - a))]) for a in alvos]
    bocas = []
    for i, qi in enumerate(escolhidos):
        img = base.copy(); q = qb[qi]
        img[..., :3] = img[..., :3] * (1 - mask) + q[..., :3] * mask
        salvar(img, os.path.join(tmp_sai, f'boca{i}.png')); bocas.append(img)
    # (14/12/2026) o vídeo "falando" do Frei Chico era só um sorriso parado: as 5 bocas saíram iguais e o 3-D ficou mudo.
    # Mede quanto a boca mais aberta difere da mais fechada (0–1; o Pe. Berthier dá ~0,2) e avisa quando quase não mexe.
    mexe = float(np.abs(qb[escolhidos[-1]][..., :3][dentro] - qb[escolhidos[0]][..., :3][dentro]).mean())
    if mexe < 0.04:
        print('AVISO a boca quase não mexe no vídeo falando (%.3f): o 3-D vai ficar de boca parada. '
              'Peça ao Grok outro vídeo com a boca abrindo bem e monte de novo' % mexe, flush=True)

    # ---------- olhos fechados (piscar) ----------
    fechados = []
    if ped.get('fechados') and os.path.exists(ped['fechados']):
        passo('3-D: olhos fechados…')
        fe = chave(abrir_rgb(ped['fechados']))
        if fe.shape[:2] != (H, W): fe = np.asarray(Image.fromarray((fe * 255).astype(np.uint8), 'RGBA').resize((W, H), Image.LANCZOS)).astype(np.float32) / 255
        mo = np.zeros((H, W), np.float32)
        for cx, cy, rx, ry in ped['olhos']:
            mo = np.maximum(mo, np.clip(1.3 - np.hypot((xx - cx) / (rx * 1.6), (yy - cy) / (ry * 1.6)), 0, 1))
        mo = nd.gaussian_filter(np.clip(mo * 3, 0, 1), 4)[..., None]
        py, px = deslocamento(base[..., :3].mean(-1) * base[..., 3], fe[..., :3].mean(-1) * fe[..., 3])
        fe = nd.shift(fe, (-py, -px, 0), order=1, mode='nearest')
        for i, b in enumerate(bocas):
            f = b.copy(); f[..., :3] = b[..., :3] * (1 - mo) + fe[..., :3] * mo
            salvar(f, os.path.join(tmp_sai, f'fechado{i}.png')); fechados.append(f'fechado{i}.png')
    elif ped.get('piscar', True):
        passo('3-D: pálpebras para piscar…')
        for i, b in enumerate(bocas):
            a = b.copy()
            for cx, cy, rx, ry in ped['olhos']:
                rx, ry = rx * 1.25, ry * 1.25
                e = np.hypot((xx - cx) / rx, (yy - cy) / ry)
                anel = (e > 1.15) & (e < 1.45) & (yy > cy - ry * 0.3)
                if anel.sum() < 10: continue
                pele = np.median(a[..., :3][anel], 0)
                m = nd.gaussian_filter(np.clip((1.12 - e) / 0.3, 0, 1), 3)
                sombra = 1 - 0.06 * np.clip((cy + ry * 0.3 - yy) / ry, 0, 1)
                a[..., :3] = a[..., :3] * (1 - m[..., None]) + pele[None, None, :] * sombra[..., None] * m[..., None]
                curva = cy + ry * 0.12 + ry * 0.2 * (1 - ((xx - cx) / (rx * 0.78)) ** 2)
                lin = np.exp(-((yy - curva) ** 2) / (2 * (max(2.0, ry * 0.05)) ** 2)) * np.clip(1 - np.abs(xx - cx) / (rx * 0.82), 0, 1) ** 0.5
                a[..., :3] = a[..., :3] * (1 - 0.8 * lin[..., None]) + np.array([0.2, 0.11, 0.08]) * 0.8 * lin[..., None]
            salvar(a, os.path.join(tmp_sai, f'fechado{i}.png')); fechados.append(f'fechado{i}.png')

    # ---------- gestos ----------
    movs = {}
    for g in ped.get('gestos', []):
        gid = g['id']; d = os.path.join(tmp_sai, 'mov_' + gid); os.makedirs(d)
        passo(f'3-D: gesto {gid}…')
        if g.get('video') and os.path.exists(g['video']):
            qs = quadros(g['video']); s2, ox2, oy2 = alinhar(qs[0])
            desloc = []
            for i, q in enumerate(qs):
                q = no_espaco(q, s2, ox2, oy2); salvar(q, os.path.join(d, f'{i:03d}.png'))
                desloc.append(rosto_desl(q))
            # onde está o rosto em cada quadro (o pulo do "alegre", o corpo que inclina): a boca que fala vai junto
            movs[gid] = {'pasta': 'mov_' + gid, 'quadros': len(qs), 'qps': 24, 'desloc': desloc}
        elif g.get('imagem') and os.path.exists(g['imagem']):
            n = gesto_de_imagem(base, chave(abrir_rgb(g['imagem'])), d, gid == 'acenando', deslocamento)
            movs[gid] = {'pasta': 'mov_' + gid, 'quadros': n, 'qps': 24}
        else:
            os.rmdir(d)

    info = {'tipo': '3d-1', 'bocas': [f'boca{i}.png' for i in range(NIV)], 'fechados': fechados,
            'rosto': [(ex0 + ex1) / 2, (ey0 + ey1) / 2 + 0.35 * ed], 'olhos': ed, 'cabeca': [1.45, 1.6],
            'bocaRegiao': [mcx, mcy, mrx, mry, teto], 'movimentos': movs,
            'caixa': [int(v) for v in caixa(base[..., 3])]}
    json.dump(info, open(os.path.join(tmp_sai, 'personagem3d.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    if os.path.isdir(sai): shutil.rmtree(sai)
    os.replace(tmp_sai, sai)
    passo('3-D pronto')


def gesto_de_imagem(base, q, d, aceno, deslocamento):
    # a pose entra num cruzamento rápido; no aceno, a mão levantada balança em volta do pulso
    H, W = base.shape[:2]
    if q.shape[:2] != (H, W): q = np.asarray(Image.fromarray((q * 255).astype(np.uint8), 'RGBA').resize((W, H), Image.LANCZOS)).astype(np.float32) / 255
    h = H // 2
    py, px = deslocamento(base[:h, :, :3].mean(-1) * base[:h, :, 3], q[:h, :, :3].mean(-1) * q[:h, :, 3])
    q = nd.shift(q, (-py, -px, 0), order=1, mode='constant')
    pm = lambda a: np.dstack([a[..., :3] * a[..., 3:], a[..., 3:]])
    upm = lambda a: np.dstack([a[..., :3] / np.maximum(a[..., 3:], 1e-4), a[..., 3:]])
    quadros = []
    for i in range(6):
        t = (i + 1) / 6; t = t * t * (3 - 2 * t)
        quadros.append(upm(pm(base) * (1 - t) + pm(q) * t))
    if aceno:
        # a mão: a parte de cima do que a pose tem a mais que a imagem parada
        novo = (q[..., 3] > 0.5) & (base[..., 3] < 0.5)
        novo = nd.binary_opening(novo, iterations=3)
        lab, n = nd.label(novo)
        if n:
            maior = np.argmax(nd.sum(novo, lab, range(1, n + 1))) + 1
            ys, xs = np.nonzero(lab == maior)
            topo = ys.min(); alt = ys.max() - topo
            mao = (lab == maior) & (np.arange(H)[:, None] < topo + alt * 0.45)
            ys2, xs2 = np.nonzero(mao)
            if len(ys2) > 50:
                pulso_x, pulso_y = xs2.mean(), ys2.max()
                rm = max(30.0, (ys2.max() - ys2.min()) * 0.75)
                yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
                m = np.clip((rm - np.hypot(xx - pulso_x, yy - (pulso_y - rm * 0.6))) / 25, 0, 1) * (yy < pulso_y + 10)
                m = nd.gaussian_filter(m, 4)
                P = pm(q); sem = P * (1 - m[..., None])
                for i in range(34):
                    ang = np.deg2rad(12 * np.sin(i / 34 * 2 * np.pi * 2)); c, s = np.cos(ang), np.sin(ang)
                    sx = pulso_x + c * (xx - pulso_x) + s * (yy - pulso_y); sy = pulso_y - s * (xx - pulso_x) + c * (yy - pulso_y)
                    rot = np.dstack([nd.map_coordinates(P[..., k], [sy, sx], order=1, mode='constant') for k in range(4)])
                    m2 = nd.map_coordinates(m, [sy, sx], order=1)[..., None]
                    quadros.append(upm(sem * (1 - m2) + rot * m2))
    quadros.append(q)
    for i, a in enumerate(quadros): salvar(a, os.path.join(d, f'{i:03d}.png'))
    return len(quadros)


# ====================================================================== cena
def cena(ped):
    import wave
    import torch
    import torch.nn.functional as F
    W, H, QPS = ped['largura'], ped['altura'], ped.get('qps', 30)
    dev = 'cuda' if torch.cuda.is_available() else 'cpu'
    if dev == 'cpu': print('AVISO sem placa NVIDIA: o 3-D vai demorar bastante pela CPU', flush=True)
    from scipy.io import wavfile
    sr, trilha = wavfile.read(ped['trilha'])
    trilha = trilha.astype(np.float32) / (32768 if trilha.dtype == np.int16 else 1)
    if trilha.ndim > 1: trilha = trilha.mean(1)
    total = len(trilha) / sr; NQ = int(total * QPS)
    falas = ped['falas']

    def rgba(p): return np.asarray(Image.open(p).convert('RGBA'))
    passo('3-D: carregando os personagens…')
    P = {}
    for nome, c in ped['personagens'].items():
        pasta = c['pasta']; j = json.load(open(os.path.join(pasta, 'personagem3d.json'), encoding='utf-8'))
        niveis = [rgba(os.path.join(pasta, b)) for b in j['bocas']]
        fech = [rgba(os.path.join(pasta, b)) for b in j.get('fechados', [])]
        ch, cw = niveis[0].shape[:2]
        ys, _ = np.nonzero(niveis[0][..., 3] > 127); y0, y1 = ys.min(), ys.max()
        esc = c['alturaTela'] / (y1 - y0)
        fx, fy = j['rosto']; ed = j['olhos']; ca = j.get('cabeca', [1.45, 1.6])
        yy, xx = np.mgrid[0:ch, 0:cw].astype(np.float32)
        hrx, hry = ca[0] * ed, ca[1] * ed
        # os mapas de profundidade em 1/4 do tamanho (o grid_sample usa coordenadas normalizadas: dá no mesmo e é ~16x mais leve)
        R = 4; yq, xq = np.mgrid[0:ch:R, 0:cw:R].astype(np.float32)
        r2 = ((xq - fx) / hrx) ** 2 + ((yq - fy) / hry) ** 2
        cabZ = np.sqrt(np.clip(1 - r2, 0, 1)); cabM = nd.gaussian_filter(np.clip((1.15 - np.sqrt(r2)) / 0.3, 0, 1), 6 / R)
        def mapas(alfa, cabZ=cabZ, cabM=cabM, R=R):
            m = alfa[::R, ::R] > 127; dd = nd.distance_transform_edt(m); cz = np.sqrt(dd / max(1, dd.max()))
            prof = nd.gaussian_filter(np.maximum(cz * 0.6, cabZ * m), 4 / R)
            return torch.from_numpy(np.stack([prof, cabM * m, cabZ]).astype(np.float32)).to(dev)[None]
        def gpu(a): return torch.from_numpy(np.array(a, copy=True)).to(dev).permute(2, 0, 1)   # uint8 na placa
        bm = j.get('bocaRegiao'); mask = None
        if bm:
            mask = np.clip(1.15 - np.hypot((xx - bm[0]) / bm[2], (yy - bm[1]) / bm[3]), 0, 1)
            mask = nd.gaussian_filter(np.clip(mask * 4, 0, 1), 6)
            if len(bm) > 4: mask = mask * np.clip((yy - bm[4]) / 10, 0, 1)
            mask = torch.from_numpy(mask.astype(np.float32)).to(dev)[None]
        P[nome] = dict(pasta=pasta, niveis=[gpu(x) for x in niveis], fech=[gpu(x) for x in fech], ch=ch, cw=cw, esc=esc, fx=fx, fy=fy, ed=ed,
                       ox=c['x'] - fx * esc, oy=c['chao'] - y1 * esc, mapas=mapas, mapa0=mapas(niveis[0][..., 3]), gpu=gpu,
                       mask=mask, hcy=fy, hry=hry, movs=j.get('movimentos', {}), cache={}, camada=c.get('camada', 0))

    # volume de cada um por quadro (a trilha só nas falas dele)
    jan = sr // QPS
    for nome, p in P.items():
        v = np.zeros(NQ)
        for f in falas:
            if f['quem'] != nome: continue
            for q in range(int(f['ini'] * QPS), min(NQ, int(f['fim'] * QPS) + 1)):
                a0 = q * jan; seg = trilha[a0:a0 + jan]
                if len(seg): v[q] = np.sqrt(np.mean(seg ** 2))
        ref = np.percentile(v[v > 0], 92) if (v > 0).any() else 1
        p['vol'] = np.convolve(v / max(ref, 1e-6), [0.25, 0.5, 0.25], 'same')

    def falando(t): return [f['quem'] for f in falas if f['ini'] - 0.1 <= t <= f['fim'] + 0.25]

    def pose(nome, t):
        for f in falas:
            if f['quem'] != nome or not f.get('gesto'): continue
            mv = P[nome]['movs'].get(f['gesto'])
            if not mv: continue
            n, qq = mv['quadros'], mv.get('qps', 24); ini = f['ini']
            ida = n / qq; volta = n / (qq * 2); segura = max(0.3, f['fim'] - ini - ida - volta)
            if ini <= t < ini + ida: return f['gesto'], min(n - 1, int((t - ini) * qq))
            if ini + ida <= t < ini + ida + segura: return f['gesto'], n - 1
            if ini + ida + segura <= t < ini + ida + segura + volta: return f['gesto'], max(0, n - 1 - int((t - ini - ida - segura) * qq * 2))
        return None, 0

    rng = np.random.default_rng(3); piscas = {}
    for nome in P:
        t = rng.uniform(0.5, 2); dd = set()
        while t < total:
            for k in range(3): dd.add(int(t * QPS) + k)
            t += rng.uniform(2.6, 4.8)
        piscas[nome] = dd

    passo('3-D: preparando o fundo…')
    fundo = Image.open(ped['fundo']).convert('RGB')
    k = max(W * 1.3 / fundo.width, H * 1.3 / fundo.height)
    fundo = np.asarray(fundo.resize((int(fundo.width * k), int(fundo.height * k)), Image.LANCZOS)).astype(np.float32) / 255
    fundo = np.stack([nd.gaussian_filter(fundo[..., c], 4) for c in range(3)], -1)
    fh, fw = fundo.shape[:2]; fundoT = torch.from_numpy(fundo).permute(2, 0, 1)[None].to(dev)

    def sobre(p):
        im = Image.open(p).convert('RGBA')
        if im.size != (W, H):
            t = Image.new('RGBA', (W, H), (0, 0, 0, 0)); t.paste(im, (0, 0)); im = t
        return torch.from_numpy(np.asarray(im).astype(np.float32) / 255).permute(2, 0, 1).to(dev)
    legendas = [(l['ini'], l['fim'], sobre(l['png'])) for l in ped.get('legendas', [])]
    marca = sobre(ped['marca']) if ped.get('marca') else None

    Y, X = torch.meshgrid(torch.arange(H, dtype=torch.float32, device=dev), torch.arange(W, dtype=torch.float32, device=dev), indexing='ij')
    def amostra(img, sy, sx, h, w):
        g = torch.stack([sx / (w - 1) * 2 - 1, sy / (h - 1) * 2 - 1], -1)[None]
        return F.grid_sample(img, g, mode='bilinear', padding_mode='zeros', align_corners=True)[0]
    def nivel(v, n): return int(np.clip(np.round(np.interp(v, [0.1, 0.95], [0, n - 1])), 0, n - 1))

    def imagem(nome, q, t):
        p = P[nome]; v = p['vol'][q]; bi = nivel(v, len(p['niveis']))
        gesto, iq = pose(nome, t)
        if gesto:
            ch_ = (gesto, iq)
            if ch_ not in p['cache']:
                fr = rgba(os.path.join(p['pasta'], p['movs'][gesto]['pasta'], f'{iq:03d}.png'))
                p['cache'].clear(); p['cache'][ch_] = (p['gpu'](fr), p['mapas'](fr[..., 3]))
            fr, mp = p['cache'][ch_]
            img = fr.float() / 255
            if p['mask'] is not None and v > 0.08:
                # a boca que fala vai para onde o rosto está neste quadro do gesto; se o rosto saiu muito do lugar
                # (virou, pulou alto), fica a boca do próprio vídeo do gesto
                dl = p['movs'][gesto].get('desloc'); dy, dx = dl[min(iq, len(dl) - 1)] if dl else (0, 0)
                if (dy * dy + dx * dx) ** 0.5 < 0.6 * p['ed']:
                    b = p['niveis'][bi][:3].float() / 255; mk = p['mask']
                    if dy or dx: b = torch.roll(b, (dy, dx), (1, 2)); mk = torch.roll(mk, (dy, dx), (1, 2))
                    img = img.clone(); img[:3] = img[:3] * (1 - mk) + b * mk
            return img, mp
        src = p['fech'][min(bi, len(p['fech']) - 1)] if (q in piscas[nome] and p['fech']) else p['niveis'][bi]
        return src.float() / 255, p['mapa0']

    proc = subprocess.Popen([ped['ffmpeg'], '-nostdin', '-y', '-loglevel', 'error', '-f', 'rawvideo', '-pix_fmt', 'rgb24', '-s', f'{W}x{H}', '-r', str(QPS), '-i', '-',
                             '-i', ped['trilha'], '-map', '0:v', '-map', '1:a'] + ped.get('codificador', ['-c:v', 'h264_nvenc', '-preset', 'p5', '-cq', '21']) +
                            ['-pix_fmt', 'yuv420p', '-c:a', 'aac', '-b:a', '160k', '-shortest', '-movflags', '+faststart', ped['saida']], stdin=subprocess.PIPE)
    cam = np.array([W / 2, H / 2, 1.0])
    ordem = sorted(P, key=lambda n_: P[n_]['camada'])
    zoom1 = 1.55 if W > H else 1.35
    for q in range(NQ):
        t = q / QPS; fal = falando(t)
        if fal:
            pts = [(P[n_]['ox'] + P[n_]['fx'] * P[n_]['esc'], P[n_]['oy'] + (P[n_]['fy'] + 0.9 * P[n_]['ed']) * P[n_]['esc']) for n_ in set(fal)]
            alvo = np.array([np.mean([x for x, _ in pts]), np.mean([y for _, y in pts]), zoom1 if len(set(fal)) == 1 else 1.15])
        else: alvo = np.array([W / 2, H / 2, 1.0])
        cam += (alvo - cam) * (1 - np.exp(-1 / QPS / 0.55))
        z = cam[2]
        cx = np.clip(cam[0], W / 2 / z, W - W / 2 / z); cy = np.clip(cam[1], H / 2 / z, H - H / 2 / z)
        cx += 8 * np.sin(t * 0.8); cy += 5 * np.sin(t * 0.6 + 1)
        wx = cx + (X - W / 2) / z; wy = cy + (Y - H / 2) / z
        par_x = -12 * np.sin(t * 0.8); par_y = -5 * np.sin(t * 0.6 + 1)
        quadro = amostra(fundoT, (wy - H / 2) * 0.8 + fh / 2 - par_y * 0.5, (wx - W / 2) * 0.8 + fw / 2 - par_x * 0.5, fh, fw)
        for nome in ordem:
            p = P[nome]; v = p['vol'][q]
            img, mp = imagem(nome, q, t)
            sx = (wx - p['ox']) / p['esc']; sy = (wy - p['oy']) / p['esc']
            resp = 1 + 0.006 * np.sin(t * 2 * np.pi / 3.6 + len(nome))
            pesc = p['hcy'] + p['hry'] * 1.05
            sy = torch.where(sy > pesc, pesc + (sy - pesc) / resp, sy)
            outros = [n_ for n_ in set(fal) if n_ != nome]; olhar = 0.0
            if outros:
                dx = np.mean([P[n_]['ox'] + P[n_]['fx'] * P[n_]['esc'] for n_ in outros]) - (p['ox'] + p['fx'] * p['esc'])
                olhar = float(np.clip(dx / 500, -1, 1)) * 0.9
            ge, _ = pose(nome, t); calma = 0.35 if ge else 1.0
            yaw = olhar + calma * (0.5 * np.sin(t * 2 * np.pi / 4.7 + len(nome)) + 0.2 * np.sin(t * 2 * np.pi / 2.3))
            pitch = calma * 0.3 * np.sin(t * 2 * np.pi / 3.1 + len(nome)) + 0.6 * v
            imgT = img[None]
            m = amostra(mp, sy, sx, p['ch'], p['cw']); pz, hm, cz = m[0], m[1], m[2]
            k_ = p['ed'] / 115
            dx = par_x * (pz - 0.3) + hm * (yaw * 16 * k_ * (cz - 0.2) + yaw * 4 * k_)
            dy = par_y * (pz - 0.3) + hm * (pitch * 9 * k_ * (cz - 0.2) + pitch * 3 * k_)
            pers = amostra(imgT, sy - dy, sx - dx, p['ch'], p['cw'])
            al = pers[3:4]; quadro = quadro * (1 - al) + pers[:3] * al
        for (a0, a1, L) in legendas:
            if a0 <= t <= a1: al = L[3:4]; quadro = quadro * (1 - al) + L[:3] * al
        if marca is not None: al = marca[3:4]; quadro = quadro * (1 - al) + marca[:3] * al
        f_ = min(1, t / 0.5, (total - t) / 0.5); quadro = quadro * max(0, f_)
        proc.stdin.write((quadro.clamp(0, 1) * 255).byte().permute(1, 2, 0).cpu().numpy().tobytes())
        if q % 15 == 0: print(f'QUADRO {q} {NQ}', flush=True)
    proc.stdin.close(); proc.wait()
    if proc.returncode != 0: raise SystemExit('o ffmpeg não conseguiu gravar o vídeo')
    passo('3-D: vídeo pronto')


if __name__ == '__main__':
    if len(sys.argv) < 3 or sys.argv[1] not in ('preparar', 'cena'):
        print('uso: preparar <pedido.json> | cena <pedido.json>', file=sys.stderr); sys.exit(2)
    ped = json.load(open(sys.argv[2], encoding='utf-8'))
    (preparar if sys.argv[1] == 'preparar' else cena)(ped)
