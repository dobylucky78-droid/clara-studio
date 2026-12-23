'use strict';
/* Clara Studio — aba 🧑‍🎨 Personagens: cada personagem com o desenho (folhas) e a voz.
   Folhas: novo personagem → parado + falando + gestos → marcar olhos e boca → 🛠 Montar (o montador grava o pacote,
   que já aparece no Bonequinhos). Voz: amostras gravadas → o motor (Qwen3-TTS ou Chatterbox) cria a voz.
   Mensagens: peLista / pe* (criação) e bqVozP / bqVoz* (voz). */
const Pe = { sel: '', lista: [], montador: false, ocupado: false, estado: '', gestos: [], marca: null, marcaDe: '', recorte: null };
const PE_MOTOR = { qwen: 'Qwen3-TTS', chatterbox: 'Chatterbox', leve: 'Leve (Kokoro + OpenVoice)' };
// quanto cada motor baixa na instalação (Python + PyTorch + modelo)
const PE_MOTOR_TAM = { qwen: 'uns 4 a 5 GB', chatterbox: 'uns 4 a 5 GB', leve: 'uns 1,3 GB' };
const peAtual = () => Pe.lista.find(x => x.id === Pe.sel);
// a voz é do personagem: na ficha do 🧊 3-D, mexe na voz do personagem de verdade (o mesmo do 2-D)
const peVozId = p => p?.so3d ? (p.para || p.id) : p?.id;

function peDesenhar() {
  // 📚 só os da coleção escolhida no menu da Animação (o 🧊 3-D de um personagem segue o personagem)
  // (14/12/2026) um cartão por personagem: a criação "só do 3-D" não entra na lista (abre pela ficha) e o cartão
  // do personagem fica marcado enquanto ela está aberta
  const lista = Pe.lista.filter(p => !p.so3d && (typeof colecaoTem !== 'function' || colecaoTem(peVozId(p))));
  const aberto = Pe.lista.find(p => p.id === Pe.sel);
  const marcado = aberto?.so3d ? aberto.para : Pe.sel;
  if (!aberto || (!aberto.so3d && !lista.some(p => p.id === Pe.sel))) Pe.sel = lista[0]?.id || '';
  const v = Bq.vozP || { por: {} };
  const selo = (ok, txt, dica) => `<span class="pe-selo${ok ? ' ok' : ''}" title="${esc(dica)}">${ok ? '✔' : '○'} ${txt}</span>`;
  $('#peLista').innerHTML = lista.map(p => {
    const d = v.por?.[peVozId(p)], voz = d?.amostras?.some(a => a.nome === d.ativa && a.prontas.includes(d.motor));
    const dois = p.montado, tres = p.tem3d;
    return `<button data-pe="${esc(p.id)}"${p.id === (aberto?.so3d ? marcado : Pe.sel) ? ' class="sel"' : ''}>
      ${p.imagem ? `<img src="${esc(p.imagem)}" alt="">` : '<span class="pe-sem">🧑‍🎨</span>'}
      <span class="pe-txt"><b>${esc(p.nome)}</b><span class="pe-selos">${selo(dois, '2-D', dois ? 'desenho 2-D pronto' : 'falta montar')}${selo(tres, '3-D', tres ? 'desenho 3-D pronto' : 'ainda sem o 3-D')}${selo(voz, 'Voz', voz ? 'voz pronta' : 'ainda sem voz')}</span></span></button>`;
  }).join('') || '<p class="dica">Nenhum personagem nesta coleção (veja 📚 Coleções…).</p>';
  $$('#peLista [data-pe]').forEach(b => b.onclick = () => { Pe.sel = b.dataset.pe; peDesenhar(); });
  peFicha();
}

