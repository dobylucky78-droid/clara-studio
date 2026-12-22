'use strict';
/* Clara Studio — aba 🎞 Edição (pedido do Marcio, 14/12/2026): editor de vídeo em camadas.
   Mídias (com cópia leve feita pelo programa) → timeline com faixas (a de cima fica por cima no vídeo) → prévia no canvas → 🎬 Gerar (FFmpeg + placa de vídeo).
   Clipe: { id, faixa, midia, ini (na timeline), de (no arquivo), dur, x, y (centro, 0–1), escala (1 = cabe na tela), rot (graus),
            ce, cc, cd, cb (recorte esq/cima/dir/baixo, 0–0,45), opac (0–1), vol (0–4), mudo, fadeIn, fadeOut }
   Projeto: { nome, formato '916' | '169', faixas [{ id, tipo 'v' | 'a', nome, oculta, mudo }], clipes [], midias [ids] } — salvo sozinho. */
const ED = {
  midias: new Map(), proj: null, zoom: 60, t: 0, tocando: false, t0: 0, p0: 0, sel: new Set(), desf: [], ref: [], snap: true,
  els: new Map(), imgs: new Map(), ondas: new Map(), pend: new Set(), iniciado: false, salvarT: 0, sujo: true, arr: null, roda: null, propSnap: null
};
// largura da coluna dos nomes das faixas: ajustável arrastando a borda (fica guardada)
let ED_CAB = Math.min(360, Math.max(120, +localStorage.getItem('ed.cab') || 226));
const ED_QPS = 30;
const edId = () => Math.random().toString(36).slice(2, 10);
const edUrl = m => 'https://edicao.local/proxies/' + encodeURIComponent(m.proxy);
const edTempo = s => { s = Math.max(0, s || 0); const m = Math.floor(s / 60), r = s - m * 60; return `${m}:${r < 10 ? '0' : ''}${r.toFixed(1)}`; };
const edAqui = () => !$('section[data-aba="edicao"]').hidden;
const edTipoFaixa = m => m?.tipo === 'audio' ? 'a' : 'v';
const edFim = () => ED.proj ? Math.max(0, ...ED.proj.clipes.map(c => c.ini + c.dur)) : 0;
const edDim = () => ED.proj?.formato === '169' ? [1920, 1080] : [1080, 1920];

function edProjNovo() {
  const d = new Date(), p = n => String(n).padStart(2, '0');
  return { versao: 1, nome: `Edição ${p(d.getDate())}-${p(d.getMonth() + 1)} ${p(d.getHours())}h${p(d.getMinutes())}`, formato: '916',
    faixas: [{ id: 'v2', tipo: 'v', nome: 'Vídeo 2' }, { id: 'v1', tipo: 'v', nome: 'Vídeo 1' }, { id: 'a1', tipo: 'a', nome: 'Áudio 1' }, { id: 'a2', tipo: 'a', nome: 'Áudio 2' }],
    clipes: [], midias: [] };
}

// ------------------------------------------------------------------ desfazer / salvar
function edMudar(fn) {
  const antes = JSON.stringify(ED.proj);
  fn();
  if (JSON.stringify(ED.proj) !== antes) { ED.desf.push(antes); if (ED.desf.length > 100) ED.desf.shift(); ED.ref = []; }
  edTudo(); edSalvar();
}
function edDesfazer() { if (!ED.desf.length) return; ED.ref.push(JSON.stringify(ED.proj)); ED.proj = JSON.parse(ED.desf.pop()); ED.sel.clear(); edTudo(); edSalvar(); }
function edRefazer() { if (!ED.ref.length) return; ED.desf.push(JSON.stringify(ED.proj)); ED.proj = JSON.parse(ED.ref.pop()); ED.sel.clear(); edTudo(); edSalvar(); }
function edSalvar(lista) {
  clearTimeout(ED.salvarT);
  ED.salvarT = setTimeout(() => { enviar({ tipo: 'edSalvar', nome: ED.proj.nome, projeto: ED.proj, lista: !!lista }); localStorage.setItem('ed.ultimo', ED.proj.nome); }, lista ? 0 : 700);
}
function edAbrirProjeto(p) {
  ED.proj = p || edProjNovo(); ED.desf = []; ED.ref = []; ED.sel.clear(); ED.t = 0; edPausar();
  ED.proj.midias = ED.proj.midias || []; ED.proj.clipes = ED.proj.clipes || []; ED.proj.faixas = ED.proj.faixas?.length ? ED.proj.faixas : edProjNovo().faixas;
  $('#edNome').value = ED.proj.nome;
  $('#edFmt169').checked = ED.proj.formato === '169'; $('#edFmt916').checked = ED.proj.formato !== '169';
  edTela(); edTudo();
}

// ------------------------------------------------------------------ mídias
function edMidiaPronta(m) { return m && m.estado === '' && m.proxy; }
function edDesenharMidias() {
  const ids = ED.proj.midias.filter(id => ED.midias.has(id));
  const usadas = new Set(ED.proj.clipes.map(c => c.midia));
  $('#edMidias').innerHTML = ids.map(id => {
    const m = ED.midias.get(id), ok = edMidiaPronta(m);
    const capa = m.miniatura ? `<img src="https://edicao.local/proxies/${encodeURIComponent(m.miniatura)}" alt="">` : `<span class="ico">${m.tipo === 'audio' ? '🎵' : m.tipo === 'imagem' ? '🖼' : '🎞'}</span>`;
    const info = m.estado.startsWith('erro') ? `<span style="color:var(--vivo)">⚠ ${esc(m.estado)}</span> <button class="peq" data-reimp="${esc(id)}">tentar de novo</button>`
      : !ok ? `⏳ ${esc(m.estado || 'preparando')}` : `${m.tipo === 'imagem' ? '🖼 imagem' : (m.tipo === 'audio' ? '🎵 ' : '🎞 ') + edTempo(m.dur)}${m.existe ? '' : ' · <span title="O arquivo original não está mais lá: o vídeo sai da cópia leve (540p)">⚠ original sumiu</span>'}`;
    return `<div class="ed-m${ok ? '' : ' prep'}" draggable="${ok}" data-m="${esc(id)}" title="${esc(m.nome)}${ok ? '\nArraste para a timeline (ou duplo clique: entra na agulha)' : ''}">
      ${capa}<div class="nm">${esc(m.nome)}</div><div class="dica">${info}</div>
      ${usadas.has(id) ? '' : `<button class="peq x" data-tirar="${esc(id)}" title="Tirar do projeto (o arquivo não é apagado)">×</button>`}</div>`;
  }).join('') || '<p class="dica">Nenhuma mídia ainda. Use ➕ Mídias… ou arraste arquivos do Explorer para cá.</p>';
  $$('#edMidias [data-m]').forEach(d => {
    d.ondragstart = e => { e.dataTransfer.setData('text/plain', 'edm:' + d.dataset.m); e.dataTransfer.effectAllowed = 'copy'; };
    d.ondblclick = () => { if (edMidiaPronta(ED.midias.get(d.dataset.m))) edMudar(() => edAdicionar(d.dataset.m, null, ED.t)); };
  });
  $$('#edMidias [data-tirar]').forEach(b => b.onclick = e => { e.stopPropagation(); edMudar(() => { ED.proj.midias = ED.proj.midias.filter(x => x !== b.dataset.tirar); }); });
  $$('#edMidias [data-reimp]').forEach(b => b.onclick = e => { e.stopPropagation(); enviar({ tipo: 'edReimportar', id: b.dataset.reimp }); });
}

// põe a mídia na timeline: na faixa pedida (se servir) ou na primeira que serve; sem ini, entra no fim da faixa
function edAdicionar(mid, faixaId, ini) {
  const m = ED.midias.get(mid); if (!edMidiaPronta(m)) return null;
  const tf = edTipoFaixa(m);
  let f = ED.proj.faixas.find(x => x.id === faixaId && x.tipo === tf) || ED.proj.faixas.find(x => x.tipo === tf && !ED.proj.clipes.some(c => c.faixa === x.id && ini != null && c.ini < ini + (m.dur || 5) && c.ini + c.dur > ini))
    || ED.proj.faixas.find(x => x.tipo === tf);
  if (!f) { f = { id: tf + edId(), tipo: tf, nome: tf === 'v' ? 'Vídeo' : 'Áudio' }; tf === 'v' ? ED.proj.faixas.unshift(f) : ED.proj.faixas.push(f); }
  if (ini == null) ini = Math.max(0, ...ED.proj.clipes.filter(c => c.faixa === f.id).map(c => c.ini + c.dur));
  const c = { id: edId(), faixa: f.id, midia: mid, ini: Math.max(0, ini), de: 0, dur: m.tipo === 'imagem' ? 5 : Math.max(0.1, m.dur), x: 0.5, y: 0.5, escala: 1, rot: 0, ce: 0, cc: 0, cd: 0, cb: 0, opac: 1, vol: 1 };
  ED.proj.clipes.push(c);
  if (!ED.proj.midias.includes(mid)) ED.proj.midias.push(mid);
  ED.sel = new Set([c.id]);
  return c;
}

