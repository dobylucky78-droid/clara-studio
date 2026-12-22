'use strict';
/* Clara Studio — aba 🖼 Imagens (pedido do Marcio, 14/12/2026): editor de artes "estilo Canva".
   Arte: { versao, nome, W, H, fundo { tipo 'cor'|'grad', cor, cor2, ang }, camadas [de baixo para cima] }
   Camada: { id, tipo 'texto'|'imagem'|'forma', nome, x, y (centro, px da arte), w, h, rot (graus), opac, oculto, travado, sombra (px) }
     texto: texto, fonte, tam, negrito, italico, cor, contorno, borda, alinh, linha, maiusc, espaco, caixa, corCaixa, opCaixa, raio   (a altura sai do texto)
     imagem: foto (id), espelhar, raio, contorno, borda   (a foto cobre a caixa: mudar a proporção da caixa recorta)
     forma: forma 'ret'|'elipse'|'linha', cor, contorno, borda, raio
   A mesma função desenha a tela (reduzida) e a arte pronta (tamanho cheio). */
const IM = { doc: null, sel: null, desf: [], ref: [], fotos: new Map(), imgs: new Map(), recursos: [], s: 1, arr: null, guias: [], salvarT: 0, iniciado: false, snapCampo: null, copia: null };
const imId = () => Math.random().toString(36).slice(2, 10);
const imAqui = () => !$('section[data-aba="imagens"]').hidden;
const IM_TAMANHOS = [
  ['post', 'Post quadrado (1080×1080)', 1080, 1080], ['retrato', 'Post retrato (1080×1350)', 1080, 1350], ['story', 'Story / Status (1080×1920)', 1080, 1920],
  ['capa', 'Capa de vídeo / YouTube (1280×720)', 1280, 720], ['hd', 'Tela deitada (1920×1080)', 1920, 1080], ['banner', 'Banner do canal (2560×1440)', 2560, 1440],
  ['a4', 'Cartaz A4 em pé (2480×3508)', 2480, 3508], ['a4d', 'A4 deitado (3508×2480)', 3508, 2480], ['a5', 'Folheto A5 (1748×2480)', 1748, 2480]
];
const IM_FONTES = ['Segoe UI', 'Segoe UI Black', 'Arial', 'Arial Black', 'Impact', 'Bahnschrift', 'Calibri', 'Cambria', 'Georgia', 'Times New Roman', 'Palatino Linotype', 'Book Antiqua', 'Garamond', 'Trebuchet MS', 'Verdana', 'Tahoma', 'Comic Sans MS', 'Ink Free', 'Segoe Print', 'Segoe Script', 'Gabriola', 'Lucida Handwriting', 'Monotype Corsiva', 'Constantia', 'Candara', 'Corbel', 'Franklin Gothic Medium', 'Consolas'];

function imNovoDoc(W = 1080, H = 1080, nome) {
  const d = new Date(), p = n => String(n).padStart(2, '0');
  return { versao: 1, nome: nome || `Arte ${p(d.getDate())}-${p(d.getMonth() + 1)} ${p(d.getHours())}h${p(d.getMinutes())}`, W, H, fundo: { tipo: 'cor', cor: '#ffffff', cor2: '#b48cff', ang: 135 }, camadas: [] };
}
const imCamada = id => IM.doc?.camadas.find(c => c.id === id);
const imSel = () => imCamada(IM.sel);

// ------------------------------------------------------------------ modelos prontos (só textos de exemplo, para trocar)
function imModelo(chave) {
  const T = (o) => ({ id: imId(), tipo: 'texto', nome: 'Texto', rot: 0, opac: 1, fonte: 'Segoe UI', tam: 64, negrito: true, italico: false, cor: '#ffffff', contorno: '#000000', borda: 0, sombra: 0, alinh: 'center', linha: 1.15, espaco: 0, maiusc: false, caixa: false, corCaixa: '#000000', opCaixa: 0.5, raio: 18, h: 100, ...o });
  const R = (o) => ({ id: imId(), tipo: 'forma', nome: 'Forma', forma: 'ret', rot: 0, opac: 1, cor: '#b48cff', contorno: '#ffffff', borda: 0, raio: 0, sombra: 0, ...o });
  const M = {
    missa: () => ({ ...imNovoDoc(1080, 1920, 'Aviso de missa'), fundo: { tipo: 'grad', cor: '#2b1458', cor2: '#7a3fd1', ang: 160 }, camadas: [
      R({ nome: 'Faixa', x: 540, y: 980, w: 940, h: 760, cor: '#ffffff', opac: 0.12, raio: 48 }),
      T({ nome: 'Chamada', texto: 'VENHA CELEBRAR', x: 540, y: 420, w: 900, tam: 92, fonte: 'Segoe UI Black', cor: '#ffd95a', espaco: 4 }),
      T({ nome: 'Título', texto: 'Missa da Comunidade', x: 540, y: 720, w: 900, tam: 110, fonte: 'Georgia', cor: '#ffffff', sombra: 12 }),
      T({ nome: 'Dia e hora', texto: 'Domingo · 9h', x: 540, y: 1010, w: 860, tam: 96, cor: '#ffffff' }),
      T({ nome: 'Local', texto: 'Igreja Matriz', x: 540, y: 1180, w: 860, tam: 64, negrito: false, cor: '#e8dcff' }),
      T({ nome: 'Rodapé', texto: 'Pascom · sua paróquia', x: 540, y: 1720, w: 900, tam: 46, negrito: false, cor: '#e8dcff' })] }),
    frase: () => ({ ...imNovoDoc(1080, 1080, 'Frase do dia'), fundo: { tipo: 'grad', cor: '#fff6e5', cor2: '#ffd9a8', ang: 135 }, camadas: [
      T({ nome: 'Aspas', texto: '“', x: 540, y: 260, w: 400, tam: 260, fonte: 'Georgia', cor: '#c8873a', negrito: false }),
      T({ nome: 'Frase', texto: 'Escreva aqui a frase ou o versículo do dia', x: 540, y: 520, w: 860, tam: 76, fonte: 'Georgia', cor: '#4a2c0f', negrito: false, italico: true, linha: 1.25 }),
      T({ nome: 'Referência', texto: '— Referência', x: 540, y: 800, w: 800, tam: 50, cor: '#8a5a24', negrito: false }),
      R({ nome: 'Linha', forma: 'linha', x: 540, y: 900, w: 300, h: 6, cor: '#c8873a' })] }),
    aniversario: () => ({ ...imNovoDoc(1080, 1350, 'Aniversariantes'), fundo: { tipo: 'grad', cor: '#ff7eb3', cor2: '#ffd36e', ang: 150 }, camadas: [
      T({ nome: 'Título', texto: 'Feliz aniversário!', x: 540, y: 220, w: 980, tam: 110, fonte: 'Segoe Script', cor: '#ffffff', sombra: 10 }),
      R({ nome: 'Cartão', x: 540, y: 760, w: 900, h: 760, cor: '#ffffff', opac: 0.85, raio: 40, sombra: 20 }),
      T({ nome: 'Nomes', texto: 'Nome 1\nNome 2\nNome 3', x: 540, y: 760, w: 820, tam: 70, cor: '#6b2f5a', linha: 1.4 }),
      T({ nome: 'Rodapé', texto: 'Deus abençoe a sua vida!', x: 540, y: 1240, w: 900, tam: 54, cor: '#ffffff', sombra: 8 })] }),
    capa: () => ({ ...imNovoDoc(1280, 720, 'Capa de vídeo'), fundo: { tipo: 'grad', cor: '#0f1d3a', cor2: '#3a6fd8', ang: 120 }, camadas: [
      R({ nome: 'Destaque', x: 360, y: 360, w: 620, h: 720, cor: '#000000', opac: 0.25 }),
      T({ nome: 'Título', texto: 'TÍTULO DO VÍDEO', x: 360, y: 300, w: 560, tam: 92, fonte: 'Impact', negrito: false, cor: '#ffe14d', borda: 6, contorno: '#000000', linha: 1.05 }),
      T({ nome: 'Subtítulo', texto: 'subtítulo aqui', x: 360, y: 500, w: 560, tam: 48, cor: '#ffffff' })] }),
    cartaz: () => ({ ...imNovoDoc(2480, 3508, 'Cartaz'), fundo: { tipo: 'cor', cor: '#fdfaf3', cor2: '#e8dcc4', ang: 180 }, camadas: [
      R({ nome: 'Topo', x: 1240, y: 420, w: 2480, h: 840, cor: '#5b2a86' }),
      T({ nome: 'Título', texto: 'TÍTULO DO EVENTO', x: 1240, y: 420, w: 2200, tam: 230, fonte: 'Segoe UI Black', cor: '#ffffff' }),
      T({ nome: 'Data', texto: 'Dia · horário', x: 1240, y: 1300, w: 2200, tam: 190, cor: '#5b2a86' }),
      T({ nome: 'Texto', texto: 'Escreva aqui os detalhes do evento: o que é, para quem, o que levar.', x: 1240, y: 1900, w: 2000, tam: 110, negrito: false, cor: '#333333', linha: 1.35 }),
      T({ nome: 'Rodapé', texto: 'Paróquia · Pascom', x: 1240, y: 3250, w: 2200, tam: 100, cor: '#5b2a86' })] })
  };
  return M[chave]?.();
}

// ------------------------------------------------------------------ desfazer / salvar
function imMudar(fn) {
  const antes = JSON.stringify(IM.doc); fn();
  if (JSON.stringify(IM.doc) !== antes) { IM.desf.push(antes); if (IM.desf.length > 100) IM.desf.shift(); IM.ref = []; }
  imTudo(); imSalvar();
}
function imDesfazer() { if (!IM.desf.length) return; IM.ref.push(JSON.stringify(IM.doc)); IM.doc = JSON.parse(IM.desf.pop()); if (!imSel()) IM.sel = null; imTela(); imTudo(); imSalvar(); }
function imRefazer() { if (!IM.ref.length) return; IM.desf.push(JSON.stringify(IM.doc)); IM.doc = JSON.parse(IM.ref.pop()); if (!imSel()) IM.sel = null; imTela(); imTudo(); imSalvar(); }
function imSalvar(lista) {
  clearTimeout(IM.salvarT);
  IM.salvarT = setTimeout(() => { enviar({ tipo: 'imgSalvar', nome: IM.doc.nome, projeto: IM.doc, lista: !!lista }); localStorage.setItem('im.ultimo', IM.doc.nome); }, lista ? 0 : 700);
}
function imAbrir(d) {
  IM.doc = d || imNovoDoc(); IM.desf = []; IM.ref = []; IM.sel = null;
  IM.doc.camadas = IM.doc.camadas || []; IM.doc.fundo = IM.doc.fundo || { tipo: 'cor', cor: '#ffffff', cor2: '#b48cff', ang: 135 };
  $('#imNome').value = IM.doc.nome; imTela(); imTudo();
}

