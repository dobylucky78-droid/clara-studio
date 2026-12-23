'use strict';
/* Clara Studio — 📰 Tirinhas do santo do dia (23/12/2026). O programa desenha (Motor\Tirinhas.cs); aqui a pessoa confere,
   escreve/edita a história e aprova com um clique. Só o aprovado vai para a nuvem da paróquia (Studio/Tirinhas). */
const TI = { dias: [], ocupado: false, conectado: false, ed: null };

function tiDesenhar() {
  $('#tiEstado').textContent = TI.estado || '';
  $('#tiDesenharSemana').disabled = TI.ocupado;
  $('#tiLista').innerHTML = TI.dias.map(d => {
    let sit, cls = '';
    if (!d.tem) sit = 'sem história no banco';
    else if (d.aprovada && d.atual) { sit = `✅ aprovada${d.enviada ? ' · na nuvem desde ' + esc(d.enviada) : ''} · vai ao ar ${d.quando === 'hoje' ? 'hoje' : 'no dia'}`; cls = 'ok'; }
    else if (d.desenhada && !d.atual) { sit = '⚠ a história mudou: desenhe de novo'; cls = 'av'; }
    else if (d.desenhada) { sit = 'desenhada · esperando a sua aprovação'; cls = 'nv'; }
    else sit = 'ainda não desenhada';
    const b = [];
    if (d.tem) b.push(`<button class="peq" data-ti="desenhar" title="Desenhar (ou desenhar de novo) esta tirinha">🎨</button>`);
    b.push(`<button class="peq" data-ti="editar" title="${d.tem ? 'Editar a história deste dia' : 'Escrever a história deste dia'}">📝${d.tem ? '' : ' Escrever'}</button>`);
    if (d.desenhada && d.atual && !d.aprovada) b.push(`<button class="peq prim" data-ti="aprovar" title="Vai para a nuvem da paróquia e o Clara Press põe no site no dia">✅ Aprovar</button>`);
    if (d.aprovada) b.push(`<button class="peq" data-ti="desaprovar" title="Tira da nuvem (e do site, na próxima leitura do Clara Press)">↩ Tirar</button>`);
    return `<div class="ti-card ${cls}" data-data="${esc(d.data)}" data-dia="${esc(d.data.slice(5))}">
      <div class="ti-mini">${d.imagem ? `<img src="${esc(d.imagem)}" alt="" data-ti="ver" title="Ver grande">` : '<span>📰</span>'}</div>
      <div class="ti-info">
        <b>${esc(d.quando)}</b>
        <span class="ti-santo">${d.tem ? esc(d.santo) : '—'}</span>
        ${d.titulo ? `<span class="dica">${esc(d.titulo)}</span>` : ''}
        ${d.tem ? `<span class="dica">${d.revisado ? '✔ revisada' : '✎ rascunho (falta revisar)'}${d.editada ? ' · editada aqui' : ''}</span>` : ''}
        <span class="ti-sit">${sit}</span>
        <span class="ti-acoes">${TI.ocupado ? '' : b.join('')}</span>
      </div>
    </div>`;
  }).join('');
  $$('#tiLista [data-ti]').forEach(el => el.onclick = () => {
    const card = el.closest('.ti-card'), data = card.dataset.data, o = el.dataset.ti;
    if (o === 'ver') { $('#tiVerImg').src = el.src; $('#dlgTiVer').showModal(); return; }
    if (o === 'editar') { TI.ed = { data, dia: card.dataset.dia }; enviar({ tipo: 'tiHistoria', dia: card.dataset.dia }); return; }
    if (o === 'desenhar') enviar({ tipo: 'tiDesenhar', data });
    if (o === 'aprovar') enviar({ tipo: 'tiAprovar', data });
    if (o === 'desaprovar') enviar({ tipo: 'tiDesaprovar', data });
  });
}