// ------------------------------------------------------------------ timeline
function edPassoRegua() { for (const s of [0.5, 1, 2, 5, 10, 15, 30, 60, 120, 300, 600]) if (s * ED.zoom >= 70) return s; return 1200; }
function edDesenharTimeline() {
  const z = ED.zoom, len = Math.max(60, edFim() + 30), larg = Math.ceil(len * z), passo = edPassoRegua();
  let regua = ''; for (let s = 0; s <= len; s += passo) regua += `<span class="ed-marca" style="left:${s * z}px">${edTempo(s).replace(/\.0$/, '')}</span>`;
  const linhas = ED.proj.faixas.map((f, i) => {
    const clipes = ED.proj.clipes.filter(c => c.faixa === f.id).map(c => {
      if (edEhTexto(c)) return `<div class="ed-clipe t${ED.sel.has(c.id) ? ' sel' : ''}" data-clipe="${c.id}" style="left:${c.ini * z}px;width:${Math.max(4, c.dur * z)}px" title="${esc(c.texto)}"><span class="ed-al e"></span><span class="cn">${esc(c.texto)}</span><span class="ed-al d"></span></div>`;
      const m = ED.midias.get(c.midia), cls = m?.tipo === 'audio' ? ' a' : m?.tipo === 'imagem' ? ' i' : '';
      const fundo = m?.miniatura && m.tipo !== 'audio' ? `background-image:url('https://edicao.local/proxies/${encodeURIComponent(m.miniatura)}')` : '';
      return `<div class="ed-clipe${cls}${ED.sel.has(c.id) ? ' sel' : ''}${c.mudo ? ' mudo' : ''}" data-clipe="${c.id}" style="left:${c.ini * z}px;width:${Math.max(4, c.dur * z)}px;${fundo}">
        <span class="ed-al e"></span>${c.tr?.d && edAnterior(c) ? `<span class="ed-trm${c.tr.tipo === 'preto' ? ' preto' : ''}" style="width:${Math.max(10, c.tr.d * z)}px" title="Transição: ${ED_TR[c.tr.tipo] || ''} · ${c.tr.d.toFixed(1)} s"></span>` : ''}${m?.temAudio ? '<canvas></canvas>' : ''}<span class="cn">${c.mudo ? '🔇 ' : ''}${esc(m?.nome || '(mídia sumiu)')}</span><span class="ed-al d"></span></div>`;
    }).join('');
    return `<div class="ed-linha${f.oculta ? ' ed-oculta' : ''}" data-faixa="${f.id}"><div class="ed-cab">
        <b title="${f.tipo === 'v' ? 'Faixa de vídeo e imagem: a de cima fica por cima no vídeo' : f.tipo === 't' ? 'Faixa de texto e legenda: fica por cima do vídeo' : 'Faixa de áudio'}">${f.tipo === 'v' ? '🎞' : f.tipo === 't' ? '🔤' : '🎵'} ${esc(f.nome)}</b>
        <span style="margin-left:auto"></span>
        ${f.tipo !== 'a' ? `<button data-ocultar="${f.id}" title="${f.oculta ? 'Mostrar a faixa' : 'Esconder a faixa (não entra no vídeo)'}">${f.oculta ? '🙈' : '👁'}</button>` : ''}
        ${f.tipo !== 't' ? `<button data-somf="${f.id}" class="${edSomAtivo(f) ? 'on' : ''}" title="Som da faixa: tirar ruído, gate, equalizador, nivelar, abaixar quando há voz">🎚</button>` : ''}
        ${f.tipo !== 't' ? `<button data-mudo="${f.id}" title="${f.mudo ? 'Ligar o som da faixa' : 'Tirar o som da faixa'}">${f.mudo ? '🔇' : '🔊'}</button>` : ''}
        ${i > 0 ? `<button data-subir="${f.id}" title="Subir a faixa">▲</button>` : ''}
        <button data-tirarf="${f.id}" title="Tirar a faixa (só se estiver vazia)">×</button><span class="ed-cab-al" title="Arraste para alargar ou estreitar"></span></div>
      <div class="ed-pista" data-pista="${f.id}" style="width:${larg}px">${clipes}</div></div>`;
  }).join('');
  $('#edTl').style.setProperty('--edcab', ED_CAB + 'px');
  $('#edTl').innerHTML = `<div class="ed-tl-in" style="width:${ED_CAB + larg}px"><div class="ed-linha ed-regua"><div class="ed-cab dica">${passo < 1 ? '½ s' : ''}<span class="ed-cab-al" title="Arraste para alargar ou estreitar"></span></div><div class="ed-pista" id="edRegua" style="width:${larg}px">${regua}</div></div>${linhas}<div class="ed-agulha" id="edAgulha"></div></div>`;
  $$('#edTl .ed-clipe canvas').forEach(cv => edOnda(cv, cv.closest('[data-clipe]').dataset.clipe));
  $$('#edTl [data-ocultar]').forEach(b => b.onclick = () => edMudar(() => { const f = edFaixa(b.dataset.ocultar); f.oculta = !f.oculta; }));
  $$('#edTl [data-somf]').forEach(b => b.onclick = () => { ED.sel.clear(); ED.somFaixa = b.dataset.somf; edTudo(); });
  $$('#edTl [data-mudo]').forEach(b => b.onclick = () => edMudar(() => { const f = edFaixa(b.dataset.mudo); f.mudo = !f.mudo; }));
  $$('#edTl [data-subir]').forEach(b => b.onclick = () => edMudar(() => { const l = ED.proj.faixas, i = l.findIndex(x => x.id === b.dataset.subir); if (i > 0) [l[i - 1], l[i]] = [l[i], l[i - 1]]; }));
  $$('#edTl [data-tirarf]').forEach(b => b.onclick = () => {
    if (ED.proj.clipes.some(c => c.faixa === b.dataset.tirarf)) return alert('A faixa ainda tem clipes: apague-os antes.');
    edMudar(() => { ED.proj.faixas = ED.proj.faixas.filter(x => x.id !== b.dataset.tirarf); });
  });
  edAgulha();
}
const edFaixa = id => ED.proj.faixas.find(x => x.id === id);
const edClipe = id => ED.proj.clipes.find(x => x.id === id);
function edAgulha() {
  const a = $('#edAgulha'); if (!a) return;
  const x = ED.t * ED.zoom, tl = $('#edTl');
  a.style.left = (ED_CAB + x) + 'px'; a.style.display = x < tl.scrollLeft - 1 ? 'none' : '';
  $('#edTempo').textContent = `${edTempo(ED.t)} / ${edTempo(edFim())}`;
  // tocando: a timeline acompanha a agulha
  if (ED.tocando && (ED_CAB + x > tl.scrollLeft + tl.clientWidth - 40)) tl.scrollLeft = x - 60;
}
// forma de onda no clipe (50 valores por segundo)
function edPicos(m) {
  if (!m?.picos) return null;
  if (!ED.ondas.has(m.id)) { const b = atob(m.picos), a = new Uint8Array(b.length); for (let i = 0; i < b.length; i++) a[i] = b.charCodeAt(i); ED.ondas.set(m.id, a); }
  return ED.ondas.get(m.id);
}
function edOnda(cv, cid) {
  const c = edClipe(cid), m = ED.midias.get(c?.midia), p = edPicos(m); if (!p) return;
  const w = Math.min(Math.max(4, Math.round(c.dur * ED.zoom)), 16000), h = 30; cv.width = w; cv.height = h; cv.style.width = w + 'px';
  const g = cv.getContext('2d'); g.fillStyle = m.tipo === 'audio' ? 'rgba(120,230,190,.85)' : 'rgba(255,255,255,.55)';
  for (let x = 0; x < w; x++) {
    const a = Math.floor((c.de + x / ED.zoom) * 50), b = Math.max(a + 1, Math.floor((c.de + (x + 1) / ED.zoom) * 50));
    let v = 0; for (let i = a; i < b && i < p.length; i++) if (p[i] > v) v = p[i];
    const hh = Math.max(1, v / 255 * h * Math.min(1.5, c.vol ?? 1)); g.fillRect(x, h - hh, 1, hh);
  }
}

// snap: bordas dos outros clipes, a agulha e o zero
function edPontos(fora) {
  const l = [0, ED.t]; for (const c of ED.proj.clipes) if (!fora.has(c.id)) l.push(c.ini, c.ini + c.dur); return l;
}
function edGrudar(t, pontos) {
  if (!ED.snap) return { t, d: Infinity };
  const lim = 8 / ED.zoom; let melhor = { t, d: Infinity };
  for (const p of pontos) { const d = Math.abs(p - t); if (d < lim && d < melhor.d) melhor = { t: p, d }; }
  return melhor;
}
const edTempoX = (x, pista) => (x - pista.getBoundingClientRect().left) / ED.zoom;

function edPointerTl(e) {
  if (e.button !== 0) return;
  const tl = $('#edTl'), alca = e.target.closest('.ed-al'), cl = e.target.closest('.ed-clipe'), regua = e.target.closest('#edRegua'), pista = e.target.closest('.ed-pista');
  if (e.target.closest('.ed-cab')) return;
  if (!pista) return;
  const antes = JSON.stringify(ED.proj);
  if (regua || !cl) {
    // régua ou espaço vazio: anda a agulha (e arrasta)
    if (!regua && !e.ctrlKey) { ED.sel.clear(); ED.somFaixa = null; edTudo(); }
    const ir = ev => { ED.t = Math.max(0, edTempoX(ev.clientX, pista)); if (ED.tocando) { ED.t0 = ED.t; ED.p0 = performance.now(); } ED.sujo = true; edAgulha(); };
    ir(e); tl.setPointerCapture(e.pointerId);
    tl.onpointermove = ir; tl.onpointerup = () => { tl.onpointermove = tl.onpointerup = null; };
    return;
  }
  const c = edClipe(cl.dataset.clipe); if (!c) return;
  if (e.ctrlKey || e.shiftKey) { ED.sel.has(c.id) ? ED.sel.delete(c.id) : ED.sel.add(c.id); }
  else if (!ED.sel.has(c.id)) ED.sel = new Set([c.id]);
  cl.classList.add('sel'); $$('#edTl .ed-clipe').forEach(x => x.classList.toggle('sel', ED.sel.has(x.dataset.clipe)));
  edDesenharProps(); ED.sujo = true;
  const x0 = e.clientX, m = ED.midias.get(c.midia), lim = m?.tipo === 'imagem' || edEhTexto(c) ? Infinity : (m?.dur || c.de + c.dur);
  const moveis = ED.proj.clipes.filter(x => ED.sel.has(x.id)).map(x => ({ c: x, ini: x.ini, de: x.de, dur: x.dur, faixa: x.faixa }));
  const base = { ini: c.ini, de: c.de, dur: c.dur, faixa: c.faixa }, pontos = edPontos(ED.sel);
  const modo = alca ? (alca.classList.contains('e') ? 'esq' : 'dir') : 'mover';
  let andou = false;
  tl.setPointerCapture(e.pointerId);
  tl.onpointermove = ev => {
    const dt = (ev.clientX - x0) / ED.zoom; if (!andou && Math.abs(ev.clientX - x0) < 3) return; andou = true;
    if (modo === 'mover') {
      let ni = base.ini + dt; const g1 = edGrudar(ni, pontos), g2 = edGrudar(ni + base.dur, pontos);
      if (g1.d <= g2.d && g1.d < Infinity) ni = g1.t; else if (g2.d < Infinity) ni = g2.t - base.dur;
      let d = ni - base.ini; const minIni = Math.min(...moveis.map(o => o.ini)); if (minIni + d < 0) d = -minIni;
      for (const o of moveis) o.c.ini = o.ini + d;
      // troca de faixa: só o clipe arrastado, para uma faixa do mesmo tipo
      const sob = document.elementFromPoint(ev.clientX, ev.clientY)?.closest('[data-pista]'), f = sob && edFaixa(sob.dataset.pista);
      if (f && f.tipo === edFaixa(base.faixa)?.tipo && moveis.length === 1) c.faixa = f.id;
    } else if (modo === 'esq') {
      let ni = edGrudar(base.ini + dt, pontos).t; let d = ni - base.ini;
      d = Math.max(d, -base.ini, m?.tipo === 'imagem' || edEhTexto(c) ? -Infinity : -base.de); d = Math.min(d, base.dur - 0.1);
      c.ini = base.ini + d; c.de = m?.tipo === 'imagem' || edEhTexto(c) ? 0 : base.de + d; c.dur = base.dur - d;
    } else {
      let nf = edGrudar(base.ini + base.dur + dt, pontos).t;
      c.dur = Math.min(Math.max(0.1, nf - base.ini), lim - base.de);
    }
    ED.sujo = true; edDesenharTimelineLeve();
  };
  tl.onpointerup = () => {
    tl.onpointermove = tl.onpointerup = null;
    if (JSON.stringify(ED.proj) !== antes) { ED.desf.push(antes); if (ED.desf.length > 100) ED.desf.shift(); ED.ref = []; edSalvar(); }
    edTudo();
  };
}
// durante o arrasto: só reposiciona (sem refazer tudo)
function edDesenharTimelineLeve() {
  for (const c of ED.proj.clipes) {
    const el = $(`#edTl [data-clipe="${c.id}"]`); if (!el) continue;
    el.style.left = c.ini * ED.zoom + 'px'; el.style.width = Math.max(4, c.dur * ED.zoom) + 'px';
    const p = el.closest('[data-pista]'); if (p && p.dataset.pista !== c.faixa) $(`#edTl [data-pista="${c.faixa}"]`)?.appendChild(el);
  }
}

function edZoom(novo, ancoraX) {
  const tl = $('#edTl'), ax = ancoraX ?? tl.clientWidth / 2, tAnc = (tl.scrollLeft + ax - ED_CAB) / ED.zoom;
  ED.zoom = Math.min(400, Math.max(2, novo));
  $('#edZoomR').value = Math.log(ED.zoom);
  edDesenharTimeline();
  tl.scrollLeft = Math.max(0, tAnc * ED.zoom - ax + ED_CAB);
}
function edCaberTudo() { const tl = $('#edTl'); edZoom((tl.clientWidth - ED_CAB - 30) / Math.max(5, edFim())); tl.scrollLeft = 0; }

// ✂ corta na agulha: os selecionados que ela atravessa (ou todos, se nada está selecionado)
function edCortar() {
  const t = ED.t, alvo = ED.proj.clipes.filter(c => c.ini + 0.05 < t && t < c.ini + c.dur - 0.05 && (!ED.sel.size || ED.sel.has(c.id)));
  if (!alvo.length) return;
  edMudar(() => {
    for (const c of alvo) {
      const m = ED.midias.get(c.midia), n = { ...c, id: edId(), ini: t, de: m?.tipo === 'imagem' ? 0 : c.de + (t - c.ini), dur: c.ini + c.dur - t, fadeIn: 0, tr: undefined };
      c.dur = t - c.ini; c.fadeOut = 0; ED.proj.clipes.push(n);
    }
  });
}
function edApagar(fechar) {
  if (!ED.sel.size) return;
  edMudar(() => {
    const fora = ED.proj.clipes.filter(c => ED.sel.has(c.id));
    ED.proj.clipes = ED.proj.clipes.filter(c => !ED.sel.has(c.id));
    if (fechar) for (const r of fora.sort((a, b) => b.ini - a.ini)) for (const c of ED.proj.clipes) if (c.faixa === r.faixa && c.ini >= r.ini + r.dur - 0.001) c.ini -= r.dur;
    ED.sel.clear();
  });
}

