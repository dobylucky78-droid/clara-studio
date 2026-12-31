'use strict';
/* Clara Studio (série MiguelAngelus) — base da tela: atalhos, abas, topo e "trazer vídeo". A aba ✂ Cortes está em cortes.js. */
const NO_APP = !!window.chrome?.webview;
const $ = s => document.querySelector(s), $$ = s => [...document.querySelectorAll(s)];
const enviar = m => NO_APP && window.chrome.webview.postMessage(m);
const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]);

// abas: 🖼 Imagens (abre nela), 🎞 Edição, ✂ Cortes e 🎬 Animação (com as sub-abas Bonequinhos, Cenários, 2-D e 3-D, que aparecem ao lado)
const ultimaAnimacao = () => localStorage.getItem('studio.animacao') || 'personagens';
$$('header nav [data-aba]').forEach(b => b.addEventListener('click', () => {
  const grupo = b.dataset.de || '';
  $$('header nav [data-aba]').forEach(x => x.classList.toggle('sel', x === b));
  $$('header nav [data-grupo]').forEach(x => x.classList.toggle('sel', x.dataset.grupo === grupo));
  $('#subAnimacao').hidden = grupo !== 'animacao';
  if (grupo === 'animacao') localStorage.setItem('studio.animacao', b.dataset.aba);
  $$('main > section[data-aba]').forEach(s => s.hidden = s.dataset.aba !== b.dataset.aba);
}));
$$('header nav [data-grupo]').forEach(b => b.addEventListener('click', () =>
  (document.querySelector(`header nav [data-de="${b.dataset.grupo}"][data-aba="${ultimaAnimacao()}"]`) || document.querySelector(`header nav [data-de="${b.dataset.grupo}"]`)).click()));

// tela de abertura: fica pelo menos 5 s e sai quando o programa responde (no navegador, sai sozinha)
const splashDesde = Date.now();
const tirarSplash = () => setTimeout(() => { const s = $('#splash'); if (!s || s.classList.contains('saindo')) return; s.classList.add('saindo'); setTimeout(() => s.remove(), 400); }, Math.max(0, 5000 - (Date.now() - splashDesde)));   // (1.0.1) pelo menos 5 s, como no Clara Mídias
if (!NO_APP) tirarSplash();
setTimeout(tirarSplash, 8000);   // garantia

// Sobre: no logotipo ou no nome
// (os cliques no logotipo ficam em tutuba.js: 1 clique abre o Sobre, 5 seguidos são o segredo do Miguel)
const abrirSobre = () => { if (!$('#dlgSobre').open) $('#dlgSobre').showModal(); };
$$('#dlgSobre [data-link]').forEach(b => b.onclick = () => enviar({ tipo: 'abrirLink', url: b.dataset.link }));

$('#btnPastaTrabalho').onclick = () => enviar({ tipo: 'abrirPastaTrabalho' });
$('#btnBrasao').onclick = () => enviar({ tipo: 'escolherBrasao' });

// "1:02:30", "25:10" ou "90" → segundos; vazio = -1
const seg = t => { t = (t || '').trim().replace(/[hm]/g, ':').replace(/s$/, ''); if (!t) return -1; const p = t.split(':').map(Number); return p.some(isNaN) ? NaN : p.reduce((a, v) => a * 60 + v, 0); };
$('#ctTrzBtn').onclick = () => {
  const ini = seg($('#ctTrzIni').value), fim = seg($('#ctTrzFim').value);
  if (isNaN(ini) || isNaN(fim)) return alert('Escreva o trecho como 25:10 ou 1:02:30 (ou deixe em branco).');
  enviar({ tipo: 'emPeArquivo', ini, fim, atraso: +$('#ctTrzAtraso').value || 0, transcrever: $('#ctTrzTranscrever').checked });
};
$('#ctTrzTranscrever').onchange = e => enviar({ tipo: 'transcreverSozinho', on: e.target.checked });

window.chrome?.webview?.addEventListener('message', e => {
  const m = e.data; if (m?.tipo !== 'inicio') return;
  $('#versao').textContent = 'v' + m.versao;
  $('#sobreVersao').textContent = 'versão ' + m.versao;
  if ($('#splashVersao')) $('#splashVersao').textContent = 'Versão ' + m.versao;
  tirarSplash();
  $('#ctTrzTranscrever').checked = !!m.transcreverSozinho;
  $('#ctBrasaoNome').textContent = m.brasao ? `(${m.brasao})` : '(escolha em 🛡 Brasão…)';
  $('#ctBrasao').disabled = !m.brasao; if (!m.brasao) $('#ctBrasao').checked = false;
  if (m.conta) mostrarConta(m.conta);
});

