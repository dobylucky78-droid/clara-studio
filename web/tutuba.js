'use strict';
/*
 * 🦈 Segredo do Miguel para a Clarinha: 5 cliques seguidos no logotipo (ou no ícone do "Sobre"), ou digitar "tutuba",
 * faz o Tutuba aparecer: a barbatana corta a água, ele salta, fica de pé acenando com a nadadeira e diz que aprovou o
 * Clara Studio. Depois mergulha de volta. (Irmão da tartaruga 🐢 do MiguelAngelus.)
 */
const PALAVRA_TUTUBA = 'tutuba';
const Tutuba = { cliques: [], buf: '', tempo: 0, rodando: false };

const TUBARAO = `<svg viewBox="0 0 200 230" width="210" height="241" aria-hidden="true">
  <!-- barbatana das costas, aparecendo atrás da cabeça -->
  <path d="M118 40 L150 4 L140 58 Z" fill="#4a6d96" stroke="#2c4566" stroke-width="3" stroke-linejoin="round"/>
  <!-- corpo -->
  <ellipse cx="100" cy="120" rx="62" ry="96" fill="#5b82b0" stroke="#2c4566" stroke-width="4"/>
  <!-- barriga -->
  <ellipse cx="100" cy="146" rx="40" ry="70" fill="#eef3f9"/>
  <!-- nadadeira esquerda (parada) -->
  <path d="M42 138 Q14 150 10 178 Q34 168 50 160 Z" fill="#4a6d96" stroke="#2c4566" stroke-width="3" stroke-linejoin="round"/>
  <!-- nadadeira direita (acenando) -->
  <g class="tb-aceno"><path d="M158 132 Q188 112 196 84 Q170 96 152 116 Z" fill="#4a6d96" stroke="#2c4566" stroke-width="3" stroke-linejoin="round"/></g>
  <!-- guelras -->
  <path d="M52 104 q-6 8 0 16 M60 100 q-6 9 0 18 M146 100 q6 9 0 18 M154 104 q6 8 0 16" fill="none" stroke="#2c4566" stroke-width="2.5" stroke-linecap="round"/>
  <!-- olhos -->
  <ellipse cx="78" cy="70" rx="15" ry="17" fill="#fff" stroke="#2c4566" stroke-width="2.5"/>
  <ellipse cx="122" cy="70" rx="15" ry="17" fill="#fff" stroke="#2c4566" stroke-width="2.5"/>
  <circle class="tb-pupila" cx="81" cy="73" r="8" fill="#1b2a3d"/><circle class="tb-pupila" cx="119" cy="73" r="8" fill="#1b2a3d"/>
  <circle cx="84" cy="69" r="3" fill="#fff"/><circle cx="122" cy="69" r="3" fill="#fff"/>
  <!-- bochechas -->
  <ellipse cx="62" cy="98" rx="9" ry="6" fill="#f28b9b" opacity=".55"/><ellipse cx="138" cy="98" rx="9" ry="6" fill="#f28b9b" opacity=".55"/>
  <!-- sorrisão com dentinhos -->
  <path d="M68 100 Q100 140 132 100 Z" fill="#5a1f33" stroke="#2c4566" stroke-width="3" stroke-linejoin="round"/>
  <path d="M74 103 l5 8 5 -6 5 8 5 -7 6 8 6 -8 5 7 5 -8 5 6 5 -8" fill="#fff" stroke="#fff" stroke-width="1" stroke-linejoin="round"/>
  <path d="M86 122 Q100 130 114 122 Q100 118 86 122 Z" fill="#f07b8f"/>
  <!-- lacinho roxo do Clara Studio -->
  <g transform="translate(100 34)">
    <path d="M0 0 L-20 -11 L-20 11 Z M0 0 L20 -11 L20 11 Z" fill="#9b5de5" stroke="#5b2a9c" stroke-width="2" stroke-linejoin="round"/>
    <circle r="5.5" fill="#b48cff" stroke="#5b2a9c" stroke-width="2"/>
  </g>
</svg>`;

const BARBATANA = `<svg viewBox="0 0 60 50" width="70" height="58" aria-hidden="true">
  <path d="M6 48 Q20 30 34 2 Q40 26 56 48 Z" fill="#4a6d96" stroke="#2c4566" stroke-width="3" stroke-linejoin="round"/>
</svg>`;