// ------------------------------------------------------------------ prévia (canvas; a placa de vídeo desenha)
function edTela() {
  const cv = $('#edCanvas'), [W, H] = edDim();
  cv.width = W / 2; cv.height = H / 2; ED.sujo = true;
}
function edEl(c, m) {
  if (m.tipo === 'imagem') {
    let im = ED.imgs.get(m.id);
    if (!im) { im = new Image(); im.onload = () => { ED.sujo = true; }; im.src = edUrl(m); ED.imgs.set(m.id, im); }
    return im;
  }
  let el = ED.els.get(c.id);
  if (!el || el.dataset.m !== m.id) {
    el = document.createElement(m.tipo === 'audio' ? 'audio' : 'video'); el.preload = 'auto'; el.playsInline = true; el.dataset.m = m.id;
    el.addEventListener('seeked', () => { ED.sujo = true; }); el.addEventListener('loadeddata', () => { ED.sujo = true; });
    el.src = edUrl(m); ED.els.set(c.id, el);
  }
  return el;
}
function edLimparEls() {
  for (const [id, el] of ED.els) if (!edClipe(id)) { el.pause(); el.removeAttribute('src'); el.load(); ED.els.delete(id); }
}
// ------------------------------------------------------------------ 🔤 legendas e textos
// faixa { tipo 't', estilo } e clipe { texto, ini, dur, origem? (o clipe transcrito) }. O programa gera com as mesmas contas (Edicao.Legendas).
const ED_ESTILOS = {
  classica: { nome: 'Clássica (branca com contorno)', fonte: 'Segoe UI', negrito: true, tam: 60, cor: '#ffffff', contorno: '#000000', borda: 5, sombra: 2, caixa: false, maiusc: false },
  fofa: { nome: 'Fofa rosa', fonte: 'Comic Sans MS', negrito: true, tam: 64, cor: '#ff6fb1', contorno: '#ffffff', borda: 6, sombra: 3, caixa: false, maiusc: false },
  clara: { nome: 'Clara (lilás)', fonte: 'Ink Free', negrito: true, tam: 68, cor: '#c9a7ff', contorno: '#2a1b4a', borda: 6, sombra: 2, caixa: false, maiusc: false },
  caixa: { nome: 'Caixa escura', fonte: 'Segoe UI', negrito: true, tam: 52, cor: '#ffffff', contorno: '#000000', borda: 0, sombra: 0, caixa: true, corCaixa: '#000000', opCaixa: 0.65, maiusc: false },
  reels: { nome: 'Destaque amarelo (Reels)', fonte: 'Arial Black', negrito: true, tam: 60, cor: '#ffe14d', contorno: '#000000', borda: 7, sombra: 0, caixa: false, maiusc: true },
  igreja: { nome: 'Igreja (dourada)', fonte: 'Georgia', negrito: true, tam: 58, cor: '#f5d27a', contorno: '#2b1a05', borda: 5, sombra: 3, caixa: false, maiusc: false },
  manuscrita: { nome: 'Manuscrita', fonte: 'Segoe Print', negrito: true, tam: 54, cor: '#ffffff', contorno: '#3b2a12', borda: 4, sombra: 2, caixa: false, maiusc: false }
};
const ED_FONTES = ['Segoe UI', 'Arial Black', 'Comic Sans MS', 'Ink Free', 'Segoe Print', 'Segoe Script', 'Georgia', 'Gabriola', 'Impact', 'Bahnschrift', 'Calibri', 'Cambria', 'Trebuchet MS', 'Verdana'];
const edEhTexto = c => c && c.texto != null;
function edEstiloNovo(preset = 'classica') {
  return { preset, ...ED_ESTILOS[preset], nome: undefined, x: 0.5, y: ED.proj?.formato === '169' ? 0.86 : 0.76, largura: 0.86 };
}
// a faixa de legenda (cria por cima de todas, se não houver)
function edFaixaTexto() {
  let f = ED.proj.faixas.find(x => x.tipo === 't');
  if (!f) { f = { id: 't' + edId(), tipo: 't', nome: 'Legenda', estilo: edEstiloNovo() }; ED.proj.faixas.unshift(f); }
  return f;
}
function edNovoTexto() {
  edMudar(() => {
    const f = ED.sel.size === 1 && edFaixa(edClipe([...ED.sel][0])?.faixa)?.tipo === 't' ? edFaixa(edClipe([...ED.sel][0]).faixa) : edFaixaTexto();
    const c = { id: edId(), faixa: f.id, ini: ED.t, de: 0, dur: 3, texto: 'Seu texto aqui' };
    ED.proj.clipes.push(c); ED.sel = new Set([c.id]);
  });
  setTimeout(() => { const a = $('#edTxt'); if (a) { a.focus(); a.select(); } }, 30);
}
// quebra o texto em linhas que cabem na largura (mesma ideia do .ass)
// (como o vídeo final: as linhas ficam de tamanhos parecidos, não uma cheia e outra com uma palavra)
function edLinhas(g, texto, max) {
  const guloso = (ws, lim) => { const o = []; let a = ''; for (const w of ws) { const t = a ? a + ' ' + w : w; if (a && g.measureText(t).width > lim) { o.push(a); a = w; } else a = t; } o.push(a); return o; };
  const out = [];
  for (const par of String(texto).split('\n')) {
    const ws = par.split(/\s+/).filter(Boolean), n = guloso(ws, max).length;
    if (n <= 1) { out.push(ws.join(' ')); continue; }
    let lim = g.measureText(ws.join(' ')).width / n, l = guloso(ws, lim);
    while (l.length > n && lim < max) { lim = Math.min(max, lim * 1.05); l = guloso(ws, lim); }
    out.push(...l);
  }
  return out;
}
function edPintarTextos(g, cv, W, H, t) {
  ED.caixasTxt = [];
  const k = cv.width / W, kk = Math.min(W, H) / 1080 * k;
  for (const f of [...ED.proj.faixas].reverse()) {
    if (f.tipo !== 't' || f.oculta) continue;
    const e = { ...ED_ESTILOS.classica, x: 0.5, y: 0.8, largura: 0.86, ...(f.estilo || {}) };
    for (const c of ED.proj.clipes.filter(c => c.faixa === f.id && edEhTexto(c) && t >= c.ini && t < c.ini + c.dur)) {
      let txt = (c.texto || '').trim(); if (!txt) continue;
      if (e.maiusc) txt = txt.toLocaleUpperCase('pt-BR');
      const tam = e.tam * kk, lh = tam * 1.25;
      g.save(); g.font = `${e.negrito !== false ? 'bold ' : ''}${tam}px "${e.fonte}"`; g.textAlign = 'center'; g.textBaseline = 'middle'; g.lineJoin = 'round';
      const linhas = edLinhas(g, txt, e.largura * W * k), cx = e.x * W * k, cy = e.y * H * k, y0 = cy - (linhas.length - 1) * lh / 2;
      let larg = 0; for (const l of linhas) larg = Math.max(larg, g.measureText(l).width);
      linhas.forEach((l, i) => {
        const y = y0 + i * lh;
        if (e.caixa) {
          const w = g.measureText(l).width, p = tam * 0.28;
          g.globalAlpha = e.opCaixa ?? 0.65; g.fillStyle = e.corCaixa || '#000'; g.fillRect(cx - w / 2 - p, y - lh / 2, w + 2 * p, lh); g.globalAlpha = 1;
        } else {
          if (e.sombra > 0) { g.fillStyle = 'rgba(0,0,0,.55)'; g.fillText(l, cx + e.sombra * kk, y + e.sombra * kk); }
          if (e.borda > 0) { g.strokeStyle = e.contorno; g.lineWidth = 2 * e.borda * kk; g.strokeText(l, cx, y); }
        }
        g.fillStyle = e.cor; g.fillText(l, cx, y);
      });
      g.restore();
      const caixa = { c, f, x0: cx - larg / 2 - tam * 0.3, x1: cx + larg / 2 + tam * 0.3, y0: y0 - lh / 2, y1: y0 + (linhas.length - 0.5) * lh };
      ED.caixasTxt.push(caixa);
      if (ED.sel.has(c.id)) { g.save(); g.strokeStyle = '#ffd95a'; g.lineWidth = 2; g.setLineDash([6, 4]); g.strokeRect(caixa.x0, caixa.y0, caixa.x1 - caixa.x0, caixa.y1 - caixa.y0); g.restore(); }
    }
  }
}
// arrastar um texto na prévia: move a faixa toda (todas as legendas dela ficam no mesmo lugar)
function edArrastarTexto(e, hit) {
  const cv = $('#edCanvas'), r = cv.getBoundingClientRect(), f = hit.f;
  ED.sel = new Set([hit.c.id]); edTudo();
  f.estilo = f.estilo || edEstiloNovo();
  const antes = JSON.stringify(ED.proj), x0 = f.estilo.x ?? 0.5, y0 = f.estilo.y ?? 0.8;
  cv.setPointerCapture(e.pointerId);
  cv.onpointermove = ev => {
    let nx = x0 + (ev.clientX - e.clientX) / r.width, ny = y0 + (ev.clientY - e.clientY) / r.height;
    if (ED.snap && Math.abs(nx - 0.5) < 0.015) nx = 0.5;
    f.estilo.x = Math.min(1, Math.max(0, nx)); f.estilo.y = Math.min(1, Math.max(0, ny)); ED.sujo = true;
  };
  cv.onpointerup = () => {
    cv.onpointermove = cv.onpointerup = null;
    if (JSON.stringify(ED.proj) !== antes) { ED.desf.push(antes); ED.ref = []; edSalvar(); }
  };
}
function edTrEstado() {
  const el = $('#edTranscEst'); if (!el) return;
  const c = ED.sel.size === 1 && edClipe([...ED.sel][0]);
  el.textContent = ED.transc ? (ED.transc.clipe === c?.id ? `📝 Transcrevendo… ${ED.transc.pc || 0}%` : '📝 Transcrevendo outro trecho…') : '';
  const b = $('#edProps [data-acao="transcrever"]'); if (b) b.disabled = !!ED.transc;
}
function edTranscrever(c) {
  if (ED.transc) return;
  if (c.dur > 20 * 60 && !confirm(`Este trecho tem ${Math.round(c.dur / 60)} minutos: a transcrição pode levar bastante tempo. Continuar?`)) return;
  ED.transc = { clipe: c.id, pc: 0 }; edTrEstado();
  enviar({ tipo: 'edTranscrever', clipe: c.id, midia: c.midia, de: c.de || 0, dur: c.dur });
}
// painel do clipe de texto: o texto e o estilo da faixa
function edPainelTexto(c) {
  const f = edFaixa(c.faixa); f.estilo = f.estilo || edEstiloNovo(); const e = f.estilo;
  const cor = (id, v, rot) => `<label class="ed-campo"><span>${rot}</span><input type="color" id="${id}" value="${v}" style="min-height:26px;padding:0;width:100%"><span></span></label>`;
  const faixa = (id, rot, v, mn, mx, un) => `<label class="ed-campo"><span>${rot}</span><input type="range" id="${id}" min="${mn}" max="${mx}" step="1" value="${v}"><output>${v}${un}</output></label>`;
  return `<div class="rot">Texto</div>
    <div class="dica" style="margin-bottom:4px">entra em ${edTempo(c.ini)} · dura ${edTempo(c.dur)}</div>
    <textarea id="edTxt" rows="3" style="width:100%;resize:vertical">${esc(c.texto)}</textarea>
    <div class="rot" style="margin-top:8px">Estilo da faixa “${esc(f.nome)}”</div>
    <p class="dica" style="margin:0 0 4px">Vale para todos os textos desta faixa. Arraste o texto na prévia para mudar o lugar.</p>
    <label class="ed-campo"><span>Modelo</span><select id="edEsPreset" style="min-height:28px;padding:2px 4px;grid-column:span 2">
      ${Object.entries(ED_ESTILOS).map(([k, s]) => `<option value="${k}"${e.preset === k ? ' selected' : ''}>${s.nome}</option>`).join('')}${ED_ESTILOS[e.preset] ? '' : '<option selected value="">(personalizado)</option>'}</select></label>
    <label class="ed-campo"><span>Fonte</span><select id="edEsFonte" style="min-height:28px;padding:2px 4px;grid-column:span 2;font-family:'${esc(e.fonte)}'">
      ${ED_FONTES.map(x => `<option style="font-family:'${x}'"${e.fonte === x ? ' selected' : ''}>${x}</option>`).join('')}</select></label>
    ${faixa('edEsTam', 'Tamanho', e.tam, 20, 160, '')}
    ${cor('edEsCor', e.cor, 'Cor da letra')}
    <label class="dica" style="display:flex;gap:6px;align-items:center;margin:4px 0"><input type="checkbox" id="edEsCaixa" style="width:auto;min-height:0"${e.caixa ? ' checked' : ''}> Caixa atrás do texto</label>
    ${e.caixa ? cor('edEsCorCaixa', e.corCaixa || '#000000', 'Cor da caixa') + faixa('edEsOpCaixa', 'Transparência', Math.round((1 - (e.opCaixa ?? 0.65)) * 100), 0, 90, '%')
      : cor('edEsContorno', e.contorno, 'Contorno') + faixa('edEsBorda', 'Grossura', e.borda, 0, 20, '') + faixa('edEsSombra', 'Sombra', e.sombra, 0, 12, '')}
    <label class="dica" style="display:flex;gap:6px;align-items:center;margin:4px 0"><input type="checkbox" id="edEsMaiusc" style="width:auto;min-height:0"${e.maiusc ? ' checked' : ''}> TUDO EM MAIÚSCULAS</label>
    <div class="linha" style="gap:4px;margin:6px 0"><span class="dica">Lugar:</span>
      <button class="peq" data-pos="0.14">⬆ Em cima</button><button class="peq" data-pos="0.5">⬌ Meio</button><button class="peq" data-pos="${ED.proj.formato === '169' ? 0.86 : 0.76}">⬇ Embaixo</button></div>`;
}
function edLigarPainelTexto(c) {
  const f = edFaixa(c.faixa), e = f.estilo;
  const ta = $('#edTxt');
  if (ta) {
    let snap = null;
    ta.onfocus = () => { snap = JSON.stringify(ED.proj); };
    ta.oninput = () => { c.texto = ta.value; ED.sujo = true; const cn = $(`#edTl [data-clipe="${c.id}"] .cn`); if (cn) cn.textContent = ta.value; };
    ta.onblur = () => { if (snap && JSON.stringify(ED.proj) !== snap) { ED.desf.push(snap); ED.ref = []; edSalvar(); } snap = null; };
    ta.onkeydown = ev => ev.stopPropagation();
  }
  const mudar = (fn, personal = true) => edMudar(() => { fn(); if (personal) e.preset = ''; });
  $('#edEsPreset')?.addEventListener('change', ev => { const k = ev.target.value; if (ED_ESTILOS[k]) edMudar(() => { Object.assign(e, ED_ESTILOS[k], { preset: k }); delete e.nome; }); });
  $('#edEsFonte')?.addEventListener('change', ev => mudar(() => { e.fonte = ev.target.value; }));
  $('#edEsCor')?.addEventListener('change', ev => mudar(() => { e.cor = ev.target.value; }));
  $('#edEsContorno')?.addEventListener('change', ev => mudar(() => { e.contorno = ev.target.value; }));
  $('#edEsCorCaixa')?.addEventListener('change', ev => mudar(() => { e.corCaixa = ev.target.value; }));
  $('#edEsCaixa')?.addEventListener('change', ev => mudar(() => { e.caixa = ev.target.checked; if (e.caixa && !e.corCaixa) { e.corCaixa = '#000000'; e.opCaixa = 0.65; } }));
  $('#edEsMaiusc')?.addEventListener('change', ev => mudar(() => { e.maiusc = ev.target.checked; }));
  // faixas: mexe ao vivo, guarda no desfazer ao soltar
  for (const [id, campo, conv] of [['edEsTam', 'tam', v => v], ['edEsBorda', 'borda', v => v], ['edEsSombra', 'sombra', v => v], ['edEsOpCaixa', 'opCaixa', v => 1 - v / 100]]) {
    const r = $('#' + id); if (!r) continue; let snap = null;
    r.oninput = () => { if (!snap) snap = JSON.stringify(ED.proj); e[campo] = conv(+r.value); e.preset = ''; r.nextElementSibling.textContent = r.value + (id === 'edEsOpCaixa' ? '%' : ''); ED.sujo = true; };
    r.onchange = () => { if (snap && JSON.stringify(ED.proj) !== snap) { ED.desf.push(snap); ED.ref = []; edSalvar(); } snap = null; };
  }
  $$('#edProps [data-pos]').forEach(b => b.onclick = () => edMudar(() => { e.y = +b.dataset.pos; e.x = 0.5; }));
}