function tiOpcoes(lista, val, vazio) {
  return (vazio ? `<option value="">${vazio}</option>` : '') + lista.map(x => `<option value="${esc(x.id)}"${x.id === val ? ' selected' : ''}>${esc(x.nome)}</option>`).join('');
}
function tiPoses(pers, id, val) {
  const p = pers.find(x => x.id === id);
  return '<option value="">normal</option>' + (p ? p.poses : []).map(x => `<option${x === val ? ' selected' : ''}>${esc(x)}</option>`).join('');
}
function tiAbrirEditor(m) {
  const h = m.historia || { santo: '', titulo: '', revisado: false, quadros: [] };
  const q = (h.quadros || []).slice(0, 4); while (q.length < 4) q.push({ cenario: '', narra: '', quem: '', pose: '', fala: '', junto: '', poseJunto: '' });
  const pers = m.personagens || [], cens = m.cenarios || [];
  TI.ed.pers = pers;
  $('#tiEdTitulo').textContent = '📝 História de ' + m.dia.split('-').reverse().join('/');
  $('#tiEdSanto').value = h.santo || ''; $('#tiEdTitulo2').value = h.titulo || ''; $('#tiEdRevisado').checked = !!h.revisado;
  $('#tiEdOriginal').hidden = !(m.editada && m.original);
  $('#tiEdErro').textContent = '';
  $('#tiEdQuadros').innerHTML = q.map((x, i) => `
    <fieldset class="ti-q" data-q="${i}">
      <legend>Quadro ${i + 1}${i === 3 ? ' (opcional)' : ''}</legend>
      <label class="dica">Cenário <select data-k="cenario">${tiOpcoes(cens, x.cenario, '(céu e grama)')}</select></label>
      <label class="dica">Narração (caixa amarela, opcional) <input data-k="narra" maxlength="120" value="${esc(x.narra || '')}"></label>
      <div class="ti-q-linha">
        <label class="dica">Quem fala <select data-k="quem">${tiOpcoes(pers, x.quem, '(ninguém)')}</select></label>
        <label class="dica">Gesto <select data-k="pose">${tiPoses(pers, x.quem, x.pose)}</select></label>
        <label class="dica">Junto <select data-k="junto">${tiOpcoes(pers, x.junto, '(ninguém)')}</select></label>
        <label class="dica">Gesto <select data-k="poseJunto">${tiPoses(pers, x.junto, x.poseJunto)}</select></label>
      </div>
      <label class="dica">Fala (balão) <textarea data-k="fala" maxlength="160" rows="2">${esc(x.fala || '')}</textarea></label>
    </fieldset>`).join('');
  // trocar o personagem troca a lista de gestos
  $$('#tiEdQuadros select[data-k="quem"], #tiEdQuadros select[data-k="junto"]').forEach(s => s.onchange = () => {
    const alvo = s.closest('.ti-q').querySelector(`select[data-k="${s.dataset.k === 'quem' ? 'pose' : 'poseJunto'}"]`);
    alvo.innerHTML = tiPoses(TI.ed.pers, s.value, '');
  });
  $('#dlgTiEditar').showModal();
}
$('#tiEdCancelar').onclick = () => $('#dlgTiEditar').close();
$('#tiEdOriginal').onclick = () => { enviar({ tipo: 'tiOriginal', dia: TI.ed.dia }); $('#dlgTiEditar').close(); };
$('#tiEdSalvar').onclick = () => {
  const quadros = $$('#tiEdQuadros .ti-q').map(f => {
    const o = {}; f.querySelectorAll('[data-k]').forEach(c => o[c.dataset.k] = c.value.trim()); return o;
  }).filter(o => o.fala || o.narra);
  const santo = $('#tiEdSanto').value.trim();
  if (!santo) { $('#tiEdErro').textContent = 'Falta o nome do santo ou da festa.'; return; }
  if (!quadros.length) { $('#tiEdErro').textContent = 'Escreva pelo menos um quadro (fala ou narração).'; return; }
  enviar({ tipo: 'tiSalvar', data: TI.ed.data, historia: { dia: TI.ed.dia, santo, titulo: $('#tiEdTitulo2').value.trim(), revisado: $('#tiEdRevisado').checked, quadros } });
  $('#dlgTiEditar').close();
};
$('#tiVerFechar').onclick = () => $('#dlgTiVer').close();
$('#tiDesenharSemana').onclick = () => enviar({ tipo: 'tiDesenhar' });
$('#tiPasta').onclick = () => enviar({ tipo: 'tiPasta' });
document.querySelector('header nav [data-aba="tirinhas"]')?.addEventListener('click', () => enviar({ tipo: 'tiLista' }));

window.chrome?.webview?.addEventListener('message', e => {
  const m = e.data;
  if (m?.tipo === 'tiLista') { TI.dias = m.dias || []; TI.estado = m.estado || ''; TI.ocupado = !!m.ocupado; TI.conectado = !!m.conectado; tiDesenhar(); }
  else if (m?.tipo === 'tiHistoria' && TI.ed && m.dia === TI.ed.dia) tiAbrirEditor(m);
});
