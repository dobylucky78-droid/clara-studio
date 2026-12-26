'use strict';
/*
 * Aba ✂ Cortes do Studio: a mesma do Cast (web\cortes.js, 0.1.27), para qualquer vídeo e com a transcrição opcional.
 * Fora desta primeira versão (ver BACKLOG do Studio): nuvem, envio ao YouTube e capa do corte.
 * O vídeo toca de https://videos.local/ (a pasta do Studio, só leitura). Quem prepara, transcreve e corta é o programa
 * (o motor do Cast: Motor\Vertical.cs e Motor\Cortes.cs). Usa do app.js: $, $$, esc, enviar.
 */
const CT = { videos: [], arquivo: '', falas: [], cand: [], ini: null, fim: null, pararEm: null, transcrito: false };
const ctTempo = s => { s = Math.max(0, s || 0); const m = Math.floor(s / 60), r = Math.floor(s % 60); return `${m}:${String(r).padStart(2, '0')}`; };
const ctSeg = t => { t = (t || '').trim().replace(',', '.'); if (!t) return null; const p = t.split(':').map(Number); return p.some(isNaN) ? null : p.reduce((a, v) => a * 60 + v, 0); };
const ctLs = (k, v) => { try { if (v === undefined) return localStorage.getItem(k) || ''; localStorage.setItem(k, v); } catch { return ''; } };