// ------------------------------------------------------------------ 🎚 som por faixa
// faixa.som = { ruido 0|1|2, gate, eq, nivelar, ganho (dB), abaixar (dB; 0 = não) } — aplicado no vídeo final (Edicao.EfeitosSom/MixarSom)
const ED_EQ = { '': 'Nenhum', voz: 'Voz mais clara', musica: 'Música (grave e brilho leves)', grave: 'Mais grave', brilho: 'Mais brilho', vento: 'Tirar ronco e vento (corta o grave)' };
const ED_SOM_PRONTO = {
  voz: { ruido: 1, gate: true, eq: 'voz', nivelar: true, ganho: 0, abaixar: 0 },
  musica: { ruido: 0, gate: false, eq: 'musica', nivelar: true, ganho: 0, abaixar: 12 },
  nada: { ruido: 0, gate: false, eq: '', nivelar: false, ganho: 0, abaixar: 0 }
};
const edSomAtivo = f => { const s = f.som; return !!s && (s.ruido > 0 || s.gate || s.eq || s.nivelar || Math.abs(s.ganho || 0) > 0.05 || s.abaixar > 0); };
function edPainelSom(f) {
  const s = { ...ED_SOM_PRONTO.nada, ...(f.som || {}) };
  const sel = (id, rot, op, v) => `<label class="ed-campo"><span>${rot}</span><select id="${id}" style="min-height:28px;padding:2px 4px;grid-column:span 2">${Object.entries(op).map(([k, n]) => `<option value="${k}"${String(v) === k ? ' selected' : ''}>${n}</option>`).join('')}</select></label>`;
  const chk = (id, rot, v, dica) => `<label class="dica" style="display:flex;gap:6px;align-items:center;margin:4px 0" title="${dica}"><input type="checkbox" id="${id}" style="width:auto;min-height:0"${v ? ' checked' : ''}> ${rot}</label>`;
  return `<div class="rot">🎚 Som da faixa “${esc(f.nome)}”</div>
    <p class="dica" style="margin:0 0 6px">Vale para todo o som desta faixa no vídeo final. A prévia normal toca sem os filtros: use 🎧 para ouvir como vai ficar.</p>
    <div class="linha" style="gap:4px;margin-bottom:6px"><button class="peq" data-sompronto="voz" title="Tirar ruído leve + gate leve + voz mais clara + nivelar">🎤 Voz</button>
      <button class="peq" data-sompronto="musica" title="Equalizador de música + nivelar + abaixar 12 dB quando há voz nas outras faixas">🎵 Música de fundo</button>
      <button class="peq" data-sompronto="nada">↺ Sem filtros</button></div>
    ${sel('edSomRuido', 'Tirar ruído', { 0: 'Não', 1: 'Leve', 2: 'Forte' }, s.ruido)}
    ${chk('edSomGate', 'Gate leve (abaixa o chiado nas pausas)', s.gate, 'Quando ninguém fala, o som de fundo da faixa desce uns 12 dB')}
    ${sel('edSomEq', 'Equalizador', ED_EQ, s.eq)}
    ${chk('edSomNivelar', 'Nivelar o volume (fala baixa sobe, alta desce)', s.nivelar, 'Deixa o volume da faixa mais por igual')}
    <label class="ed-campo"><span>Volume</span><input type="range" id="edSomGanho" min="-12" max="12" step="1" value="${s.ganho || 0}"><output>${(s.ganho > 0 ? '+' : '') + (s.ganho || 0)} dB</output></label>
    ${sel('edSomAbaixar', 'Abaixar quando há voz', { 0: 'Não', 6: '−6 dB (pouco)', 10: '−10 dB', 12: '−12 dB', 15: '−15 dB', 20: '−20 dB (bastante)' }, s.abaixar || 0)}
    <p class="dica" style="margin:2px 0 6px">“Abaixar”: esta faixa desce enquanto as outras faixas (as que não abaixam) estão soando — bom para a música de fundo.</p>
    <div class="linha" style="gap:6px;align-items:center"><button class="peq" id="edSomOuvir" title="Prepara 15 s a partir da agulha, com todos os filtros, e toca">🎧 Ouvir 15 s com os filtros</button><span class="dica" id="edSomEst"></span></div>`;
}
function edLigarPainelSom(f) {
  const mudar = fn => edMudar(() => { f.som = { ...ED_SOM_PRONTO.nada, ...(f.som || {}) }; fn(f.som); });
  $$('#edProps [data-sompronto]').forEach(b => b.onclick = () => mudar(s => Object.assign(s, ED_SOM_PRONTO[b.dataset.sompronto])));
  $('#edSomRuido').onchange = e => mudar(s => { s.ruido = +e.target.value; });
  $('#edSomGate').onchange = e => mudar(s => { s.gate = e.target.checked; });
  $('#edSomEq').onchange = e => mudar(s => { s.eq = e.target.value; });
  $('#edSomNivelar').onchange = e => mudar(s => { s.nivelar = e.target.checked; });
  $('#edSomAbaixar').onchange = e => mudar(s => { s.abaixar = +e.target.value; });
  const g = $('#edSomGanho');
  g.oninput = () => { g.nextElementSibling.textContent = (+g.value > 0 ? '+' : '') + g.value + ' dB'; };
  g.onchange = () => mudar(s => { s.ganho = +g.value; });
  $('#edSomOuvir').onclick = () => {
    if (ED.preouvindo) return;
    if (!ED.proj.clipes.length) return alert('A timeline está vazia.');
    ED.preouvindo = true; edPausar(); ED.audioPrev?.pause();
    $('#edSomEst').textContent = '⏳ preparando…';
    enviar({ tipo: 'edPreouvir', projeto: ED.proj, de: ED.t, dur: 15 });
  };
}

// ------------------------------------------------------------------ transições
// c.tr = { tipo: 'dissolver' | 'preto', d } vale na emenda com o clipe anterior da mesma faixa. Usa a sobra do arquivo
// depois do fim do anterior (ou, se faltar, antes do começo deste): a timeline não muda. Mesma conta do programa (Efetivos).
const ED_TR = { dissolver: 'Dissolver (sobrepor)', preto: 'Esmaecer pelo preto' };
function edAnterior(c) {
  return ED.proj.clipes.filter(o => o.faixa === c.faixa && o.id !== c.id && Math.abs(o.ini + o.dur - c.ini) <= 0.05)[0] || null;
}
function edSobras(p, c) {
  const mp = ED.midias.get(p.midia), mc = ED.midias.get(c.midia);
  const cauda = mp?.tipo === 'imagem' ? Infinity : Math.max(0, (mp?.dur || 0) - (p.de || 0) - p.dur);
  const cabeca = mc?.tipo === 'imagem' ? Infinity : Math.max(0, c.de || 0);
  return cauda + cabeca;
}
function edEfetivos() {
  const r = new Map();
  for (const c of ED.proj.clipes) r.set(c.id, { ini: c.ini, de: c.de || 0, dur: c.dur, vIn: null, vOut: null, aIn: 0, aOut: 0 });
  for (const f of ED.proj.faixas) {
    const l = ED.proj.clipes.filter(c => c.faixa === f.id).sort((a, b) => a.ini - b.ini);
    for (let i = 1; i < l.length; i++) {
      const c = l[i], p = l[i - 1], d = Math.min(c.tr?.d || 0, 10);
      if (d < 0.05 || Math.abs(p.ini + p.dur - c.ini) > 0.05) continue;
      const mp = ED.midias.get(p.midia), mc = ED.midias.get(c.midia); if (!mp || !mc) continue;
      const cauda = mp.tipo === 'imagem' ? Infinity : Math.max(0, (mp.dur || 0) - (p.de || 0) - p.dur);
      const cabeca = mc.tipo === 'imagem' ? Infinity : Math.max(0, c.de || 0);
      const b = Math.min(d, cauda), a = Math.min(d - b, cabeca), L = a + b; if (L < 0.05) continue;
      const ep = r.get(p.id), ec = r.get(c.id);
      ep.dur += b; ec.ini -= a; ec.de = Math.max(0, ec.de - a); ec.dur += a;
      if (c.tr.tipo === 'preto') { ep.vOut = [ep.dur - L, L / 2]; ec.vIn = [L / 2, L / 2]; }
      else ec.vIn = [0, L];
      ep.aOut = L; ec.aIn = L;
    }
  }
  return r;
}
// quanto o clipe aparece agora (0–1), pela transição
function edAlfaTr(e, t) {
  const l = t - e.ini; let a = 1;
  if (e.vIn) a *= Math.min(1, Math.max(0, (l - e.vIn[0]) / e.vIn[1]));
  if (e.vOut) a *= 1 - Math.min(1, Math.max(0, (l - e.vOut[0]) / e.vOut[1]));
  return a;
}
// põe (ou tira) a transição de entrada nos clipes escolhidos; sem seleção, na emenda debaixo da agulha
function edPorTransicao(tipo, d) {
  let alvo = [...ED.sel].map(edClipe).filter(c => c && edAnterior(c));
  if (!alvo.length) alvo = ED.proj.clipes.filter(c => Math.abs(c.ini - ED.t) < Math.max(0.3, 12 / ED.zoom) && edAnterior(c));
  if (!alvo.length) return alert('Selecione o clipe que começa numa emenda (logo depois de outro na mesma faixa) ou ponha a agulha na emenda.');
  edMudar(() => { for (const c of alvo) { if (tipo) c.tr = { tipo, d: d ?? c.tr?.d ?? 1 }; else delete c.tr; } });
}