// (1.0.6) 👤 contas: Paróquia (principal), MiguelAngelus, Studio Martins… cada uma com os seus projetos, artes, pasta e brasão
let CONTA = null;
const mostrarConta = c => {
  CONTA = c;
  $('#contaNome').textContent = c.nome;
  document.body.classList.toggle('outra-conta', !c.principal);
  // (1.0.7) ☁ em todas as contas: na principal é a nuvem da paróquia; nas outras, o Google Drive da própria conta
  $('#navNuvem').textContent = c.principal ? '☁ Paróquia' : '☁ Nuvem';
  $('#navNuvem').title = c.principal ? 'Compartilhar personagens, cenários, artes e cortes com a Pascom pela nuvem da paróquia (Google Drive)'
    : `Levar personagens, cenários, artes e cortes de ${c.nome} de um computador para outro pelo Google Drive da própria conta`;
  // numa conta que não é a principal, se estava numa aba da paróquia, volta para 🖼 Imagens
  if (!c.principal && $$('header nav [data-so-principal].sel').length) $('header nav [data-aba="imagens"]').click();
  $('#contasLista').innerHTML = (c.lista || []).map(x => `<div class="conta-item${x.atual ? ' atual' : ''}">
    <b>${esc(x.nome)}</b>${x.principal ? '<span class="dica">principal</span>' : ''}${x.atual ? '<span class="dica">✓ aberta aqui</span>' : x.aberta ? '<span class="dica">aberta em outra janela</span>' : ''}
    ${x.atual ? '' : `<button class="peq" data-conta-abrir="${esc(x.id)}">Abrir</button>`}
    <button class="peq" data-conta-renomear="${esc(x.id)}" title="Trocar o nome">✏</button>
    ${x.principal || x.atual ? '' : `<button class="peq" data-conta-tirar="${esc(x.id)}" title="Tirar a conta (projetos e artes dela vão para a Lixeira; a Pasta do Studio dela fica onde está)">🗑</button>`}
  </div>`).join('');
  $$('[data-conta-abrir]').forEach(b => b.onclick = () => { b.disabled = true; enviar({ tipo: 'contaAbrir', id: b.dataset.contaAbrir }); });
  $$('[data-conta-renomear]').forEach(b => b.onclick = () => {
    const x = c.lista.find(y => y.id === b.dataset.contaRenomear); const nome = prompt('Novo nome da conta:', x?.nome || '');
    if (nome && nome.trim()) enviar({ tipo: 'contaRenomear', id: b.dataset.contaRenomear, nome: nome.trim() });
  });
  $$('[data-conta-tirar]').forEach(b => b.onclick = () => {
    const x = c.lista.find(y => y.id === b.dataset.contaTirar);
    if (confirm(`Tirar a conta "${x?.nome}"?\n\nOs projetos da Edição e as artes dela vão para a Lixeira do Windows (dá para recuperar de lá). Os vídeos já feitos na Pasta do Studio dela continuam onde estão.`))
      enviar({ tipo: 'contaTirar', id: b.dataset.contaTirar });
  });
};
$('#btnConta').onclick = () => { $('#contasErro').hidden = true; enviar({ tipo: 'contas' }); if (!$('#dlgContas').open) $('#dlgContas').showModal(); };
$('#contasFechar').onclick = () => $('#dlgContas').close();
$('#contaCriar').onclick = () => {
  const nome = $('#contaNova').value.trim(); if (!nome) return $('#contaNova').focus();
  $('#contaCriar').disabled = true; enviar({ tipo: 'contaCriar', nome, abrir: true });
};
window.chrome?.webview?.addEventListener('message', e => {
  const m = e.data; if (m?.tipo !== 'contas') return;
  $('#contaCriar').disabled = false;
  if (m.conta) mostrarConta(m.conta);
  $('#contasErro').hidden = !m.erro; $('#contasErro').textContent = m.erro ? '⚠ ' + m.erro : '';
  if (m.erro) $$('[data-conta-abrir]').forEach(b => b.disabled = false); else $('#contaNova').value = '';
});
// (1.0.0) ⬆ versão nova no GitHub: procura 15 s depois de abrir (só na cópia instalada e assinada) e mostra a faixa no topo
let ATUALIZACAO = null, buscaManual = false;
window.chrome?.webview?.addEventListener('message', e => {
  const m = e.data;
  if (m?.tipo === 'atualizacao') {
    if (m.nova && m.url) {
      ATUALIZACAO = m;
      $('#faixaAtualizarTexto').textContent = `Saiu o Clara Studio ${m.nova} (você está na ${m.atual}).`;
      $('#btnAtualizar').disabled = false; $('#faixaAtualizar').hidden = false;
    } else if (buscaManual) alert(m.ok === false ? (m.erro || 'Não consegui procurar versão nova.')
      : m.ligada === false ? `Esta cópia (${m.atual}) não é a instalada assinada: a atualização automática fica desligada.`
      : `Você já está na versão mais nova (${m.atual}).`);
    buscaManual = false;
  } else if (m?.tipo === 'atualizando') {
    $('#faixaAtualizar').hidden = false;
    if (m.erro) { $('#faixaAtualizarTexto').textContent = 'Não deu para atualizar: ' + m.erro; $('#btnAtualizar').disabled = false; }
    else $('#faixaAtualizarTexto').textContent = m.texto;
  }
});
$('#btnAtualizar').onclick = () => { if (!ATUALIZACAO) return; $('#btnAtualizar').disabled = true; enviar({ tipo: 'atualizar', url: ATUALIZACAO.url }); };
$('#btnAtualizarDepois').onclick = () => { $('#faixaAtualizar').hidden = true; };
$('#btnBuscarVersao').onclick = () => { buscaManual = true; enviar({ tipo: 'atualizacao' }); };
setTimeout(() => enviar({ tipo: 'atualizacao' }), 15e3);

