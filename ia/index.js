#!/usr/bin/env node
'use strict';
/* Clara Studio — extensão para o app Claude (MCP por stdin/stdout). Gerada pelo próprio Studio (🤖 IA › Ligar ao Claude).
   Só repassa os pedidos para o Studio aberto neste computador (127.0.0.1, com a senha que ele sorteia ao ligar o 🤖 IA).
   Argumento: a pasta de dados do Studio (onde fica ia\conector.json). Sem dependências. Licença MIT. */
const fs = require('fs'), http = require('http'), path = require('path'), os = require('os'), readline = require('readline');
const dados = process.argv[2] || '';
const arqPorta = path.join(dados, 'ia', 'conector.json');
// o app Claude é empacotado e pode ver uma cópia velha do AppData\Local: o Studio grava também em ~\.clarastudio
const arqPortaCasa = path.join(os.homedir(), '.clarastudio', 'conector.json');
const lerJson = a => JSON.parse(fs.readFileSync(a, 'utf8').replace(/^\uFEFF/, ''));
const info = lerJson(path.join(__dirname, 'ferramentas.json'));

const mandar = o => process.stdout.write(JSON.stringify(o) + '\n');
const ok = (id, result) => mandar({ jsonrpc: '2.0', id, result });
const falha = (id, code, message) => mandar({ jsonrpc: '2.0', id, error: { code, message } });
const texto = (t, erro) => ({ content: [{ type: 'text', text: t }], isError: !!erro });

function chamar(nome, args) {
  return new Promise(resolve => {
    let porta = null;
    if (!/[\\/]Temp[\\/]/i.test(dados)) try { porta = lerJson(arqPortaCasa); } catch { }   // primeiro a de fora do AppData
    if (!porta) try { porta = lerJson(arqPorta); } catch { }
    if (!porta) return resolve(texto('O Clara Studio não está aberto, ou o 🤖 IA está desligado (botão no alto da janela do Studio). Peça à pessoa para abrir o Studio e ligar o 🤖 IA.', true));
    const corpo = Buffer.from(JSON.stringify({ nome, args }), 'utf8');
    const req = http.request({ host: '127.0.0.1', port: porta.porta, path: '/ferramenta', method: 'POST', timeout: 900000,
      headers: { 'Content-Type': 'application/json', 'Content-Length': corpo.length, 'X-Senha': porta.senha } }, res => {
      const partes = []; res.on('data', d => partes.push(d));
      res.on('end', () => {
        let r; try { r = JSON.parse(Buffer.concat(partes).toString('utf8')); } catch { return resolve(texto('Resposta estranha do Studio.', true)); }
        if (r.erro) return resolve(texto(r.erro, true));
        const content = [];
        if (r.imagem) { const i = r.imagem.indexOf(','); content.push({ type: 'image', data: i >= 0 ? r.imagem.slice(i + 1) : r.imagem, mimeType: r.imagem.startsWith('data:image/png') ? 'image/png' : 'image/jpeg' }); }
        content.push({ type: 'text', text: r.resultado == null ? 'feito' : typeof r.resultado === 'string' ? r.resultado : JSON.stringify(r.resultado) });
        resolve({ content, isError: false });
      });
    });
    req.on('timeout', () => req.destroy(new Error('demorou demais')));
    req.on('error', e => resolve(texto('Não consegui falar com o Clara Studio (' + e.message + '). Ele está aberto com o 🤖 IA ligado?', true)));
    req.end(corpo);
  });
}

readline.createInterface({ input: process.stdin }).on('line', async linha => {
  if (!linha.trim()) return;
  let m; try { m = JSON.parse(linha); } catch { return falha(null, -32700, 'JSON inválido'); }
  if (m.id === undefined || m.id === null) return;   // notificações
  try {
    switch (m.method) {
      case 'initialize':
        return ok(m.id, { protocolVersion: m.params?.protocolVersion || info.protocolo, capabilities: { tools: {} },
          serverInfo: { name: 'clara-studio', title: 'Clara Studio', version: info.versao }, instructions: info.instrucoes });
      case 'ping': return ok(m.id, {});
      case 'tools/list': return ok(m.id, { tools: info.ferramentas });
      case 'tools/call': return ok(m.id, await chamar(m.params?.name || '', m.params?.arguments || {}));
      default: return falha(m.id, -32601, 'método não suportado: ' + m.method);
    }
  } catch (e) { falha(m.id, -32603, String(e?.message || e)); }
});
