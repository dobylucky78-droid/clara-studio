'use strict';
/* Clara Studio — Animação › 🏞 Cenários: os do programa e os da paróquia, com a chave de ligar/desligar (desligado some do 2-D),
   a carga das imagens deitada (16:9) e em pé (9:16) e dos vídeos (cenário vivo), e o prompt pronto para pedir o cenário a uma IA. */
const Cn = { lista: [], sel: '', ocupado: false, espera: 0 };
const cnAtual = () => Cn.lista.find(x => x.id === Cn.sel);

function cnDesenhar() {
  if (!Cn.sel || !Cn.lista.some(c => c.id === Cn.sel)) Cn.sel = Cn.lista[0]?.id || '';
  const lig = Cn.lista.filter(c => c.ligado).length;
  $('#cnContagem').textContent = `${lig} de ${Cn.lista.length} ligados`;
  $('#cnTodosLig').hidden = lig === Cn.lista.length;
  $('#cnLista').innerHTML = Cn.lista.map(c => `
    <div class="cn-item${c.id === Cn.sel ? ' sel' : ''}${c.ligado ? '' : ' off'}" data-cn="${esc(c.id)}">
      ${c.fundo169 || c.fundo ? `<img src="${esc(c.fundo169 || c.fundo)}" alt="">` : '<span class="pe-sem" style="width:64px;height:36px;flex:0 0 64px">🏞</span>'}
      <span class="cn-txt"><b>${esc(c.nome)}</b><span class="dica">${c.daParoquia ? 'da paróquia' : 'do programa'}${c.vivo169 || c.vivo ? ' · 🌿 vivo' : ''}${c.tempos ? ' · tempos litúrgicos' : ''}${!c.fundo169 && !c.fundo ? ' · ⚠ falta a imagem' : ''}</span></span>
      <input type="checkbox" data-cn-lig="${esc(c.id)}" ${c.ligado ? 'checked' : ''} title="Ligado: aparece na lista do 2-D">
    </div>`).join('');
  $$('#cnLista [data-cn]').forEach(d => d.onclick = e => { if (e.target.matches('input')) return; Cn.sel = d.dataset.cn; cnDesenhar(); });
  $$('#cnLista [data-cn-lig]').forEach(i => i.onchange = () => enviar({ tipo: 'cnLigar', id: i.dataset.cnLig, ligado: i.checked }));

  const c = cnAtual();
  $('#cnVazio').hidden = !!c; $('#cnFicha').hidden = !c;
  if (!c) return;
  $('#cnNome').textContent = c.nome;
  $('#cnLigado').checked = c.ligado;
  $('#cnDoPrograma').hidden = c.daParoquia;
  $('#cnEdita').hidden = !c.daParoquia;
  if (document.activeElement !== $('#cnENome')) $('#cnENome').value = c.nome;
  $('#cnApagar').hidden = !c.daParoquia;
  $$('#cnFicha [data-cn-arq]').forEach(b => b.hidden = !c.daParoquia);
  for (const [f, img, vid, sem, fundo, vivo] of [['169', '#cnImg169', '#cnVid169', '#cnSem169', c.fundo169, c.vivo169], ['916', '#cnImg916', '#cnVid916', '#cnSem916', c.fundo, c.vivo]]) {
    const v = $(vid);
    $(img).hidden = !fundo || !!vivo; if (fundo && $(img).getAttribute('src') !== fundo) $(img).src = fundo;
    v.hidden = !vivo;
    if (vivo && v.getAttribute('src') !== vivo) { v.src = vivo; v.play().catch(() => {}); }
    if (!vivo && v.getAttribute('src')) { v.removeAttribute('src'); v.load(); }
    $(sem).hidden = !!(fundo || vivo);
    $(sem).textContent = c.daParoquia ? 'sem imagem (o Studio recorta da outra)' : 'sem imagem';
    const tirar = $(`.cn-bt[data-fmt="${f}"]`);
    tirar.querySelector(`[data-cn-tirar^="vivo"]`).hidden = !(c.daParoquia && vivo);
    tirar.querySelector(`[data-cn-tirar^="fundo"]`).hidden = !(c.daParoquia && fundo);
  }
  $$('#cnFicha [data-cn-arq]').forEach(b => b.disabled = Cn.ocupado);
  $('#cnPacoteL').hidden = !c.daParoquia; $('#cnPacoteBtn').disabled = Cn.ocupado;   // (0.0.12)
  if (!$('#cnPLugar').value && c.daParoquia) $('#cnPLugar').placeholder = `ex.: ${c.nome.toLowerCase()}…`;
}