function edSync() {
  const t = ED.t, ef = edEfetivos();
  for (const c of ED.proj.clipes) {
    const m = ED.midias.get(c.midia); if (!edMidiaPronta(m) || m.tipo === 'imagem') continue;
    const e = ef.get(c.id), el = edEl(c, m), f = edFaixa(c.faixa), dentro = t >= e.ini && t < e.ini + e.dur, local = t - e.ini + e.de;
    let vol = (f?.mudo || c.mudo) ? 0 : Math.min(1, c.vol ?? 1);
    if (c.fadeIn > 0 && t - c.ini < c.fadeIn) vol *= Math.max(0, (t - c.ini) / c.fadeIn);
    if (c.fadeOut > 0 && c.ini + c.dur - t < c.fadeOut) vol *= Math.max(0, (c.ini + c.dur - t) / c.fadeOut);
    // transição: mixagem cruzada (um desce enquanto o outro sobe)
    if (e.aIn > 0 && t - e.ini < e.aIn) vol *= Math.sin(Math.PI / 2 * Math.max(0, (t - e.ini) / e.aIn));
    if (e.aOut > 0 && e.ini + e.dur - t < e.aOut) vol *= Math.sin(Math.PI / 2 * Math.max(0, (e.ini + e.dur - t) / e.aOut));
    el.volume = Math.max(0, Math.min(1, vol));
    if (ED.tocando && dentro) {
      if (el.paused) { el.currentTime = local; el.play().catch(() => { }); }
      else if (Math.abs(el.currentTime - local) > 0.3) el.currentTime = local;
    } else {
      if (!el.paused) el.pause();
      if (dentro && Math.abs(el.currentTime - local) > 0.04 && !el.seeking) el.currentTime = local;
      else if (ED.tocando && t < e.ini && e.ini - t < 1.2 && Math.abs(el.currentTime - e.de) > 0.1 && !el.seeking) el.currentTime = e.de;   // já fica pronto para entrar
    }
  }
}
// o tamanho do clipe na tela (o mesmo cálculo do programa no vídeo final)
function edCaixa(c, m, W, H) {
  const cw = 1 - (c.ce || 0) - (c.cd || 0), ch = 1 - (c.cc || 0) - (c.cb || 0), a = (m.w * cw) / Math.max(1, m.h * ch), e = c.escala ?? 1;
  return a > W / H ? [W * e, W * e / a] : [H * e * a, H * e];
}
function edPintar() {
  const cv = $('#edCanvas'), g = cv.getContext('2d'), [W, H] = edDim(), k = cv.width / W;
  g.fillStyle = '#000'; g.fillRect(0, 0, cv.width, cv.height);
  const t = ED.t, faixas = [...ED.proj.faixas].reverse(), ef = edEfetivos();
  let selCaixa = null;
  for (const f of faixas) {
    if (f.tipo !== 'v' || f.oculta) continue;
    for (const c of ED.proj.clipes.filter(c => { const e = ef.get(c.id); return c.faixa === f.id && t >= e.ini && t < e.ini + e.dur; }).sort((a, b) => a.ini - b.ini)) {
      const m = ED.midias.get(c.midia); if (!edMidiaPronta(m) || m.tipo === 'audio') continue;
      const alfa = (c.opac ?? 1) * edAlfaTr(ef.get(c.id), t); if (alfa <= 0.001) continue;
      const el = edEl(c, m), sw = m.tipo === 'imagem' ? el.naturalWidth : el.videoWidth, sh = m.tipo === 'imagem' ? el.naturalHeight : el.videoHeight;
      const [dw, dh] = edCaixa(c, m, W, H);
      g.save(); g.translate(c.x * cv.width, c.y * cv.height); g.rotate((c.rot || 0) * Math.PI / 180); g.globalAlpha = alfa;
      if (sw && (m.tipo === 'imagem' ? el.complete : el.readyState >= 2))
        g.drawImage(el, sw * (c.ce || 0), sh * (c.cc || 0), sw * (1 - (c.ce || 0) - (c.cd || 0)), sh * (1 - (c.cc || 0) - (c.cb || 0)), -dw * k / 2, -dh * k / 2, dw * k, dh * k);
      g.restore();
      if (ED.sel.has(c.id)) selCaixa = { c, dw: dw * k, dh: dh * k };
    }
  }
  edPintarTextos(g, cv, W, H, t);
  if (selCaixa) {
    const { c, dw, dh } = selCaixa;
    g.save(); g.translate(c.x * cv.width, c.y * cv.height); g.rotate((c.rot || 0) * Math.PI / 180);
    g.strokeStyle = '#ffd95a'; g.lineWidth = 2; g.setLineDash([6, 4]); g.strokeRect(-dw / 2, -dh / 2, dw, dh); g.restore();
  }
}
function edLoop(agora) {
  requestAnimationFrame(edLoop);
  if (!ED.proj || !edAqui()) { if (ED.tocando) edPausar(); return; }
  if (ED.tocando) {
    ED.t = ED.t0 + (agora - ED.p0) / 1000;
    if (ED.t >= edFim()) { ED.t = edFim(); edPausar(); }
    edAgulha(); ED.sujo = true;
  }
  edSync();
  if (ED.sujo) { ED.sujo = false; edPintar(); }
}
function edTocar() { if (ED.t >= edFim() - 0.05) ED.t = 0; ED.tocando = true; ED.t0 = ED.t; ED.p0 = performance.now(); $('#edPlay').textContent = '⏸'; }
function edPausar() { ED.tocando = false; for (const el of ED.els.values()) el.pause(); if ($('#edPlay')) $('#edPlay').textContent = '▶'; ED.sujo = true; }

// arrastar na prévia: move o clipe; roda = tamanho; Shift+roda = girar
function edAcharNaTela(px, py) {
  const cv = $('#edCanvas'), [W, H] = edDim(), k = cv.width / W, t = ED.t;
  for (const f of ED.proj.faixas) {
    if (f.tipo !== 'v' || f.oculta) continue;
    const l = ED.proj.clipes.filter(c => c.faixa === f.id && t >= c.ini && t < c.ini + c.dur).sort((a, b) => b.ini - a.ini);
    for (const c of l) {
      const m = ED.midias.get(c.midia); if (!edMidiaPronta(m) || m.tipo === 'audio') continue;
      const [dw, dh] = edCaixa(c, m, W, H), r = -(c.rot || 0) * Math.PI / 180, dx = px - c.x * cv.width, dy = py - c.y * cv.height;
      const lx = dx * Math.cos(r) - dy * Math.sin(r), ly = dx * Math.sin(r) + dy * Math.cos(r);
      if (Math.abs(lx) <= dw * k / 2 && Math.abs(ly) <= dh * k / 2) return c;
    }
  }
  return null;
}
function edPointerTela(e) {
  const cv = $('#edCanvas'), r = cv.getBoundingClientRect(), esc_ = cv.width / r.width;
  const px = (e.clientX - r.left) * esc_, py = (e.clientY - r.top) * esc_;
  const hit = (ED.caixasTxt || []).slice().reverse().find(b => px >= b.x0 && px <= b.x1 && py >= b.y0 && py <= b.y1);
  if (hit) return edArrastarTexto(e, hit);
  const c = edAcharNaTela(px, py);
  if (!c) { ED.sel.clear(); edTudo(); return; }
  ED.sel = new Set([c.id]); edTudo();
  const antes = JSON.stringify(ED.proj), x0 = c.x, y0 = c.y;
  cv.setPointerCapture(e.pointerId);
  cv.onpointermove = ev => {
    let nx = x0 + (ev.clientX - e.clientX) * esc_ / cv.width, ny = y0 + (ev.clientY - e.clientY) * esc_ / cv.height;
    if (ED.snap) { if (Math.abs(nx - 0.5) < 0.012) nx = 0.5; if (Math.abs(ny - 0.5) < 0.012) ny = 0.5; }
    c.x = nx; c.y = ny; ED.sujo = true; edPropsValores();
  };
  cv.onpointerup = () => {
    cv.onpointermove = cv.onpointerup = null;
    if (JSON.stringify(ED.proj) !== antes) { ED.desf.push(antes); ED.ref = []; edSalvar(); }
  };
}
function edRodaTela(e) {
  const c = ED.sel.size === 1 && edClipe([...ED.sel][0]); if (!c) return;
  const m = ED.midias.get(c.midia); if (!m || m.tipo === 'audio') return;
  e.preventDefault();
  if (!ED.roda) ED.roda = JSON.stringify(ED.proj);
  if (e.shiftKey) c.rot = Math.round(((c.rot || 0) + (e.deltaY > 0 ? 2 : -2)) * 10) / 10;
  else c.escala = Math.min(20, Math.max(0.05, (c.escala ?? 1) * (e.deltaY > 0 ? 1 / 1.05 : 1.05)));
  ED.sujo = true; edPropsValores();
  clearTimeout(ED.rodaT);
  ED.rodaT = setTimeout(() => { if (JSON.stringify(ED.proj) !== ED.roda) { ED.desf.push(ED.roda); ED.ref = []; edSalvar(); } ED.roda = null; }, 600);
}

