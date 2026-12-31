'use strict';
/* Clara Studio (1.0.1) — ☁ Paróquia: personagens, cenários, artes, cortes e imagens prontas de um computador da Pascom para
   outro pela nuvem da paróquia (Google Drive, pasta MiguelAngelus/Studio). Nada vai sozinho: cada item é mandado ou baixado
   quando a pessoa pede; ao baixar, o que havia aqui vai para a Lixeira. */
const PAR = { itens: [], filtro: localStorage.getItem('studio.parFiltro') || 'personagens', ocupado: false, info: {} };
const PAR_TIPOS = [
  ['personagens', '🧸 Personagens'], ['cenarios', '🏞 Cenários'], ['artes', '🖼 Artes (editáveis)'],
  ['cortes', '✂ Cortes'], ['imagens', '🖼 Imagens prontas'],
];
const PAR_PARTE = { '2d': '2-D (desenho)', '3d': '3-D', voz: '🎙 voz', '': '' };
const parMB = b => b < 0 ? '' : b < 1048576 ? Math.max(1, Math.round(b / 1024)) + ' KB' : (b / 1048576).toFixed(b < 10485760 ? 1 : 0).replace('.', ',') + ' MB';
const PAR_SIT = {
  'so-aqui': ['só aqui', ''], 'so-nuvem': ['só na nuvem', 'nv'], igual: ['✓ igual aqui e na nuvem', 'ok'],
  'nuvem-nova': ['⬇ mais novo na nuvem', 'nv'], 'mudou-aqui': ['☁ mudou aqui', 'aq'], 'os-dois': ['⚠ diferente aqui e na nuvem', 'av'],
};

function parBotoes(it) {
  const b = [];
  const mandar = it.aqui >= 0 && it.sit !== 'igual', baixar = it.nuvem >= 0 && it.sit !== 'igual';
  if (mandar) b.push(`<button class="peq${it.sit === 'so-aqui' || it.sit === 'mudou-aqui' ? ' prim' : ''}" data-par="parMandar">☁ ${it.nuvem >= 0 ? 'Mandar o daqui' : 'Mandar'}</button>`);
  if (baixar) b.push(`<button class="peq${it.sit === 'so-nuvem' || it.sit === 'nuvem-nova' ? ' prim' : ''}" data-par="parBaixar">⬇ ${it.aqui >= 0 ? 'Trazer o da nuvem' : 'Baixar'}</button>`);
  if (it.nuvem >= 0) b.push(`<button class="peq par-tirar" data-par="parTirar" title="Tira da nuvem (fica 30 dias na lixeira do Google Drive); o que está aqui não muda">🗑</button>`);
  return b.join('');
}

function parLinha(it, comParte) {
  const [txt, cls] = PAR_SIT[it.sit] || [it.sit, ''];
  const onde = [it.aqui >= 0 ? `aqui ${parMB(it.aqui)}` : '', it.nuvem >= 0 ? `nuvem ${parMB(it.nuvem)} · ${it.quando}${it.pc ? ' · de ' + esc(it.pc) : ''}` : ''].filter(Boolean).join(' · ');
  return `<div class="par-linha" data-par-item="${esc(it.tipo)}" data-par-id="${esc(it.id)}" data-par-parte="${esc(it.parte)}">
    <span class="par-nome">${comParte ? `<b>${esc(PAR_PARTE[it.parte] || it.parte)}</b>` : `<b>${esc(it.nome)}</b>`}<span class="dica">${onde}</span></span>
    <span class="par-sit ${cls}">${txt}</span>
    <span class="par-acoes">${PAR.ocupado ? '' : parBotoes(it)}</span>
  </div>`;
}

