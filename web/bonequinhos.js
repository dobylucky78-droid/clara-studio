'use strict';
/* Clara Studio — aba 🎭 Bonequinhos: escreve a fala, escolhe o personagem e a voz, e o programa faz o vídeo em pé
   (boca pela voz, piscadas, câmera e legenda). Tudo no computador: voz gravada, voz do personagem (criada de uma amostra) ou do Windows. */
const Bq = { pacotes: [], cenarios: [], videos: [], vozes: null, rodando: false, aberta: '', escolhendo: false, junto: null, marcando: false, marcados: new Set() };

// mesmas frases do motor (Bonequinhos.Frases): quebra nos pontos; frase com mais de 120 letras quebra na vírgula mais perto do meio
function bqPartir(f, l) {
  if (f.length <= 120) { l.push(f); return; }
  const meio = Math.floor(f.length / 2); let melhor = -1;
  for (let i = 25; i < f.length - 25; i++) if (',;:'.includes(f[i]) && (melhor < 0 || Math.abs(i - meio) < Math.abs(melhor - meio))) melhor = i;
  if (melhor < 0) { melhor = f.lastIndexOf(' ', meio); if (melhor <= 0) melhor = f.indexOf(' ', meio); }
  if (melhor <= 0) { l.push(f); return; }
  bqPartir(f.slice(0, melhor + 1).trim(), l); bqPartir(f.slice(melhor + 1).trim(), l);
}
const bqFrases = t => {
  const l = [];
  for (const m of String(t || '').replace(/\s+/g, ' ').trim().match(/[^.!?…]+(?:[.!?…]+["”’')\]]*)?/g) || []) {
    const f = m.trim();
    if (f && /[\p{L}\p{N}_]/u.test(f)) bqPartir(f, l); else if (f && l.length) l[l.length - 1] += f;
  }
  return l;
};

// gestos: nome bonito de cada pose (as poses vêm do pacote do personagem)
// 🧊 3-D (1ª geração, 12/12/2026): o desenho padrão; o 2-D antigo fica como opção. Cada um tem os seus gestos.
const bqEm3d = () => $('#bqEstilo3d').checked;
const bqPoses = p => (bqEm3d() ? p?.poses3d : p?.poses) || [];
function bqEstiloUI(trocou) {
  try { localStorage.setItem('bqEstilo', bqEm3d() ? '3d' : '2d'); } catch { }
  const sem = bqEm3d() ? Bq.pacotes.filter(p => !p.tem3d).map(p => p.nome) : [];
  $('#bqSem3d').textContent = sem.length ? `· ainda sem 3-D: ${sem.join(', ')} (faça em 🧸 Bonequinhos)` : '';
  if (trocou === true) { Bq.gestos = null; bqGestos(); }
  if (bqModoConv()) bqConvDesenhar();
}
const BQ_GESTO = { acenando: '👋 acenando', abencoando: '✝ abençoando', rezando: '🙏 rezando', explicando: '🗣 explicando', alegre: '🙌 alegre', apontando: '👉 apontando', rindo: '😄 rindo', pensando: '🤔 pensando', surpreso: '😮 surpreso', dancando: '💃 dançando', abracando: '🤗 abraçando' };
function bqGestos() {
  const p = Bq.pacotes.find(x => x.id === $('#bqPacote').value), poses = bqPoses(p), fr = bqFrases($('#bqTexto').value);
  $('#bqGestosL').hidden = !poses.length || !fr.length;
  if (!poses.length) return;
  // padrão: acena na primeira frase (se o personagem acena)
  if (!Bq.gestos || Bq.gestosDe !== p.id) { Bq.gestos = poses.includes('acenando') ? ['acenando'] : []; Bq.gestosDe = p.id; }
  const op = v => `<option value="">🧍 parado</option>` + poses.map(x => `<option value="${esc(x)}"${x === v ? ' selected' : ''}>${esc(BQ_GESTO[x] || x)}</option>`).join('');
  $('#bqGestos').innerHTML = fr.map((f, i) => `<div class="bq-g"><select data-gesto="${i}">${op(Bq.gestos[i] || '')}</select><span title="${esc(f)}">${i + 1}. ${esc(f)}</span></div>`).join('');
  $$('#bqGestos [data-gesto]').forEach(s => s.onchange = () => { Bq.gestos[+s.dataset.gesto] = s.value; });
}

function bqResumo() {
  const t = $('#bqTexto').value, n = bqFrases(t).length, pal = (t.trim().match(/\S+/g) || []).length;
  // ~2,5 palavras por segundo na fala calma
  const s = Math.round(pal / 2.5 + n * 0.35 + 1.3);
  $('#bqResumo').textContent = pal ? `${n} frase${n === 1 ? '' : 's'} · ${pal} palavras · uns ${s >= 60 ? Math.floor(s / 60) + ' min ' + (s % 60) + ' s' : s + ' s'} de vídeo` : '';
}

function bqVozUI() {
  const win = $('#bqVozWin').checked, per = $('#bqVozPer').checked;
  $('#bqBlocoArquivo').hidden = win || per;
  $('#bqBlocoWindows').hidden = !win;
  $('#bqBlocoPersonagem').hidden = !per;
  bqVozP();
}

// 🎙 voz do personagem: só o resumo de quem fala (as amostras e o motor ficam na aba 🧑‍🎨 Personagens)
function bqVozP() {
  const v = Bq.vozP, f = $('#bqPacote').value, p = Bq.pacotes.find(x => x.id === f);
  if (!v || !p) { $('#bqVpResumo').textContent = ''; return; }
  const d = v.por?.[f] || { amostras: [] }, a = d.amostras.find(x => x.nome === d.ativa), motor = d.motor || 'qwen';
  const nm = { chatterbox: 'Chatterbox', leve: 'Leve (Kokoro + OpenVoice)' }[motor] || 'Qwen3-TTS';
  $('#bqVpResumo').innerHTML = !v.motores?.[motor] ? `⚠ O motor de voz do <b>${esc(p.nome)}</b> (${nm}) ainda não está instalado.`
    : a && a.prontas.includes(motor) ? `✅ <b>${esc(p.nome)}</b> fala com a voz "${esc(a.nome)}" (${nm}).`
    : `⚠ O <b>${esc(p.nome)}</b> ainda não tem voz: mande uma amostra em Personagens.`;
  $('#bqVpExprL').hidden = motor !== 'chatterbox';
}

function bqPersonagens() {
  const sel = $('#bqPacote'), atual = sel.value;
  sel.innerHTML = Bq.pacotes.map(p => `<option value="${esc(p.id)}">${esc(p.nome)}</option>`).join('');
  if (atual && Bq.pacotes.some(p => p.id === atual)) sel.value = atual;
  bqQuemCartoes();
  const cs = $('#bqCenario'), cAtual = cs.value;
  cs.innerHTML = Bq.cenarios.map(c => `<option value="${esc(c.id)}">${esc(c.nome)}</option>`).join('');
  if (cAtual && Bq.cenarios.some(c => c.id === cAtual)) cs.value = cAtual;
  bqTempos();
  bqFalante();
}

// (14/12/2026) a foto do bonequinho em pé no lugar de só o nome (o select #bqPacote continua, escondido, guardando a escolha)
const bqFoto = p => p?.imagem ? `<img src="${esc(p.imagem)}" alt="" loading="lazy">` : '<span class="sem">🧸</span>';
function bqQuemCartoes() {
  const atual = $('#bqPacote').value;
  $('#bqQuemCartoes').innerHTML = Bq.pacotes.map(p => `<button type="button" class="bq-cartao${p.id === atual ? ' sel' : ''}" data-quem="${esc(p.id)}" aria-pressed="${p.id === atual}" title="${esc(p.descricao || p.nome)}">${bqFoto(p)}<span>${esc(p.nome)}</span></button>`).join('') || '<p class="dica">Nenhum personagem ainda.</p>';
  $$('#bqQuemCartoes [data-quem]').forEach(b => b.onclick = () => { $('#bqPacote').value = b.dataset.quem; bqQuemCartoes(); bqFalante(); });
}

// cenários com decoração por tempo litúrgico (a igreja): começa "pela data de hoje" e deixa trocar à mão
function bqTempos() {
  const c = Bq.cenarios.find(x => x.id === $('#bqCenario').value), ts = c?.tempos || [], sel = $('#bqTempo'), atual = sel.value;
  $('#bqTempoL').hidden = !ts.length;
  if (!ts.length) { sel.innerHTML = ''; bqVivoUI(); return; }
  const hoje = ts.find(t => t.id === Bq.tempoHoje);
  sel.innerHTML = `<option value="">📅 Pela data de hoje${hoje ? ' — ' + esc(hoje.nome) : ''}</option>` +
    ts.map(t => `<option value="${esc(t.id)}">${esc(t.nome)}</option>`).join('') + '<option value="nenhum">Sem decoração (a igreja comum)</option>';
  if ([...sel.options].some(o => o.value === atual)) sel.value = atual;
  bqVivoUI();
}

// 🌿 cenário vivo: só aparece quando o cenário (no tempo escolhido) tem vídeo
function bqVivoUI() {
  const c = Bq.cenarios.find(x => x.id === $('#bqCenario').value);
  let vivo = !!c?.vivo;
  if (c?.tempos?.length) {
    const tv = $('#bqTempo').value, tid = tv === '' ? Bq.tempoHoje : tv;
    vivo = tv === 'nenhum' ? !!c.vivo : !!c.tempos.find(t => t.id === tid)?.vivo;
  }
  $('#bqVivoL').hidden = !vivo;
}

// quem fala sempre aparece; os outros: marcados = aparecem junto (começa com todos)
function bqFalante() {
  const f = $('#bqPacote').value, p = Bq.pacotes.find(x => x.id === f);
  if ($('#bqQuemCartoes .sel')?.dataset.quem !== f) bqQuemCartoes();
  // com poucos personagens, todos aparecem juntos; com muitos (os fantoches), cada um marca quem quer na cena
  if (!Bq.junto) Bq.junto = new Set(Bq.pacotes.length <= 3 ? Bq.pacotes.map(x => x.id) : []);
  $('#bqPacoteDesc').textContent = p?.descricao ? `${p.nome}: ${p.descricao}` : '';
  const outros = Bq.pacotes.filter(x => x.id !== f);
  $('#bqJunto').innerHTML = outros.length ? outros.map(x => `<label><input type="checkbox" data-junto="${esc(x.id)}"${Bq.junto.has(x.id) ? ' checked' : ''}> ${esc(x.nome)}</label>`).join('') : '—';
  $$('#bqJunto [data-junto]').forEach(c => c.onchange = () => { c.checked ? Bq.junto.add(c.dataset.junto) : Bq.junto.delete(c.dataset.junto); });
  bqGestos();
  bqVozP();
}

// ------------------------------------------------------------------ 💬 conversa entre 2 ou 3 personagens (decidido 05/12)
// elenco (quem entra e com que voz) + roteiro fala por fala (quem, gesto, texto e, se a voz for gravada, o áudio da fala).
// Fica guardado neste computador (localStorage) para não perder o roteiro ao fechar o programa.
const BQ_CORES = ['#5b3ca0', '#0e6e56', '#aa461e'];   // as mesmas do nome na legenda do vídeo
const BQ_EXPR = [[0.3, '😌 calma'], [0.5, '🙂 natural'], [0.7, '😃 animada'], [1.0, '🤩 bem animada']];   // mesmas faixas da régua do modo de um personagem
Bq.conv = (() => { try { const c = JSON.parse(localStorage.getItem('bqConversa') || 'null'); if (c && Array.isArray(c.falas)) return c; } catch { } return { elenco: [], voz: {}, falas: [] }; })();
const bqConvSalvar = () => { try { localStorage.setItem('bqConversa', JSON.stringify(Bq.conv)); } catch { } };
const bqModoConv = () => $('#bqModoConv').checked;
const bqNomeDe = id => Bq.pacotes.find(p => p.id === id)?.nome || id;
const bqSemAcento = s => String(s || '').normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase().trim();

function bqModoUI() {
  const c = bqModoConv();
  $('#bqConversa').hidden = !c;
  $('#bqSoUm').hidden = c;
  $('#bqQuemL').hidden = c;
  $('#bqJuntoL').hidden = c;
  $('#bqPacoteDesc').hidden = c;
  try { localStorage.setItem('bqModo', c ? 'conv' : 'um'); } catch { }
  if (c) bqConvDesenhar();
}

// cor de cada um: pela ordem da esquerda para a direita entre os que falam (igual ao vídeo)
function bqCorDe(id) {
  const falam = Bq.pacotes.map(p => p.id).filter(x => Bq.conv.falas.some(f => f.quem === x));
  const i = falam.indexOf(id);
  return i < 0 ? 'transparent' : BQ_CORES[Math.min(2, i)];
}

// a voz de cada personagem: 🎭 a dele (amostra), 🎙 gravada (um áudio por fala) ou uma voz do Windows
function bqVozPronta(id) {
  const v = Bq.vozP, d = v?.por?.[id], motor = d?.motor || 'qwen';
  const a = d?.amostras?.find(x => x.nome === d.ativa);
  return !!(v?.motores?.[motor] && a && a.prontas.includes(motor));
}
function bqVozPadrao(id) {
  if (bqVozPronta(id)) return 'personagem';
  return Bq.vozes?.length ? 'win:' + Bq.vozes[0].nome : 'arquivo';
}
const bqVozDe = id => Bq.conv.voz[id] || bqVozPadrao(id);

function bqElenco() {
  const el = Bq.conv.elenco = Bq.conv.elenco.filter(id => Bq.pacotes.some(p => p.id === id));
  const win = (Bq.vozes || []).map(v => `<option value="win:${esc(v.nome)}">🖥 ${esc(v.nome.replace(/^Microsoft /, '').replace(/ Desktop$/, ''))}</option>`).join('');
  $('#bqElenco').innerHTML = Bq.pacotes.map(p => {
    const dentro = el.includes(p.id), cheio = !dentro && el.length >= 3;
    const pronta = bqVozPronta(p.id);
    return `<div class="bq-el${dentro ? ' sel' : ''}"${cheio ? ' style="opacity:.5"' : ''}><label${cheio ? ' title="No máximo 3 na conversa"' : ''}>${bqFoto(p)}<span class="bq-nome"><input type="checkbox" data-elenco="${esc(p.id)}"${dentro ? ' checked' : ''}${cheio ? ' disabled' : ''}>
      <span class="bq-cor" style="background:${dentro ? bqCorDe(p.id) : 'transparent'}"></span>${esc(p.nome)}</span></label>
      ${dentro ? `<select data-voz="${esc(p.id)}"><option value="personagem">🎭 voz do personagem${pronta ? '' : ' (ainda sem voz)'}</option><option value="arquivo">🎙 áudio gravado (um por fala)</option>${win}</select>` : ''}</div>`;
  }).join('') || '<p class="dica">Nenhum personagem ainda.</p>';
  $$('#bqElenco [data-voz]').forEach(s => { s.value = bqVozDe(s.dataset.voz); if (!s.value) s.selectedIndex = 0; s.onchange = () => { Bq.conv.voz[s.dataset.voz] = s.value; bqConvSalvar(); bqConvDesenhar(); }; });
  $$('#bqElenco [data-elenco]').forEach(c => c.onchange = () => {
    const id = c.dataset.elenco;
    if (c.checked && !Bq.conv.elenco.includes(id)) Bq.conv.elenco.push(id);
    if (!c.checked) Bq.conv.elenco = Bq.conv.elenco.filter(x => x !== id);
    bqConvSalvar(); bqConvDesenhar();
  });
}

function bqRoteiro() {
  const el = Bq.conv.elenco, falas = Bq.conv.falas;
  if (!el.length) { $('#bqRoteiro').innerHTML = '<p class="dica">Marque no elenco quem participa da conversa.</p>'; return; }
  $('#bqRoteiro').innerHTML = falas.map((f, i) => {
    const p = Bq.pacotes.find(x => x.id === f.quem), poses = bqPoses(p);
    const quem = `<select data-quem="${i}" style="border-left:5px solid ${bqCorDe(f.quem)}">${!el.includes(f.quem) ? `<option value="${esc(f.quem)}">⚠ ${esc(bqNomeDe(f.quem))} (fora do elenco)</option>` : ''}${el.map(id => `<option value="${esc(id)}"${id === f.quem ? ' selected' : ''}>${esc(bqNomeDe(id))}</option>`).join('')}</select>`;
    const gesto = `<select data-gestoc="${i}"><option value="">🧍 parado</option>${poses.map(x => `<option value="${esc(x)}"${x === f.gesto ? ' selected' : ''}>${esc(BQ_GESTO[x] || x)}</option>`).join('')}</select>`;
    // 🎭 voz do personagem no Chatterbox: cada fala com a sua expressão (como a régua do modo de um personagem)
    const chatter = bqVozDe(f.quem) === 'personagem' && (Bq.vozP?.por?.[f.quem]?.motor || 'qwen') === 'chatterbox';
    const ex = +(f.expressao ?? 0.5);
    const expr = chatter ? `<select data-expr="${i}" title="Expressão da voz nesta fala">${BQ_EXPR.map(([v, t]) => `<option value="${v}"${Math.abs(v - ex) < 0.05 ? ' selected' : ''}>${t}</option>`).join('')}</select>` : '<span></span>';
    // 👥 fala em dupla: quem fala junto (o mesmo texto, ao mesmo tempo)
    const outrosEl = el.filter(id => id !== f.quem), fj = (f.juntos || []).filter(id => outrosEl.includes(id));
    // (13/12) 👥 todos juntos: com 3 no elenco, os 3 falam a mesma fala
    const jt = outrosEl.length > 1 && fj.length >= outrosEl.length ? '*todos' : fj[0] || '';
    const junto = el.length > 1 ? `<div class="bq-aud">👥 Junto com: <select data-junto="${i}"><option value="">ninguém (fala sozinho)</option>${outrosEl.map(id => `<option value="${esc(id)}"${id === jt ? ' selected' : ''}>${esc(bqNomeDe(id))}</option>`).join('')}${outrosEl.length > 1 ? `<option value="*todos"${jt === '*todos' ? ' selected' : ''}>todos (os ${el.length} juntos)</option>` : ''}</select></div>` : '';
    const aud = bqVozDe(f.quem) === 'arquivo' ?`<div class="bq-aud"><button class="peq" data-aud="${i}">🎙 Escolher o áudio…</button><span class="dica">${f.audioNome ? '✅ ' + esc(f.audioNome) : '⚠ falta o áudio desta fala'}</span></div>` : '';
    return `<div class="bq-fala"><span class="n">${i + 1}.</span>${quem}${gesto}${expr}
      <span class="bq-acoes"><button class="peq" data-sobe="${i}" title="Subir"${i === 0 ? ' disabled' : ''}>↑</button><button class="peq" data-desce="${i}" title="Descer"${i === falas.length - 1 ? ' disabled' : ''}>↓</button><button class="peq" data-tira="${i}" title="Tirar esta fala">🗑</button></span>
      <textarea data-texto="${i}" rows="2" placeholder="O que ${esc(bqNomeDe(f.quem))} fala">${esc(f.texto || '')}</textarea>${junto}${aud}</div>`;
  }).join('') || '<p class="dica">Ainda sem falas: use ➕ Fala nova ou 📋 Colar texto pronto.</p>';
  $$('#bqRoteiro [data-quem]').forEach(s => s.onchange = () => { const f = falas[+s.dataset.quem]; f.quem = s.value; f.gesto = ''; f.audio = f.audioNome = ''; bqConvSalvar(); bqConvDesenhar(); });
  $$('#bqRoteiro [data-gestoc]').forEach(s => s.onchange = () => { falas[+s.dataset.gestoc].gesto = s.value; bqConvSalvar(); });
  $$('#bqRoteiro [data-junto]').forEach(s => s.onchange = () => {
    const f = falas[+s.dataset.junto];
    f.juntos = s.value === '*todos' ? Bq.conv.elenco.filter(id => id !== f.quem) : s.value ? [s.value] : [];
    bqConvSalvar(); bqConvResumo();
  });
  $$('#bqRoteiro [data-expr]').forEach(s => s.onchange = () => { falas[+s.dataset.expr].expressao = +s.value; bqConvSalvar(); });
  $$('#bqRoteiro [data-texto]').forEach(t => t.oninput = () => { falas[+t.dataset.texto].texto = t.value; bqConvSalvar(); bqConvResumo(); });
  $$('#bqRoteiro [data-sobe]').forEach(b => b.onclick = () => { const i = +b.dataset.sobe; [falas[i - 1], falas[i]] = [falas[i], falas[i - 1]]; bqConvSalvar(); bqConvDesenhar(); });
  $$('#bqRoteiro [data-desce]').forEach(b => b.onclick = () => { const i = +b.dataset.desce; [falas[i + 1], falas[i]] = [falas[i], falas[i + 1]]; bqConvSalvar(); bqConvDesenhar(); });
  $$('#bqRoteiro [data-tira]').forEach(b => b.onclick = () => { falas.splice(+b.dataset.tira, 1); bqConvSalvar(); bqConvDesenhar(); });
  $$('#bqRoteiro [data-aud]').forEach(b => b.onclick = () => enviar({ tipo: 'bqEscolherAudioFala', i: +b.dataset.aud }));
}

function bqConvResumo() {
  const fs = Bq.conv.falas.filter(f => (f.texto || '').trim());
  const pal = fs.reduce((s, f) => s + ((f.texto.trim().match(/\S+/g) || []).length), 0);
  const nf = fs.reduce((s, f) => s + bqFrases(f.texto).length, 0);
  const s = Math.round(pal / 2.5 + nf * 0.35 + fs.length * 0.5 + 1.9);
  const quem = new Set(fs.map(f => f.quem)).size;
  $('#bqConvResumo').textContent = fs.length ? `${fs.length} fala${fs.length === 1 ? '' : 's'} · ${quem} personage${quem === 1 ? 'm' : 'ns'} falando · ${pal} palavras · uns ${s >= 60 ? Math.floor(s / 60) + ' min ' + (s % 60) + ' s' : s + ' s'} de vídeo` : '';
  $('#bqConvVel').hidden = !Bq.conv.elenco.some(id => bqVozDe(id).startsWith('win:'));
}

function bqConvDesenhar() { if (!Bq.pacotes.length) return; bqElenco(); bqRoteiro(); bqConvResumo(); }

// colar um texto pronto ("Vovô: …" uma fala por linha) → vira o roteiro; o nome vale pelo começo, sem acento
// nome sem acento, sem pontos e com "padre"/"pe." iguais (o texto pode dizer "Padre Berthier" e o personagem ser "Pe. Berthier")
const bqNomeLimpo = s => bqSemAcento(s).replace(/[.,;()"'“”]/g, ' ').replace(/\bpadre\b/g, 'pe').replace(/\bpe\b/g, 'pe').replace(/\s+/g, ' ').trim();
function bqAcharPersonagem(nome) {
  const n = bqNomeLimpo(nome); if (!n) return null;
  const todos = [...Bq.pacotes].sort((a, b) => (Bq.conv.elenco.includes(b.id) ? 1 : 0) - (Bq.conv.elenco.includes(a.id) ? 1 : 0));
  const pal = s => s.split(' ').filter(w => w.length >= 4 && w !== 'teste');
  return todos.find(p => bqNomeLimpo(p.nome) === n || bqSemAcento(p.id) === n.replace(/ /g, '_'))
      || todos.find(p => bqNomeLimpo(p.nome).startsWith(n + ' ') || n.startsWith(bqNomeLimpo(p.nome) + ' '))
      || todos.find(p => pal(bqNomeLimpo(p.nome)).some(w => pal(n).includes(w)))
      || null;
}
// 📄 (12/12/2026) também serve para o roteiro em PDF/Word (ex.: o da Pastoral da Animação Infantil): nomes em
// maiúsculas ("CHANTY LEE:"), fala em dupla ("CHANTY LEE E LUNA:"), fala quebrada em várias linhas, títulos
// ("Vivência", "Homilia prossegue…") e indicações entre parênteses ficam de fora
function bqColar(texto) {
  const falas = [], naoAchei = new Set();
  let aberta = false;   // a última fala ainda recebe as linhas de baixo (continuação)
  const maiusc = s => /\p{L}/u.test(s) && s === s.toLocaleUpperCase('pt-BR');
  for (const linha of String(texto || '').split(/\r?\n/)) {
    const l = linha.replace(/\s+/g, ' ').replace(/\s*\/+\s*$/, '').trim(); if (!l) continue;
    if (/^[([].*[)\]]\.?$/.test(l)) { aberta = false; continue; }   // (indicação de cena)
    // "Nome: fala" — o nome é curto (até 4 palavras); "Ou seja: levar…" no meio da fala não conta como nome
    const m = l.match(/^[-–•*\s]*([^:]{1,40}?)\s*:\s*(.*)$/);
    let nomes = null;
    if (m && /^todos( juntos)?$/i.test(m[1].trim())) nomes = ['*todos'];   // (13/12) "TODOS:" = todo o elenco junto
    else if (m && m[1].trim().split(/\s+/).length <= 6) {
      // "CHANTY LEE E LUNA" / "Vovô e Miguel" / "Luna, Miguel": um personagem por parte
      const partes = m[1].split(/\s*,\s*|\s+e\s+|\s+E\s+|\s*&\s*/).filter(Boolean);
      const ps = partes.map(bqAcharPersonagem);
      if (ps.length && ps.every(Boolean)) nomes = [...new Set(ps.map(p => p.id))];
      else if (maiusc(m[1]) || (partes.length === 1 && m[1].trim().split(/\s+/).length <= 2 && /^\p{Lu}/u.test(m[1].trim()) && !falas.length)) {
        if (falas.length) naoAchei.add(m[1].trim());   // fala de alguém que não é personagem: fica de fora (não gruda na de cima)
        aberta = false; continue;
      }
    }
    if (nomes) { falas.push({ quem: nomes[0], juntos: nomes.slice(1), gesto: '', texto: m[2] }); aberta = true; continue; }
    if (!falas.length) continue;   // cabeçalho antes da primeira fala
    // título solto ("Vivência", "Homilia prossegue…") depois de uma fala terminada: fecha a fala
    const ult = falas[falas.length - 1];
    if (l.split(' ').length <= 3 && !/[!?,;:]/.test(l) && /[.!?…]["”']?$/.test(ult.texto.trim())) { aberta = false; continue; }
    if (aberta) ult.texto += (ult.texto ? ' ' : '') + l;
  }
  const quem = [...new Set(falas.flatMap(f => [f.quem, ...(f.juntos || [])]))].filter(id => id !== '*todos');
  // "TODOS:" vira a fala de quem aparece no roteiro (ou do elenco já marcado, se o texto só tiver "TODOS")
  const todos = quem.length ? quem : Bq.conv.elenco.slice(0, 3);
  for (const f of falas) if (f.quem === '*todos') { f.quem = todos[0]; f.juntos = todos.slice(1); }
  if (falas.some(f => !f.quem)) return '⚠ "Todos" precisa de pelo menos um personagem no roteiro ou no elenco.';
  if (quem.length > 3) return '⚠ O texto tem mais de 3 personagens: ' + quem.map(bqNomeDe).join(', ') + '. No máximo 3 na conversa.';
  if (!falas.length) return '⚠ Não achei nenhuma fala. Comece cada linha pelo nome do personagem e dois-pontos (ex.: "Vovô: Bom dia!").';
  Bq.conv.falas = falas;
  Bq.conv.elenco = [...new Set([...quem, ...Bq.conv.elenco])].slice(0, 3);
  bqConvSalvar();
  return `✅ ${falas.length} fala(s) de ${quem.map(bqNomeDe).join(', ')}.` + (naoAchei.size ? ` ⚠ Ficaram de fora (não achei o personagem): ${[...naoAchei].slice(0, 4).join(', ')}.` : '');
}

$('#bqModoUm').onchange = $('#bqModoConv').onchange = bqModoUI;
$('#bqFalaNova').onclick = () => {
  const el = Bq.conv.elenco; if (!el.length) { bqEstado('⚠ Marque antes quem participa (Elenco).', false); return; }
  // a próxima fala é de quem não falou por último
  const ult = Bq.conv.falas[Bq.conv.falas.length - 1]?.quem, prox = el[(el.indexOf(ult) + 1) % el.length] || el[0];
  Bq.conv.falas.push({ quem: prox, gesto: '', texto: '' }); bqConvSalvar(); bqConvDesenhar();
  setTimeout(() => $(`#bqRoteiro [data-texto="${Bq.conv.falas.length - 1}"]`)?.focus(), 0);
};
$('#bqColarBtn').onclick = () => { $('#bqColar').hidden = false; $('#bqColarTxt').focus(); };
// 📄 roteiro de um arquivo (PDF, Word, texto): o programa tira o texto e a tela separa as falas, como no colar
$('#bqArqRoteiroBtn').onclick = () => enviar({ tipo: 'bqRoteiroArquivo' });
function bqRoteiroDoArquivo(m) {
  if (m.erro) { bqEstado('⚠ ' + m.erro, false); return; }
  if (Bq.conv.falas.some(f => (f.texto || '').trim()) && !confirm(`Trocar o roteiro atual pelo do arquivo "${m.nome}"?`)) return;
  const r = bqColar(m.texto); bqEstado(r.startsWith('✅') ? r + ' Agora escolha os gestos de cada fala.' : r, false);
  if (r.startsWith('✅')) bqConvDesenhar();
}
$('#bqColarCancelar').onclick = () => { $('#bqColar').hidden = true; };
$('#bqColarOk').onclick = () => {
  const t = $('#bqColarTxt').value;
  if (!t.trim()) { bqEstado('⚠ Cole o texto da conversa na caixa.', false); return; }
  if (Bq.conv.falas.some(f => (f.texto || '').trim()) && !confirm('Trocar o roteiro atual pelo texto colado?')) return;
  const r = bqColar(t); bqEstado(r, false);
  if (r.startsWith('✅')) { $('#bqColar').hidden = true; $('#bqColarTxt').value = ''; bqConvDesenhar(); }
};
$('#bqRoteiroLimpar').onclick = () => { if (Bq.conv.falas.length && !confirm('Apagar todas as falas do roteiro?')) return; Bq.conv.falas = []; bqConvSalvar(); bqConvDesenhar(); };
$('#bqVelC').oninput = () => { const v = +$('#bqVelC').value; $('#bqVelCTxt').textContent = v === 0 ? 'normal' : v < 0 ? 'mais devagar' : 'mais rápido'; };

// o pedido da conversa para o motor
function bqGerarConversa() {
  const falas = Bq.conv.falas.filter(f => (f.texto || '').trim());
  if (!falas.length) { bqEstado('⚠ Escreva as falas da conversa.', false); return; }
  const fora = falas.find(f => !Bq.conv.elenco.includes(f.quem));
  if (fora) { bqEstado(`⚠ A fala ${Bq.conv.falas.indexOf(fora) + 1} é de ${bqNomeDe(fora.quem)}, que está fora do elenco.`, false); return; }
  const semAudio = falas.find(f => bqVozDe(f.quem) === 'arquivo' && !f.audio);
  if (semAudio) { bqEstado(`⚠ Falta escolher o áudio gravado da fala ${Bq.conv.falas.indexOf(semAudio) + 1} (${bqNomeDe(semAudio.quem)}).`, false); return; }
  enviar({
    tipo: 'bqGerar', cenario: $('#bqCenario').value, nome: $('#bqNome').value.trim(),
    formato: $('#bqFmt169').checked ? '169' : '916', tempo: $('#bqTempoL').hidden ? '' : $('#bqTempo').value, vivo: !$('#bqVivoL').hidden && $('#bqVivo').checked,
    velocidade: +$('#bqVelC').value, expressao: +$('#bqVpExpr').value, em3d: bqEm3d(), ...bqNoVideo(),
    falas: falas.map(f => {
      const v = bqVozDe(f.quem);
      // 👥 quem fala junto: cada um com a voz escolhida no elenco
      const juntos = (f.juntos || []).filter(id => id !== f.quem && Bq.conv.elenco.includes(id)).map(id => {
        const vj = bqVozDe(id);
        return { quem: id, voz: vj.startsWith('win:') ? 'windows' : vj, vozWindows: vj.startsWith('win:') ? vj.slice(4) : '' };
      });
      return { quem: f.quem, gesto: f.gesto || '', texto: f.texto.trim(), voz: v.startsWith('win:') ? 'windows' : v, vozWindows: v.startsWith('win:') ? v.slice(4) : '', audio: f.audio || '', expressao: +(f.expressao ?? 0.5), juntos };
    })
  });
}

function bqDesenharLista() {
  $('#bqNHist').textContent = Bq.videos.length ? `(${Bq.videos.length})` : '';
  // marcados que sumiram da pasta saem da marcação
  Bq.marcados = new Set([...Bq.marcados].filter(n => Bq.videos.some(v => v.nome === n)));
  $('#bqMarcarBtn').hidden = Bq.marcando || !Bq.videos.length;
  $('#bqMarcarBarra').hidden = !Bq.marcando;
  $('#bqApagarMarcados').textContent = `🗑 Apagar marcados (${Bq.marcados.size})`;
  $('#bqApagarMarcados').disabled = !Bq.marcados.size;
  $('#bqVideos').innerHTML = Bq.videos.length ? Bq.videos.map(v => `
    <div class="ct-linha">
      ${Bq.marcando ? `<input type="checkbox" class="bq-marca" data-marca="${esc(v.nome)}"${Bq.marcados.has(v.nome) ? ' checked' : ''} title="Marcar para apagar">` : ''}
      <button class="ct-item${v.nome === Bq.aberta ? ' sel' : ''}" data-ver="${esc(v.nome)}"><b>${esc(v.nome.replace(/\.mp4$/i, ''))}</b><span class="dica">${esc(v.quando)} · ${ctMb(v.tamanho)}</span></button>
      <button class="peq" data-editar="${esc(v.nome)}" title="Abrir na 🎞 Edição (cortar, juntar com outros vídeos, música…)">✏</button>
      <button class="peq" data-mostrar="${esc(v.nome)}" title="Mostrar o arquivo na pasta (para mandar pelo WhatsApp, publicar…)">📂</button>
      <button class="peq${v.infantil ? ' bq-inf-ok' : ''}" data-infantil="${esc(v.nome)}" title="${v.infantil ? esc('Já mandado para o site: ' + bqInfEstado(v.nome)) : 'Publicar no site, na área Infantil (YouTube feito para crianças)'}">🧸${v.infantil ? ' ✓' : ''}</button>
    </div>`).join('') : '<p class="dica">Os vídeos feitos aqui aparecem nesta lista (pasta Vídeos\\Clara Studio\\Bonequinhos).</p>';
  $$('#bqVideos [data-marca]').forEach(c => c.onchange = () => { c.checked ? Bq.marcados.add(c.dataset.marca) : Bq.marcados.delete(c.dataset.marca); bqDesenharLista(); });
  // marcando: clicar no vídeo também marca/desmarca
  $$('#bqVideos [data-ver]').forEach(b => b.onclick = () => {
    if (!Bq.marcando) return bqAbrir(b.dataset.ver);
    const n = b.dataset.ver; Bq.marcados.has(n) ? Bq.marcados.delete(n) : Bq.marcados.add(n); bqDesenharLista();
  });
  $$('#bqVideos [data-mostrar]').forEach(b => b.onclick = () => enviar({ tipo: 'bqMostrar', nome: b.dataset.mostrar }));
  $$('#bqVideos [data-infantil]').forEach(b => b.onclick = () => bqInfAbrir(b.dataset.infantil));
  $$('#bqVideos [data-editar]').forEach(b => b.onclick = () => edEditar('bq', b.dataset.editar));
}

function bqAbrir(nome) {
  Bq.aberta = nome;
  const v = $('#bqVideo');
  v.src = 'https://videos.local/Bonequinhos/' + encodeURIComponent(nome) + '?t=' + Date.now();
  v.onloadedmetadata = () => { if (v.videoWidth) v.style.aspectRatio = `${v.videoWidth} / ${v.videoHeight}`; };
  v.play().catch(() => { });
  bqDesenharLista();
}

function bqEstado(texto, rodando) {
  Bq.rodando = !!rodando;
  $('#bqEstado').textContent = texto || '';
  $('#bqGerar').disabled = Bq.rodando;
  $('#bqParar').hidden = !Bq.rodando;
}

$('#bqTexto').addEventListener('input', () => { bqResumo(); clearTimeout(Bq.tGestos); Bq.tGestos = setTimeout(bqGestos, 300); });
$('#bqPacote').onchange = bqFalante;
$('#bqCenario').onchange = bqTempos;
$('#bqTempo').onchange = bqVivoUI;
$('#bqVozArq').onchange = $('#bqVozWin').onchange = $('#bqVozPer').onchange = bqVozUI;
$('#bqVpExpr').oninput = () => { const v = +$('#bqVpExpr').value; $('#bqVpExprTxt').textContent = v < 0.45 ? 'calma' : v < 0.65 ? 'natural' : v < 0.85 ? 'animada' : 'bem animada'; };
$('#bqAudioBtn').onclick = () => { Bq.escolhendo = true; enviar({ tipo: 'bqEscolherAudio' }); };
$('#bqVel').oninput = () => { const v = +$('#bqVel').value; $('#bqVelTxt').textContent = v === 0 ? 'normal' : v < 0 ? 'mais devagar' : 'mais rápido'; };
$('#bqPasta').onclick = () => enviar({ tipo: 'bqPasta' });
$('#bqParar').onclick = () => enviar({ tipo: 'bqParar' });
$('#bqGerar').onclick = () => {
  if (bqModoConv()) return bqGerarConversa();
  const texto = $('#bqTexto').value.trim();
  if (!texto) { bqEstado('⚠ Escreva a fala.', false); $('#bqTexto').focus(); return; }
  enviar({
    tipo: 'bqGerar', falante: $('#bqPacote').value, cenario: $('#bqCenario').value, acenar: false, gestos: $('#bqGestosL').hidden ? [] : $$('#bqGestos [data-gesto]').map(s => s.value),
    presentes: $$('#bqJunto [data-junto]').filter(c => c.checked).map(c => c.dataset.junto), texto, nome: $('#bqNome').value.trim(),
    formato: $('#bqFmt169').checked ? '169' : '916', tempo: $('#bqTempoL').hidden ? '' : $('#bqTempo').value, vivo: !$('#bqVivoL').hidden && $('#bqVivo').checked,
    voz: $('#bqVozWin').checked ? 'windows' : $('#bqVozPer').checked ? 'personagem' : 'arquivo', vozWindows: $('#bqVozSel').value, velocidade: +$('#bqVel').value,
    expressao: +$('#bqVpExpr').value, em3d: bqEm3d(), ...bqNoVideo()
  });
};
// (13/12) 🏷 selo e 💬 legenda: dá para tirar do vídeo; a escolha fica guardada
function bqNoVideo() { return { semSelo: !$('#bqSelo').checked, semLegenda: !$('#bqLegenda').checked }; }
try {
  if (localStorage.getItem('bqSemSelo') === '1') $('#bqSelo').checked = false;
  if (localStorage.getItem('bqSemLegenda') === '1') $('#bqLegenda').checked = false;
} catch { }
$('#bqSelo').onchange = () => { try { localStorage.setItem('bqSemSelo', $('#bqSelo').checked ? '0' : '1'); } catch { } };
$('#bqLegenda').onchange = () => { try { localStorage.setItem('bqSemLegenda', $('#bqLegenda').checked ? '0' : '1'); } catch { } };
// 🗑 apagar vídeos feitos (vão para a Lixeira do Windows)
$('#bqMarcarBtn').onclick = () => { Bq.marcando = true; Bq.marcados.clear(); bqDesenharLista(); };
$('#bqMarcarSair').onclick = () => { Bq.marcando = false; Bq.marcados.clear(); bqDesenharLista(); };
$('#bqApagarMarcados').onclick = () => {
  if (!Bq.marcados.size) return;
  $('#bqApLista').innerHTML = [...Bq.marcados].map(n => '• ' + esc(n.replace(/\.mp4$/i, ''))).join('<br>');
  $('#dlgBqApagar').showModal();
};
$('#bqApCancelar').onclick = () => $('#dlgBqApagar').close();
$('#bqApOk').onclick = () => {
  const nomes = [...Bq.marcados];
  // o vídeo aberto no tocador solta o arquivo antes de ir para a Lixeira
  if (nomes.includes(Bq.aberta)) { const v = $('#bqVideo'); v.pause(); v.removeAttribute('src'); v.load(); Bq.aberta = ''; }
  $('#dlgBqApagar').close();
  Bq.marcando = false; Bq.marcados.clear();
  enviar({ tipo: 'bqApagar', nomes });
};

// ------------------------------------------------------------------ 📚 coleções (12/12/2026)
// grupos de personagens para finalidades diferentes (ex.: 🧸 Animação Infantil, ⛪ Coroinhas e Acólitos). Escolhida uma
// coleção, só os personagens dela aparecem no 3-D (no elenco, no "quem fala" e na leitura do roteiro). Um pode estar em várias.
const bqColAtual = () => { try { return localStorage.getItem('bqColecao') || ''; } catch { return ''; } };
// vale para toda a Animação: 🧸 Bonequinhos (personagens.js) e 🧊 3-D
function colecaoTem(id) {
  const c = (Bq.colecoes || []).find(x => x.id === bqColAtual());
  return !c || c.membros.includes(id);
}
// personagem novo criado com uma coleção escolhida: entra nela
function colecaoIncluir(id) {
  const c = (Bq.colecoes || []).find(x => x.id === bqColAtual());
  if (!c || !id || id.endsWith('__3d') || c.membros.includes(id)) return;
  c.membros.push(id); enviar({ tipo: 'bqColecoes', colecoes: Bq.colecoes });
}
function bqDaColecao() { return (Bq.todos || []).filter(p => colecaoTem(p.id)); }
function bqColecaoUI() {
  const sel = $('#colecaoSel'), at = bqColAtual();
  sel.innerHTML = '<option value="">Todos os bonequinhos</option>' + (Bq.colecoes || []).map(c => `<option value="${esc(c.id)}">${esc(c.nome)}</option>`).join('');
  sel.value = (Bq.colecoes || []).some(c => c.id === at) ? at : '';
}
$('#colecaoSel').onchange = () => {
  try { localStorage.setItem('bqColecao', $('#colecaoSel').value); } catch { }
  Bq.pacotes = bqDaColecao(); Bq.junto = null;
  bqPersonagens(); bqEstiloUI(); if (bqModoConv()) bqConvDesenhar();
  if (typeof peDesenhar === 'function' && Pe.lista.length) peDesenhar();
};
// as coleções chegam junto com a lista dos bonequinhos: pede ao abrir a Animação
document.querySelector('header nav [data-grupo="animacao"]')?.addEventListener('click', () => { if (!Bq.todos) enviar({ tipo: 'bqLista' }); });function bqColecoesEditar() {
  const ed = $('#bqColecoesEd'), cols = Bq.colEd;
  ed.innerHTML = cols.map((c, i) => `<div class="bq-col" style="margin-bottom:8px">
      <input data-colnome="${i}" value="${esc(c.nome)}" maxlength="40" style="width:240px"> <button class="peq" data-coltira="${i}" title="Apagar a coleção (os personagens continuam)">🗑</button>
      <div class="dica">${(Bq.todos || []).map(p => `<label style="margin-right:10px"><input type="checkbox" data-colmembro="${i}" value="${esc(p.id)}"${c.membros.includes(p.id) ? ' checked' : ''}> ${esc(p.nome)}</label>`).join('')}</div></div>`).join('') +
    `<button class="peq" id="bqColNova">＋ Nova coleção</button> <button class="peq" id="bqColSalvar">✔ Salvar</button> <button class="peq" id="bqColCancelar">Cancelar</button>`;
  $$('#bqColecoesEd [data-colnome]').forEach(x => x.oninput = () => { cols[+x.dataset.colnome].nome = x.value; });
  $$('#bqColecoesEd [data-coltira]').forEach(x => x.onclick = () => { cols.splice(+x.dataset.coltira, 1); bqColecoesEditar(); });
  $$('#bqColecoesEd [data-colmembro]').forEach(x => x.onchange = () => {
    const c = cols[+x.dataset.colmembro];
    c.membros = x.checked ? [...new Set([...c.membros, x.value])] : c.membros.filter(id => id !== x.value);
  });
  $('#bqColNova').onclick = () => { cols.push({ id: 'c' + Date.now().toString(36), nome: 'Nova coleção', membros: [] }); bqColecoesEditar(); };
  $('#bqColSalvar').onclick = () => { ed.hidden = true; enviar({ tipo: 'bqColecoes', colecoes: cols.filter(c => c.nome.trim()) }); };
  $('#bqColCancelar').onclick = () => { ed.hidden = true; };
}
$('#bqColecoesBtn').onclick = () => {
  const ed = $('#bqColecoesEd');
  if (!ed.hidden) { ed.hidden = true; return; }
  Bq.colEd = JSON.parse(JSON.stringify(Bq.colecoes || []));
  ed.hidden = false; bqColecoesEditar();
};

// a lista só é pedida quando a aba abre pela primeira vez (as vozes do Windows demoram um segundinho)
document.querySelector('header nav [data-aba="bonequinhos"]')?.addEventListener('click', () => { if (!Bq.vozes) enviar({ tipo: 'bqLista' }); });

window.chrome?.webview?.addEventListener('message', e => {
  const m = e.data;
  switch (m?.tipo) {
    case 'bqLista':
      Bq.todos = m.pacotes || []; Bq.colecoes = m.colecoes || [];
      bqColecaoUI();
      if (typeof peDesenhar === 'function' && Pe.lista.length) peDesenhar();
      Bq.pacotes = bqDaColecao();Bq.cenarios = m.cenarios || []; Bq.videos = m.videos || []; Bq.tempoHoje = m.tempoHoje || '';
      bqPersonagens();
      bqEstiloUI();
      $('#bqAudioNome').textContent = m.audio || 'nenhum escolhido';
      if (Bq.escolhendo && m.audio) { $('#bqVozArq').checked = true; bqVozUI(); }
      Bq.escolhendo = false;
      bqDesenharLista();
      bqEstado(m.estado, m.rodando);
      break;
    case 'bqVozes':
      Bq.vozes = m.vozes || [];
      $('#bqVozSel').innerHTML = Bq.vozes.length ? Bq.vozes.map(v => `<option value="${esc(v.nome)}">${esc(v.nome.replace(/^Microsoft /, '').replace(/ Desktop$/, ''))} (${esc(v.cultura)})</option>`).join('') : '<option value="">nenhuma voz instalada</option>';
      if (bqModoConv()) bqConvDesenhar();
      break;
    case 'bqVozP': Bq.vozP = m; bqVozP(); if (bqModoConv()) bqConvDesenhar(); break;
    case 'bqAudioFala': {
      const f = Bq.conv.falas[m.i];
      if (f) { f.audio = m.caminho; f.audioNome = m.nome; bqConvSalvar(); bqRoteiro(); }
      break;
    }
    case 'bqEstado': bqEstado(m.texto, m.rodando); break;
    case 'bqRoteiroTexto': if (!bqModoConv()) { $('#bqModoConv').checked = true; bqModoUI(); } bqRoteiroDoArquivo(m); break;
    case 'bqPronto': bqAbrir(m.nome); break;
  }
});
$('#bqEstilo3d').onchange = $('#bqEstilo2d').onchange = () => bqEstiloUI(true);
try { if (localStorage.getItem('bqEstilo') === '2d') $('#bqEstilo2d').checked = true; } catch { }
bqVozUI();
bqResumo();
try { if (localStorage.getItem('bqModo') === 'conv') $('#bqModoConv').checked = true; } catch { }
bqModoUI();

// ---------------------------------------------------------------- (23/12/2026) 🧸 Publicar no site (área Infantil)
const BqInf = { nome: '', estados: {} };
const BQ_INF_NOMES = { pedido: 'esperando o Clara Mídias', 'na fila': 'na fila do YouTube', publicado: 'no ar ✓', erro: 'não deu (veja a fila do Clara Mídias)', cancelado: 'cancelado no Clara Mídias' };
function bqInfEstado(nome) { const e = BqInf.estados[nome]; return e === undefined ? 'mandado' : (BQ_INF_NOMES[e] || e || 'mandado'); }
function bqInfAbrir(nome) {
  const v = Bq.videos.find(x => x.nome === nome); if (!v) return;
  BqInf.nome = nome;
  $('#bqInfVideo').textContent = nome + (v.infantil ? ' — já foi mandado uma vez (' + bqInfEstado(nome) + '); mandar de novo cria outro vídeo no YouTube.' : '');
  $('#bqInfTitulo').value = nome.replace(/\.mp4$/i, '').replace(/[_-]+/g, ' ').replace(/\s+\d{8}.*$/, '').trim();
  $('#bqInfDesc').value = ''; $('#bqInfErro').textContent = ''; $('#bqInfOk').disabled = false;
  $('#dlgBqInfantil').showModal(); $('#bqInfTitulo').select();
}
$('#bqInfCancelar').onclick = () => $('#dlgBqInfantil').close();
$('#bqInfOk').onclick = () => {
  const titulo = $('#bqInfTitulo').value.trim();
  if (!titulo) { $('#bqInfErro').textContent = 'Falta o título.'; return; }
  $('#bqInfOk').disabled = true; $('#bqInfErro').textContent = '';
  enviar({ tipo: 'bqInfantil', nome: BqInf.nome, titulo, descricao: $('#bqInfDesc').value.trim() });
};
document.querySelector('header nav [data-aba="bonequinhos"]')?.addEventListener('click', () => enviar({ tipo: 'bqInfantilEstados' }));
window.chrome?.webview?.addEventListener('message', e => {
  const m = e.data;
  if (m?.tipo === 'bqInfantilFeito') {
    if (m.andando) { $('#bqInfErro').style.color = ''; $('#bqInfErro').textContent = 'Mandando o vídeo para a nuvem… (pode fechar esta janela)'; return; }
    $('#bqInfOk').disabled = false;
    if (m.erro) { $('#bqInfErro').style.color = '#e08a7a'; $('#bqInfErro').textContent = '⚠ ' + m.erro; if (!$('#dlgBqInfantil').open) bqEstado('⚠ ' + m.erro, false); }
    else { $('#dlgBqInfantil').close(); bqEstado(m.ok || '🧸 Mandado.', false); enviar({ tipo: 'bqInfantilEstados' }); }
  } else if (m?.tipo === 'bqInfantilEstados') { BqInf.estados = m.estados || {}; bqDesenharLista(); }
});