function peFicha() {
  const p = peAtual();
  const dono = p?.so3d ? Pe.lista.find(x => x.id === p.para) : null;
  $('#peNome').textContent = p ? (p.so3d ? '🧊 3-D de ' + (dono?.nome || p.nome) : p.nome) : '';
  $('#peVoltar').hidden = !p?.so3d;
  $('#peDesc').textContent = p?.descricao || '';
  $('#peFoto').hidden = !p?.imagem; if (p?.imagem) $('#peFoto').src = p.imagem;
  const cria = p && !p.doPrograma && p.criacao;
  $('#peEdita').hidden = !cria;
  $('#peFolhasProg').hidden = !p || !!cria;
  // (1.0.1) ☁ veio da nuvem da paróquia: pronto para usar, mas as folhas de criação ficaram no computador onde foi feito
  $('#peFolhasProg').textContent = p && !p.doPrograma ? 'Personagem pronto (veio de outro computador: as folhas de criação ficaram lá).' : 'Personagem que veio com o programa.';
  // 🧊 3-D: os do programa (e os criados antes do 3-D) ganham o desenho 3-D por uma criação só dele
  $('#pe3dL').hidden = !p || !!cria;
  if (p && !cria) {
    $('#pe3dSit').textContent = p.tem3d ? '🧊 3-D pronto.' : p.criacao3d ? '🧊 3-D em criação.' : '🧊 Ainda sem o desenho 3-D.';
    $('#pe3dBtn').textContent = p.criacao3d ? '🧊 Abrir o 3-D' : '🧊 Fazer o 3-D';
  }
  $('#peFolhasCria').hidden = !cria;
  if (cria) peCriacao(p);
  // voz: só de personagem montado (o do programa já é)
  $('#peVozAntes').hidden = !p || p.montado || !!p.so3d;
  $('#peVozCorpo').hidden = !p || (!p.montado && !p.so3d);
  peVoz();
}

// ---------------------------------------------------------------- criação (folhas)
function peCriacao(p) {
  const c = p.criacao, url = f => `https://criacao.local/${encodeURIComponent(p.id)}/${encodeURIComponent(f)}?t=${Date.now() % 1e7}`;
  if (document.activeElement?.closest?.('#peEdita') == null) {
    $('#peENome').value = c.nome || ''; $('#peEDesc').value = c.descricao || ''; $('#peETam').value = c.tamanho || 'medio';
  }
  $('#peMontadorFalta').hidden = Pe.montador;
  $('#peInstalarMontador').disabled = Pe.ocupado;
  $('#peImgParado').hidden = !c.parado; if (c.parado) $('#peImgParado').src = url(c.parado);
  $('#peVidBoca').textContent = c.bocaVideo ? '✔ vídeo recebido' : 'nenhum ainda';
  const gs = c.gestos || [];
  $('#peGestos').innerHTML = gs.map(g => `<div class="pe-g">
      ${g.imagem ? `<img src="${url(g.imagem)}" alt="">` : ''}<b>${esc(BQ_GESTO[g.id] || g.id)}</b>
      <button class="peq" data-pe-folha="gesto:${esc(g.id)}">${g.imagem ? 'Trocar imagem' : 'Escolher imagem…'}</button>
      <button class="peq" data-pe-folha="gestoVideo:${esc(g.id)}">${g.video ? '✔ vídeo · trocar' : 'Vídeo (opcional)…'}</button>
      <label class="dica" title="Para gestos em que a boca e os olhos da imagem ficam como estão (ex.: rindo de olhos fechados)"><input type="checkbox" data-pe-semboca="${esc(g.id)}"${g.semBoca ? ' checked' : ''} style="width:auto;min-height:0"> sem boca falando</label>
      <button class="peq" data-pe-tirar="${esc(g.id)}" title="Tirar este gesto">✕</button></div>`).join('') || '<div class="dica">Nenhum gesto (o personagem fica parado, só falando e piscando).</div>';
  const livres = Pe.gestos.filter(g => !gs.some(x => x.id === g));
  $('#peGestoNovo').innerHTML = livres.map(g => `<option value="${esc(g)}">${esc(BQ_GESTO[g] || g)}</option>`).join('');
  $('#peGestoAdd').disabled = !livres.length || gs.length >= 5;
  $$('#peFolhasCria [data-pe-folha]').forEach(b => b.onclick = () => enviar({ tipo: 'peFolha', id: p.id, qual: b.dataset.peFolha }));
  $$('#peGestos [data-pe-tirar]').forEach(b => b.onclick = () => enviar({ tipo: 'peTirarGesto', id: p.id, gesto: b.dataset.peTirar }));
  $$('#peGestos [data-pe-semboca]').forEach(c2 => c2.onchange = () => enviar({ tipo: 'peSemBoca', id: p.id, gesto: c2.dataset.peSemboca, sem: c2.checked }));
  // marcação de olhos e boca (na imagem parada)
  $('#peMarcaL').hidden = !c.parado || !c.olhos;
  if (c.parado && c.olhos) peMarcaCarregar(p, url(c.parado));
  $('#peMarcaSit').textContent = c.marcado ? '✔ marcado' : '⚠ confira e clique em ✔ Marcação certa';
  $('#peMontar').disabled = Pe.ocupado || !Pe.montador || !!p.falta;
  $('#peMontar').textContent = p.so3d ? (p.montado ? '🧊 Montar o 3-D de novo' : '🧊 Montar o 3-D') : p.montado ? '🛠 Montar de novo' : '🛠 Montar o personagem';
  $('#peFalta').textContent = !Pe.montador ? 'instale antes o montador' : p.falta ? 'Falta: ' + p.falta : p.montado ? '' : 'Tudo pronto para montar.';
  $('#peCriaEstado').textContent = Pe.estado || '';
  // (14/12/2026) os 3 passos, cada um com ✔ quando está bom
  const p1 = !!(c.parado && c.bocaVideo), p2 = !!c.marcado, p3 = !!p.montado && !Pe.ocupado;
  const passo = (n, ok, txt, ativo) => `<span class="pe-passo${ok ? ' ok' : ativo ? ' agora' : ''}">${ok ? '✔' : n}. ${txt}</span>`;
  $('#pePassos').innerHTML = passo(1, p1, 'Pacote do Grok', !p1) + passo(2, p2, 'Olhos e boca', p1 && !p2) + passo(3, p3, p.so3d ? 'Montar o 3-D' : 'Montar (2-D + 3-D)', p1 && p2 && !p3);
  $('#peApagar').disabled = Pe.ocupado;
}