$('#cnNovoBtn').onclick = () => { $('#cnNovoL').hidden = false; $('#cnNovoL').style.display = 'flex'; $('#cnNovoNome').focus(); };
$('#cnNovoCancelar').onclick = () => { $('#cnNovoL').hidden = true; $('#cnNovoL').style.display = ''; };
$('#cnNovoOk').onclick = () => { const nome = $('#cnNovoNome').value.trim(); if (!nome) return $('#cnNovoNome').focus(); enviar({ tipo: 'cnNovo', nome }); $('#cnNovoNome').value = ''; $('#cnNovoCancelar').click(); };
$('#cnNovoNome').onkeydown = e => { if (e.key === 'Enter') $('#cnNovoOk').click(); };
$('#cnKitBtn').onclick = () => enviar({ tipo: 'cnKit' });
$('#cnTodosLig').onclick = () => Cn.lista.filter(c => !c.ligado).forEach(c => enviar({ tipo: 'cnLigar', id: c.id, ligado: true }));
$('#cnLigado').onchange = e => enviar({ tipo: 'cnLigar', id: Cn.sel, ligado: e.target.checked });
$('#cnENome').onchange = e => enviar({ tipo: 'cnNome', id: Cn.sel, nome: e.target.value });
$$('#cnFicha [data-cn-arq]').forEach(b => b.onclick = () => enviar({ tipo: 'cnArquivo', id: Cn.sel, qual: b.dataset.cnArq }));
$$('#cnFicha [data-cn-tirar]').forEach(b => b.onclick = () => {
  const q = b.dataset.cnTirar;
  if (confirm(q.startsWith('vivo') ? 'Tirar o vídeo deste formato? (o cenário fica parado)' : 'Tirar a imagem deste formato?')) enviar({ tipo: 'cnTirar', id: Cn.sel, qual: q });
});
$('#cnApagar').onclick = () => { const c = cnAtual(); if (c && confirm(`Apagar o cenário "${c.nome}"? Ele vai para a Lixeira do Windows.`)) enviar({ tipo: 'cnApagar', id: c.id }); };