// ------------------------------------------------------------------ propriedades do clipe
const ED_PROPS = [
  ['x', 'Posição ↔', 0, 100, 0.5, v => v * 100, v => v / 100, '%'], ['y', 'Posição ↕', 0, 100, 0.5, v => v * 100, v => v / 100, '%'],
  ['escala', 'Tamanho', 5, 400, 1, v => v * 100, v => v / 100, '%'], ['rot', 'Girar', -180, 180, 0, v => v, v => v, '°'],
  ['ce', 'Recorte esq.', 0, 45, 0, v => v * 100, v => v / 100, '%'], ['cd', 'Recorte dir.', 0, 45, 0, v => v * 100, v => v / 100, '%'],
  ['cc', 'Recorte cima', 0, 45, 0, v => v * 100, v => v / 100, '%'], ['cb', 'Recorte baixo', 0, 45, 0, v => v * 100, v => v / 100, '%'],
  ['opac', 'Opacidade', 0, 100, 1, v => v * 100, v => v / 100, '%']
];
const ED_SOM = [['vol', 'Volume', 0, 300, 1, v => v * 100, v => v / 100, '%'], ['fadeIn', 'Entrada suave', 0, 5, 0, v => v, v => v, 's'], ['fadeOut', 'Saída suave', 0, 5, 0, v => v, v => v, 's']];
function edDesenharProps() {
  const box = $('#edProps');
  if (!ED.sel.size && ED.somFaixa && edFaixa(ED.somFaixa)) { box.innerHTML = edPainelSom(edFaixa(ED.somFaixa)); edLigarPainelSom(edFaixa(ED.somFaixa)); return; }
  if (ED.sel.size !== 1) {
    box.innerHTML = ED.sel.size ? `<div class="rot">${ED.sel.size} clipes selecionados</div><p class="dica">Arraste para mover juntos · Delete apaga · C corta na agulha.</p>`
      : `<div class="rot">Clipe</div><p class="dica">Clique num clipe da timeline (ou na prévia) para ajustar posição, tamanho, giro, recorte, opacidade e volume.<br><br>
         <b>Atalhos</b>: Espaço toca/pausa · C corta na agulha · T transição na emenda (Shift+T: pelo preto) · Delete apaga · Shift+Delete apaga e fecha o buraco · Ctrl+Z desfaz · Ctrl+Y refaz ·
         ← → um quadro (Shift: 1 s) · Ctrl+roda na timeline: zoom · na prévia: arraste move, roda muda o tamanho, Shift+roda gira · S liga/desliga o snap.</p>`;
    return;
  }
  const c = edClipe([...ED.sel][0]);
  if (edEhTexto(c)) { box.innerHTML = edPainelTexto(c); edLigarPainelTexto(c); return; }
  const m = ED.midias.get(c.midia), vis = m && m.tipo !== 'audio', som = m?.temAudio;
  const campo = ([k, nome, mn, mx]) => `<label class="ed-campo"><span>${nome}</span><input type="range" data-p="${k}" min="${mn}" max="${mx}" step="${mx <= 5 ? 0.1 : 1}"><output data-o="${k}"></output></label>`;
  box.innerHTML = `<div class="rot">Clipe</div><div class="dica" style="margin-bottom:6px"><b>${esc(m?.nome || '')}</b><br>entra em ${edTempo(c.ini)} · dura ${edTempo(c.dur)}${m?.tipo !== 'imagem' ? ` · do arquivo: ${edTempo(c.de)}` : ''}</div>
    ${m?.tipo === 'imagem' ? `<label class="ed-campo"><span>Duração</span><input type="number" id="edDurImg" min="0.2" step="0.5" value="${c.dur.toFixed(1)}" style="min-height:30px;padding:2px 6px;width:100%"><span>s</span></label>` : ''}
    ${vis ? ED_PROPS.map(campo).join('') + `<div class="linha" style="gap:4px;margin:6px 0">
      <button class="peq" data-acao="centro">⊕ Centralizar</button><button class="peq" data-acao="caber">▣ Caber</button><button class="peq" data-acao="preencher">⛶ Preencher</button>
      <button class="peq" data-acao="girar">↻ 90°</button><button class="peq" data-acao="restaurar">↺ Restaurar</button></div>` : ''}
    ${edTrPainel(c)}
    ${som ? `<div class="rot" style="margin-top:8px">Som</div>` + ED_SOM.map(campo).join('') + `<label class="dica" style="display:flex;gap:6px;align-items:center"><input type="checkbox" id="edMudoC" style="width:auto;min-height:0"${c.mudo ? ' checked' : ''}> 🔇 Sem som</label>
      <div class="linha" style="gap:4px;margin-top:6px"><button class="peq" data-acao="transcrever" title="Transcreve a fala deste trecho (no computador, com o modelo de fala dos Cortes) e põe como legenda numa faixa de texto">📝 Transcrever (legenda)</button><span class="dica" id="edTranscEst"></span></div>
      ${m.tipo === 'video' ? '<button class="peq" data-acao="separar" style="margin-top:6px" title="Põe o som deste vídeo numa faixa de áudio (para cortar ou mexer separado); o vídeo fica sem som">🔊 Separar o áudio</button>' : ''}` : ''}`;
  edPropsValores();
  const todos = [...ED_PROPS, ...ED_SOM];
  $$('#edProps [data-p]').forEach(inp => {
    const def = todos.find(x => x[0] === inp.dataset.p);
    inp.onpointerdown = inp.onfocus = () => { if (!ED.propSnap) ED.propSnap = JSON.stringify(ED.proj); };
    inp.oninput = () => { if (!ED.propSnap) ED.propSnap = JSON.stringify(ED.proj); c[def[0]] = def[6](+inp.value); ED.sujo = true; edPropsValores(); if (def[0] === 'vol') edDesenharTimelineOnda(c); };
    inp.onchange = () => { if (ED.propSnap && JSON.stringify(ED.proj) !== ED.propSnap) { ED.desf.push(ED.propSnap); ED.ref = []; edSalvar(); } ED.propSnap = null; };
  });
  // clicar no número abre uma caixinha para digitar o valor (Enter confirma, Esc desiste)
  $$('#edProps [data-o]').forEach(o => {
    o.title = 'Clique para digitar o valor';
    o.onclick = ev => {
      ev.preventDefault(); ev.stopPropagation();
      const def = todos.find(x => x[0] === o.dataset.o), [k, , mn, mx, dv, mostrar, guardar, un] = def;
      const caixa = document.createElement('input');
      caixa.className = 'ed-digitar'; caixa.value = un === 's' ? mostrar(c[k] ?? dv).toFixed(1) : Math.round(mostrar(c[k] ?? dv));
      o.replaceWith(caixa); caixa.focus(); caixa.select();
      let feito = false;
      const fechar = ok => {
        if (feito) return; feito = true;
        const v = parseFloat(caixa.value.replace(',', '.').replace(/[^\d.\-]/g, ''));
        caixa.replaceWith(o);
        if (ok && isFinite(v)) edMudar(() => { c[k] = guardar(Math.min(mx, Math.max(mn, v))); });
        else edPropsValores();
      };
      caixa.onkeydown = e => { e.stopPropagation(); if (e.key === 'Enter') fechar(true); else if (e.key === 'Escape') fechar(false); };
      caixa.onblur = () => fechar(true);
    };
  });
  $('#edTrTipo')?.addEventListener('change', e => edMudar(() => { if (e.target.value) c.tr = { tipo: e.target.value, d: c.tr?.d || 1 }; else delete c.tr; }));
  $('#edTrDur')?.addEventListener('change', e => edMudar(() => { if (c.tr) c.tr.d = Math.min(10, Math.max(0.1, parseFloat(String(e.target.value).replace(',', '.')) || 1)); }));
  $('#edDurImg')?.addEventListener('change', e => edMudar(() => { c.dur = Math.max(0.2, +e.target.value || 5); }));
  $('#edMudoC')?.addEventListener('change', e => edMudar(() => { c.mudo = e.target.checked; }));
  edTrEstado();
  $$('#edProps [data-acao]').forEach(b => b.onclick = () => b.dataset.acao === 'transcrever' ? edTranscrever(c) : edMudar(() => {
    const [W, H] = edDim();
    switch (b.dataset.acao) {
      case 'centro': c.x = 0.5; c.y = 0.5; break;
      case 'caber': c.escala = 1; break;
      case 'preencher': { const e0 = c.escala; c.escala = 1; const [w, h] = edCaixa(c, m, W, H); c.escala = Math.max(W / w, H / h) || e0; c.x = 0.5; c.y = 0.5; break; }
      case 'girar': c.rot = (((c.rot || 0) + 90 + 180) % 360) - 180; break;
      case 'restaurar': Object.assign(c, { x: 0.5, y: 0.5, escala: 1, rot: 0, ce: 0, cc: 0, cd: 0, cb: 0, opac: 1 }); break;
      case 'separar': {
        let f = ED.proj.faixas.find(x => x.tipo === 'a' && !ED.proj.clipes.some(o => o.faixa === x.id && o.ini < c.ini + c.dur && o.ini + o.dur > c.ini));
        if (!f) { f = { id: 'a' + edId(), tipo: 'a', nome: 'Áudio' }; ED.proj.faixas.push(f); }
        ED.proj.clipes.push({ ...c, id: edId(), faixa: f.id, mudo: false });
        c.mudo = true; break;
      }
    }
  }));
}
// bloco "Transição de entrada" do painel: só aparece se o clipe começa colado no fim de outro, na mesma faixa
function edTrPainel(c) {
  const p = edAnterior(c);
  if (!p) return `<div class="rot" style="margin-top:8px">Transição</div><p class="dica">Para emendar com transição, o clipe precisa começar colado no fim de outro na mesma faixa (corte com C ou encoste com o Snap).</p>`;
  const sobra = edSobras(p, c), d = c.tr?.d || 1;
  const aviso = !c.tr ? '' : sobra < 0.05 ? '<p class="dica" style="color:#ffb86b">⚠ Os dois pedaços não têm sobra de arquivo nesta emenda (o anterior vai até o fim do arquivo e este começa do início): a transição não vai aparecer. Encurte um pouco um dos dois.</p>'
    : sobra < d ? `<p class="dica" style="color:#ffb86b">⚠ Só há ${sobra.toFixed(1)} s de sobra de arquivo nesta emenda: a transição vai durar ${sobra.toFixed(1)} s.</p>` : '';
  return `<div class="rot" style="margin-top:8px">Transição de entrada</div>
    <label class="ed-campo"><span>Tipo</span><select id="edTrTipo" style="min-height:28px;padding:2px 4px;grid-column:span 2">
      <option value="">Nenhuma (corte seco)</option>${Object.entries(ED_TR).map(([k, n]) => `<option value="${k}"${c.tr?.tipo === k ? ' selected' : ''}>${n}</option>`).join('')}</select></label>
    ${c.tr ? `<label class="ed-campo"><span>Duração</span><input type="number" id="edTrDur" min="0.1" max="10" step="0.1" value="${d.toFixed(1)}" style="min-height:28px;padding:2px 6px;width:100%"><span>s</span></label>` : ''}
    ${aviso}<p class="dica">O som faz a mixagem cruzada: o do pedaço anterior desce enquanto o deste sobe. Atalho: T (dissolver) · Shift+T (pelo preto).</p>`;
}
function edPropsValores() {
  const c = ED.sel.size === 1 && edClipe([...ED.sel][0]); if (!c) return;
  for (const [k, , , , def, mostrar, , un] of [...ED_PROPS, ...ED_SOM]) {
    const inp = $(`#edProps [data-p="${k}"]`); if (!inp) continue;
    const v = mostrar(c[k] ?? def); if (document.activeElement !== inp || ED.propSnap == null) inp.value = v;
    $(`#edProps [data-o="${k}"]`).textContent = (un === 's' ? v.toFixed(1) : Math.round(v)) + un;
  }
}
function edDesenharTimelineOnda(c) { const cv = $(`#edTl [data-clipe="${c.id}"] canvas`); if (cv) edOnda(cv, c.id); }

// ------------------------------------------------------------------ vídeo pronto
function edDesenharFeitos(m) {
  $('#edFeitos').innerHTML = (m.videos || []).map(v => `<div class="ed-feito"><span title="${esc(v.nome)}">${m.ultimo === v.nome ? '🆕 ' : ''}${esc(v.nome.replace(/\.mp4$/i, ''))}<br><span class="dica">${esc(v.quando)} · ${ctMb(v.tamanho)}</span></span>
    <button class="peq" data-edmostrar="${esc(v.nome)}" title="Mostrar na pasta">📂</button></div>`).join('') || '<p class="dica">Os vídeos gerados aqui ficam em Vídeos\\Clara Studio\\Edição.</p>';
  $$('#edFeitos [data-edmostrar]').forEach(b => b.onclick = () => enviar({ tipo: 'edMostrar', nome: b.dataset.edmostrar }));
}
$('#edGerar').onclick = () => {
  if (!ED.proj.clipes.length) return alert('A timeline está vazia: arraste as mídias para ela.');
  const faltam = ED.proj.clipes.map(c => ED.midias.get(c.midia)).filter(m => !edMidiaPronta(m));
  if (faltam.length) return alert('Espere terminar de preparar as mídias (⏳ na lista) antes de gerar.');
  edPausar(); clearTimeout(ED.salvarT);
  enviar({ tipo: 'edSalvar', nome: ED.proj.nome, projeto: ED.proj });
  enviar({ tipo: 'edGerar', projeto: ED.proj });
};
$('#edParar').onclick = () => enviar({ tipo: 'edParar' });
$('#edPasta').onclick = () => enviar({ tipo: 'edPasta' });

// ------------------------------------------------------------------ tudo
function edTudo() {
  if (!ED.proj) return;
  for (const id of [...ED.sel]) if (!edClipe(id)) ED.sel.delete(id);
  edDesenharMidias(); edDesenharTimeline(); edDesenharProps(); edLimparEls();
  $('#edDesf').disabled = !ED.desf.length; $('#edRef').disabled = !ED.ref.length;
  $('#edSnap').classList.toggle('on', ED.snap);
  ED.sujo = true;
}