// a área de marcação mostra a cabeça ampliada: recorte de 680 px de largura (da imagem 1080x1920) em volta dos olhos
function peMarcaCarregar(p, src) {
  const c = p.criacao, chave = p.id + '|' + JSON.stringify(c.olhos) + JSON.stringify(c.boca) + c.parado;
  if (Pe.marcaDe === chave) return;
  Pe.marcaDe = chave;
  const o = c.olhos, b = c.boca;
  Pe.marca = { olhos: [[o[0], o[1], o[2], o[3]], [o[4], o[5], o[6], o[7]]], boca: [b[0], b[1], b[2], b[3]] };
  const CW = 680, CH = Math.round(CW * 500 / 420), cx = (o[0] + o[4]) / 2, cy = (o[1] + o[5]) / 2;
  Pe.recorte = { x: Math.max(0, Math.min(1080 - CW, Math.round(cx - CW / 2))), y: Math.max(0, Math.min(1920 - CH, Math.round(cy - CH * 0.42))), w: CW };
  $('#peMarca').style.backgroundImage = `url("${src}")`;
  peMarcaDesenhar();
}

function peMarcaDesenhar() {
  const el = $('#peMarca'), k = (el.clientWidth || 420) / Pe.recorte.w, r = Pe.recorte, m = Pe.marca;
  el.style.backgroundSize = `${1080 * k}px auto`;
  el.style.backgroundPosition = `${-r.x * k}px ${-r.y * k}px`;
  $$('#peMarca .pe-olho').forEach((d, i) => {
    const [cx, cy, rx, ry] = m.olhos[i];
    Object.assign(d.style, { left: (cx - rx - r.x) * k + 'px', top: (cy - ry - r.y) * k + 'px', width: 2 * rx * k + 'px', height: 2 * ry * k + 'px' });
  });
  const [x0, y0, x1, y1] = m.boca, bd = $('#peMarca .pe-boca');
  Object.assign(bd.style, { left: (x0 - r.x) * k + 'px', top: (y0 - r.y) * k + 'px', width: (x1 - x0) * k + 'px', height: (y1 - y0) * k + 'px' });
}