// (1.0.0) 📦 Componentes: o que o Studio baixa só quando a pessoa quiser (FFmpeg, rostos, uv, o Miguel, cenários)
let COMP = [], compFalta = '';
const desenharComp = () => {
  $('#compLista').innerHTML = COMP.map(c => `<div class="comp-item${c.id === compFalta && !c.tem ? ' falta' : ''}">
    <div><b>${esc(c.nome)}</b><span class="dica">${esc(c.serve)}</span>${c.andamento.startsWith('⚠') ? `<span class="dica" style="display:block;color:#f0a050;margin-top:3px">${esc(c.andamento)}</span>` : ''}</div>
    ${c.tem ? '<span class="ok">✓ instalado</span>' : c.andamento && !c.andamento.startsWith('⚠') ? `<span class="dica and">${esc(c.andamento)}</span>`
      : `<button class="peq" data-baixar="${c.id}">⬇ ${c.andamento ? 'Tentar de novo' : 'Baixar'} (${esc(c.mb)})</button>`}</div>`).join('');
  $$('#compLista [data-baixar]').forEach(b => b.onclick = () => { b.disabled = true; enviar({ tipo: 'componenteBaixar', id: b.dataset.baixar }); });
  $('#compTudo').hidden = COMP.every(c => c.tem);
};
const abrirComp = (falta, aviso) => {
  compFalta = falta || ''; $('#compAviso').hidden = !aviso; $('#compAviso').innerHTML = aviso || '';
  desenharComp(); if (!$('#dlgComponentes').open) $('#dlgComponentes').showModal();
};
$('#btnComponentes').onclick = () => { enviar({ tipo: 'componentes' }); abrirComp(); };
$('#compFechar').onclick = () => $('#dlgComponentes').close();
$('#compTudo').onclick = () => COMP.filter(c => !c.tem && !c.andamento.startsWith('baixando')).forEach(c => enviar({ tipo: 'componenteBaixar', id: c.id }));
window.chrome?.webview?.addEventListener('message', e => {
  const m = e.data;
  if (m?.tipo === 'componentes') {
    const primeira = !COMP.length; COMP = m.itens || []; desenharComp();
    // primeira vez (nada baixado): mostra a lista uma vez, depois da tela de abertura
    if (primeira && !COMP.some(c => c.tem) && !localStorage.getItem('studio.componentesVisto')) {
      localStorage.setItem('studio.componentesVisto', '1');
      setTimeout(() => abrirComp('', '<b>Bem-vindo!</b> Para começar, o mais usado é o <b>🎬 FFmpeg</b> (sem ele não sai vídeo). O resto pode ficar para quando precisar — o Studio avisa.'), 3000);
    }
  } else if (m?.tipo === 'faltaComponente') {
    const c = COMP.find(x => x.id === m.id);
    abrirComp(m.id, `Para isso o Clara Studio precisa do <b>${esc(c?.nome || m.id)}</b>. Baixe uma vez e tente de novo.`);
  }
});

// avisa o programa que a tela está pronta (ele manda a lista e os ajustes)
enviar({ tipo: 'pronto' });