// ------------------------------------------------------------------ desenhar
function imFoto(id) {
  const f = IM.fotos.get(id); if (!f) return null;
  let im = IM.imgs.get(id);
  if (!im) { im = new Image(); im.onload = () => imPintar(); im.src = f.url; IM.imgs.set(id, im); }
  return im.complete && im.naturalWidth ? im : null;
}
// desenho vetorial (SVG): vira imagem pelo próprio navegador — num <img> o SVG não roda script nem busca nada de fora
function imSvgLimpo(s) {
  s = String(s || '').replace(/<\?xml[^>]*\?>/gi, '').replace(/<!DOCTYPE[^>]*>/gi, '')
    .replace(/<script[\s\S]*?<\/script>/gi, '').replace(/<foreignObject[\s\S]*?<\/foreignObject>/gi, '')
    .replace(/\son\w+\s*=\s*("[^"]*"|'[^']*')/gi, '').trim();
  if (!/^<svg[\s>]/i.test(s)) throw new Error('o desenho precisa começar com <svg …>');
  if (!/xmlns=/.test(s.slice(0, s.indexOf('>')))) s = s.replace(/^<svg/i, '<svg xmlns="http://www.w3.org/2000/svg"');
  return s;
}
function imSvgProporcao(s) {
  const vb = /viewBox\s*=\s*["']\s*[-\d.]+[\s,]+[-\d.]+[\s,]+([\d.]+)[\s,]+([\d.]+)/i.exec(s);
  if (vb && +vb[1] > 0 && +vb[2] > 0) return +vb[1] / +vb[2];
  const w = /\swidth\s*=\s*["']([\d.]+)/i.exec(s), h = /\sheight\s*=\s*["']([\d.]+)/i.exec(s);
  return w && h && +h[1] > 0 ? +w[1] / +h[1] : 1;
}
IM.svgs = new Map();
function imSvg(s) {
  if (!s) return null;
  let im = IM.svgs.get(s);
  if (!im) {
    im = new Image(); im.onload = () => imPintar(); im.onerror = () => { im.ruim = true; };
    try { im.src = 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(imSvgLimpo(s)); } catch { im.ruim = true; }
    IM.svgs.set(s, im); if (IM.svgs.size > 60) IM.svgs.delete(IM.svgs.keys().next().value);
  }
  return im.complete && !im.ruim && im.naturalWidth ? im : null;
}
function imFonte(c, tam = c.tam) { return `${c.italico ? 'italic ' : ''}${c.negrito ? '700 ' : '400 '}${tam}px "${c.fonte}", "Segoe UI", sans-serif`; }
// quebra o texto na largura da caixa (respeitando as quebras de linha digitadas); a altura da camada sai daqui
function imLinhas(g, c) {
  g.font = imFonte(c); if ('letterSpacing' in g) g.letterSpacing = (c.espaco || 0) + 'px';
  const pad = c.caixa ? c.tam * 0.4 : 0, max = Math.max(10, c.w - 2 * pad);
  const txt = c.maiusc ? String(c.texto).toLocaleUpperCase('pt-BR') : String(c.texto);
  const out = [];
  for (const par of txt.split('\n')) {
    const ws = par.split(/ +/); let a = '';
    if (!par) { out.push(''); continue; }
    for (const w of ws) {
      const t = a ? a + ' ' + w : w;
      if (a && g.measureText(t).width > max) { out.push(a); a = w; } else a = t;
    }
    out.push(a);
  }
  c.h = Math.max(c.tam * 0.6, out.length * c.tam * (c.linha || 1.15) + 2 * pad);
  return { linhas: out, pad };
}
function imCaminhoRet(g, x, y, w, h, r) {
  r = Math.max(0, Math.min(r || 0, w / 2, h / 2));
  g.beginPath(); if (g.roundRect) g.roundRect(x, y, w, h, r); else g.rect(x, y, w, h);
}
function imSombra(g, c, k) { if (c.sombra > 0) { g.shadowColor = 'rgba(0,0,0,.5)'; g.shadowBlur = c.sombra * k; g.shadowOffsetX = g.shadowOffsetY = c.sombra * k / 3; } }
function imSemSombra(g) { g.shadowColor = 'transparent'; g.shadowBlur = 0; g.shadowOffsetX = g.shadowOffsetY = 0; }
function imDesenharCamada(g, c, k) {
  if (c.tipo === 'texto') {
    const { linhas, pad } = imLinhas(g, c); const w = c.w, h = c.h, lh = c.tam * (c.linha || 1.15);
    if (c.caixa) { g.save(); g.globalAlpha *= c.opCaixa ?? 0.5; imSombra(g, c, k); g.fillStyle = c.corCaixa || '#000'; imCaminhoRet(g, -w / 2, -h / 2, w, h, c.raio ?? 18); g.fill(); g.restore(); }
    g.font = imFonte(c); if ('letterSpacing' in g) g.letterSpacing = (c.espaco || 0) + 'px';
    g.textAlign = c.alinh || 'center'; g.textBaseline = 'middle'; g.lineJoin = 'round';
    const x = c.alinh === 'left' ? -w / 2 + pad : c.alinh === 'right' ? w / 2 - pad : 0;
    linhas.forEach((l, i) => {
      const y = -h / 2 + pad + lh * (i + 0.5);
      if (c.borda > 0) { g.save(); if (!c.caixa) imSombra(g, c, k); g.strokeStyle = c.contorno || '#000'; g.lineWidth = c.borda * 2; g.strokeText(l, x, y); g.restore(); }
      g.save(); if (!c.caixa && !(c.borda > 0)) imSombra(g, c, k); g.fillStyle = c.cor || '#fff'; g.fillText(l, x, y); g.restore();
    });
  } else if (c.tipo === 'imagem') {
    const im = imFoto(c.foto), w = c.w, h = c.h;
    g.save(); imSombra(g, c, k);
    imCaminhoRet(g, -w / 2, -h / 2, w, h, c.raio || 0);
    if (c.sombra > 0) { g.fillStyle = '#000'; g.fill(); imSemSombra(g); }
    g.clip();
    if (im) {
      // cobre a caixa (recorta o que sobra)
      const a = im.naturalWidth / im.naturalHeight; let dw = w, dh = w / a; if (dh < h) { dh = h; dw = h * a; }
      if (c.espelhar) g.scale(-1, 1);
      g.drawImage(im, -dw / 2 + (c.ox || 0) * (dw - w), -dh / 2 + (c.oy || 0) * (dh - h), dw, dh);
    } else { g.fillStyle = '#7a6f99'; g.fillRect(-w / 2, -h / 2, w, h); }
    g.restore();
    if (c.borda > 0) { g.save(); g.strokeStyle = c.contorno || '#fff'; g.lineWidth = c.borda; imCaminhoRet(g, -w / 2, -h / 2, w, h, c.raio || 0); g.stroke(); g.restore(); }
  } else if (c.tipo === 'svg') {
    const im = imSvg(c.svg), w = c.w, h = c.h;
    g.save(); imSombra(g, c, k); if (c.espelhar) g.scale(-1, 1);
    if (im) g.drawImage(im, -w / 2, -h / 2, w, h); else { g.strokeStyle = '#7a6f99'; g.setLineDash([10, 8]); g.strokeRect(-w / 2, -h / 2, w, h); }
    g.restore();
  } else if (c.tipo === 'forma') {
    const w = c.w, h = c.h; g.save(); imSombra(g, c, k); g.fillStyle = c.cor || '#b48cff';
    if (c.forma === 'elipse') { g.beginPath(); g.ellipse(0, 0, w / 2, h / 2, 0, 0, Math.PI * 2); }
    else imCaminhoRet(g, -w / 2, -h / 2, w, h, c.forma === 'linha' ? h / 2 : c.raio || 0);
    g.fill(); g.restore();
    if (c.borda > 0 && c.forma !== 'linha') { g.save(); g.strokeStyle = c.contorno || '#fff'; g.lineWidth = c.borda; g.stroke(); g.restore(); }
  }
}
function imDesenhar(g, d, k) {
  g.save(); g.scale(k, k);
  const f = d.fundo;
  if (f.tipo === 'grad') {
    const a = (f.ang ?? 135) * Math.PI / 180, r = Math.hypot(d.W, d.H) / 2, cx = d.W / 2, cy = d.H / 2;
    const gr = g.createLinearGradient(cx - Math.sin(a) * r, cy + Math.cos(a) * r, cx + Math.sin(a) * r, cy - Math.cos(a) * r);
    gr.addColorStop(0, f.cor); gr.addColorStop(1, f.cor2); g.fillStyle = gr;
  } else g.fillStyle = f.cor || '#fff';
  g.fillRect(0, 0, d.W, d.H);
  for (const c of d.camadas) {
    if (c.oculto) continue;
    g.save(); g.translate(c.x, c.y); g.rotate((c.rot || 0) * Math.PI / 180); g.globalAlpha = c.opac ?? 1;
    imDesenharCamada(g, c, 1); g.restore();
  }
  g.restore();
}
// tela: a arte reduzida para caber, mais a seleção e as guias
function imTela() {
  if (!IM.doc) return;
  const area = $('#imArea'), cv = $('#imCanvas'), dpr = devicePixelRatio || 1;
  const aw = Math.max(100, area.clientWidth - 30), ah = Math.max(100, area.clientHeight - 30);
  IM.s = Math.min(aw / IM.doc.W, ah / IM.doc.H);
  cv.style.width = Math.round(IM.doc.W * IM.s) + 'px'; cv.style.height = Math.round(IM.doc.H * IM.s) + 'px';
  cv.width = Math.round(IM.doc.W * IM.s * dpr); cv.height = Math.round(IM.doc.H * IM.s * dpr);
  $('#imZoom').textContent = Math.round(IM.s * 100) + '%';
  imPintar();
}
const IM_ALCAS = [[-1, -1], [0, -1], [1, -1], [1, 0], [1, 1], [0, 1], [-1, 1], [-1, 0]];
function imPintar() {
  if (!IM.doc) return;
  const cv = $('#imCanvas'), g = cv.getContext('2d'), dpr = devicePixelRatio || 1, k = IM.s * dpr;
  g.setTransform(1, 0, 0, 1, 0, 0); g.clearRect(0, 0, cv.width, cv.height);
  imDesenhar(g, IM.doc, k);
  // guias de alinhamento
  g.save(); g.scale(k, k); g.strokeStyle = '#ff3bd4'; g.lineWidth = 1.5 / IM.s; g.setLineDash([8 / IM.s, 6 / IM.s]);
  for (const gu of IM.guias) { g.beginPath(); if (gu.x != null) { g.moveTo(gu.x, 0); g.lineTo(gu.x, IM.doc.H); } else { g.moveTo(0, gu.y); g.lineTo(IM.doc.W, gu.y); } g.stroke(); }
  g.restore();
  const c = imSel(); if (!c || c.oculto) return;
  g.save(); g.scale(k, k); g.translate(c.x, c.y); g.rotate((c.rot || 0) * Math.PI / 180);
  const px = 1 / IM.s, w = c.w, h = c.h;
  g.strokeStyle = c.travado ? '#ff9b3b' : '#7c4dff'; g.lineWidth = 2 * px; g.strokeRect(-w / 2, -h / 2, w, h);
  if (!c.travado) {
    for (const [hx, hy] of IM_ALCAS) {
      if (c.tipo === 'texto' && hx === 0) continue;   // texto: a altura sai do texto
      g.fillStyle = '#fff'; g.strokeStyle = '#7c4dff'; g.lineWidth = 2 * px;
      g.beginPath(); g.arc(hx * w / 2, hy * h / 2, 6 * px, 0, Math.PI * 2); g.fill(); g.stroke();
    }
    g.beginPath(); g.moveTo(0, -h / 2); g.lineTo(0, -h / 2 - 28 * px); g.stroke();
    g.fillStyle = '#7c4dff'; g.beginPath(); g.arc(0, -h / 2 - 28 * px, 7 * px, 0, Math.PI * 2); g.fill();
  }
  g.restore();
}

// ------------------------------------------------------------------ mexer com o mouse
function imPonto(e) { const r = $('#imCanvas').getBoundingClientRect(); return { x: (e.clientX - r.left) / IM.s, y: (e.clientY - r.top) / IM.s }; }
function imLocal(c, p) { const a = -(c.rot || 0) * Math.PI / 180, dx = p.x - c.x, dy = p.y - c.y; return { x: dx * Math.cos(a) - dy * Math.sin(a), y: dx * Math.sin(a) + dy * Math.cos(a) }; }
function imAcharEm(p) {
  for (let i = IM.doc.camadas.length - 1; i >= 0; i--) {
    const c = IM.doc.camadas[i]; if (c.oculto) continue;
    const l = imLocal(c, p); if (Math.abs(l.x) <= c.w / 2 + 2 && Math.abs(l.y) <= c.h / 2 + 2) return c;
  }
  return null;
}
function imAlca(c, p) {
  if (!c || c.travado || c.oculto) return null;
  const l = imLocal(c, p), r = 11 / IM.s;
  if (Math.hypot(l.x, l.y + c.h / 2 + 28 / IM.s) <= r) return 'girar';
  for (const [hx, hy] of IM_ALCAS) { if (c.tipo === 'texto' && hx === 0) continue; if (Math.hypot(l.x - hx * c.w / 2, l.y - hy * c.h / 2) <= r) return [hx, hy]; }
  return null;
}
function imPointer(e) {
  if (!IM.doc || e.button !== 0) return;
  const p = imPonto(e); let c = imSel(); const alca = imAlca(c, p);
  if (!alca) { c = imAcharEm(p); IM.sel = c?.id || null; imTudo(); }
  if (!c || c.travado) return;
  e.preventDefault(); $('#imCanvas').setPointerCapture(e.pointerId);
  IM.arr = { modo: alca === 'girar' ? 'girar' : alca ? 'redim' : 'mover', alca, p0: p, o: JSON.parse(JSON.stringify(c)), antes: JSON.stringify(IM.doc) };
}
function imMover(e) {
  const cv = $('#imCanvas');
  if (!IM.arr) { if (IM.doc) { const p = imPonto(e), a = imAlca(imSel(), p); cv.style.cursor = a === 'girar' ? 'grab' : a ? (a[0] * a[1] > 0 ? 'nwse-resize' : a[0] * a[1] < 0 ? 'nesw-resize' : a[0] ? 'ew-resize' : 'ns-resize') : imAcharEm(p) ? 'move' : 'default'; } return; }
  const A = IM.arr, c = imSel(), o = A.o, p = imPonto(e); if (!c) return;
  IM.guias = [];
  if (A.modo === 'mover') {
    let x = o.x + p.x - A.p0.x, y = o.y + p.y - A.p0.y;
    if (!e.altKey) {
      // gruda no centro e nas bordas da arte (e nos centros das outras camadas)
      const tol = 8 / IM.s, W = IM.doc.W, H = IM.doc.H, bw = c.w / 2, bh = c.h / 2;
      const xs = [[W / 2, 0], [bw, -1], [W - bw, 1]], ys = [[H / 2, 0], [bh, -1], [H - bh, 1]];
      for (const o2 of IM.doc.camadas) if (o2.id !== c.id && !o2.oculto) { xs.push([o2.x, 2]); ys.push([o2.y, 2]); }
      for (const [v, t] of xs) if (Math.abs(x - v) < tol) { x = v; IM.guias.push({ x: t === -1 ? 0 : t === 1 ? W : v }); break; }
      for (const [v, t] of ys) if (Math.abs(y - v) < tol) { y = v; IM.guias.push({ y: t === -1 ? 0 : t === 1 ? H : v }); break; }
    }
    c.x = Math.round(x); c.y = Math.round(y);
  } else if (A.modo === 'girar') {
    let ang = Math.atan2(p.y - c.y, p.x - c.x) * 180 / Math.PI + 90;
    ang = ((ang + 540) % 360) - 180;
    if (e.shiftKey) ang = Math.round(ang / 15) * 15; else for (const s of [-180, -90, 0, 90, 180]) if (Math.abs(ang - s) < 3) ang = s;
    c.rot = Math.round(ang * 10) / 10;
  } else {
    const [hx, hy] = A.alca, a = (o.rot || 0) * Math.PI / 180;
    const dX = p.x - A.p0.x, dY = p.y - A.p0.y, lx = dX * Math.cos(-a) - dY * Math.sin(-a), ly = dX * Math.sin(-a) + dY * Math.cos(-a);
    let w = Math.max(12, o.w + hx * lx), h = Math.max(12, o.h + hy * ly);
    const canto = hx && hy, manter = canto && (c.tipo !== 'forma' || !e.shiftKey) || (c.tipo === 'forma' && e.shiftKey && canto);
    if (c.tipo === 'texto') {
      if (canto) { const kk = Math.max(0.05, w / o.w); c.tam = Math.max(6, Math.round(o.tam * kk)); w = o.w * kk; c.borda = o.borda ? Math.round(o.borda * kk * 10) / 10 : o.borda; }
      c.w = Math.round(w); imLinhas($('#imCanvas').getContext('2d'), c); h = c.h;
      const dw = c.w - o.w, dh = canto ? h - o.h : 0;
      c.x = Math.round(o.x + (dw / 2 * hx) * Math.cos(a) - (dh / 2 * hy) * Math.sin(a)); c.y = Math.round(o.y + (dw / 2 * hx) * Math.sin(a) + (dh / 2 * hy) * Math.cos(a));
    } else {
      if (manter && canto) { const kk = Math.max(w / o.w, h / o.h); w = o.w * kk; h = o.h * kk; }
      if (!hx) w = o.w; if (!hy) h = o.h;
      c.w = Math.round(w); c.h = Math.round(h);
      const dw = (c.w - o.w) / 2 * hx, dh = (c.h - o.h) / 2 * hy;
      c.x = Math.round(o.x + dw * Math.cos(a) - dh * Math.sin(a)); c.y = Math.round(o.y + dw * Math.sin(a) + dh * Math.cos(a));
    }
  }
  imPintar(); imPropsValores();
}
function imSoltar() {
  if (!IM.arr) return;
  const A = IM.arr; IM.arr = null; IM.guias = [];
  if (JSON.stringify(IM.doc) !== A.antes) { IM.desf.push(A.antes); IM.ref = []; imSalvar(); }
  imTudo();
}

// ------------------------------------------------------------------ pôr coisas
function imPor(c) {
  imMudar(() => {
    c.id = imId(); c.rot = c.rot || 0; c.opac = c.opac ?? 1; c.sombra = c.sombra || 0;
    if (c.x == null) { c.x = IM.doc.W / 2; c.y = IM.doc.H / 2; }
    IM.doc.camadas.push(c); IM.sel = c.id;
  });
}
function imPorTexto(titulo) {
  const W = IM.doc.W, base = Math.min(W, IM.doc.H);
  imPor({ tipo: 'texto', nome: titulo ? 'Título' : 'Texto', texto: titulo ? 'Seu título' : 'Escreva aqui o seu texto', fonte: titulo ? 'Segoe UI Black' : 'Segoe UI', tam: Math.round(base * (titulo ? 0.09 : 0.05)), negrito: true, italico: false,
    cor: IM.doc.fundo.tipo === 'cor' && /^#(f|e|d)/i.test(IM.doc.fundo.cor) ? '#222222' : '#ffffff', contorno: '#000000', borda: 0, alinh: 'center', linha: 1.15, espaco: 0, maiusc: false,
    caixa: false, corCaixa: '#000000', opCaixa: 0.55, raio: 18, w: Math.round(W * 0.8), h: 100 });
  setTimeout(() => { const t = $('#imTxt'); if (t) { t.focus(); t.select(); } }, 30);
}
function imPorForma(forma) {
  const b = Math.min(IM.doc.W, IM.doc.H);
  imPor({ tipo: 'forma', nome: { ret: 'Retângulo', elipse: 'Círculo', linha: 'Linha' }[forma], forma, cor: forma === 'linha' ? '#222222' : '#b48cff', contorno: '#ffffff', borda: 0, raio: forma === 'ret' ? Math.round(b * 0.02) : 0,
    w: Math.round(b * (forma === 'linha' ? 0.5 : 0.35)), h: Math.round(forma === 'linha' ? Math.max(4, b * 0.006) : b * 0.35) });
}
function imPorFoto(id, onde) {
  const f = IM.fotos.get(id); if (!f) return;
  const colocar = im => {
    const a = im ? im.naturalWidth / im.naturalHeight : 1, W = IM.doc.W, H = IM.doc.H;
    let w = W * 0.6, h = w / a; if (h > H * 0.6) { h = H * 0.6; w = h * a; }
    imPor({ tipo: 'imagem', nome: (f.nome || 'Foto').replace(/\.[^.]+$/, ''), foto: id, w: Math.round(w), h: Math.round(h), raio: 0, borda: 0, contorno: '#ffffff', espelhar: false, x: onde?.x, y: onde?.y });
  };
  const im = imFoto(id); if (im) return colocar(im);
  const t = new Image(); t.onload = () => { IM.imgs.set(id, t); colocar(t); }; t.onerror = () => colocar(null); t.src = f.url;
}
function imOrdem(id, para) {
  imMudar(() => {
    const l = IM.doc.camadas, i = l.findIndex(c => c.id === id); if (i < 0) return; const [c] = l.splice(i, 1);
    const j = para === 'frente' ? l.length : para === 'tras' ? 0 : para === 'acima' ? Math.min(l.length, i + 1) : Math.max(0, i - 1);
    l.splice(j, 0, c);
  });
}
function imDuplicar() { const c = imSel(); if (!c) return; const n = JSON.parse(JSON.stringify(c)); n.x += 30; n.y += 30; n.nome += ' (cópia)'; imPor(n); }
function imApagar() { if (!IM.sel) return; imMudar(() => { IM.doc.camadas = IM.doc.camadas.filter(c => c.id !== IM.sel); IM.sel = null; }); }
function imTamanho(W, H) {
  W = Math.max(64, Math.min(8000, Math.round(W))); H = Math.max(64, Math.min(8000, Math.round(H)));
  if (W === IM.doc.W && H === IM.doc.H) return;
  imMudar(() => {
    // as camadas acompanham: posição na mesma proporção, tamanho pela menor mudança
    const kx = W / IM.doc.W, ky = H / IM.doc.H, k = Math.min(kx, ky);
    for (const c of IM.doc.camadas) { c.x = Math.round(c.x * kx); c.y = Math.round(c.y * ky); c.w = Math.round(c.w * k); c.h = Math.round(c.h * k); if (c.tam) c.tam = Math.max(6, Math.round(c.tam * k)); if (c.borda) c.borda = Math.round(c.borda * k * 10) / 10; if (c.sombra) c.sombra = Math.round(c.sombra * k); if (c.raio) c.raio = Math.round(c.raio * k); }
    IM.doc.W = W; IM.doc.H = H;
  });
  imTela();
}

// ------------------------------------------------------------------ painéis
function imDesenharEsq() {
  $('#imTam').innerHTML = '<option value="">📐 Mudar o tamanho…</option>' + IM_TAMANHOS.map(([k, n]) => `<option value="${k}">${n}</option>`).join('');
  $('#imFotos').innerHTML = [...IM.fotos.values()].map(f => `<div class="im-foto" data-foto="${esc(f.id)}" draggable="true" title="${esc(f.nome)}\nClique: põe na arte · arraste para a arte">
      <img src="${esc(f.url)}" alt="" loading="lazy"><button class="peq x" data-esquecer="${esc(f.id)}" title="Tirar da lista (vai para a Lixeira)">×</button></div>`).join('')
    || '<p class="dica">Nenhuma foto ainda. Use ➕ Fotos… ou arraste arquivos do Explorer para a arte.</p>';
  $$('#imFotos [data-foto]').forEach(d => {
    d.onclick = e => { if (e.target.closest('[data-esquecer]')) return; imPorFoto(d.dataset.foto); };
    d.ondragstart = e => { e.dataTransfer.setData('text/plain', 'imf:' + d.dataset.foto); e.dataTransfer.effectAllowed = 'copy'; };
  });
  $$('#imFotos [data-esquecer]').forEach(b => b.onclick = e => { e.stopPropagation(); if (confirm('Tirar esta foto da lista? (o arquivo copiado vai para a Lixeira; as artes que usam ficam sem ela)')) enviar({ tipo: 'imgEsquecer', id: b.dataset.esquecer }); });
  $('#imRecursos').innerHTML = IM.recursos.map(r => `<button class="im-rec" data-rec="${r.i}" title="${esc(r.nome)}">${r.url ? `<img src="${esc(r.url)}" alt="" loading="lazy">` : '🛡'}<span>${esc(r.nome)}</span></button>`).join('') || '<p class="dica">Nenhum bonequinho criado ainda.</p>';
  $$('#imRecursos [data-rec]').forEach(b => b.onclick = () => enviar({ tipo: 'imgRecurso', i: +b.dataset.rec }));
}
function imDesenharCamadas() {
  const l = [...IM.doc.camadas].reverse();
  $('#imCamadas').innerHTML = l.map(c => `<div class="im-cam${c.id === IM.sel ? ' sel' : ''}" data-cam="${c.id}">
      <span class="ic">${c.tipo === 'texto' ? '🔤' : c.tipo === 'imagem' ? '🖼' : c.tipo === 'svg' ? '✏️' : c.forma === 'elipse' ? '◯' : c.forma === 'linha' ? '─' : '▭'}</span>
      <span class="nm" title="${esc(c.tipo === 'texto' ? c.texto : c.nome)}">${esc(c.tipo === 'texto' ? (c.texto || '').split('\n')[0].slice(0, 40) || c.nome : c.nome)}</span>
      <button class="peq" data-cver="${c.id}" title="Mostrar / esconder">${c.oculto ? '🚫' : '👁'}</button>
      <button class="peq" data-ctrava="${c.id}" title="Travar (não mexe sem querer)">${c.travado ? '🔒' : '🔓'}</button>
      <button class="peq" data-csobe="${c.id}" title="Para cima (na frente)">▲</button><button class="peq" data-cdesce="${c.id}" title="Para baixo (atrás)">▼</button></div>`).join('')
    || '<p class="dica">A arte está vazia: comece por um modelo ou pelos botões à esquerda.</p>';
  $$('#imCamadas [data-cam]').forEach(d => d.onclick = e => { if (e.target.closest('button')) return; IM.sel = d.dataset.cam; imTudo(); });
  $$('#imCamadas [data-cver]').forEach(b => b.onclick = () => imMudar(() => { const c = imCamada(b.dataset.cver); c.oculto = !c.oculto; }));
  $$('#imCamadas [data-ctrava]').forEach(b => b.onclick = () => imMudar(() => { const c = imCamada(b.dataset.ctrava); c.travado = !c.travado; }));
  $$('#imCamadas [data-csobe]').forEach(b => b.onclick = () => imOrdem(b.dataset.csobe, 'acima'));
  $$('#imCamadas [data-cdesce]').forEach(b => b.onclick = () => imOrdem(b.dataset.cdesce, 'abaixo'));
}
// campos do painel: [chave, rótulo, tipo, min, max, passo]
function imCampo(c, k, rot, tipo, min, max, passo, fmt) {
  const v = c[k];
  if (tipo === 'cor') return `<label class="ed-campo"><span>${rot}</span><input type="color" data-k="${k}" value="${esc(v || '#000000')}" style="grid-column:span 2;min-height:28px;padding:0 2px"></label>`;
  if (tipo === 'sim') return `<label class="dica" style="display:inline-flex;gap:5px;align-items:center;margin:3px 10px 3px 0"><input type="checkbox" data-k="${k}" style="width:auto;min-height:0"${v ? ' checked' : ''}> ${rot}</label>`;
  if (tipo === 'sel') return `<label class="ed-campo"><span>${rot}</span><select data-k="${k}" style="grid-column:span 2;min-height:28px;padding:2px 4px">${min.map(([a, b]) => `<option value="${esc(a)}"${String(v) === String(a) ? ' selected' : ''}>${esc(b)}</option>`).join('')}</select></label>`;
  return `<label class="ed-campo"><span>${rot}</span><input type="range" data-k="${k}" min="${min}" max="${max}" step="${passo}" value="${v ?? 0}"><output data-o="${k}">${fmt ? fmt(v) : Math.round((v ?? 0) * 100) / 100}</output></label>`;
}
const imPc = v => Math.round((v ?? 1) * 100) + '%';
function imPainel() {
  const box = $('#imProps'), c = imSel(), d = IM.doc, b = Math.min(d.W, d.H);
  if (!c) {
    const f = d.fundo;
    box.innerHTML = `<div class="rot">Fundo da arte · ${d.W}×${d.H}</div>
      ${imCampo(f, 'tipo', 'Tipo', 'sel', [['cor', 'Cor lisa'], ['grad', 'Degradê']])}
      ${imCampo(f, 'cor', f.tipo === 'grad' ? 'Cor 1' : 'Cor', 'cor')}
      ${f.tipo === 'grad' ? imCampo(f, 'cor2', 'Cor 2', 'cor') + imCampo(f, 'ang', 'Direção', 'num', 0, 360, 5, v => Math.round(v) + '°') : ''}
      <p class="dica" style="margin-top:8px">Clique numa coisa da arte para mexer nela. Arraste para mover; as bolinhas mudam o tamanho e a de cima gira (Shift: de 15 em 15°). Alt: solta sem grudar nas guias.</p>`;
    imLigarCampos(box, f, true); return;
  }
  let h = `<div class="rot">${c.tipo === 'texto' ? '🔤 Texto' : c.tipo === 'imagem' ? '🖼 Foto' : c.tipo === 'svg' ? '✏️ Desenho' : '▭ Forma'} <span class="linha" style="gap:4px">
      <button class="peq" id="imDup" title="Duplicar — Ctrl+D">⧉</button><button class="peq" id="imApagarBtn" title="Apagar — Delete">🗑</button></span></div>`;
  if (c.tipo === 'texto') {
    h += `<textarea id="imTxt" rows="3" style="width:100%;resize:vertical;font-size:15px">${esc(c.texto)}</textarea>
      <label class="ed-campo"><span>Estilo</span><select id="imEstilo" style="grid-column:span 2;min-height:28px;padding:2px 4px"><option value="">— aplicar um estilo pronto —</option>${Object.entries(ED_ESTILOS).map(([k, e]) => `<option value="${k}">${esc(e.nome)}</option>`).join('')}</select></label>
      ${imCampo(c, 'fonte', 'Fonte', 'sel', IM_FONTES.map(x => [x, x]))}
      ${imCampo(c, 'tam', 'Tamanho', 'num', 8, Math.round(b * 0.4), 1, v => v + ' px')}
      ${imCampo(c, 'cor', 'Cor', 'cor')}
      <div>${imCampo(c, 'negrito', 'Negrito', 'sim')}${imCampo(c, 'italico', 'Itálico', 'sim')}${imCampo(c, 'maiusc', 'MAIÚSCULAS', 'sim')}</div>
      ${imCampo(c, 'alinh', 'Alinhar', 'sel', [['center', 'Centro'], ['left', 'Esquerda'], ['right', 'Direita']])}
      ${imCampo(c, 'linha', 'Entrelinha', 'num', 0.7, 2.5, 0.05)}
      ${imCampo(c, 'espaco', 'Espaçamento', 'num', -5, 40, 0.5, v => v + ' px')}
      ${imCampo(c, 'borda', 'Contorno', 'num', 0, Math.round(b * 0.02), 0.5, v => v + ' px')}${c.borda > 0 ? imCampo(c, 'contorno', 'Cor do contorno', 'cor') : ''}
      <div>${imCampo(c, 'caixa', 'Caixa atrás do texto', 'sim')}</div>
      ${c.caixa ? imCampo(c, 'corCaixa', 'Cor da caixa', 'cor') + imCampo(c, 'opCaixa', 'Caixa: opacidade', 'num', 0.05, 1, 0.05, imPc) + imCampo(c, 'raio', 'Cantos', 'num', 0, Math.round(b * 0.08), 1) : ''}`;
  } else if (c.tipo === 'imagem') {
    h += `${imCampo(c, 'raio', 'Cantos', 'num', 0, Math.round(Math.min(c.w, c.h) / 2), 1, v => v + ' px')}
      ${imCampo(c, 'borda', 'Moldura', 'num', 0, Math.round(b * 0.03), 1, v => v + ' px')}${c.borda > 0 ? imCampo(c, 'contorno', 'Cor da moldura', 'cor') : ''}
      ${imCampo(c, 'ox', 'Enquadrar ↔', 'num', -0.5, 0.5, 0.01)}${imCampo(c, 'oy', 'Enquadrar ↕', 'num', -0.5, 0.5, 0.01)}
      <div>${imCampo(c, 'espelhar', 'Espelhar', 'sim')}</div>
      <div class="linha" style="gap:4px;margin:4px 0"><button class="peq" id="imCirculo" title="Deixa a foto redonda">◯ Redonda</button><button class="peq" id="imOriginal" title="Volta a proporção da foto">↺ Proporção original</button><button class="peq" id="imCobrir" title="A foto cobre a arte toda (fundo)">⛶ Cobrir a arte</button></div>`;
  } else if (c.tipo === 'svg') {
    h += `<div>${imCampo(c, 'espelhar', 'Espelhar', 'sim')}</div>
      <div class="linha" style="gap:4px;margin:4px 0"><button class="peq" id="imSvgProp" title="Volta a proporção do desenho">↺ Proporção original</button><button class="peq" id="imCobrir" title="O desenho cobre a arte toda (fundo)">⛶ Cobrir a arte</button></div>
      <details style="margin:6px 0"><summary class="dica" style="cursor:pointer">&lt;/&gt; Código do desenho (SVG)</summary><textarea id="imSvgCod" rows="8" spellcheck="false" style="width:100%;font:12px Consolas,monospace;resize:vertical">${esc(c.svg)}</textarea><div id="imSvgErro" class="dica"></div></details>`;
  } else {
    h += `${imCampo(c, 'forma', 'Forma', 'sel', [['ret', 'Retângulo'], ['elipse', 'Círculo / elipse'], ['linha', 'Linha']])}
      ${imCampo(c, 'cor', 'Cor', 'cor')}
      ${c.forma === 'ret' ? imCampo(c, 'raio', 'Cantos', 'num', 0, Math.round(Math.min(c.w, c.h) / 2), 1, v => v + ' px') : ''}
      ${c.forma !== 'linha' ? imCampo(c, 'borda', 'Contorno', 'num', 0, Math.round(b * 0.03), 1, v => v + ' px') + (c.borda > 0 ? imCampo(c, 'contorno', 'Cor do contorno', 'cor') : '') : ''}`;
  }
  h += `<div class="rot" style="margin-top:10px">Geral</div>
    ${imCampo(c, 'opac', 'Opacidade', 'num', 0.05, 1, 0.05, imPc)}
    ${imCampo(c, 'sombra', 'Sombra', 'num', 0, Math.round(b * 0.05), 1, v => v + ' px')}
    ${imCampo(c, 'rot', 'Girar', 'num', -180, 180, 1, v => Math.round(v) + '°')}
    <div class="linha" style="gap:4px;flex-wrap:wrap;margin-top:6px">
      <button class="peq" data-alin="ch" title="Centralizar na horizontal">↔ Centro</button><button class="peq" data-alin="cv" title="Centralizar na vertical">↕ Meio</button>
      <button class="peq" data-ordem="frente" title="Trazer para a frente">⤒ Frente</button><button class="peq" data-ordem="tras" title="Mandar para trás">⤓ Atrás</button></div>`;
  box.innerHTML = h;
  imLigarCampos(box, c, false);
  $('#imDup').onclick = imDuplicar; $('#imApagarBtn').onclick = imApagar;
  $$('#imProps [data-alin]').forEach(bt => bt.onclick = () => imMudar(() => { if (bt.dataset.alin === 'ch') c.x = IM.doc.W / 2; else c.y = IM.doc.H / 2; }));
  $$('#imProps [data-ordem]').forEach(bt => bt.onclick = () => imOrdem(c.id, bt.dataset.ordem));
  if (c.tipo === 'texto') {
    const t = $('#imTxt');
    t.oninput = () => { if (!IM.snapCampo) IM.snapCampo = JSON.stringify(IM.doc); c.texto = t.value; imPintar(); imDesenharCamadas(); };
    t.onchange = imFecharCampo;
    $('#imEstilo').onchange = e => { const s = ED_ESTILOS[e.target.value]; if (!s) return; imMudar(() => Object.assign(c, { fonte: s.fonte, negrito: s.negrito, cor: s.cor, contorno: s.contorno, borda: s.borda, maiusc: s.maiusc, caixa: s.caixa, corCaixa: s.corCaixa || c.corCaixa, opCaixa: s.opCaixa ?? c.opCaixa, sombra: s.sombra ? Math.max(4, s.sombra * 3) : 0 })); };
  }
  if (c.tipo === 'svg') {
    $('#imSvgProp').onclick = () => imMudar(() => { c.h = Math.round(c.w / imSvgProporcao(c.svg)); });
    $('#imCobrir').onclick = () => imMudar(() => { Object.assign(c, { x: IM.doc.W / 2, y: IM.doc.H / 2, w: IM.doc.W, h: IM.doc.H, rot: 0 }); const l = IM.doc.camadas; l.splice(l.indexOf(c), 1); l.unshift(c); });
    $('#imSvgCod').onchange = e => { try { imSvgLimpo(e.target.value); imMudar(() => { c.svg = e.target.value; }); } catch (er) { $('#imSvgErro').textContent = '⚠ ' + er.message; } };
  }
  if (c.tipo === 'imagem') {
    $('#imCirculo').onclick = () => imMudar(() => { const m = Math.min(c.w, c.h); c.w = c.h = m; c.raio = m / 2; });
    $('#imOriginal').onclick = () => { const im = imFoto(c.foto); if (im) imMudar(() => { c.h = Math.round(c.w * im.naturalHeight / im.naturalWidth); }); };
    $('#imCobrir').onclick = () => imMudar(() => { Object.assign(c, { x: IM.doc.W / 2, y: IM.doc.H / 2, w: IM.doc.W, h: IM.doc.H, rot: 0, raio: 0 }); const l = IM.doc.camadas; l.splice(l.indexOf(c), 1); l.unshift(c); });
  }
}
function imLigarCampos(box, alvo, ehFundo) {
  box.querySelectorAll('[data-k]').forEach(el => {
    const k = el.dataset.k, num = el.type === 'range';
    const ler = () => el.type === 'checkbox' ? el.checked : num ? +el.value : el.value;
    if (el.tagName === 'SELECT' || el.type === 'checkbox') { el.onchange = () => imMudar(() => { alvo[k] = ler(); }); return; }
    el.oninput = () => {
      if (!IM.snapCampo) IM.snapCampo = JSON.stringify(IM.doc);
      alvo[k] = ler(); const o = box.querySelector(`output[data-o="${k}"]`);
      if (o) o.textContent = imFmt(k, alvo[k]);
      imPintar();
    };
    el.onchange = imFecharCampo;
  });
  // clicar no número: digitar o valor
  box.querySelectorAll('output[data-o]').forEach(o => o.onclick = () => {
    const k = o.dataset.o, r = box.querySelector(`input[data-k="${k}"]`); if (!r) return;
    const inp = document.createElement('input'); inp.className = 'ed-digitar'; inp.value = alvo[k] ?? 0; o.replaceWith(inp); inp.focus(); inp.select();
    let feito = false;
    const fim = ok => {
      if (feito) return; feito = true;
      const v = parseFloat(String(inp.value).replace(',', '.').replace(/[%°px ]/g, ''));
      if (ok && isFinite(v)) imMudar(() => { alvo[k] = Math.min(+r.max, Math.max(+r.min, k === 'opac' || k === 'opCaixa' ? (v > 1 ? v / 100 : v) : v)); }); else imPainel();
    };
    inp.onkeydown = e => { if (e.key === 'Enter') fim(true); else if (e.key === 'Escape') fim(false); };
    inp.onblur = () => fim(true);
  });
}
function imFmt(k, v) {
  if (k === 'opac' || k === 'opCaixa') return imPc(v); if (k === 'rot' || k === 'ang') return Math.round(v) + '°';
  if (['tam', 'borda', 'espaco', 'raio', 'sombra'].includes(k)) return v + ' px'; return Math.round(v * 100) / 100;
}
function imFecharCampo() {
  if (!IM.snapCampo) return;
  const a = IM.snapCampo; IM.snapCampo = null;
  if (a !== JSON.stringify(IM.doc)) { IM.desf.push(a); IM.ref = []; imSalvar(); }
  imTudo();
}
function imPropsValores() {
  const c = imSel(); if (!c) return;
  for (const k of ['rot', 'tam']) { const r = $(`#imProps input[data-k="${k}"]`), o = $(`#imProps output[data-o="${k}"]`); if (r) r.value = c[k]; if (o) o.textContent = imFmt(k, c[k]); }
}
function imDesenharFeitas(l) {
  $('#imFeitas').innerHTML = (l || []).map(a => `<div class="ed-feito"><span title="${esc(a.nome)}">🖼 ${esc(a.nome)}</span><span class="dica">${esc(a.quando)} · ${esc(a.tamanho || '')}</span>
    <button class="peq" data-immostrar="${esc(a.nome)}" title="Mostrar na pasta">📂</button></div>`).join('') || '<p class="dica">Nenhuma arte salva ainda.</p>';
  $$('#imFeitas [data-immostrar]').forEach(b => b.onclick = () => enviar({ tipo: 'imgMostrar', nome: b.dataset.immostrar }));
}
function imTudo() {
  if (!IM.doc) return;
  if (IM.sel && !imSel()) IM.sel = null;
  imDesenharCamadas(); imPainel(); imPintar();
  $('#imDesf').disabled = !IM.desf.length; $('#imRef').disabled = !IM.ref.length;
}

// ------------------------------------------------------------------ a arte pronta
async function imArte(formato = 'png', escala = 1, q = 0.92) {
  const fontes = [...new Set(IM.doc.camadas.filter(c => c.tipo === 'texto').map(c => imFonte(c, 40)))];
  try { await Promise.all(fontes.map(f => document.fonts.load(f))); } catch { }
  for (const c of IM.doc.camadas) if (c.tipo === 'imagem') imFoto(c.foto);
  for (const c of IM.doc.camadas) if (c.tipo === 'svg') imSvg(c.svg);
  const falta = c => !c.oculto && (c.tipo === 'imagem' ? IM.fotos.has(c.foto) && !imFoto(c.foto) : c.tipo === 'svg' ? !imSvg(c.svg) && !IM.svgs.get(c.svg)?.ruim : false);
  for (let i = 0; i < 40 && IM.doc.camadas.some(falta); i++) await new Promise(r => setTimeout(r, 100));
  const cv = document.createElement('canvas'); cv.width = Math.round(IM.doc.W * escala); cv.height = Math.round(IM.doc.H * escala);
  imDesenhar(cv.getContext('2d'), IM.doc, escala);
  return cv.toDataURL(formato === 'jpg' ? 'image/jpeg' : 'image/png', q);
}
async function imExportar(paraEdicao) {
  const fmt = $('#imFormato').value, btn = $('#imExportar');
  btn.disabled = true; $('#imEstado').textContent = '⏳ Preparando a arte…';
  try { enviar({ tipo: 'imgExportar', nome: IM.doc.nome, dados: await imArte(paraEdicao ? 'png' : fmt), edicao: !!paraEdicao }); }
  catch (e) { $('#imEstado').textContent = '⚠ ' + e.message; btn.disabled = false; }
}

// ------------------------------------------------------------------ 🎨 gerador de ilustrações (stable-diffusion.cpp no computador)
const IM_GER_ESTILOS = {
  folheto: 'liturgical illustration, flat vector art, clean shapes, soft gradients, warm glowing light, catholic art, centered composition, highly detailed',
  pintura: 'classical religious oil painting, renaissance style, dramatic chiaroscuro light, highly detailed, masterpiece',
  vitral: 'stained glass window, vivid jewel colors, black lead lines, catholic church, luminous, symmetrical',
  aquarela: 'soft watercolor illustration, pastel colors, paper texture, gentle light, delicate',
  infantil: "children's book illustration, cute, colorful, soft rounded shapes, friendly",
  foto: 'photograph, realistic, natural light, high detail, 35mm, depth of field'
};
// um empurrão para quem escreve em português (o modelo só entende inglês direito)
const IM_GER_PT = { 'coroa do advento': 'advent wreath', 'nossa senhora': 'Virgin Mary', 'menino jesus': 'baby Jesus', 'espírito santo': 'Holy Spirit dove', 'são josé': 'Saint Joseph', 'presépio': 'nativity scene manger', 'velas': 'candles', 'vela': 'candle', 'acesas': 'lit', 'acesa': 'lit', 'cruz': 'cross', 'cálice': 'chalice', 'hóstia': 'host eucharist', 'pomba': 'dove', 'estrela': 'star', 'anjos': 'angels', 'anjo': 'angel', 'pastores': 'shepherds', 'ovelhas': 'sheep', 'ovelha': 'sheep', 'cordeiro': 'lamb', 'igreja': 'church', 'altar': 'altar', 'flores': 'flowers', 'rosas': 'roses', 'trigo': 'wheat', 'uvas': 'grapes', 'pão': 'bread', 'peixes': 'fish', 'barco': 'boat', 'mar': 'sea', 'montanha': 'mountain', 'deserto': 'desert', 'rio': 'river', 'luz': 'light', 'céu': 'sky', 'noite': 'night', 'estrelada': 'starry', 'roxo': 'purple', 'roxa': 'purple', 'rosa': 'pink', 'dourado': 'golden', 'dourada': 'golden', 'branco': 'white', 'vermelho': 'red', 'verde': 'green', 'azul': 'blue', 'três': 'three', 'quatro': 'four', 'com': 'with', 'e': 'and', 'de': 'of', 'do': 'of the', 'da': 'of the', 'no': 'in the', 'na': 'in the', 'sobre': 'over', 'santo': 'saint', 'santa': 'saint', 'mãos': 'hands', 'rezando': 'praying', 'coração': 'heart', 'chamas': 'flames', 'fogo': 'fire', 'raios': 'rays', 'manjedoura': 'manger', 'reis magos': 'three wise men', 'bíblia': 'bible', 'terço': 'rosary', 'sino': 'bell', 'sinos': 'bells' };
function imGerIngles(t) {
  let s = ' ' + String(t).toLowerCase() + ' ';
  for (const [pt, en] of Object.entries(IM_GER_PT).sort((a, b) => b[0].length - a[0].length)) s = s.replace(new RegExp(`(?<=[\\s,.;])${pt}(?=[\\s,.;])`, 'g'), en);
  return s.trim();
}
IM.ger = null;   // { pid, ok, fail }
function imGerar(prompt, estilo, extra = {}) {
  return new Promise((ok, fail) => {
    if (IM.ger) return fail(new Error('já estou gerando uma ilustração; espere terminar'));
    const pid = imId(); IM.ger = { pid, ok, fail };
    const sufixo = estilo && IM_GER_ESTILOS[estilo] ? IM_GER_ESTILOS[estilo] : '';
    const texto = sufixo ? prompt + ', ' + sufixo : prompt;
    $('#imGerBarra').hidden = false; $('#imGerBarra').value = 0; $('#imGerCancelar').hidden = false; $('#imGerar').disabled = true; $('#imGerSit').textContent = '⏳ carregando o modelo…';
    enviar({ tipo: 'imgGerar', pid, prompt: texto, pt: extra.pt || '', sufixo, negativo: extra.negativo || '', largura: extra.largura || IM.doc.W, altura: extra.altura || IM.doc.H, semente: extra.semente ?? -1, passos: extra.passos || 25 });
  });
}
function imGerFim() { IM.ger = null; $('#imGerBarra').hidden = true; $('#imGerCancelar').hidden = true; $('#imGerar').disabled = !IM.gerPronto; }
function imColocarFoto(id, cobrir) {
  return new Promise(res => {
    const f = IM.fotos.get(id); const x = new Image();
    x.onload = () => {
      IM.imgs.set(id, x); const W = IM.doc.W, H = IM.doc.H, a = x.naturalWidth / x.naturalHeight;
      let w = W * 0.7, h = w / a; if (h > H * 0.7) { h = H * 0.7; w = h * a; }
      const c = cobrir ? { tipo: 'imagem', nome: 'Ilustração', foto: id, x: W / 2, y: H / 2, w: W, h: H, raio: 0, borda: 0, contorno: '#ffffff', espelhar: false }
        : { tipo: 'imagem', nome: 'Ilustração', foto: id, w: Math.round(w), h: Math.round(h), raio: 0, borda: 0, contorno: '#ffffff', espelhar: false };
      if (cobrir) {
        // fundo: atrás dos textos e desenhos, mas na frente de fundos anteriores (senão a nova ficaria escondida)
        imMudar(() => {
          const l = IM.doc.camadas, ehFundo = o => (o.tipo === 'imagem' || o.tipo === 'svg') && o.w >= W - 2 && o.h >= H - 2 && Math.abs(o.x - W / 2) < 3 && Math.abs(o.y - H / 2) < 3 && !o.rot;
          let i = 0; l.forEach((o, j) => { if (ehFundo(o)) i = j + 1; });
          c.id = imId(); c.rot = 0; c.opac = 1; c.sombra = 0; l.splice(i, 0, c); IM.sel = c.id;
        });
      } else imPor(c);
      res(c.id);
    };
    x.onerror = () => res(null); x.src = f.url;
  });
}
function imGerEstado(e, tr) {
  IM.gerPronto = !!e?.pronto;
  // 🌐 tradutor português → inglês (sem ele, vai o dicionário imGerIngles)
  if (tr) {
    $('#imTradInst').hidden = !!tr.pronto || !e?.pronto;
    $('#imTradBtn').disabled = !!tr.ocupado; $('#imTradSit').textContent = tr.estado || '';
    if (tr.ocupado) { clearTimeout(IM.tradT); IM.tradT = setTimeout(() => enviar({ tipo: 'imgGeradorEstado' }), 3000); }
  }
  $('#imGerar').disabled = !IM.gerPronto || !!IM.ger;
  if (!IM.ger) $('#imGerSit').textContent = e?.pronto ? '' : e?.programa ? '⏳ falta o modelo (ainda baixando?)' : 'gerador não instalado';
  $('#imGerar').title = e?.pronto ? 'Modelo: ' + e.modelo : 'O gerador de ilustrações não está pronto neste computador';
}
$('#imGerar').onclick = async () => {
  const t = $('#imGerTxt').value.trim(); if (!t) { $('#imGerTxt').focus(); return; }
  $('#imGerTrad').hidden = true;
  try { const r = await imGerar(imGerIngles(t), $('#imGerEstilo').value, { pt: t }); await imColocarFoto(r.id, $('#imGerFundo').checked); $('#imGerSit').textContent = '✅ pronta (semente ' + r.semente + ')'; }
  catch (e) { $('#imGerSit').textContent = '⚠ ' + e.message; }
};
$('#imGerCancelar').onclick = () => enviar({ tipo: 'imgGerarCancelar' });
$('#imTradBtn').onclick = () => { $('#imTradBtn').disabled = true; $('#imTradSit').textContent = 'começando…'; enviar({ tipo: 'imgTradutorInstalar' }); };
$('#imGerTxt').addEventListener('focus', () => { if (!IM.gerPronto) enviar({ tipo: 'imgGeradorEstado' }); });

// arquivos .svg soltos na arte viram desenho (editável); o resto vai para as fotos
function imSoltarSvg(files, onde) {
  const l = [...files].filter(f => /\.svg$/i.test(f.name)); if (!l.length || l.length !== files.length) return false;
  for (const f of l) f.text().then(s => {
    try { imSvgLimpo(s); } catch { alert(f.name + ': não parece um desenho SVG'); return; }
    const p = imSvgProporcao(s), b = Math.min(IM.doc.W, IM.doc.H) * 0.6;
    imPor({ tipo: 'svg', nome: f.name.replace(/\.svg$/i, ''), svg: s, espelhar: false, w: Math.round(p >= 1 ? b : b * p), h: Math.round(p >= 1 ? b / p : b), x: onde?.x, y: onde?.y });
  });
  return true;
}

// ------------------------------------------------------------------ 🤖 pedidos da IA (o conector; cada mudança com Ctrl+Z)
const IM_IA_NUM = { x: [-1e5, 1e5], y: [-1e5, 1e5], w: [4, 2e4], h: [2, 2e4], rot: [-360, 360], opac: [0, 1], sombra: [0, 500], tam: [4, 2000], borda: [0, 300], linha: [0.5, 4], espaco: [-20, 200], opCaixa: [0, 1], raio: [0, 1e4], ox: [-0.5, 0.5], oy: [-0.5, 0.5] };
const IM_IA_TXT = ['nome', 'texto', 'fonte', 'cor', 'contorno', 'corCaixa', 'alinh', 'forma', 'foto', 'svg'];
const IM_IA_SIM = ['negrito', 'italico', 'maiusc', 'caixa', 'espelhar', 'oculto', 'travado'];
function imIaCampos(c, k) {
  const ign = [];
  for (const [ch, v] of Object.entries(k || {})) {
    if (IM_IA_NUM[ch] && typeof v === 'number' && isFinite(v)) c[ch] = Math.min(IM_IA_NUM[ch][1], Math.max(IM_IA_NUM[ch][0], v));
    else if (IM_IA_SIM.includes(ch)) c[ch] = !!v;
    else if (IM_IA_TXT.includes(ch) && v != null) c[ch] = String(v);
    else ign.push(ch);
  }
  if (c.alinh && !['center', 'left', 'right'].includes(c.alinh)) c.alinh = 'center';
  if (c.tipo === 'forma' && !['ret', 'elipse', 'linha'].includes(c.forma)) c.forma = 'ret';
  return ign;
}
async function imIaPronto() {
  if (!imAqui()) $('header nav [data-aba="imagens"]').click();
  for (let i = 0; i < 50 && !IM.doc; i++) await new Promise(r => setTimeout(r, 100));
  if (!IM.doc) throw new Error('a aba Imagens não abriu');
}
async function imIaExecutar(nome, a) {
  await imIaPronto();
  const d = IM.doc;
  switch (nome) {
    case 'mostrar_imagens': return { resultado: 'ok' };
    case 'img_ver': {
      const ctx = $('#imCanvas').getContext('2d'); for (const c of d.camadas) if (c.tipo === 'texto') imLinhas(ctx, c);
      return { resultado: { nome: d.nome, largura: d.W, altura: d.H, fundo: d.fundo, camadas: d.camadas.map(c => c.tipo === 'svg' ? { ...c, svg: `(desenho SVG, ${(c.svg || '').length} caracteres)` } : c), selecionada: IM.sel, fotos: [...IM.fotos.values()].map(f => ({ id: f.id, nome: f.nome })) } };
    }
    case 'img_tela': { const k = Math.min(1, 1200 / Math.max(d.W, d.H)); return { imagem: await imArte('jpg', k, 0.85), resultado: `arte ${d.W}×${d.H} (retrato a ${Math.round(k * 100)}%)` }; }
    case 'img_nova': {
      imSalvar(true);
      let n = a.modelo ? imModelo(a.modelo) : imNovoDoc(Math.round(a.largura || 1080), Math.round(a.altura || 1080));
      if (!n) throw new Error('modelo desconhecido: ' + a.modelo);
      if (a.nome) n.nome = String(a.nome);
      imAbrir(n); imSalvar(true); return { resultado: { nome: n.nome, largura: n.W, altura: n.H, camadas: n.camadas.map(c => ({ id: c.id, nome: c.nome, tipo: c.tipo })) } };
    }
    case 'img_por': {
      const t = a.tipo, b = Math.min(d.W, d.H);
      if (!['texto', 'forma', 'imagem'].includes(t)) throw new Error('tipo deve ser texto, forma ou imagem');
      const base = t === 'texto' ? { tipo: t, nome: 'Texto', texto: 'Texto', fonte: 'Segoe UI', tam: Math.round(b * 0.06), negrito: true, italico: false, cor: '#ffffff', contorno: '#000000', borda: 0, alinh: 'center', linha: 1.15, espaco: 0, maiusc: false, caixa: false, corCaixa: '#000000', opCaixa: 0.55, raio: 18, w: Math.round(d.W * 0.8), h: 100 }
        : t === 'forma' ? { tipo: t, nome: 'Forma', forma: 'ret', cor: '#b48cff', contorno: '#ffffff', borda: 0, raio: 0, w: Math.round(b * 0.35), h: Math.round(b * 0.35) }
        : { tipo: t, nome: 'Foto', foto: '', raio: 0, borda: 0, contorno: '#ffffff', espelhar: false, w: Math.round(b * 0.5), h: Math.round(b * 0.5) };
      const ign = imIaCampos(base, a.campos);
      if (t === 'imagem') {
        if (!IM.fotos.has(base.foto)) throw new Error('foto não encontrada: ' + base.foto + ' (veja as fotos em img_ver ou use img_importar_fotos)');
        if (!a.campos?.h) { const im = imFoto(base.foto) || await new Promise(r => { const x = new Image(); x.onload = () => r(x); x.onerror = () => r(null); x.src = IM.fotos.get(base.foto).url; }); if (im) base.h = Math.round(base.w * im.naturalHeight / im.naturalWidth); }
      }
      if (t === 'forma' && base.forma === 'linha' && !a.campos?.h) base.h = Math.max(4, Math.round(b * 0.006));
      imPor(base); return { resultado: { camada: base.id, ...(ign.length ? { ignorados: ign } : {}) } };
    }
    case 'img_desenhar': {
      const s = imSvgLimpo(a.svg);
      const prop = imSvgProporcao(s), b = { tipo: 'svg', nome: String(a.nome || 'Desenho'), svg: String(a.svg), espelhar: false };
      if (a.cobrir) Object.assign(b, { x: d.W / 2, y: d.H / 2, w: d.W, h: d.H });
      else { b.w = Math.round(+a.w || (prop >= d.W / d.H ? d.W * 0.8 : d.H * 0.8 * prop)); b.h = Math.round(+a.h || b.w / prop); if (typeof a.x === 'number') b.x = a.x; if (typeof a.y === 'number') b.y = a.y; }
      const im = await new Promise(r => { const x = new Image(); x.onload = () => r(x); x.onerror = () => r(null); x.src = 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(s); });
      if (!im) throw new Error('o navegador não conseguiu desenhar este SVG (confira se é um SVG válido, sem imagens de fora)');
      imPor(b);
      if (a.atras) imOrdem(b.id, 'tras');
      return { resultado: { camada: b.id, w: b.w, h: b.h } };
    }
    case 'img_gerar': {
      if (!IM.gerPronto) throw new Error('o gerador de ilustrações não está pronto neste computador (programa ou modelo faltando)');
      $('#imGerTxt').value = a.prompt || '';
      const r = await imGerar(String(a.prompt || ''), a.estilo || '', { negativo: a.negativo, semente: typeof a.semente === 'number' ? a.semente : -1, passos: a.passos });
      const cam = await imColocarFoto(r.id, a.cobrir !== false);
      $('#imGerSit').textContent = '✅ pronta (semente ' + r.semente + ')';
      return { resultado: { camada: cam, foto: r.id, semente: r.semente, dica: 'confira com img_tela; para variar, gere de novo (outra semente); para refazer igual com ajuste, use a mesma semente' } };
    }
    case 'img_alterar': {
      const c = imCamada(a.camada); if (!c) throw new Error('não existe a camada ' + a.camada);
      let ign; imMudar(() => { ign = imIaCampos(c, a.campos); });
      return { resultado: 'feito' + (ign.length ? ' (ignorei: ' + ign.join(', ') + ')' : '') };
    }
    case 'img_fundo': imMudar(() => { const f = d.fundo; if (a.tipo === 'cor' || a.tipo === 'grad') f.tipo = a.tipo; if (a.cor) f.cor = String(a.cor); if (a.cor2) f.cor2 = String(a.cor2); if (typeof a.ang === 'number') f.ang = a.ang; }); return { resultado: 'feito' };
    case 'img_ordem': if (!imCamada(a.camada)) throw new Error('não existe a camada ' + a.camada); imOrdem(a.camada, a.para); return { resultado: 'feito' };
    case 'img_apagar': { const ids = new Set(a.camadas || []); const n0 = d.camadas.length; imMudar(() => { d.camadas = d.camadas.filter(c => !ids.has(c.id)); }); return { resultado: `apaguei ${n0 - IM.doc.camadas.length} camada(s)` }; }
    case 'img_tamanho': imTamanho(+a.largura, +a.altura); return { resultado: `${IM.doc.W}×${IM.doc.H}` };
    case 'img_desfazer': if (!IM.desf.length) return { resultado: 'nada para desfazer' }; imDesfazer(); return { resultado: 'desfeito' };
    case 'img_salvar': {
      const pid = imId();
      const r = await new Promise(async res => {
        IM.esperaExp = { pid, ok: res }; setTimeout(() => res({ erro: 'demorou demais para salvar' }), 60000);
        enviar({ tipo: 'imgExportar', nome: d.nome, dados: await imArte(a.para_edicao ? 'png' : (a.formato === 'jpg' ? 'jpg' : 'png')), edicao: !!a.para_edicao, pid });
      });
      if (r.erro) throw new Error(r.erro);
      return { resultado: `salva: ${r.nome} (pasta Imagens do Studio)` + (a.para_edicao ? ' e posta na Edição' : '') };
    }
  }
  throw new Error('ferramenta desconhecida: ' + nome);
}

// ------------------------------------------------------------------ botões, teclado, mensagens
$('#imImportar').onclick = () => enviar({ tipo: 'imgImportar', por: false });
$('#imNovo').onclick = () => { imSalvar(true); imAbrir(imNovoDoc(IM.doc?.W, IM.doc?.H)); imSalvar(true); };
$('#imNome').onchange = e => { const n = e.target.value.trim(); if (!n) { e.target.value = IM.doc.nome; return; } IM.doc.nome = n; imSalvar(true); };
$('#imProjetos').onchange = e => { const n = e.target.value; e.target.value = ''; if (!n || n === IM.doc.nome) return; clearTimeout(IM.salvarT); enviar({ tipo: 'imgSalvar', nome: IM.doc.nome, projeto: IM.doc }); enviar({ tipo: 'imgAbrir', nome: n }); };
$('#imTam').onchange = e => { const t = IM_TAMANHOS.find(x => x[0] === e.target.value); e.target.value = ''; if (t) imTamanho(t[2], t[3]); };
$('#imTamLivre').onclick = () => { const r = prompt('Tamanho em pixels (largura × altura):', `${IM.doc.W} x ${IM.doc.H}`); const m = r && r.match(/(\d+)\D+(\d+)/); if (m) imTamanho(+m[1], +m[2]); };
$$('[data-immodelo]').forEach(b => b.onclick = () => { const d = imModelo(b.dataset.immodelo); if (!d) return; if (IM.doc.camadas.length && !confirm('Começar uma arte nova com este modelo? (a atual fica salva)')) return; imSalvar(true); imAbrir(d); imSalvar(true); });
$('#imPorTitulo').onclick = () => imPorTexto(true);
$('#imPorTexto').onclick = () => imPorTexto(false);
$$('[data-imforma]').forEach(b => b.onclick = () => imPorForma(b.dataset.imforma));
$('#imPorFoto').onclick = () => enviar({ tipo: 'imgImportar', por: true });
$('#imDesf').onclick = imDesfazer; $('#imRef').onclick = imRefazer;
$('#imExportar').onclick = () => imExportar(false);
$('#imParaEdicao').onclick = () => imExportar(true);
$('#imPasta').onclick = () => enviar({ tipo: 'imgPasta' });
$('#imCanvas').addEventListener('pointerdown', imPointer);
$('#imCanvas').addEventListener('pointermove', imMover);
$('#imCanvas').addEventListener('pointerup', imSoltar);
$('#imCanvas').addEventListener('pointercancel', imSoltar);
$('#imCanvas').addEventListener('dblclick', () => { const t = $('#imTxt'); if (t) { t.focus(); t.select(); } });
$('#imArea').addEventListener('pointerdown', e => { if (e.target.id === 'imArea' && IM.sel) { IM.sel = null; imTudo(); } });
// soltar: foto da lista na arte; arquivos do Explorer (o programa recebe o caminho)
$('#imArea').addEventListener('dragover', e => { if (e.dataTransfer.types.includes('text/plain') || e.dataTransfer.types.includes('Files')) { e.preventDefault(); e.dataTransfer.dropEffect = 'copy'; } });
$('#imArea').addEventListener('drop', e => {
  e.preventDefault(); e.stopPropagation();
  if (e.dataTransfer.files?.length && imSoltarSvg(e.dataTransfer.files, imPonto(e))) return;
  if (e.dataTransfer.files?.length) { if (window.chrome?.webview?.postMessageWithAdditionalObjects) window.chrome.webview.postMessageWithAdditionalObjects({ tipo: 'imgSoltar' }, e.dataTransfer.files); return; }
  const d = e.dataTransfer.getData('text/plain'); if (d.startsWith('imf:')) { const p = imPonto(e); imPorFoto(d.slice(4), p); }
});
$('#imEsq').addEventListener('dragover', e => { if (e.dataTransfer.types.includes('Files')) { e.preventDefault(); e.dataTransfer.dropEffect = 'copy'; } });
$('#imEsq').addEventListener('drop', e => { if (!e.dataTransfer.files?.length) return; e.preventDefault(); e.stopPropagation(); window.chrome?.webview?.postMessageWithAdditionalObjects?.({ tipo: 'imgSoltar' }, e.dataTransfer.files); });
document.addEventListener('keydown', e => {
  if (!imAqui() || !IM.doc || e.target.closest('input,textarea,select,[contenteditable]') || document.querySelector('dialog[open]')) return;
  const k = e.key.toLowerCase(), c = imSel();
  if (e.ctrlKey && k === 'z') { e.preventDefault(); e.shiftKey ? imRefazer() : imDesfazer(); }
  else if (e.ctrlKey && k === 'y') { e.preventDefault(); imRefazer(); }
  else if (e.ctrlKey && k === 'd') { e.preventDefault(); imDuplicar(); }
  else if (e.ctrlKey && k === 'c' && c) { IM.copia = JSON.parse(JSON.stringify(c)); }
  else if (e.ctrlKey && k === 'v' && IM.copia) { e.preventDefault(); const n = JSON.parse(JSON.stringify(IM.copia)); n.x += 30; n.y += 30; IM.copia = n; imPor(JSON.parse(JSON.stringify(n))); }
  else if ((k === 'delete' || k === 'backspace') && c) { e.preventDefault(); imApagar(); }
  else if (k === 'escape') { IM.sel = null; imTudo(); }
  else if (k === 't' && !e.ctrlKey) { e.preventDefault(); imPorTexto(false); }
  else if (c && !c.travado && k.startsWith('arrow')) {
    e.preventDefault(); const p = e.shiftKey ? 10 : 1;
    if (!IM.snapCampo) IM.snapCampo = JSON.stringify(IM.doc);
    if (k === 'arrowleft') c.x -= p; if (k === 'arrowright') c.x += p; if (k === 'arrowup') c.y -= p; if (k === 'arrowdown') c.y += p;
    imPintar(); clearTimeout(IM.setaT); IM.setaT = setTimeout(imFecharCampo, 600);
  }
});
addEventListener('resize', () => { if (imAqui()) imTela(); });
$('header nav [data-aba="imagens"]').addEventListener('click', () => {
  if (!IM.iniciado) { IM.iniciado = true; enviar({ tipo: 'imgIniciar' }); }
  setTimeout(imTela, 30);
});
window.chrome?.webview?.addEventListener('message', e => {
  const m = e.data; if (!m?.tipo?.startsWith('img')) return;
  switch (m.tipo) {
    case 'imgFotos':
      IM.fotos = new Map((m.fotos || []).map(f => [f.id, f]));
      if (IM.doc) imDesenharEsq();
      if (m.fora?.length) alert('Estes arquivos não são imagens que o Studio conheça:\n' + m.fora.join('\n'));
      if (m.por && IM.doc) for (const f of m.novas || []) imPorFoto(f.id);
      break;
    case 'imgRecursos': IM.recursos = m.recursos || []; if (IM.doc) imDesenharEsq(); break;
    case 'imgFeitas': imDesenharFeitas(m.artes); break;
    case 'imgProjetos': {
      const l = m.projetos || [];
      $('#imProjetos').innerHTML = '<option value="">📂 Abrir arte…</option>' + l.map(p => `<option value="${esc(p.nome)}">${esc(p.nome)} · ${esc(p.quando)}</option>`).join('');
      if (!IM.doc) {
        const ult = localStorage.getItem('im.ultimo');
        if (ult && l.some(p => p.nome === ult)) enviar({ tipo: 'imgAbrir', nome: ult }); else { imAbrir(imModelo('frase')); imDesenharEsq(); }
      }
      break;
    }
    case 'imgProjeto': {
      let d = null; try { d = m.projeto ? JSON.parse(m.projeto) : null; } catch { }
      imAbrir(d); imDesenharEsq(); if (!d) { IM.doc.nome = m.nome || IM.doc.nome; $('#imNome').value = IM.doc.nome; }
      break;
    }
    case 'imgExportada':
      $('#imExportar').disabled = false;
      $('#imEstado').textContent = m.erro ? '⚠ Não deu para salvar: ' + m.erro : '✅ Salva: ' + m.nome;
      if (IM.esperaExp && m.pid === IM.esperaExp.pid) { IM.esperaExp.ok(m); IM.esperaExp = null; }
      break;
    case 'imgGeradorEstado': imGerEstado(m.estado, m.tradutor); break;
    case 'imgTraduzido':
      if (IM.ger?.pid === m.pid) { $('#imGerTrad').hidden = false; $('#imGerTrad').title = 'Foi para o gerador em inglês: ' + m.texto; }
      break;
    case 'imgGerando':
      if (IM.ger?.pid === m.pid && m.texto) $('#imGerSit').textContent = m.texto;
      if (IM.ger?.pid === m.pid && m.total) { $('#imGerBarra').max = m.total; $('#imGerBarra').value = m.passo; $('#imGerSit').textContent = `🎨 desenhando… ${m.passo}/${m.total}`; }
      break;
    case 'imgGerada':
      if (IM.ger?.pid === m.pid) { const g = IM.ger; imGerFim(); if (m.erro) g.fail(new Error(m.erro)); else g.ok({ id: m.id, semente: m.semente }); }
      break;
    case 'imgParaEdicao': $('#imEstado').textContent = '🎞 Mandada para a Edição'; $('header nav [data-aba="edicao"]').click(); break;
  }
});

// (15/12) o Studio abre na 🖼 Imagens (ordem das abas: Imagens, Edição, Cortes, Animação)
$('header nav [data-aba="imagens"]').click();