// arrastar: no meio move; no puxador do canto muda o tamanho
$('#peMarca').addEventListener('pointerdown', e => {
  const alvo = e.target.closest('.pe-olho, .pe-boca'); if (!alvo || !Pe.marca) return;
  e.preventDefault();
  const k = $('#peMarca').clientWidth / Pe.recorte.w, tam = e.target.tagName === 'I', ini = JSON.parse(JSON.stringify(Pe.marca)), x0 = e.clientX, y0 = e.clientY;
  const olho = alvo.classList.contains('pe-olho') ? +alvo.dataset.olho : -1;
  alvo.setPointerCapture(e.pointerId);
  const mover = ev => {
    const dx = (ev.clientX - x0) / k, dy = (ev.clientY - y0) / k, m = Pe.marca;
    if (olho >= 0) {
      const o = ini.olhos[olho];
      if (tam) { const r = Math.max(8, Math.round(o[2] + (dx + dy) / 2)); m.olhos[olho] = [o[0], o[1], r, r]; }
      else m.olhos[olho] = [Math.round(o[0] + dx), Math.round(o[1] + dy), o[2], o[3]];
    } else {
      const b = ini.boca;
      m.boca = tam ? [b[0], b[1], Math.max(b[0] + 16, Math.round(b[2] + dx)), Math.max(b[1] + 12, Math.round(b[3] + dy))]
                   : [Math.round(b[0] + dx), Math.round(b[1] + dy), Math.round(b[2] + dx), Math.round(b[3] + dy)];
    }
    peMarcaDesenhar();
    $('#peMarcaSit').textContent = '⚠ mudou: clique em ✔ Marcação certa';
  };
  const soltar = () => { alvo.removeEventListener('pointermove', mover); alvo.removeEventListener('pointerup', soltar); };
  alvo.addEventListener('pointermove', mover); alvo.addEventListener('pointerup', soltar);
});
$('#peMarcaOk').onclick = () => { const m = Pe.marca; if (m) enviar({ tipo: 'peMarcar', id: Pe.sel, olhos: [...m.olhos[0], ...m.olhos[1]], boca: m.boca }); };
window.addEventListener('resize', () => { if (Pe.marca && !$('#peMarcaL').hidden) peMarcaDesenhar(); });

// dados do personagem (nome, descrição, tamanho): grava ao sair do campo
['#peENome', '#peEDesc', '#peETam'].forEach(s => $(s).addEventListener('change', () =>
  enviar({ tipo: 'peDados', id: Pe.sel, nome: $('#peENome').value, descricao: $('#peEDesc').value, tamanho: $('#peETam').value })));
$('#peGestoAdd').onclick = () => { const g = $('#peGestoNovo').value; if (g) enviar({ tipo: 'peFolha', id: Pe.sel, qual: 'gesto:' + g }); };
$('#peMontar').onclick = () => enviar({ tipo: 'peMontar', id: Pe.sel });
$('#pePacoteBtn').onclick = () => enviar({ tipo: 'pePacote', id: Pe.sel });
// (14/12/2026) 📋 o pedido ao Grok já com o nome, o apelido, a descrição e os gestos do personagem (copia para colar no Grok)
const PE_GESTO_GROK = { acenando: 'levanta a mão e acena', rezando: 'mãos postas', alegre: 'braços para cima', rindo: 'rindo de boca aberta',
  abencoando: 'mão direita levantada abençoando', explicando: 'mãos abertas na altura do peito', apontando: 'aponta para o lado',
  pensando: 'dedo no queixo, olhando para cima', surpreso: 'sobrancelhas para cima, boca em "O", mãos perto do rosto', dancando: 'dancinha no lugar', abracando: 'abraço' };