function tutuba() {
  if (Tutuba.rodando) return;
  Tutuba.rodando = true;
  const palco = document.createElement('div');
  palco.className = 'tb-palco';
  palco.innerHTML =
    '<div class="tb-mar"><div class="tb-onda"></div><div class="tb-onda tb-onda2"></div></div>' +
    `<div class="tb-barbatana">${BARBATANA}</div>` +
    `<div class="tb-heroi">${TUBARAO}<div class="tb-balao">Tutuba aprovou! 🦈</div></div>` +
    '<div class="tb-frente"><div class="tb-onda"></div></div>' +
    Array.from({ length: 12 }, (_, i) => `<span class="tb-gota" style="--dx:${(i - 5.5) * 22}px;animation-delay:${2.3 + (i % 3) * 0.05}s"></span>`).join('') +
    Array.from({ length: 10 }, (_, i) => `<span class="tb-bolha" style="left:${8 + i * 9}%;animation-delay:${(i % 5) * 0.5}s"></span>`).join('') +
    '<div class="tb-recado">O Tutuba aprovou o <b>Clara</b> <i>Studio</i>! 🦈<small>um presente do Miguel para a Clarinha 💜</small></div>';
  document.body.appendChild(palco);
  setTimeout(() => { palco.remove(); Tutuba.rodando = false; }, 7600);
}

// 5 cliques em até 3 segundos, somando o logotipo do alto e o ícone do "Sobre"
function contarCliqueTutuba() {
  const agora = Date.now();
  Tutuba.cliques = Tutuba.cliques.filter(t => agora - t < 3000).concat(agora);
  if (Tutuba.cliques.length >= 5) {
    Tutuba.cliques = [];
    const sobre = document.getElementById('dlgSobre'); if (sobre?.open) sobre.close();
    tutuba();
    return true;
  }
  return false;
}

const emCampoTutuba = el => el && (el.tagName === 'INPUT' || el.tagName === 'TEXTAREA' || el.tagName === 'SELECT' || el.isContentEditable);

(function ligarTutuba() {
  // logotipo: 1 clique abre o "Sobre" (com um instantinho de espera); cliques seguidos contam para o segredo
  const marca = document.querySelector('header .marca');
  if (marca) {
    let espera = 0;
    marca.addEventListener('click', () => {
      contarCliqueTutuba();
      clearTimeout(espera);
      if (Tutuba.cliques.length === 1) espera = setTimeout(() => { if (Tutuba.cliques.length === 1) abrirSobre(); }, 450);
    });
    marca.addEventListener('keydown', e => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); abrirSobre(); } });
  }
  document.querySelector('#dlgSobre .sobre-topo img')?.addEventListener('click', contarCliqueTutuba);
  // digitando fora das caixas de texto
  window.addEventListener('keydown', e => {
    if (emCampoTutuba(e.target) || e.ctrlKey || e.altKey || e.metaKey || e.key.length !== 1) return;
    clearTimeout(Tutuba.tempo);
    Tutuba.tempo = setTimeout(() => { Tutuba.buf = ''; }, 2500);
    const k = e.key.toLowerCase(), tentativa = Tutuba.buf + k;
    if (!PALAVRA_TUTUBA.startsWith(tentativa)) { Tutuba.buf = PALAVRA_TUTUBA.startsWith(k) ? k : ''; return; }
    Tutuba.buf = tentativa;
    if (tentativa === PALAVRA_TUTUBA) { Tutuba.buf = ''; tutuba(); }
  }, true);
  // digitando numa caixa de texto de uma linha: a palavra some da caixa e o Tutuba aparece
  document.addEventListener('input', e => {
    const c = e.target;
    if (!c || c.tagName !== 'INPUT' || typeof c.value !== 'string') return;
    if (c.value.toLowerCase().includes(PALAVRA_TUTUBA)) {
      c.value = c.value.replace(new RegExp(PALAVRA_TUTUBA, 'ig'), '').trim();
      c.dispatchEvent(new Event('input', { bubbles: true }));
      tutuba();
    }
  });
})();