function parDesenhar() {
  const i = PAR.info;
  const pr = i.principal !== false;   // (1.0.7) nas outras contas: o Google Drive da própria conta
  const cn = i.contaNome || '';
  $('#parTitulo').textContent = pr ? '☁ Nuvem da paróquia' : `☁ Google Drive da conta ${cn}`;
  $('#parExplica').innerHTML = pr
    ? 'Personagens, cenários, artes, cortes e imagens prontas passam de um computador da Pascom para outro pela <b>conta Google da paróquia</b> (pasta <i>MiguelAngelus › Studio</i> no Google Drive). Nada vai sozinho: você escolhe o que mandar e o que baixar. Ao baixar, o que havia aqui vai para a Lixeira.'
    : `Personagens, cenários, artes, cortes e imagens prontas da conta <b>${esc(cn)}</b> passam de um computador para outro pelo <b>Google Drive da própria conta</b> (pasta <i>Clara Studio</i>). A nuvem da paróquia não é usada aqui. Nada vai sozinho: você escolhe o que mandar e o que baixar. Ao baixar, o que havia aqui vai para a Lixeira.`;
  const st = $('#parConta');
  if (!i.conectado) { st.textContent = pr ? '○ este computador não está ligado à nuvem da paróquia' : '○ esta conta ainda não está ligada ao Google Drive'; st.className = 'dica par-off'; }
  else { st.textContent = '● ligado' + (i.propria ? (i.conta ? ': ' + i.conta : '') : ` (pelo acesso da ${i.fonte} deste computador)`) + (i.lida ? ` · lida às ${i.lida}` : ''); st.className = 'dica par-on'; }
  $('#parConectar').hidden = !!i.propria;
  $('#parConectar').textContent = i.conectado ? '🔑 Entrar com outra conta (só no Studio)' : pr ? '🔑 Entrar com a conta da paróquia' : `🔑 Entrar com a conta Google de ${cn}`;
  $('#parConectar').title = !pr && i.clienteDoMidias ? `Usa o mesmo ID do cliente da conta "${i.clienteDoMidias}" do Clara Mídias deste computador` : '';
  $('#parConectar').disabled = !i.temCliente;
  $('#parArquivo').hidden = !!i.conectado;
  $('#parArquivo').title = pr ? 'O arquivo JSON do ID do cliente (Google Cloud), o mesmo do MiguelAngelus' : 'O arquivo JSON do ID do cliente (Google Cloud) do projeto desta conta';
  $('#parDesconectar').hidden = !i.propria;
  $('#parLer').disabled = !i.conectado || PAR.ocupado;
  $('#parSemCliente').hidden = !!i.temCliente || !!i.conectado;
  $('#parSemCliente').textContent = pr
    ? 'Neste computador não há MiguelAngelus, Secretaria nem Cast ligados à nuvem. Escolha o arquivo do Google Cloud (o mesmo ID do cliente do MiguelAngelus) e entre com a conta da paróquia.'
    : `O Clara Mídias deste computador não tem uma conta "${cn}" ligada ao YouTube. Escolha o arquivo do Google Cloud do projeto desta conta e entre com a conta Google dela.`;

  $('#parFiltros').innerHTML = PAR_TIPOS.map(([t, nome]) => {
    const l = PAR.itens.filter(x => x.tipo === t);
    const ids = new Set(l.map(x => x.id));
    const novos = new Set(l.filter(x => x.sit === 'so-nuvem' || x.sit === 'nuvem-nova').map(x => x.id)).size;
    return `<button class="peq${PAR.filtro === t ? ' sel' : ''}" data-par-filtro="${t}">${nome} <span class="dica">${ids.size}</span>${novos ? ` <span class="par-novo" title="Novidades na nuvem">${novos} ⬇</span>` : ''}</button>`;
  }).join('');
  $$('#parFiltros [data-par-filtro]').forEach(b => b.onclick = () => { PAR.filtro = b.dataset.parFiltro; localStorage.setItem('studio.parFiltro', PAR.filtro); parDesenhar(); });

  const l = PAR.itens.filter(x => x.tipo === PAR.filtro).sort((a, b) => a.nome.localeCompare(b.nome, 'pt') || a.parte.localeCompare(b.parte));
  let html = '';
  if (PAR.filtro === 'personagens') {
    const grupos = new Map();
    for (const it of l) { if (!grupos.has(it.id)) grupos.set(it.id, []); grupos.get(it.id).push(it); }
    for (const [id, partes] of grupos) {
      const ordem = ['2d', '3d', 'voz'];
      partes.sort((a, b) => ordem.indexOf(a.parte) - ordem.indexOf(b.parte));
      html += `<div class="par-grupo pn"><div class="par-gtit"><b>${esc(partes[0].nome)}</b> <span class="dica">${esc(id)}</span></div>${partes.map(p => parLinha(p, true)).join('')}</div>`;
    }
  } else html = l.length ? `<div class="par-grupo pn">${l.map(it => parLinha(it, false)).join('')}</div>` : '';
  $('#parLista').innerHTML = html || `<p class="dica par-vazio">${i.conectado ? 'Nada aqui nem na nuvem deste tipo ainda.' : i.principal === false ? 'Ligue esta conta ao Google Drive dela para ver o que já foi mandado de outro computador.' : 'Ligue este computador à nuvem da paróquia para ver o que a Pascom já compartilhou.'}</p>`;
  $$('#parLista [data-par]').forEach(b => b.onclick = () => parAgir(b));
}