// (14/12/2026) texto do pedido revisto pelo Marcio com o Grok: uma etapa por vez, regra da boca (curta, mais baixa, abre no mesmo lugar)
function peTextoGrok(p) {
  const c = p.criacao || {}, nome = c.nome || p.nome || '<nome>', ap = (p.so3d ? p.para : p.id) || '<apelido>';
  const existe = !!c.parado;
  const gs = (c.gestos || []).map(g => g.id).filter(g => PE_GESTO_GROK[g]);
  const arqG = gs.length
    ? gs.map((g, i) => `${i + 3}. ${ap}_${g}.png e ${ap}_${g}.mp4 (${PE_GESTO_GROK[g]})`)
    : [3, 4, 5].map((n, i) => `${n}. ${ap}_<gesto${i + 1}>.png e ${ap}_<gesto${i + 1}>.mp4`);
  return [
    'Grok, vou criar a folha de animação de um personagem para o Clara Studio.',
    'Faça UMA etapa por vez e me mostre o resultado antes de passar para a próxima.',
    '',
    'PERSONAGEM',
    existe
      ? `- Personagem existente: anexei a imagem do personagem ${nome}. Mantenha o mesmo estilo 3D, rosto, cores, roupa e cabelo.`
      : `- Personagem do zero: crie primeiro o ${nome} assim: ${c.descricao || '<descrição: idade, pele, cabelo, roupa, jeito>'}. Estilo boneco 3D fofo, rosto simples e bem visível. Só sigo para a folha depois de eu aprovar.`,
    '',
    'REGRAS PARA TODAS AS IMAGENS E VÍDEOS',
    '- Fundo verde chapado (chroma key), sem sombra no chão, sem texto, formato 9:16.',
    '- Corpo inteiro, de frente, em pé, pés perto da borda de baixo, cabeça no terço de cima.',
    '- Mesmo enquadramento e mesmo tamanho em tudo: o rosto sempre exatamente no mesmo lugar.',
    '- Câmera parada nos vídeos (sem zoom, sem mexer).',
    '- Nada cobrindo a boca (cabelo, mãos, objetos).',
    '',
    'REGRA DA BOCA (muito importante)',
    '- Boca fechada CURTA: no máximo da largura entre as pupilas, num sorriso leve e pouco curvo, sem mostrar dentes.',
    '- Boca mais BAIXA no rosto: deixe uma faixa de pele visível entre o nariz e a boca. A boca não pode encostar no nariz.',
    '- Ao falar, a boca abre no MESMO lugar e com a MESMA largura, o queixo desce para abrir (A, É, Ó). Nunca vira um sorrisão largo e nunca sobe até o nariz.',
    '',
    `ARQUIVOS (use exatamente estes nomes, sem acento, e junte tudo em ${ap}.zip)`,
    `1. ${ap}_parado.png: parado, braços ao lado do corpo, boca fechada curta (regra da boca), olhos abertos olhando para a frente.`,
    `2. ${ap}_boca.mp4: 5 segundos falando sem parar, como quem conta uma história animado. A boca abre bem e fecha o tempo todo, dá para ver dentes e língua quando abre. Cabeça e corpo parados, mesmo quadro da imagem 1. Não pode ficar parado sorrindo de boca fechada.`,
    ...arqG,
    '   Regras dos gestos: vídeo de 3 segundos, começa igual à imagem 1, faz o gesto, sem tirar os pés nem o rosto do lugar, mãos sempre dentro da tela, boca fechada igual à da imagem 1 (menos em "rindo" e "surpreso"). A imagem .png é a pose final do gesto.',
    ...(gs.length ? [] : ['', 'GESTOS DISPONÍVEIS (escolha 3 ou mais)',
      Object.entries(PE_GESTO_GROK).map(([g, d]) => `${g} (${d})`).join(', ') + '.']),
    '',
    'ANTES DE ENTREGAR, CONFIRA',
    '- O rosto está no mesmo lugar em todos os arquivos?',
    '- A boca fechada é curta, está abaixo do nariz com espaço e cabe no retângulo da boca do programa?',
    '- No vídeo da boca, ela abre no mesmo lugar o tempo todo?',
    '- Fundo verde liso, sem sombra e sem texto?'
  ].join('\n');
}$('#peGrokBtn').onclick = async () => {
  const p = peAtual(); if (!p) return;
  const t = peTextoGrok(p);
  try { await navigator.clipboard.writeText(t); $('#peCriaEstado').textContent = (p.criacao?.parado ? '📋 Pedido copiado: cole no Grok junto com a imagem do personagem.' : '📋 Pedido copiado: cole no Grok (personagem do zero: ele cria o desenho primeiro).') + ' Antes de trazer o .zip, confira se a boca abre de verdade no vídeo falando.'; }
  catch { prompt('Copie o pedido para o Grok:', t); }
};
$('#peVoltar').onclick = () => { const p = peAtual(); if (p?.so3d) { Pe.sel = p.para; peDesenhar(); } };
$('#pe3dBtn').onclick = () => { const p = peAtual(); if (!p) return; if (p.criacao3d) { Pe.sel = p.criacao3d; peDesenhar(); } else enviar({ tipo: 'pe3d', id: p.id }); };
$('#peInstalarMontador').onclick = () => {
  if (confirm('Instalar o montador de personagens?\n\nBaixa uns 150 MB (Python, numpy, Pillow e SciPy) para a pasta de dados do Clara Studio.')) enviar({ tipo: 'peInstalarMontador' });
};
$('#peApagar').onclick = () => {
  const p = peAtual(); if (!p) return;
  if (confirm(`Mandar o personagem "${p.nome}" (folhas e pacote montado) para a Lixeira do Windows?\n\nA voz dele fica guardada.`)) enviar({ tipo: 'peApagar', id: p.id });
};
$('#peKitBtn').onclick = () => enviar({ tipo: 'peKit' });
$('#peNovoBtn').onclick = () => { $('#peNovoL').hidden = false; $('#peNovoNome').focus(); };
$('#peNovoCancelar').onclick = () => { $('#peNovoL').hidden = true; };
$('#peNovoOk').onclick = () => {
  const nome = $('#peNovoNome').value.trim(); if (!nome) return $('#peNovoNome').focus();
  enviar({ tipo: 'peNovo', nome, descricao: $('#peNovoDesc').value.trim() });
  $('#peNovoL').hidden = true; $('#peNovoNome').value = ''; $('#peNovoDesc').value = '';
};