// barra de cima e timeline
$('#edImportar').onclick = () => enviar({ tipo: 'edImportar' });
$('#edNovo').onclick = () => { edSalvar(true); edAbrirProjeto(edProjNovo()); edSalvar(true); };
$('#edNome').onchange = e => { const n = e.target.value.trim(); if (!n) { e.target.value = ED.proj.nome; return; } ED.proj.nome = n; edSalvar(true); };
$('#edProjetos').onchange = e => { const n = e.target.value; e.target.value = ''; if (!n || n === ED.proj.nome) return; clearTimeout(ED.salvarT); enviar({ tipo: 'edSalvar', nome: ED.proj.nome, projeto: ED.proj }); enviar({ tipo: 'edAbrir', nome: n }); };
$$('input[name="edFmt"]').forEach(r => r.onchange = () => edMudar(() => { ED.proj.formato = $('#edFmt169').checked ? '169' : '916'; edTela(); }));
$('#edPlay').onclick = () => ED.tocando ? edPausar() : edTocar();
$('#edIni').onclick = () => { ED.t = 0; if (ED.tocando) { ED.t0 = 0; ED.p0 = performance.now(); } ED.sujo = true; edAgulha(); $('#edTl').scrollLeft = 0; };
$('#edFimBtn').onclick = () => { edPausar(); ED.t = edFim(); ED.sujo = true; edAgulha(); };
$('#edCortar').onclick = edCortar;
$('#edTrans').onclick = () => edPorTransicao('dissolver');
$('#edApagar').onclick = () => edApagar(false);
$('#edFechar').onclick = () => edApagar(true);
$('#edDesf').onclick = edDesfazer;
$('#edRef').onclick = edRefazer;
$('#edSnap').onclick = () => { ED.snap = !ED.snap; edTudo(); };
$('#edZoomMenos').onclick = () => edZoom(ED.zoom / 1.4);
$('#edZoomMais').onclick = () => edZoom(ED.zoom * 1.4);
$('#edZoomR').oninput = e => edZoom(Math.exp(+e.target.value));
$('#edCaber').onclick = edCaberTudo;
$('#edFaixaV').onclick = () => edMudar(() => { const n = ED.proj.faixas.filter(f => f.tipo === 'v').length + 1; ED.proj.faixas.unshift({ id: 'v' + edId(), tipo: 'v', nome: 'Vídeo ' + n }); });
$('#edTexto').onclick = edNovoTexto;
$('#edFaixaA').onclick =() => edMudar(() => { const n = ED.proj.faixas.filter(f => f.tipo === 'a').length + 1; ED.proj.faixas.push({ id: 'a' + edId(), tipo: 'a', nome: 'Áudio ' + n }); });
$('#edTl').addEventListener('pointerdown', e => {
  const al = e.target.closest('.ed-cab-al'); if (!al) return;
  e.preventDefault(); e.stopPropagation();
  const x0 = e.clientX, w0 = ED_CAB, tl = $('#edTl'), interno = $('#edTl .ed-tl-in');
  const larg = interno ? interno.offsetWidth - w0 : 0;
  const mover = ev => {
    ED_CAB = Math.round(Math.min(360, Math.max(120, w0 + ev.clientX - x0)));
    tl.style.setProperty('--edcab', ED_CAB + 'px'); if (interno) interno.style.width = (ED_CAB + larg) + 'px'; edAgulha();
  };
  const soltar = () => { removeEventListener('pointermove', mover); removeEventListener('pointerup', soltar); localStorage.setItem('ed.cab', ED_CAB); document.body.style.cursor = ''; };
  document.body.style.cursor = 'col-resize';
  addEventListener('pointermove', mover); addEventListener('pointerup', soltar);
}, true);
$('#edTl').addEventListener('pointerdown', edPointerTl);
$('#edTl').addEventListener('scroll', edAgulha);
$('#edTl').addEventListener('wheel', e => { if (!e.ctrlKey) return; e.preventDefault(); edZoom(ED.zoom * (e.deltaY > 0 ? 1 / 1.2 : 1.2), e.clientX - $('#edTl').getBoundingClientRect().left); }, { passive: false });
$('#edCanvas').addEventListener('pointerdown', edPointerTela);
$('#edCanvas').addEventListener('wheel', edRodaTela, { passive: false });
// soltar mídias da lista na timeline
$('#edTl').addEventListener('dragover', e => { if (e.dataTransfer.types.includes('text/plain')) { e.preventDefault(); e.dataTransfer.dropEffect = 'copy'; } });
$('#edTl').addEventListener('drop', e => {
  const d = e.dataTransfer.getData('text/plain'); if (!d.startsWith('edm:')) return; e.preventDefault();
  const pista = e.target.closest('[data-pista]'), mid = d.slice(4), m = ED.midias.get(mid); if (!m) return;
  let ini = pista ? Math.max(0, edTempoX(e.clientX, pista)) : ED.t;
  const g = edGrudar(ini, edPontos(new Set())); ini = g.t;
  edMudar(() => edAdicionar(mid, pista?.dataset.pista, ini));
});
// arquivos do Explorer: soltos em qualquer lugar da Edição (o programa recebe o caminho); fora dela, não deixa a janela abrir o arquivo
window.addEventListener('dragover', e => { if (e.dataTransfer?.types?.includes('Files')) { e.preventDefault(); e.dataTransfer.dropEffect = edAqui() ? 'copy' : 'none'; } });
window.addEventListener('drop', e => {
  if (!e.dataTransfer?.files?.length) return;
  e.preventDefault();
  if (edAqui() && window.chrome?.webview?.postMessageWithAdditionalObjects) window.chrome.webview.postMessageWithAdditionalObjects({ tipo: 'edSoltar' }, e.dataTransfer.files);
});
// teclado (só na Edição e fora das caixas de texto)
document.addEventListener('keydown', e => {
  if (!edAqui() || !ED.proj || e.target.closest('input,textarea,select,[contenteditable]') || document.querySelector('dialog[open]')) return;
  const k = e.key.toLowerCase();
  if (k === ' ') { e.preventDefault(); ED.tocando ? edPausar() : edTocar(); }
  else if (k === 'c' && !e.ctrlKey) edCortar();
  else if (k === 't' && !e.ctrlKey) edPorTransicao(e.shiftKey ? 'preto' : 'dissolver');
  else if (k === 'l' && !e.ctrlKey) { e.preventDefault(); edNovoTexto(); }
  else if (k === 'delete' || k === 'backspace') { e.preventDefault(); edApagar(e.shiftKey); }
  else if (e.ctrlKey && k === 'z') { e.preventDefault(); e.shiftKey ? edRefazer() : edDesfazer(); }
  else if (e.ctrlKey && k === 'y') { e.preventDefault(); edRefazer(); }
  else if (e.ctrlKey && k === 'a') { e.preventDefault(); ED.sel = new Set(ED.proj.clipes.map(c => c.id)); edTudo(); }
  else if (k === 's' && !e.ctrlKey) { ED.snap = !ED.snap; edTudo(); }
  else if (k === 'home') $('#edIni').click();
  else if (k === 'end') $('#edFimBtn').click();
  else if (k === 'arrowleft' || k === 'arrowright') {
    e.preventDefault(); const p = e.shiftKey ? 1 : 1 / ED_QPS;
    ED.t = Math.max(0, Math.round((ED.t + (k === 'arrowright' ? p : -p)) * ED_QPS) / ED_QPS); if (ED.tocando) { ED.t0 = ED.t; ED.p0 = performance.now(); } ED.sujo = true; edAgulha();
  }
  else if (k === '+' || k === '=') edZoom(ED.zoom * 1.4);
  else if (k === '-') edZoom(ED.zoom / 1.4);
});

// ✏ Editar (Bonequinhos e Cortes): abre o vídeo pronto aqui
function edEditar(de, nome) {
  $('header nav [data-aba="edicao"]').click();
  enviar({ tipo: 'edAbrirVideo', de, nome });
}
// ao entrar na aba pela primeira vez, pede a biblioteca e os projetos
$('header nav [data-aba="edicao"]').addEventListener('click', () => {
  if (!ED.iniciado) { ED.iniciado = true; enviar({ tipo: 'edIniciar' }); }
  setTimeout(() => { ED.sujo = true; edAgulha(); }, 50);
});