function parAgir(b) {
  const linha = b.closest('[data-par-item]');
  const it = PAR.itens.find(x => x.tipo === linha.dataset.parItem && x.id === linha.dataset.parId && x.parte === linha.dataset.parParte);
  if (!it) return;
  const acao = b.dataset.par, nome = it.nome + (it.parte ? ' — ' + (PAR_PARTE[it.parte] || it.parte) : '');
  if (acao === 'parMandar' && it.parte === 'voz' &&
    !confirm(`Mandar a VOZ de "${it.nome}" para a nuvem?\n\nA voz é feita de gravações de uma pessoa de verdade. Só mande se ela (ou, se for criança, os pais) concordou com o uso da voz dela.`)) return;
  if (acao === 'parMandar' && it.nuvem >= 0 && it.sit === 'os-dois' &&
    !confirm(`"${nome}" também mudou na nuvem.\n\nMandar o daqui por cima do que está lá?`)) return;
  if (acao === 'parBaixar' && it.aqui >= 0 &&
    !confirm(`Trazer "${nome}" da nuvem?\n\nO que está aqui vai para a Lixeira do Windows e fica o da nuvem.`)) return;
  if (acao === 'parTirar' && !confirm(`Tirar "${nome}" da nuvem?\n\nOs outros computadores deixam de ver. Fica 30 dias na lixeira do Google Drive. O que está aqui não muda.`)) return;
  if (acao === 'parBaixar' && it.parte === '3d' && it.nuvem > 300 * 1048576 &&
    !confirm(`O 3-D de "${it.nome}" tem ${parMB(it.nuvem)}. Baixar agora?`)) return;
  $('#parMsg').textContent = ''; $('#parMsg').className = 'dica';
  enviar({ tipo: acao, item: it.tipo, id: it.id, partes: [it.parte] });
}

function parAndamento(m) {
  PAR.ocupado = !!m.ocupado;
  $('#parAndamento').hidden = !m.ocupado;
  $('#parEstado').textContent = m.estado || '';
  const bar = $('#parBarra');
  if (m.porcento >= 0) bar.value = m.porcento; else bar.removeAttribute('value');
}

window.chrome?.webview?.addEventListener('message', e => {
  const m = e.data;
  if (m?.tipo === 'parLista') {
    PAR.itens = m.itens || []; PAR.info = m;
    parAndamento(m);
    parDesenhar();
  } else if (m?.tipo === 'parAndamento') {
    const antes = PAR.ocupado;
    parAndamento(m);
    if (antes !== PAR.ocupado) parDesenhar();
  } else if (m?.tipo === 'parMsg') {
    const p = $('#parMsg');
    p.textContent = m.erro ? '⚠ ' + m.erro : (m.texto || '');
    p.className = 'dica ' + (m.erro ? 'par-erro' : 'par-okmsg');
  }
});

$('#parConectar').onclick = () => enviar({ tipo: 'parConectar' });
$('#parArquivo').onclick = () => enviar({ tipo: 'parArquivoCliente' });
$('#parDesconectar').onclick = () => { if (confirm('Desligar o acesso próprio do Studio a esta nuvem?\n\nNada é apagado da nuvem nem deste computador.')) enviar({ tipo: 'parDesconectar' }); };
$('#parLer').onclick = () => enviar({ tipo: 'parLer' });
$('header nav [data-aba="paroquia"]').addEventListener('click', () => enviar({ tipo: 'parLista' }));