// ---------------------------------------------------------------- voz
function peVoz() {
  const p = peAtual(), v = Bq.vozP;
  if (!p || !v || (!p.montado && !p.so3d)) return;
  const vid = peVozId(p);
  const d = v.por?.[vid] || { amostras: [], motor: 'qwen' }, motor = d.motor || 'qwen', instalado = !!v.motores?.[motor];
  $('#peMotor').value = motor;
  $('#peMotor').disabled = v.ocupado;
  $('#peMotorFalta').hidden = instalado;
  $('#peMotorTam').textContent = PE_MOTOR_TAM[motor] || PE_MOTOR_TAM.qwen;
  $('#peInstalar').disabled = v.ocupado;
  $('#peEnviar').disabled = v.ocupado || !instalado;
  $('#peVozEstado').textContent = v.estado || '';
  $('#peAmostras').innerHTML = d.amostras.length ? d.amostras.map(a => {
    const pronta = a.prontas.includes(motor);
    return `<div class="bq-vp">
      <label title="${esc(a.nome)}"><input type="radio" name="peAtiva" data-pe-ativa="${esc(a.nome)}"${a.nome === d.ativa ? ' checked' : ''}${v.ocupado ? ' disabled' : ''}>
        ${esc(a.nome)} <span class="dica">· ${a.segundos} s · ${esc(a.quando)}${pronta ? '' : ' · ainda sem voz neste motor'}</span></label>
      ${!pronta && instalado ? `<button class="peq" data-pe-criar="${esc(a.nome)}"${v.ocupado ? ' disabled' : ''}>Criar a voz</button>` : ''}
      <button class="peq" data-pe-apagar="${esc(a.nome)}" title="Mandar esta amostra para a Lixeira do Windows"${v.ocupado ? ' disabled' : ''}>🗑</button></div>`;
  }).join('') : '<div class="dica">Nenhuma amostra ainda.</div>';
  // ✨ (0.0.8) RVC
  const r = v.rvc || {}, at = d.amostras.find(a => a.nome === d.ativa);
  $('#peRvc').hidden = !r.placa;
  $('#peRvcFalta').hidden = !!r.pronto; $('#peRvcOk').hidden = !r.pronto;
  $('#peRvcInstalar').disabled = v.ocupado;
  $('#peRvcUsar').checked = !!d.usaRvc; $('#peRvcUsar').disabled = v.ocupado || !at?.rvc;
  $('#peRvcTreinar').disabled = v.ocupado || !at;
  $('#peRvcTreinar').textContent = at?.rvc ? '🎓 Treinar de novo' : '🎓 Treinar o RVC com a amostra escolhida';
  $('#peRvcSit').textContent = !at ? '· mande antes uma amostra' : at.rvc ? (d.usaRvc ? '· ligado: as falas saem com o RVC' : '· treinado, mas desligado')
    : `· a amostra "${at.nome}" ainda não foi treinada (${at.segundos >= 120 ? 'uns 30 a 40 min' : 'uns 20 min'} na placa)`;
  $$('#peAmostras [data-pe-ativa]').forEach(r => r.onchange = () => enviar({ tipo: 'bqVozEscolher', personagem: vid, nome: r.dataset.peAtiva }));
  $$('#peAmostras [data-pe-criar]').forEach(b => b.onclick = () => enviar({ tipo: 'bqVozRecriar', personagem: vid, nome: b.dataset.peCriar }));
  $$('#peAmostras [data-pe-apagar]').forEach(b => b.onclick = () => {
    if (confirm(`Mandar a amostra "${b.dataset.peApagar}" do ${p.nome} para a Lixeira do Windows?`)) enviar({ tipo: 'bqVozApagar', personagem: vid, nome: b.dataset.peApagar });
  });
}