// ------------------------------------------------------------------ 🤖 conector de IA (o programa repassa os pedidos; aqui eles viram ações com Ctrl+Z)
const ED_IA_CAMPOS = { ini: [0, 1e6], de: [0, 1e6], dur: [0.05, 1e6], x: [-2, 3], y: [-2, 3], escala: [0.02, 20], rot: [-360, 360], opac: [0, 1], vol: [0, 4], fadeIn: [0, 60], fadeOut: [0, 60], ce: [0, .45], cc: [0, .45], cd: [0, .45], cb: [0, .45] };
const edEsperar = ms => new Promise(r => setTimeout(r, ms));
function edIaAviso(txt) {
  let el = $('#edIaAviso');
  if (!el) { el = document.createElement('div'); el.id = 'edIaAviso'; document.body.appendChild(el); }
  el.textContent = '🤖 ' + txt; el.classList.add('on'); clearTimeout(ED.iaAvisoT); ED.iaAvisoT = setTimeout(() => el.classList.remove('on'), 3500);
}
async function edIaPronto() {
  if (!edAqui()) $('header nav [data-aba="edicao"]').click();
  for (let i = 0; i < 50 && !ED.proj; i++) await edEsperar(100);
  if (!ED.proj) throw new Error('a aba Edição não abriu');
}
function edIaResumo() {
  const p = ED.proj, nm = id => ED.midias.get(id)?.nome;
  return {
    nome: p.nome, formato: p.formato === '169' ? '169 (deitado 1920×1080)' : '916 (em pé 1080×1920)', duracao: +edFim().toFixed(2), agulha: +ED.t.toFixed(2),
    estado: $('#edEstado')?.textContent || '', gerando: !!ED.rodando, transcrevendo: ED.transc ? `clipe ${ED.transc.clipe}: ${ED.transc.pc || 0}%` : null,
    faixas: p.faixas.map((f, i) => ({ id: f.id, tipo: f.tipo, nome: f.nome, ordem: i, oculta: !!f.oculta, mudo: !!f.mudo, som: f.som, estilo: f.estilo })),
    clipes: [...p.clipes].sort((a, b) => a.faixa.localeCompare(b.faixa) || a.ini - b.ini).map(c => {
      const o = { id: c.id, faixa: c.faixa, ini: +c.ini.toFixed(3), dur: +c.dur.toFixed(3), fim: +(c.ini + c.dur).toFixed(3) };
      if (edEhTexto(c)) { o.texto = c.texto; if (c.origem) o.origem = c.origem; return o; }
      Object.assign(o, { midia: c.midia, midiaNome: nm(c.midia), de: +(c.de || 0).toFixed(3) });
      for (const k of ['x', 'y', 'escala', 'rot', 'opac', 'vol', 'fadeIn', 'fadeOut', 'ce', 'cc', 'cd', 'cb']) if (c[k] != null && c[k] !== ({ x: .5, y: .5, escala: 1, opac: 1, vol: 1 }[k] ?? 0)) o[k] = c[k];
      if (c.mudo) o.mudo = true; if (c.tr) o.transicao = c.tr;
      return o;
    }),
    midias: p.midias.map(id => ED.midias.get(id)).filter(Boolean).map(m => ({ id: m.id, nome: m.nome, tipo: m.tipo, dur: m.dur ? +m.dur.toFixed(2) : null, pronta: !!edMidiaPronta(m), estado: m.estado || undefined }))
  };
}
const edIaClipe = id => { const c = edClipe(id); if (!c) throw new Error('não existe o clipe ' + id + ' (veja ver_projeto)'); return c; };
const edIaFaixa = id => { const f = edFaixa(id); if (!f) throw new Error('não existe a faixa ' + id + ' (veja ver_projeto)'); return f; };
async function edIaTela(t) {
  edPausar();
  if (t != null) { ED.t = Math.max(0, Math.min(+t, edFim())); edAgulha(); }
  ED.sujo = true; edSync(); edPintar();
  // espera os vídeos chegarem no ponto
  for (let i = 0; i < 30; i++) { await edEsperar(100); if ([...ED.els.values()].every(el => !el.seeking && el.readyState >= 2)) break; }
  ED.sujo = true; edPintar(); await edEsperar(60);
  return $('#edCanvas').toDataURL('image/jpeg', 0.82);
}
async function edIaExecutar(nome, a) {
  if (nome.startsWith('img_') || nome === 'mostrar_imagens') return imIaExecutar(nome, a);   // 🖼 (imagens.js)
  if (nome === 'mostrar_edicao') { await edIaPronto(); return { resultado: 'ok' }; }
  await edIaPronto();
  const p = ED.proj;
  switch (nome) {
    case 'ver_projeto': return { resultado: edIaResumo() };
    case 'ver_biblioteca': return { resultado: [...ED.midias.values()].map(m => ({ id: m.id, nome: m.nome, tipo: m.tipo, dur: m.dur ? +m.dur.toFixed(2) : null, pronta: !!edMidiaPronta(m), noProjeto: p.midias.includes(m.id) })) };
    case 'ver_tela': { const img = await edIaTela(a.tempo); return { imagem: img, resultado: `prévia em ${edTempo(ED.t)} (${p.formato === '169' ? 'deitado' : 'em pé'}, metade do tamanho)` }; }
    case 'adicionar_midia': {
      const m = ED.midias.get(a.midia); if (!m) throw new Error('não existe a mídia ' + a.midia); if (!edMidiaPronta(m)) throw new Error('a mídia ainda está sendo preparada: ' + (m.estado || ''));
      let c; edMudar(() => {
        c = edAdicionar(a.midia, a.faixa, a.ini == null ? null : Math.max(0, +a.ini));
        if (c && m.tipo !== 'imagem') { if (a.de != null) c.de = Math.min(Math.max(0, +a.de), Math.max(0, m.dur - 0.1)); c.dur = Math.min(c.dur, m.dur - c.de); }
        if (c && a.dur != null) c.dur = m.tipo === 'imagem' ? Math.max(0.1, +a.dur) : Math.max(0.1, Math.min(+a.dur, m.dur - c.de));
      });
      if (!c) throw new Error('não deu para pôr a mídia');
      return { resultado: { clipe: c.id, faixa: c.faixa, ini: c.ini, dur: c.dur } };
    }
    case 'alterar_clipe': {
      const c = edIaClipe(a.clipe), k = a.campos || {}, m = ED.midias.get(c.midia), ign = [];
      edMudar(() => {
        for (const [ch, v] of Object.entries(k)) {
          if (ED_IA_CAMPOS[ch] && typeof v === 'number' && isFinite(v)) c[ch] = Math.min(ED_IA_CAMPOS[ch][1], Math.max(ED_IA_CAMPOS[ch][0], v));
          else if (ch === 'mudo') c.mudo = !!v;
          else if (ch === 'texto' && edEhTexto(c)) c.texto = String(v);
          else if (ch === 'faixa' && edFaixa(v) && (edFaixa(v).tipo === 't') === edEhTexto(c)) c.faixa = v;
          else ign.push(ch);
        }
        if (m && m.tipo !== 'imagem' && !edEhTexto(c)) { c.de = Math.min(c.de, Math.max(0, m.dur - 0.1)); c.dur = Math.min(c.dur, m.dur - c.de); }
      });
      return { resultado: 'feito' + (ign.length ? ' (ignorei: ' + ign.join(', ') + ')' : '') };
    }
    case 'cortar': {
      const t = +a.tempo, antes = p.clipes.length;
      ED.t = Math.max(0, t); ED.sel = new Set(a.clipes?.length ? a.clipes : []); edCortar(); ED.sel.clear(); edTudo();
      const novos = p.clipes.slice(antes).map(c => c.id);
      if (!novos.length) throw new Error('nenhum clipe passa por ' + t + ' s (o corte precisa ficar dentro do clipe)');
      return { resultado: { pedacosNovos: novos } };
    }
    case 'apagar_clipes': {
      const ids = (a.clipes || []).filter(id => edClipe(id)); if (!ids.length) throw new Error('nenhum destes clipes existe');
      ED.sel = new Set(ids); edApagar(!!a.fechar_buraco); return { resultado: `apaguei ${ids.length} clipe(s)` };
    }
    case 'adicionar_faixa': {
      const tipo = a.tipo; if (!['v', 'a', 't'].includes(tipo)) throw new Error('tipo deve ser v, a ou t');
      let f; edMudar(() => {
        const n = p.faixas.filter(x => x.tipo === tipo).length + 1;
        f = { id: tipo + edId(), tipo, nome: a.nome || (tipo === 'v' ? 'Vídeo ' : tipo === 'a' ? 'Áudio ' : 'Legenda ') + n };
        if (tipo === 't') f.estilo = edEstiloNovo();
        tipo === 'a' ? p.faixas.push(f) : p.faixas.unshift(f);
      });
      return { resultado: { faixa: f.id } };
    }
    case 'alterar_faixa': {
      const f = edIaFaixa(a.faixa);
      edMudar(() => {
        if (a.nome != null) f.nome = String(a.nome);
        if (a.oculta != null) f.oculta = !!a.oculta;
        if (a.mudo != null && f.tipo !== 't') f.mudo = !!a.mudo;
        if (a.som && f.tipo !== 't') {
          const s = { ...ED_SOM_PRONTO.nada, ...(f.som || {}), ...a.som };
          s.ruido = Math.max(0, Math.min(2, +s.ruido || 0)); s.ganho = Math.max(-12, Math.min(12, +s.ganho || 0)); s.abaixar = Math.max(0, Math.min(40, +s.abaixar || 0));
          s.gate = !!s.gate; s.nivelar = !!s.nivelar; if (!(s.eq in ED_EQ)) s.eq = '';
          f.som = s;
        }
        if (a.estilo && f.tipo === 't') {
          const e = a.estilo.preset && ED_ESTILOS[a.estilo.preset] ? { ...f.estilo, ...ED_ESTILOS[a.estilo.preset], nome: undefined, ...a.estilo } : { ...f.estilo, ...a.estilo };
          f.estilo = e;
        }
      });
      return { resultado: 'feito' };
    }
    case 'adicionar_texto': {
      let c; edMudar(() => {
        const f = a.faixa && edFaixa(a.faixa)?.tipo === 't' ? edFaixa(a.faixa) : edFaixaTexto();
        c = { id: edId(), faixa: f.id, ini: Math.max(0, +a.ini || 0), de: 0, dur: Math.max(0.2, +a.dur || 3), texto: String(a.texto ?? '') };
        p.clipes.push(c);
      });
      return { resultado: { clipe: c.id, faixa: c.faixa } };
    }
    case 'transicao': {
      const c = edIaClipe(a.clipe); if (!edAnterior(c)) throw new Error('este clipe não começa logo depois de outro na mesma faixa (não há emenda)');
      edMudar(() => { if (a.tipo === 'nenhuma') delete c.tr; else c.tr = { tipo: a.tipo === 'preto' ? 'preto' : 'dissolver', d: Math.max(0.1, Math.min(5, +a.dur || 1)) }; });
      return { resultado: 'feito' };
    }
    case 'transcrever': {
      const c = edIaClipe(a.clipe); if (edEhTexto(c)) throw new Error('este é um clipe de texto');
      if (ED.transc) throw new Error('já estou transcrevendo outro trecho; espere terminar (veja transcrevendo em ver_projeto)');
      ED.transc = { clipe: c.id, pc: 0 }; edTrEstado();
      enviar({ tipo: 'edTranscrever', clipe: c.id, midia: c.midia, de: c.de || 0, dur: c.dur });
      return { resultado: `transcrevendo ${c.dur.toFixed(0)} s (uns ${Math.ceil(c.dur * 3 / 60)} min); as legendas aparecem na faixa de legenda quando terminar` };
    }
    case 'desfazer': if (!ED.desf.length) return { resultado: 'nada para desfazer' }; edDesfazer(); return { resultado: 'desfeito' };
    case 'refazer': if (!ED.ref.length) return { resultado: 'nada para refazer' }; edRefazer(); return { resultado: 'refeito' };
    case 'novo_projeto': {
      edSalvar(true); edAbrirProjeto(edProjNovo());
      if (a.nome) { ED.proj.nome = String(a.nome); $('#edNome').value = ED.proj.nome; }
      if (a.formato === '169') { ED.proj.formato = '169'; $('#edFmt169').checked = true; edTela(); }
      edTudo(); edSalvar(true); return { resultado: { nome: ED.proj.nome } };
    }
    case 'gerar_video': {
      if (ED.rodando) throw new Error('já está gerando um vídeo: ' + ($('#edEstado')?.textContent || ''));
      if (!p.clipes.length) throw new Error('a timeline está vazia');
      if (p.clipes.some(c => !edEhTexto(c) && !edMidiaPronta(ED.midias.get(c.midia)))) throw new Error('há mídias ainda sendo preparadas');
      edPausar(); clearTimeout(ED.salvarT);
      enviar({ tipo: 'edSalvar', nome: p.nome, projeto: p }); enviar({ tipo: 'edGerar', projeto: p });
      return { resultado: `começou a gerar "${p.nome}" (${edFim().toFixed(1)} s); acompanhe o estado por ver_projeto` };
    }
  }
  throw new Error('ferramenta desconhecida: ' + nome);
}
const ED_IA_NOMES = { ver_projeto: 'lendo o projeto', ver_biblioteca: 'olhando a biblioteca', ver_tela: 'olhando a prévia', adicionar_midia: 'pondo mídia', alterar_clipe: 'ajustando clipe', cortar: 'cortando', apagar_clipes: 'apagando clipes', adicionar_faixa: 'criando faixa', alterar_faixa: 'ajustando faixa', adicionar_texto: 'pondo texto', transicao: 'transição', transcrever: 'transcrevendo', desfazer: 'desfazendo', refazer: 'refazendo', novo_projeto: 'projeto novo', gerar_video: 'gerando o vídeo', img_ver: 'olhando a arte', img_tela: 'olhando a arte', img_nova: 'arte nova', img_por: 'pondo na arte', img_desenhar: 'desenhando', img_gerar: 'pintando a ilustração', img_alterar: 'ajustando a arte', img_fundo: 'mudando o fundo', img_ordem: 'arrumando as camadas', img_apagar: 'apagando da arte', img_tamanho: 'mudando o tamanho', img_desfazer: 'desfazendo', img_salvar: 'salvando a arte' };
window.chrome?.webview?.addEventListener('message', async e => {
  const m = e.data; if (m?.tipo !== 'iaPedido') return;
  if (m.nome !== 'mostrar_edicao') edIaAviso('IA: ' + (ED_IA_NOMES[m.nome] || m.nome));
  try { const r = await edIaExecutar(m.nome, m.args || {}); enviar({ tipo: 'iaResposta', pid: m.pid, ...r }); }
  catch (err) { enviar({ tipo: 'iaResposta', pid: m.pid, erro: String(err?.message || err) }); }
});
// janela 🤖 IA (no alto)
$('#btnIA').onclick = () => $('#dlgIA').showModal();
$('#iaFechar').onclick = () => $('#dlgIA').close();
$('#iaLigado').onchange = e => enviar({ tipo: 'iaLigar', on: e.target.checked });
$('#iaExtensao').onclick = () => enviar({ tipo: 'iaExtensao' });
window.chrome?.webview?.addEventListener('message', e => {
  const m = e.data; if (m?.tipo !== 'iaEstado') return;
  $('#iaLigado').checked = !!m.ligado; $('#btnIA').classList.toggle('on', !!m.ligado);
  if (m.exe) ED.iaExe = m.exe, ED.iaDados = m.dados;
  if (ED.iaExe) $('#iaCmd').textContent = `"${ED.iaExe}" --mcp`;
  $('#iaSit').textContent = m.erro ? '⚠ ' + m.erro : m.extensao ? '🧩 Extensão criada: ' + m.extensao.split('\\').pop() : m.ligado ? '🟢 Ligado: a IA já pode usar a Edição.' : '⚪ Desligado.';
});

window.chrome?.webview?.addEventListener('message', e => {
  const m = e.data; if (!m?.tipo?.startsWith('ed')) return;
  switch (m.tipo) {
    case 'edMidias': for (const x of m.midias || []) ED.midias.set(x.id, x); if (ED.proj) edTudo(); break;
    case 'edMidia': {
      const x = m.midia; ED.midias.set(x.id, x); ED.ondas.delete(x.id);
      if (!ED.proj) break;
      if (edMidiaPronta(x) && ED.pend.has(x.id)) { ED.pend.delete(x.id); edMudar(() => edAdicionar(x.id, null, null)); }
      else if (ED.proj.midias.includes(x.id)) { edDesenharMidias(); if (edMidiaPronta(x)) edDesenharTimeline(); }
      break;
    }
    case 'edImportadas': {
      for (const x of m.midias || []) if (x) ED.midias.set(x.id, x);
      if (m.fora?.length) alert('Estes arquivos não são vídeo, imagem nem áudio que o Studio conheça:\n' + m.fora.join('\n'));
      if (!ED.proj) edAbrirProjeto(null);
      if (m.novo && ED.proj.clipes.length && confirm('Abrir este vídeo num projeto novo?\n\nOK = projeto novo · Cancelar = acrescentar no projeto aberto')) { edSalvar(true); edAbrirProjeto(edProjNovo()); }
      edMudar(() => {
        for (const id of m.ids || []) {
          if (!ED.proj.midias.includes(id)) ED.proj.midias.push(id);
          if (m.novo) { if (edMidiaPronta(ED.midias.get(id))) edAdicionar(id, null, null); else ED.pend.add(id); }
        }
      });
      break;
    }
    case 'edProjetos': {
      const l = m.projetos || [];
      $('#edProjetos').innerHTML = '<option value="">📂 Abrir projeto…</option>' + l.map(p => `<option value="${esc(p.nome)}">${esc(p.nome)} · ${esc(p.quando)}</option>`).join('');
      if (!ED.proj) {
        const ult = localStorage.getItem('ed.ultimo');
        if (ult && l.some(p => p.nome === ult)) enviar({ tipo: 'edAbrir', nome: ult }); else edAbrirProjeto(null);
      }
      break;
    }
    case 'edProjeto': {
      let p = null; try { p = m.projeto ? JSON.parse(m.projeto) : null; } catch { }
      edAbrirProjeto(p); if (!p) { ED.proj.nome = m.nome || ED.proj.nome; $('#edNome').value = ED.proj.nome; }
      break;
    }
    case 'edEstado':
      $('#edEstado').textContent = m.texto || ''; ED.rodando = !!m.rodando;
      $('#edGerar').disabled = ED.rodando; $('#edParar').hidden = !ED.rodando;
      break;
    case 'edFeitos': edDesenharFeitos(m); break;
    case 'edPreouvido': {
      ED.preouvindo = false; const st = $('#edSomEst');
      if (m.erro) { if (st) st.textContent = ''; alert(m.erro); break; }
      ED.audioPrev?.pause(); ED.audioPrev = new Audio(m.url); ED.audioPrev.play().catch(() => { });
      if (st) st.textContent = '▶ tocando 15 s com os filtros';
      ED.audioPrev.onended = () => { const s2 = $('#edSomEst'); if (s2) s2.textContent = ''; };
      break;
    }
    case 'edTranscrevendo': ED.transc = { clipe: m.clipe, pc: m.pc }; edTrEstado(); break;
    case 'edTranscrito': {
      ED.transc = null; edTrEstado();
      if (m.erro) { alert(m.erro); break; }
      const c = edClipe(m.clipe); if (!c || !m.falas?.length) break;
      edMudar(() => {
        const f = edFaixaTexto();
        // transcreveu de novo o mesmo clipe: troca as legendas antigas dele
        ED.proj.clipes = ED.proj.clipes.filter(x => !(x.faixa === f.id && x.origem === c.id));
        for (const fa of m.falas) ED.proj.clipes.push({ id: edId(), faixa: f.id, ini: c.ini + fa.i, de: 0, dur: Math.max(0.3, fa.f - fa.i), texto: fa.t, origem: c.id });
      });
      break;
    }
  }
});
edTela();
requestAnimationFrame(edLoop);