function ctMsg(t) {
  const el = $('#ctEstado');
  el.innerHTML = esc(t || '').replace(/https:\/\/[^\s<"]+/g, u => `<a href="#" data-link="${u}">abrir a página</a>`);
}
$('#ctEstado').addEventListener('click', e => { const a = e.target.closest('[data-link]'); if (a) { e.preventDefault(); enviar({ tipo: 'abrirLink', url: a.dataset.link }); } });

// cada vídeo: ☑ (no modo marcar) + o item + 🗑
const ctChave = (nome, corte) => (corte ? 'c:' : 'h:') + nome;
const ctMb = b => !b ? '' : b >= 1073741824 ? (b / 1073741824).toLocaleString('pt-BR', { maximumFractionDigits: 1 }) + ' GB' : Math.max(1, Math.round(b / 1048576)) + ' MB';
const ctMarca = (nome, corte) => CT.marcar ? `<input type="checkbox" data-marca="${esc(ctChave(nome, corte))}" ${CT.marcados?.has(ctChave(nome, corte)) ? 'checked' : ''} title="Marcar para apagar">` : '';
const ctLixo = (nome, corte) => `<button class="peq ct-lixo" data-lixo="${esc(nome)}" data-corte="${corte ? 1 : ''}" title="Apagar…">🗑</button>`;
// "<vídeo> - corte 15m54-16m42.mp4" → base (o vídeo), rótulo "15:54 – 16:42" e duração "48 s"
const ctHms = (h, m, s) => (+h || 0) * 3600 + (+m || 0) * 60 + (+s || 0);
const ctRelogio = t => { const h = Math.floor(t / 3600), m = Math.floor(t % 3600 / 60), s = t % 60; return (h ? h + ':' + String(m).padStart(2, '0') : m) + ':' + String(s).padStart(2, '0'); };
function ctPartesCorte(nome) {
  const sem = nome.replace(/\.mp4$/i, ''), i = sem.lastIndexOf(' - corte ');
  if (i < 0) return { base: 'Outros cortes', rotulo: sem, dur: '' };
  const base = sem.slice(0, i), resto = sem.slice(i + 9);
  const r = resto.match(/^(?:(\d+)h)?(\d+)m(\d+)-(?:(\d+)h)?(\d+)m(\d+)(.*)$/);
  if (!r) return { base, rotulo: resto, dur: '' };
  const a = ctHms(r[1], r[2], r[3]), b = ctHms(r[4], r[5], r[6]), d = Math.max(0, b - a);
  return { base, rotulo: `${ctRelogio(a)} – ${ctRelogio(b)}${r[7] ? ' ' + r[7].trim() : ''}`, dur: d >= 60 ? `${Math.floor(d / 60)} min ${d % 60 ? (d % 60) + ' s' : ''}`.trim() : d + ' s' };
}
// "Santa Missa · Natal … — Solenidade · 24_12 19h 0h32m31-0h50m46" → "Santa Missa · 24_12 19h" (o nome inteiro fica no title)
function ctBaseCurta(base) {
  const b = base.replace(/\s+\d+h\d+m\d+-\d+h\d+m\d+$/, '').trim(), p = b.split(' · ');
  return p.length >= 3 ? p[0] + ' · ' + p[p.length - 1] : b;
}
function ctRenderLista(m) {
  CT.videos = m.videos || []; CT.temModelo = !!m.temModelo; CT.rodando = !!m.rodando;
  $('#ctVideos').innerHTML = CT.videos.map(v => `<div class="ct-linha">${ctMarca(v.arquivo, false)}<div class="ct-item ${v.arquivo === CT.arquivo ? 'sel' : ''}" role="button" tabindex="0" data-arq="${esc(v.arquivo)}" style="border:1px solid var(--bd);border-radius:10px;cursor:pointer;${v.arquivo === CT.arquivo ? 'border-color:var(--ac);background:var(--acx)' : 'background:var(--pn2)'}">
      <b>${esc(v.nome)}</b><span class="dica">${esc(v.quando)} · ${v.transcrito ? `${v.candidatos} sugest${v.candidatos === 1 ? 'ão' : 'ões'}` : 'sem transcrição'}${v.tamanho ? ' · ' + ctMb(v.tamanho) : ''}</span>
      ${v.transcrito ? '' : `<button class="peq ct-tr" data-transcrever="${esc(v.arquivo)}" ${CT.temModelo && !CT.rodando ? '' : 'disabled'} title="${CT.temModelo ? 'Transcreve neste computador (dá a legenda e as sugestões de corte). Um vídeo de 10 min leva alguns minutos.' : 'Baixe antes o modelo de fala (abaixo)'}">📝 Transcrever</button>`}</div>${ctLixo(v.arquivo, false)}</div>`).join('')
    || '<p class="dica">Nenhum vídeo ainda. Use "➕ Trazer vídeo do computador…" acima.</p>';
  CT.cortes = m.cortes || [];
  // (26/12/2026) cartões agrupados pelo vídeo de origem: na coluna estreita o nome inteiro quebrava palavra por palavra
  const grupos = new Map();
  for (const c of CT.cortes) { const p = ctPartesCorte(c.nome); if (!grupos.has(p.base)) grupos.set(p.base, []); grupos.get(p.base).push({ c, p }); }
  $('#ctProntos').innerHTML = [...grupos].map(([base, itens]) => `<div class="ct-grupo">
      <div class="ct-grupo-tit" title="${esc(base)}">🎬 ${esc(ctBaseCurta(base))}</div>
      ${itens.map(({ c, p }) => `<div class="ct-linha ct-cartao">${ctMarca(c.nome, true)}<div class="ct-corpo" title="${esc(c.nome.replace(/\.mp4$/i, ''))}">
        <div class="ct-cartao-nome">✂ ${esc(p.rotulo)}</div>
        <div class="dica">${[p.dur, c.tamanho ? ctMb(c.tamanho) : ''].filter(Boolean).join(' · ')}</div>
        <div class="ct-botoes"><button class="peq" data-pub="${esc(c.nome)}">Publicar…</button><button class="peq" data-som="${esc(c.nome)}" title="Acertar o som com a imagem (voz adiantada ou atrasada), sem refazer o corte">🔊</button><button class="peq" data-editar="${esc(c.nome)}" title="Abrir na 🎞 Edição">✏</button>${ctLixo(c.nome, true)}</div>
      </div></div>`).join('')}</div>`).join('') || '<p class="dica">Nenhum ainda.</p>';
  $('#ctNHom').textContent = CT.videos.length ? `(${CT.videos.length})` : '';
  $('#ctNCor').textContent = CT.cortes.length ? `(${CT.cortes.length})` : '';
  $('#ctModelo').hidden = !!m.temModelo;
  const sel = $('#ctMusica'), atual = sel.value || ctLs('ctMusica');
  const vin = (id, vazio) => { const s = $(id), at = s.value || ctLs(id); s.innerHTML = `<option value="">${vazio}</option>` + (m.vinhetas || []).map(x => `<option value="${esc(x)}" ${x === at ? 'selected' : ''}>${esc(x.replace(/\.[^.]+$/, ''))}</option>`).join(''); };
  vin('#ctAbertura', '— nenhuma —'); vin('#ctEncerramento', '— nenhum —');
  sel.innerHTML = '<option value="">— nenhuma —</option>' + (m.musicas || []).map(x => `<option value="${esc(x)}" ${x === atual ? 'selected' : ''}>${esc(x.replace(/\.[^.]+$/, ''))}</option>`).join('');
  // o vídeo aberto acabou de ser transcrito: recarrega o texto
  const aberto = CT.videos.find(v => v.arquivo === CT.arquivo);
  if (aberto && aberto.transcrito && !CT.transcrito) enviar({ tipo: 'cortesAbrir', arquivo: CT.arquivo });
}

function ctAbrir(arq) {
  CT.arquivo = arq; CT.falas = []; CT.cand = []; CT.ini = CT.fim = null; CT.transcrito = false;
  $$('#ctVideos .ct-item').forEach(b => { const s = b.dataset.arq === arq; b.classList.toggle('sel', s); b.style.borderColor = s ? 'var(--ac)' : 'var(--bd)'; b.style.background = s ? 'var(--acx)' : 'var(--pn2)'; });
  $('#ctVideo').src = 'https://videos.local/' + encodeURIComponent(arq);
  $('#ctFalas').innerHTML = '<p class="dica">Carregando…</p>'; $('#ctCandidatos').innerHTML = '';
  ctMarcar();
  enviar({ tipo: 'cortesAbrir', arquivo: arq });
}

function ctRenderTexto(m) {
  if (m.arquivo !== CT.arquivo) return;
  CT.falas = m.falas || []; CT.cand = (m.candidatos || []).filter(c => !ctDescartado(c)); CT.transcrito = !!m.falas;
  $('#ctSugBarra').hidden = !m.falas;
  $('#ctGerarDica').textContent = m.falas ? 'com legenda' : 'sem legenda (vídeo sem transcrição)';
  if (!m.falas) {
    $('#ctFalas').innerHTML = '<p class="dica">Este vídeo não tem transcrição (é opcional). Dá para tocar o vídeo, marcar o trecho com ⟦ aqui e aqui ⟧ e gerar o corte sem legenda. Para ter legenda e sugestões, use 📝 Transcrever na lista à esquerda.</p>';
    $('#ctCandidatos').innerHTML = '<p class="dica">As sugestões aparecem depois da transcrição.</p>';
    return;
  }
  ctRenderCand();
  ctRenderFalas();
}
// 👎 descartados ficam lembrados por vídeo (não voltam nas próximas buscas)
const ctDescLer = () => { try { return JSON.parse(ctLs('ctDesc:' + CT.arquivo) || '[]'); } catch { return []; } };
const ctDescartado = c => ctDescLer().some(([a, b]) => Math.abs(a - c.I) < 0.5 && Math.abs(b - c.F) < 0.5);
function ctRenderCand(aviso = '') {
  $('#ctCandidatos').innerHTML = (aviso ? `<p class="dica" style="color:var(--ac)">${esc(aviso)}</p>` : '') + (CT.cand.map((c, k) => `<div class="ct-cand" data-k="${k}">
      <div class="linha" style="justify-content:space-between;align-items:center"><b>${ctTempo(c.I)}–${ctTempo(c.F)} · ${Math.round(c.F - c.I)} s</b>
        <span><button class="peq" data-a="ver">▶ Ver</button> <button class="peq" data-a="usar">Usar este trecho</button> <button class="peq" data-a="descartar" title="Tirar da lista (não volta nas próximas buscas deste vídeo)">👎</button></span></div>
      <div class="dica">${esc(c.Motivo || '')}</div>
      <div class="ct-cand-txt">${esc(c.Texto)}</div></div>`).join('') || '<p class="dica">Nenhuma sugestão com essas escolhas. Troque a duração ou o assunto, ou marque o trecho na transcrição.</p>');
}
function ctSugPedir(novo) {
  if (!CT.arquivo || !CT.falas.length) return;
  const [min, max] = $('#ctSugDur').value.split('-').map(Number);
  const dentro = $('#ctSugDentro').checked;
  if (dentro && (CT.ini == null || CT.fim == null)) return alert('Marque antes o início e o fim do trecho onde procurar.');
  const excluir = [...ctDescLer(), ...(novo ? [] : CT.cand.map(c => [c.I, c.F]))];
  $('#ctCandidatos').insertAdjacentHTML('afterbegin', '<p class="dica">🔎 procurando…</p>');
  enviar({ tipo: 'cortesSugerir', arquivo: CT.arquivo, novo, min, max, palavras: $('#ctSugPal').value, de: dentro ? CT.ini : null, ate: dentro ? CT.fim : null, excluir, quantos: 5 });
}
$('#ctSugProcurar').onclick = () => ctSugPedir(true);
$('#ctSugMais').onclick = () => ctSugPedir(false);
$('#ctSugPal').addEventListener('keydown', e => { if (e.key === 'Enter') ctSugPedir(true); });
function ctRenderFalas() {
  $('#ctFalas').innerHTML = CT.falas.map((f, i) => {
    const dentro = CT.ini != null && CT.fim != null && f.I >= CT.ini - 0.05 && f.F <= CT.fim + 0.05;
    const sug = CT.cand.some(c => f.I >= c.I - 0.05 && f.F <= c.F + 0.05);
    return `<div class="ct-fala ${dentro ? 'marcada' : ''} ${sug ? 'sug' : ''}" data-i="${i}"><span class="t">${ctTempo(f.I)}</span><span class="x">${esc(f.T)}</span></div>`;
  }).join('');
}
function ctMarcar() {
  $('#ctIni').value = CT.ini != null ? ctTempo(CT.ini) : '';
  $('#ctFim').value = CT.fim != null ? ctTempo(CT.fim) : '';
  const d = CT.ini != null && CT.fim != null ? CT.fim - CT.ini : 0;
  $('#ctDur').textContent = d > 0 ? `${Math.round(d)} s` + (d > 90 ? ' · longo (até 90 s alcança mais gente; o Reels aceita até 3 min)' : '') : '';
  ctTotal();
  $$('#ctFalas .ct-fala').forEach(el => {
    const f = CT.falas[+el.dataset.i];
    el.classList.toggle('marcada', CT.ini != null && CT.fim != null && f.I >= CT.ini - 0.05 && f.F <= CT.fim + 0.05);
  });
}
function ctTocar(ini, fim) {
  const v = $('#ctVideo'); if (!v.src) return;
  v.currentTime = ini; CT.pararEm = fim; v.play().catch(() => {});
}

window.chrome?.webview?.addEventListener('message', e => {
  const m = e.data; if (!m || typeof m !== 'object') return;
  if (m.tipo === 'cortesLista') ctRenderLista(m);
  else if (m.tipo === 'cortesTexto') ctRenderTexto(m);
  else if (m.tipo === 'cortesMsg' || m.tipo === 'cortesApagado') ctMsg(m.texto);
  else if (m.tipo === 'cortesMais' && m.arquivo === CT.arquivo) {
    const novos = (m.candidatos || []).filter(c => !ctDescartado(c));
    if (m.novo) CT.cand = novos;
    else CT.cand = [...CT.cand, ...novos].sort((a, b) => a.I - b.I);
    ctRenderCand(!novos.length ? (m.novo ? '' : 'Não achei mais trechos diferentes com essas escolhas.') : m.novo ? '' : `➕ ${novos.length} trecho${novos.length > 1 ? 's' : ''} a mais.`);
    ctRenderFalas();
  }
  // o andamento (versão em pé, transcrição, corte) chega a cada segundo
  else if (m.tipo === 'estado') {
    $('#ctGerar').disabled = !!m.ocupado; $('#ctBaixar').disabled = !!m.ocupado; $('#ctTrzBtn').disabled = !!m.ocupado;
    $$('#ctVideos [data-transcrever]').forEach(b => b.disabled = !!m.ocupado || !CT.temModelo);
    CT.rodando = !!m.ocupado;
    if (m.texto && m.texto !== CT.ultEstado) { CT.ultEstado = m.texto; $('#ctEstado').textContent = m.texto; }
  }
});
$('#ctVideos').addEventListener('click', e => {
  const t = e.target.closest('[data-transcrever]');
  if (t) { e.stopPropagation(); t.disabled = true; enviar({ tipo: 'cortesTranscrever', arquivo: t.dataset.transcrever }); return; }
  const b = e.target.closest('[data-arq]'); if (b) ctAbrir(b.dataset.arq);
});
$('#ctVideos').addEventListener('keydown', e => { if (e.key === 'Enter' && e.target.dataset?.arq) ctAbrir(e.target.dataset.arq); });
$('#ctCandidatos').addEventListener('click', e => {
  const b = e.target.closest('[data-a]'), c = CT.cand[+e.target.closest('[data-k]')?.dataset.k]; if (!b || !c) return;
  if (b.dataset.a === 'descartar') {
    ctLs('ctDesc:' + CT.arquivo, JSON.stringify([...ctDescLer(), [c.I, c.F]]));
    CT.cand = CT.cand.filter(x => x !== c); ctRenderCand(); ctRenderFalas();
    return;
  }
  if (b.dataset.a === 'ver') ctTocar(c.I, c.F);
  CT.ini = c.I; CT.fim = c.F; ctMarcar();
});
$('#ctFalas').addEventListener('click', e => {
  const el = e.target.closest('.ct-fala'); if (!el || e.target.isContentEditable) return;
  const f = CT.falas[+el.dataset.i];
  if (e.altKey) { ctTirarAdd([[f.I, f.F]]); return; }      // Alt+clique: tira a frase do corte
  if (e.shiftKey && CT.ini != null) CT.fim = Math.max(f.F, CT.ini + 1);
  else { CT.ini = f.I; if (CT.fim == null || CT.fim <= f.I) CT.fim = null; $('#ctVideo').currentTime = f.I; }
  ctMarcar();
});
// corrigir o texto de uma frase (duplo clique; Enter ou sair do campo grava)
$('#ctFalas').addEventListener('dblclick', e => {
  const x = e.target.closest('.ct-fala')?.querySelector('.x'); if (!x) return;
  x.contentEditable = 'true'; x.focus();
});
$('#ctFalas').addEventListener('keydown', e => { if (e.key === 'Enter' && e.target.isContentEditable) { e.preventDefault(); e.target.blur(); } });
$('#ctFalas').addEventListener('focusout', e => {
  const x = e.target; if (!x.isContentEditable) return;
  x.contentEditable = 'false';
  const i = +x.closest('.ct-fala').dataset.i, t = x.textContent.trim();
  if (t && t !== CT.falas[i].T) { CT.falas[i].T = t; enviar({ tipo: 'corteFala', arquivo: CT.arquivo, i, texto: t }); }
});
$('#ctIni').onchange = () => { CT.ini = ctSeg($('#ctIni').value); ctMarcar(); };
$('#ctFim').onchange = () => { CT.fim = ctSeg($('#ctFim').value); ctMarcar(); };
// sem transcrição: marca pelo ponto do vídeo
$('#ctMarcaIni').onclick = () => { if (!CT.arquivo) return; CT.ini = Math.round($('#ctVideo').currentTime * 10) / 10; if (CT.fim != null && CT.fim <= CT.ini) CT.fim = null; ctMarcar(); };
$('#ctMarcaFim').onclick = () => { if (!CT.arquivo) return; const t = Math.round($('#ctVideo').currentTime * 10) / 10; if (CT.ini != null && t <= CT.ini) return alert('O fim precisa ser depois do início.'); CT.fim = t; ctMarcar(); };
$('#ctVer').onclick = () => { if (CT.ini != null) ctTocar(CT.ini, CT.fim ?? CT.ini + 60); };
$('#ctVideo').addEventListener('timeupdate', e => { if (CT.pararEm != null && e.target.currentTime >= CT.pararEm) { e.target.pause(); CT.pararEm = null; } });
$('#ctGerar').onclick = () => {
  if (!CT.arquivo) return alert('Escolha um vídeo à esquerda.');
  if (CT.ini == null || CT.fim == null || CT.fim - CT.ini < 3) return alert('Marque o início e o fim do trecho (⟦ aqui e aqui ⟧ no vídeo, clique e Shift+clique nas frases, ou escreva os tempos).');
  $('#ctAudio').pause();
  const tirar = ctTirarLer();
  if (tirar === null) return alert('Em "Tirar do meio", escreva início-fim separados por ponto e vírgula (ex.: 1:20,9-1:24,2; 2:05-2:07).');
  const nomes = [];
  for (const row of $$('.ct-trecho:has(.ctNm)')) {
    const nome = row.querySelector('.ctNm').value.trim(); if (!nome) continue;
    const t = ctSeg(row.querySelector('.ctNt').value);
    if (t == null) return alert(`Escreva em que tempo aparece o nome "${nome}" (ex.: 0:00 ou 1:02).`);
    nomes.push({ nome, funcao: row.querySelector('.ctFn').value.trim(), t });
  }
  enviar({ tipo: 'corteGerar', arquivo: CT.arquivo, ini: CT.ini, fim: CT.fim, musica: $('#ctMusica').value, volume: +$('#ctVolume').value, abertura: $('#ctAbertura').value, encerramento: $('#ctEncerramento').value,
    tirar, nomes, brasao: $('#ctBrasao').checked, caber: $('#ctCaber').checked });
};

// "Tirar do meio": "1:20,9-1:24,2; 2:05-2:07" ⇄ [[80.9, 84.2], [125, 127]]
const ctTempoDec = s => { const m = Math.floor(s / 60), r = s - m * 60; return `${m}:${r < 10 ? '0' : ''}${r.toFixed(1).replace('.', ',')}`; };
function ctTirarLer() {
  const txt = $('#ctTirar').value.trim(); if (!txt) return [];
  const out = [];
  for (const parte of txt.split(';').map(x => x.trim()).filter(Boolean)) {
    const [a, b] = parte.split('-').map(ctSeg);
    if (a == null || b == null || b <= a) return null;
    out.push([a, b]);
  }
  return out.sort((x, y) => x[0] - y[0]);
}
function ctTirarAdd(lista) {
  const atual = ctTirarLer() || [];
  const todos = [...atual, ...lista].sort((x, y) => x[0] - y[0]);
  $('#ctTirar').value = todos.map(([a, b]) => `${ctTempoDec(a)}-${ctTempoDec(b)}`).join('; ');
  ctTotal();
}
// quanto fica o corte, já sem os pedaços (as vinhetas não entram na conta)
function ctTotal() {
  const el = $('#ctTotal'); if (!el) return;
  if (CT.ini == null || CT.fim == null) { el.textContent = ''; return; }
  const tirar = ctTirarLer() || [];
  const fora = tirar.reduce((s, [a, b]) => s + Math.max(0, Math.min(b, CT.fim) - Math.max(a, CT.ini)), 0);
  const d = CT.fim - CT.ini - fora;
  el.textContent = `trecho: ${ctTempo(d)}${fora > 0 ? ` (sem ${Math.round(fora)} s tirados)` : ''}` + (d > 175 ? ' · com as vinhetas deve passar de 3 min' : '');
}
$('#ctTirar').addEventListener('input', ctTotal);
$('#ctPausas').onclick = () => {
  if (CT.ini == null || CT.fim == null) return alert('Marque antes o início e o fim do trecho.');
  if (!CT.falas.length) return alert('Este vídeo não tem transcrição: as pausas são achadas pelo texto. Use 📝 Transcrever na lista.');
  const novas = [];
  const fs = CT.falas.filter(f => f.F > CT.ini && f.I < CT.fim);
  for (let k = 0; k + 1 < fs.length; k++) {
    const gap = fs[k + 1].I - fs[k].F;
    if (gap > 1.5) novas.push([+(fs[k].F + 0.25).toFixed(1), +(fs[k + 1].I - 0.25).toFixed(1)]);
  }
  if (!novas.length) return alert('Não achei pausas de mais de 1,5 s neste trecho.');
  ctTirarAdd(novas);
};
$('#ctPasta').onclick = () => enviar({ tipo: 'cortesPasta' });
$('#ctBaixar').onclick = () => enviar({ tipo: 'cortesModelo' });
// música de fundo: escolher, ouvir no volume do corte (toca junto com o vídeo, para sentir a mistura)
const ctVol = () => { const v = +$('#ctVolume').value; $('#ctVolumeTxt').textContent = v + '%'; $('#ctAudio').volume = Math.min(1, v / 100); ctLs('ctVolume', String(v)); };
$('#ctVolume').value = ctLs('ctVolume') || 10; ctVol();
$('#ctVolume').oninput = ctVol;
$('#ctMusica').onchange = () => { ctLs('ctMusica', $('#ctMusica').value); const a = $('#ctAudio'); a.pause(); a.removeAttribute('src'); $('#ctOuvir').textContent = '♪ Ouvir'; };
$('#ctOuvir').onclick = () => {
  const a = $('#ctAudio'), mus = $('#ctMusica').value; if (!mus) return alert('Escolha uma música (ou coloque músicas na pasta).');
  if (!a.paused) { a.pause(); $('#ctOuvir').textContent = '♪ Ouvir'; return; }
  a.src = 'https://videos.local/' + encodeURIComponent('Músicas de fundo') + '/' + encodeURIComponent(mus); ctVol();
  a.play().catch(() => {}); $('#ctOuvir').textContent = '■ Parar';
};
$('#ctMusicasPasta').onclick = () => enviar({ tipo: 'cortesMusicasPasta' });
$('#ctVinhetasPasta').onclick = () => enviar({ tipo: 'cortesVinhetasPasta' });
['#ctAbertura', '#ctEncerramento'].forEach(id => $(id).onchange = () => ctLs(id, $(id).value));

// ---------- publicar um corte à mão (Instagram/Facebook pela Meta, YouTube Studio) ----------
$('#ctProntos').addEventListener('click', e => {
  const ed = e.target.closest('[data-editar]'); if (ed) return edEditar('cortes', ed.dataset.editar);
  const so = e.target.closest('[data-som]'); if (so) return ctSomAbrir(so.dataset.som);
  const b = e.target.closest('[data-pub]'); if (!b) return;
  CT.pub = b.dataset.pub;
  const base = CT.pub.replace(/\.mp4$/i, '').replace(/\s*-\s*corte\s+[\dmh-]+$/i, '').replace(' (em pé)', '').trim();
  $('#ctPubNome').textContent = '✂ ' + CT.pub.replace(/\.mp4$/i, '');
  $('#ctPubLegenda').value = `${base}\n\n${ctLs('ctPubFim') || '#fé #igreja #pascom'}`;
  $('#ctPub').hidden = false;
  $('#ctPub').scrollIntoView({ block: 'nearest' });
});
// o fim da legenda (as hashtags) fica lembrado para o próximo corte
const ctPubGuardarFim = () => { const p = $('#ctPubLegenda').value.split(/\n\s*\n/); if (p.length > 1) ctLs('ctPubFim', p[p.length - 1].trim()); };
const ctPubManual = onde => { ctPubGuardarFim(); enviar({ tipo: 'cortePublicar', nome: CT.pub, onde, legenda: $('#ctPubLegenda').value }); };
$('#ctPubMeta').onclick = () => ctPubManual('meta');
$('#ctPubStudio').onclick = () => ctPubManual('youtube');
$('#ctPubFechar').onclick = () => { $('#ctPub').hidden = true; CT.pub = null; };

// ---------- (25/12/2026) acertar o som de um corte pronto: assiste, muda os ms, aplica no próprio corte (segundos) ----------
const ctSomVer = (nome, novo) => { const v = $('#ctSomVideo'); v.src = 'https://videos.local/Cortes/' + encodeURIComponent(nome) + (novo ? '?v=' + Date.now() : ''); v.load(); };
function ctSomAbrir(nome) {
  CT.som = nome;
  $('#ctSomNome').textContent = '🔊 ' + nome.replace(/\.mp4$/i, '');
  $('#ctSomMs').value = ctLs('ctSomMs') || '300';
  $('#ctSomFeito').textContent = '';
  ctSomVer(nome, true);
  $('#ctSom').hidden = false; $('#ctSom').scrollIntoView({ block: 'nearest' });
}
const ctSomPasso = d => { const i = $('#ctSomMs'); i.value = String((parseInt(i.value, 10) || 0) + d); };
$('#ctSomMenos').onclick = () => ctSomPasso(-50);
$('#ctSomMais').onclick = () => ctSomPasso(50);
$('#ctSomAplicar').onclick = () => {
  const ms = parseInt($('#ctSomMs').value, 10) || 0;
  if (!CT.som || !ms) return;
  if (Math.abs(ms) > 2000) return alert('Use até 2000 ms (2 segundos) para mais ou para menos.');
  ctLs('ctSomMs', String(ms));
  const v = $('#ctSomVideo'); v.pause(); v.removeAttribute('src'); v.load();   // solta o arquivo para o Studio poder trocar
  $('#ctSomAplicar').disabled = true; $('#ctSomFeito').textContent = 'Acertando…';
  enviar({ tipo: 'corteSom', nome: CT.som, ms });
};
$('#ctSomFechar').onclick = () => { const v = $('#ctSomVideo'); v.pause(); v.removeAttribute('src'); v.load(); $('#ctSom').hidden = true; CT.som = null; };
window.chrome?.webview?.addEventListener('message', e => {
  const m = e.data; if (!m || m.tipo !== 'corteSomPronto') return;
  $('#ctSomAplicar').disabled = false;
  if (m.nome !== CT.som) return;
  $('#ctSomFeito').textContent = m.erro ? '⚠ ' + m.erro
    : `✔ Som ${m.ms > 0 ? 'atrasado' : 'adiantado'} ${Math.abs(m.ms)} ms. Assista; se ainda não bateu, aplique mais um ajuste (para desfazer, aplique ${-m.ms}).`;
  ctSomVer(CT.som, true);
});

// ---------- seções da esquerda que abrem e fecham (o Studio lembra) ----------
for (const d of $$('.ct-lado details[data-sec]')) {
  const k = 'ctSec:' + d.dataset.sec, v = ctLs(k);
  if (v) d.open = v === '1';
  d.addEventListener('toggle', () => ctLs(k, d.open ? '1' : '0'));
}
$('.ct-lado').addEventListener('click', e => { if (e.target.closest('summary button')) e.preventDefault(); });

// ---------- 🗑 apagar (Lixeira do Windows) ----------
CT.marcar = false; CT.marcados = new Set();
const ctBaseH = nome => nome.replace(/\.mp4$/i, '').replace(' (em pé)', '');
const ctCortesDe = h => { const pre = ctBaseH(h) + ' - corte '; return CT.cortes.map(c => c.nome).filter(n => n.startsWith(pre)); };
let ctApagando = null;
function ctAbrirApagar(lista) {
  if (!lista.length) return;
  ctApagando = lista;
  const nh = lista.filter(x => !x.corte).length, nc = lista.length - nh;
  $('#apLista').innerHTML = lista.slice(0, 30).map(x => `<div>${x.corte ? '✂ ' : ''}${esc(ctBaseH(x.nome))}</div>`).join('') + (lista.length > 30 ? `<div>… e mais ${lista.length - 30}</div>` : '');
  const juntos = [...new Set(lista.filter(x => !x.corte).flatMap(x => ctCortesDe(x.nome)))].filter(n => !lista.some(x => x.corte && x.nome === n));
  $('#apJuntoL').hidden = !juntos.length; $('#apJunto').checked = false;
  $('#apJuntoTxt').textContent = `Apagar também ${juntos.length === 1 ? 'o corte feito' : `os ${juntos.length} cortes feitos`} ${nh === 1 ? 'deste vídeo' : 'destes vídeos'} (de fábrica, os cortes ficam)`;
  $('#dlgApagar h3').textContent = `🗑 Apagar ${[nh && `${nh} vídeo${nh > 1 ? 's' : ''}`, nc && `${nc} corte${nc > 1 ? 's' : ''}`].filter(Boolean).join(' e ')}`;
  $('#dlgApagar').showModal();
}
$('#apCancelar').onclick = () => $('#dlgApagar').close();
$('#apOk').onclick = () => {
  const junto = !$('#apJuntoL').hidden && $('#apJunto').checked;
  const itens = ctApagando.map(x => ({ nome: x.nome, corte: x.corte }));
  // o vídeo aberto no meio: solta antes (o arquivo não pode estar em uso)
  if (itens.some(x => !x.corte && x.nome === CT.arquivo)) {
    const v = $('#ctVideo'); v.pause(); v.removeAttribute('src'); v.load();
    CT.arquivo = ''; CT.falas = []; CT.cand = []; $('#ctFalas').innerHTML = '<p class="dica">Escolha um vídeo à esquerda.</p>'; $('#ctCandidatos').innerHTML = '';
  }
  if (CT.pub && itens.some(x => x.corte && x.nome === CT.pub)) { $('#ctPub').hidden = true; CT.pub = null; }
  $('#dlgApagar').close();
  ctMsg('🗑 apagando…');
  enviar({ tipo: 'cortesApagar', itens, cortesJunto: junto });
  ctMarcarSair();
};
document.addEventListener('click', e => {
  const b = e.target.closest('.ct-lado [data-lixo]'); if (!b) return;
  e.preventDefault(); e.stopPropagation();
  ctAbrirApagar([{ nome: b.dataset.lixo, corte: !!b.dataset.corte }]);
});
function ctMarcarContar() { const n = CT.marcados.size; $('#ctApagarMarcados').textContent = `🗑 Apagar marcados (${n})`; $('#ctApagarMarcados').disabled = !n; }
function ctMarcarSair() {
  if (!CT.marcar) return;
  CT.marcar = false; CT.marcados.clear();
  $('#ctMarcarBarra').hidden = true; $('#ctMarcarBtn').hidden = false;
  enviar({ tipo: 'cortesLista' });
}
$('#ctMarcarBtn').onclick = () => {
  CT.marcar = true; CT.marcados.clear();
  $('#ctMarcarBarra').hidden = false; $('#ctMarcarBtn').hidden = true;
  ctMarcarContar(); enviar({ tipo: 'cortesLista' });
};
$('#ctMarcarSair').onclick = ctMarcarSair;
$('.ct-lado').addEventListener('change', e => {
  const k = e.target.dataset?.marca; if (!k) return;
  if (e.target.checked) CT.marcados.add(k); else CT.marcados.delete(k);
  ctMarcarContar();
});
$('#ctApagarMarcados').onclick = () => ctAbrirApagar([...CT.marcados].map(k => ({ nome: k.slice(2), corte: k[0] === 'c' })));