$('#peMotor').onchange = () => enviar({ tipo: 'bqVozEscolher', personagem: peVozId(peAtual()), motor: $('#peMotor').value });
$('#peInstalar').onclick = () => {
  const m = $('#peMotor').value;
  if (confirm(`Instalar o motor de voz ${PE_MOTOR[m]}?\n\nBaixa ${PE_MOTOR_TAM[m] || PE_MOTOR_TAM.qwen} (Python, PyTorch e o modelo) para a pasta de dados do Clara Studio. Pode levar bastante tempo; dá para continuar usando o programa.`))
    enviar({ tipo: 'bqVozInstalar', motor: m });
};
$('#peEnviar').onclick = () => enviar({ tipo: 'bqVozAmostra', personagem: peVozId(peAtual()) });
$('#peRvcInstalar').onclick = () => {
  if (confirm('Instalar o RVC?\n\nNa próxima janela, escolha a pasta (uns 12 GB: o Applio, o Python com o PyTorch da placa e os modelos-base). Pode ser um HD grande. Demora; dá para continuar usando o programa.'))
    enviar({ tipo: 'bqRvcInstalar' });
};
$('#peRvcUsar').onchange = () => enviar({ tipo: 'bqRvcUsar', personagem: peVozId(peAtual()), sim: $('#peRvcUsar').checked });
$('#peRvcTreinar').onclick = () => {
  const p = peAtual(), d = Bq.vozP?.por?.[peVozId(p)]; if (!p || !d?.ativa) return;
  if (confirm(`Treinar o RVC com a amostra "${d.ativa}" do ${p.nome}?\n\nUsa a gravação inteira e leva uns 20 a 40 minutos na placa de vídeo. Enquanto treina, as vozes ficam ocupadas.`))
    enviar({ tipo: 'bqRvcTreinar', personagem: peVozId(p), nome: d.ativa });
};

// abrir a aba: pede as listas (personagens + vozes)
document.querySelector('header nav [data-aba="personagens"]')?.addEventListener('click', () => {
  enviar({ tipo: 'peLista' });
  if (!Bq.vozes) enviar({ tipo: 'bqLista' }); else enviar({ tipo: 'bqVozP' });
  setTimeout(() => { if (Pe.marca && !$('#peMarcaL').hidden) peMarcaDesenhar(); }, 50);
});
// do Bonequinhos: "Vozes em Personagens" abre a aba já no personagem que fala
$('#bqVpIr').onclick = () => { Pe.sel = $('#bqPacote').value; document.querySelector('header nav [data-aba="personagens"]').click(); };

window.chrome?.webview?.addEventListener('message', e => {
  const m = e.data;
  switch (m?.tipo) {
    case 'peLista':
      Pe.lista = m.lista || []; Pe.montador = !!m.montador; Pe.ocupado = !!m.ocupado; Pe.estado = m.estado || ''; Pe.gestos = m.gestos || [];
      peDesenhar(); break;
    case 'peAbrir': Pe.sel = m.id; if (typeof colecaoIncluir === 'function') colecaoIncluir(m.id); peDesenhar(); break;
    case 'bqVozP': if (Pe.lista.length) peDesenhar(); break;
  }
});