// ✨ prompt pronto (o mesmo do kit, com o que foi escrito)
function cnPrompt(qual) {
  const lugar = $('#cnPLugar').value.trim() || '<descreva o lugar>';
  const epoca = $('#cnPEpoca').value.trim() || '<época: ex.: dezembro, noite quente de verão>';
  const mexe = $('#cnPMexe').value.trim() || '<o que mexe: ex.: luzinhas piscando, chamas das velas tremulando, folhas balançando>';
  if (qual === 'video') return `Faça um vídeo de 6 segundos a partir desta imagem, com movimento SUTIL e contínuo: ${mexe}.
- Câmera totalmente parada: sem zoom, sem girar, sem cortes.
- Ninguém em primeiro plano nem no chão da frente (é onde os personagens do Studio ficam); se o movimento pedir gente, só ao longe, pequena e desfocada. Sem texto, sem som.
- O cenário não muda: mesmas cores, mesmos objetos, mesma luz do começo ao fim.`;
  if (qual === 'pacote') return `Grok, vou criar um CENÁRIO para o Clara Studio (vídeos curtos da Pastoral da Comunicação de uma paróquia católica).
O cenário é só o FUNDO: os personagens entram depois, na frente, pelo programa.
Faça uma etapa por vez e espere eu aprovar antes de seguir para a próxima.

O LUGAR: ${lugar}.
ÉPOCA E CLIMA: a história se passa no Brasil, em ${epoca}. (No Brasil, dezembro é verão: nada de neve.)
ESTILO: filme de animação 3D — formas arredondadas, cores quentes, luz suave, acabamento liso de cinema.

REGRAS DE TODAS AS IMAGENS:
- SEM pessoas, SEM personagens, SEM animais em primeiro plano, SEM texto, letras ou logotipos;
- câmera na altura de uma criança, olhando de frente para o lugar;
- o CHÃO ocupa o terço de baixo da imagem, plano e livre, sem nada na frente (é onde os personagens ficam em pé);
- o fundo um pouco desfocado; nada importante bem no meio da imagem, na altura do chão.

ETAPA 1 — imagem DEITADA 16:9 (1920 x 1080).

ETAPA 2 — a partir da deitada aprovada, o MESMO cenário EM PÉ 9:16 (1080 x 1920): mesmo lugar, mesmos objetos, mesmas cores e mesma luz; o que estava dos lados pode subir ou ficar mais perto, para caber em pé.

ETAPA 3 — dois vídeos de 6 segundos, um de cada imagem aprovada, com movimento SUTIL e contínuo: ${mexe}.
- câmera totalmente parada: sem zoom, sem girar, sem cortes;
- ninguém em primeiro plano nem no chão da frente; se o movimento pedir gente, só ao longe, pequena e desfocada;
- sem texto e sem som; o cenário não muda (mesmas cores, objetos e luz do começo ao fim).

ETAPA FINAL — entregue tudo num único arquivo .zip, com exatamente estes nomes:
  deitado.png   (etapa 1)
  em_pe.png     (etapa 2)
  deitado.mp4   (vídeo da etapa 1)
  em_pe.mp4     (vídeo da etapa 2)
Se não conseguir fazer os vídeos, mande o .zip só com as duas imagens.`;
  if (qual === '916') return `Refaça este MESMO cenário (imagem anexada) no formato EM PÉ 9:16 (1080 x 1920): mesmo lugar, mesmos objetos, mesmas cores e mesma luz.
SEM pessoas e SEM texto. O chão plano e livre ocupa o terço de baixo da imagem; o que estava dos lados pode subir ou ficar mais perto, para caber em pé.`;
  return `Crie um cenário para animação católica, no estilo de filme de animação 3D: formas arredondadas, cores quentes, luz suave, acabamento liso de cinema.
O cenário é: ${lugar}.
A história se passa no Brasil, em ${epoca}. (No Brasil, dezembro é verão: nada de neve.)

Regras da imagem:
- formato DEITADO 16:9 (1920 x 1080);
- SEM pessoas, SEM personagens, SEM animais em primeiro plano, SEM texto, letras ou logotipos;
- câmera na altura de uma criança, olhando de frente para o lugar;
- o CHÃO ocupa a parte de baixo da imagem (mais ou menos o último terço), plano e livre, sem móveis na frente, para os personagens ficarem em pé ali;
- o fundo um pouco desfocado;
- nada importante bem no meio da imagem, na altura do chão (é onde os personagens ficam).`;
}
$$('[data-cn-prompt]').forEach(b => b.onclick = async () => {
  const t = cnPrompt(b.dataset.cnPrompt);
  $('#cnPTexto').value = t;
  try { await navigator.clipboard.writeText(t); $('#cnEstado').textContent = '📋 Prompt copiado: cole na IA (Grok, ChatGPT, Gemini…).'; }
  catch { $('#cnPTexto').select(); document.execCommand('copy'); $('#cnEstado').textContent = '📋 Prompt copiado.'; }
});

// (0.0.12) 📦 pedido do pacote ao Grok: salva um .txt (e copia) com o lugar, a época e o que mexe; o .zip volta pelo 📦
$('#cnPedidoBtn').onclick = async () => {
  const t = cnPrompt('pacote');
  $('#cnPTexto').value = t;
  try { await navigator.clipboard.writeText(t); } catch { }
  enviar({ tipo: 'cnPedido', nome: cnAtual()?.nome || $('#cnPLugar').value.trim().slice(0, 40) || 'cenário', texto: t });
};
$('#cnPacoteBtn').onclick = () => enviar({ tipo: 'cnPacote', id: Cn.sel });
document.querySelector('header nav [data-aba="cenarios"]')?.addEventListener('click', () => enviar({ tipo: 'cnLista' }));
window.chrome?.webview?.addEventListener('message', e => {
  const m = e.data;
  switch (m?.tipo) {
    case 'cnLista':
      Cn.lista = m.lista || []; Cn.ocupado = !!m.ocupado;
      $('#cnEstado').textContent = m.estado || '';
      cnDesenhar();
      clearTimeout(Cn.espera);
      if (Cn.ocupado) Cn.espera = setTimeout(() => enviar({ tipo: 'cnLista' }), 1500);   // o vídeo está sendo preparado
      break;
    case 'cnAbrir': Cn.sel = m.id; cnDesenhar(); break;
  }
});
