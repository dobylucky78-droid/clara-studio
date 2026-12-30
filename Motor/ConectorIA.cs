// 🤖 Conector de IA (14/12/2026, pedido do Marcio): deixa uma IA (Claude ou outra que fale MCP) mexer na Edição.
// Duas partes no mesmo ClaraStudio.exe:
//  • no Studio aberto: uma porta só deste computador (127.0.0.1) com senha sorteada a cada abertura; desligada de fábrica
//    (🤖 IA, no alto da janela). Cada pedido vira uma ação na tela da Edição, com Ctrl+Z.
//  • "ClaraStudio.exe --mcp": o que o app da IA abre (MCP por stdin/stdout, JSON-RPC uma mensagem por linha). Ele só repassa
//    os pedidos para a porta do Studio aberto — nada sai do computador por aqui; o que vai para a IA é o que ela lê nas respostas.
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using MiguelAngelusCast;

namespace MiguelAngelusStudio
{
    static class ConectorIA
    {
        public const string Protocolo = "2025-06-18";
        static string PastaIA => Path.Combine(Program.PastaDados, "ia");
        static string ArqPorta => Path.Combine(PastaIA, "conector.json");
        // cópia fora do AppData (o app Claude, empacotado, pode ver uma cópia velha do AppData\Local): só o Studio de verdade (sem STUDIO_DADOS)
        static bool DadosDeTeste => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STUDIO_DADOS"));
        static string ArqPortaCasa => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".clarastudio", "conector.json");

        // ------------------------------------------------------------------ as ferramentas (o que a IA pode fazer)
        static JsonObject Obj(params (string k, JsonNode v)[] p) { var o = new JsonObject(); foreach (var (k, v) in p) o[k] = v; return o; }
        static JsonObject T(string tipo, string desc) => Obj(("type", tipo), ("description", desc));
        static JsonObject En(string desc, params string[] op) { var o = T("string", desc); o["enum"] = new JsonArray(op.Select(x => (JsonNode)x).ToArray()); return o; }
        static JsonObject Esquema(string[] req, params (string k, JsonNode v)[] props)
        {
            var o = Obj(("type", "object"), ("properties", Obj(props)));
            if (req.Length > 0) o["required"] = new JsonArray(req.Select(x => (JsonNode)x).ToArray());
            return o;
        }
        static readonly string[] Nada = Array.Empty<string>();

        public static JsonArray Ferramentas()
        {
            JsonObject F(string nome, string desc, JsonObject esquema, bool so_le = false, bool destrutiva = false)
            {
                var f = Obj(("name", nome), ("description", desc), ("inputSchema", esquema));
                f["annotations"] = Obj(("readOnlyHint", so_le), ("destructiveHint", destrutiva));
                return f;
            }
            var campos = Obj(
                ("ini", T("number", "início na timeline (s)")), ("de", T("number", "ponto de entrada no arquivo (s)")), ("dur", T("number", "duração (s)")),
                ("x", T("number", "centro horizontal 0–1")), ("y", T("number", "centro vertical 0–1")), ("escala", T("number", "1 = cabe na tela")),
                ("rot", T("number", "graus")), ("opac", T("number", "0–1")), ("vol", T("number", "volume 0–4 (1 = normal)")), ("mudo", T("boolean", "sem som")),
                ("fadeIn", T("number", "s")), ("fadeOut", T("number", "s")), ("ce", T("number", "recorte esquerda 0–0,45")), ("cc", T("number", "recorte cima")),
                ("cd", T("number", "recorte direita")), ("cb", T("number", "recorte baixo")), ("texto", T("string", "só clipes de texto")), ("faixa", T("string", "mover para outra faixa (id)")));
            return new JsonArray(new JsonNode[] {
                F("ver_projeto", "Mostra o projeto aberto na aba Edição do Clara Studio: formato (916 = em pé 1080×1920, 169 = deitado), duração, posição da agulha, faixas (a primeira da lista fica por cima no vídeo; tipo v = vídeo, a = áudio, t = legenda/texto, com 'som' = filtros da faixa e 'estilo' = estilo da legenda), clipes (tempos em segundos) e mídias do projeto. Comece sempre por aqui.", Esquema(Nada), true),
                F("ver_biblioteca", "Lista todas as mídias já importadas no Studio (também as que ainda não estão no projeto), com id, nome, tipo e duração.", Esquema(Nada), true),
                F("importar_arquivos", "Importa arquivos de vídeo, imagem ou áudio do computador (caminhos completos) para o projeto. O Studio prepara uma cópia leve; espere 'pronta' em ver_projeto antes de usar.", Esquema(new[] { "caminhos" }, ("caminhos", Obj(("type", "array"), ("items", Obj(("type", "string")))))), false),
                F("ver_tela", "Tira um retrato da prévia do vídeo num instante (como vai ficar, sem os filtros de som). Use para conferir enquadramento e legendas.", Esquema(Nada, ("tempo", T("number", "segundos; sem isto, usa a agulha"))), true),
                F("adicionar_midia", "Põe uma mídia do projeto/biblioteca na timeline. Sem faixa, escolhe uma do tipo certo; sem ini, entra no fim da faixa.", Esquema(new[] { "midia" }, ("midia", T("string", "id da mídia")), ("faixa", T("string", "id da faixa")), ("ini", T("number", "s")), ("de", T("number", "entrada no arquivo (s)")), ("dur", T("number", "s")))),
                F("alterar_clipe", "Muda campos de um clipe (tempo, posição, tamanho, volume, texto…). Só os campos enviados mudam.", Esquema(new[] { "clipe", "campos" }, ("clipe", T("string", "id do clipe")), ("campos", Obj(("type", "object"), ("properties", campos))))),
                F("cortar", "Corta em um instante os clipes que passam por ele (ou só os indicados), deixando dois pedaços.", Esquema(new[] { "tempo" }, ("tempo", T("number", "s na timeline")), ("clipes", Obj(("type", "array"), ("items", Obj(("type", "string"))))))),
                F("apagar_clipes", "Apaga clipes. Com fechar_buraco, puxa para trás o que vinha depois na mesma faixa.", Esquema(new[] { "clipes" }, ("clipes", Obj(("type", "array"), ("items", Obj(("type", "string"))))), ("fechar_buraco", T("boolean", "padrão: falso"))), false, true),
                F("adicionar_faixa", "Cria uma faixa nova (v = vídeo, fica por cima; a = áudio; t = legenda/texto).", Esquema(new[] { "tipo" }, ("tipo", En("tipo", "v", "a", "t")), ("nome", T("string", "nome")))),
                F("alterar_faixa", "Muda uma faixa: nome, oculta, mudo; 'som' (faixas de vídeo/áudio): {ruido 0|1|2, gate, eq ''|voz|musica|grave|brilho|vento, nivelar, ganho -12..12 dB, abaixar 0|6|10|12|15|20 = descer X dB enquanto as outras faixas soam (música de fundo)}; 'estilo' (faixa t): {preset classica|fofa|clara|caixa|reels|igreja|manuscrita, fonte, negrito, tam (px em 1080), cor '#rrggbb', contorno, borda, sombra, caixa, corCaixa, opCaixa, maiusc, x, y (0–1), largura (0–1)}. Os campos de som/estilo enviados se juntam aos que já existem.",
                    Esquema(new[] { "faixa" }, ("faixa", T("string", "id da faixa")), ("nome", T("string", "")), ("oculta", T("boolean", "")), ("mudo", T("boolean", "")), ("som", T("object", "filtros de som")), ("estilo", T("object", "estilo da legenda")))),
                F("adicionar_texto", "Põe um texto/legenda na tela por um tempo (na faixa de legenda; cria uma se não houver).", Esquema(new[] { "texto", "ini", "dur" }, ("texto", T("string", "")), ("ini", T("number", "s")), ("dur", T("number", "s")), ("faixa", T("string", "id de uma faixa t (opcional)")))),
                F("transicao", "Transição na emenda entre um clipe e o anterior na mesma faixa (o clipe indicado é o que começa).", Esquema(new[] { "clipe", "tipo" }, ("clipe", T("string", "id")), ("tipo", En("dissolver = um some enquanto o outro aparece, com o som cruzado; preto = passa pelo preto; nenhuma = tira", "dissolver", "preto", "nenhuma")), ("dur", T("number", "s (padrão 1)")))),
                F("transcrever", "Transcreve a fala de um clipe (no próprio computador) e cria as legendas na faixa de legenda. Demora uns 3 s por segundo de fala: chame ver_projeto depois para ver o resultado.", Esquema(new[] { "clipe" }, ("clipe", T("string", "id do clipe de vídeo ou áudio")))),
                F("desfazer", "Desfaz a última mudança (como Ctrl+Z).", Esquema(Nada)),
                F("refazer", "Refaz o que foi desfeito.", Esquema(Nada)),
                F("novo_projeto", "Salva o projeto aberto e começa um novo, vazio.", Esquema(Nada, ("nome", T("string", "")), ("formato", En("916 = em pé; 169 = deitado", "916", "169")))),
                F("gerar_video", "Gera o vídeo final (MP4) do projeto na pasta Edição do Studio, usando a placa de vídeo. Pode levar minutos; acompanhe por ver_projeto (campo estado).", Esquema(Nada)),
                // 🖼 Imagens (artes)
                F("img_ver", "Mostra a arte aberta na aba 🖼 Imagens: tamanho (px), fundo, camadas (da de trás para a da frente; x,y = centro em px; w,h; rot em graus; texto com fonte/tam/cor/borda/caixa…; imagem com foto; forma ret|elipse|linha) e as fotos disponíveis (id). Comece por aqui.", Esquema(Nada), true),
                F("img_tela", "Retrato da arte como vai ficar (JPG reduzido). Use para conferir.", Esquema(Nada), true),
                F("img_nova", "Começa uma arte nova (a atual fica salva). Com modelo, já vem montada: missa (story), frase (post), aniversario (post retrato), capa (1280×720), cartaz (A4).", Esquema(Nada, ("nome", T("string", "")), ("largura", T("number", "px")), ("altura", T("number", "px")), ("modelo", En("modelo pronto", "missa", "frase", "aniversario", "capa", "cartaz")))),
                F("img_por", "Põe uma camada na arte (na frente). tipo texto: campos {texto, fonte, tam, negrito, italico, cor '#rrggbb', borda (contorno px), contorno (cor), sombra (px), alinh center|left|right, linha (entrelinha), espaco, maiusc, caixa, corCaixa, opCaixa, raio, w (largura da caixa)}; tipo forma: {forma ret|elipse|linha, cor, borda, contorno, raio, w, h}; tipo imagem: {foto (id de img_ver), w, h, raio, borda, contorno, espelhar, ox/oy enquadrar -0,5..0,5}. Todos aceitam x, y (centro; padrão: meio da arte), rot, opac, sombra, nome.",
                    Esquema(new[] { "tipo" }, ("tipo", En("tipo", "texto", "forma", "imagem")), ("campos", T("object", "campos da camada")))),
                F("img_desenhar", "Põe na arte uma ILUSTRAÇÃO vetorial desenhada por você em SVG (camada ✏️ Desenho, editável). Use para capas e ilustrações litúrgicas sem texto: cenas, símbolos (cruz, cálice, hóstia, pomba, coroa e velas do Advento, presépio, estrela, ramos, cordeiro, chamas, raios de luz), paisagens, molduras e ornamentos. Estilo de folheto: traço limpo, formas chapadas com degradês suaves (linearGradient/radialGradient), luz e sombra por camadas de cor, paleta do tempo litúrgico (Advento roxo/rosa, Natal branco/dourado, Quaresma roxo, Páscoa branco/dourado, Pentecostes e mártires vermelho, Comum verde, Maria azul). Regras: comece com <svg viewBox=\"0 0 L A\">, sem <script>, sem imagens ou fontes de fora, sem texto (a menos que pedido); prefira path/circle/ellipse/polygon com gradientes e opacidade; capriche no detalhe (dezenas de formas). Sem x/y fica no centro; cobrir=true ocupa a arte toda (vira o fundo); atras=true manda para trás das outras camadas. Confira com img_tela e refaça (img_alterar campos {svg}) se precisar.",
                    Esquema(new[] { "svg" }, ("svg", T("string", "o código <svg …>…</svg>")), ("nome", T("string", "nome da camada")), ("x", T("number", "centro, px")), ("y", T("number", "centro, px")), ("w", T("number", "largura px")), ("h", T("number", "altura px (sem ela, segue a proporção do viewBox)")), ("cobrir", T("boolean", "ocupa a arte toda")), ("atras", T("boolean", "vai para trás de tudo")))),
                F("img_gerar", "Gera uma ILUSTRAÇÃO pintada (bitmap) com o modelo de imagem instalado no computador da pessoa (Stable Diffusion, roda na placa de vídeo, 20–90 s; nada sai do computador). Escreva o prompt EM INGLÊS, descritivo (assunto, cena, luz, cores, composição); evite pedir texto escrito (o modelo erra letras — ponha textos depois com img_por). estilo acrescenta termos prontos: folheto (vetor litúrgico), pintura (clássica), vitral, aquarela, infantil, foto; ou deixe vazio e descreva o estilo no prompt. Sem cobrir=false, a imagem vira o fundo da arte (atrás de tudo). Pessoas/rostos saem às vezes deformados: prefira símbolos, cenas e paisagens. Confira com img_tela.",
                    Esquema(new[] { "prompt" }, ("prompt", T("string", "descrição em inglês")), ("estilo", En("estilo pronto", "folheto", "pintura", "vitral", "aquarela", "infantil", "foto")), ("negativo", T("string", "o que evitar, em inglês")), ("semente", T("number", "repete o mesmo resultado; sem ela é aleatória")), ("passos", T("number", "8–50, padrão 25")), ("cobrir", T("boolean", "padrão true: vira o fundo")))),
                F("img_alterar", "Muda campos de uma camada (os mesmos de img_por). Só os enviados mudam.", Esquema(new[] { "camada", "campos" }, ("camada", T("string", "id")), ("campos", T("object", "")))),
                F("img_fundo", "Fundo da arte: {tipo cor|grad, cor, cor2, ang (graus do degradê)}.", Esquema(Nada, ("tipo", En("tipo", "cor", "grad")), ("cor", T("string", "#rrggbb")), ("cor2", T("string", "#rrggbb")), ("ang", T("number", "graus")))),
                F("img_ordem", "Muda a camada de lugar na pilha.", Esquema(new[] { "camada", "para" }, ("camada", T("string", "id")), ("para", En("frente = na frente de tudo; tras = atrás de tudo", "frente", "tras", "acima", "abaixo")))),
                F("img_apagar", "Apaga camadas da arte.", Esquema(new[] { "camadas" }, ("camadas", Obj(("type", "array"), ("items", Obj(("type", "string")))))), false, true),
                F("img_tamanho", "Muda o tamanho da arte (as camadas acompanham).", Esquema(new[] { "largura", "altura" }, ("largura", T("number", "px")), ("altura", T("number", "px")))),
                F("img_importar_fotos", "Traz fotos do computador (caminhos completos) para a lista de fotos das artes; depois use img_por com o id.", Esquema(new[] { "caminhos" }, ("caminhos", Obj(("type", "array"), ("items", Obj(("type", "string"))))))),
                F("img_desfazer", "Desfaz a última mudança na arte (Ctrl+Z).", Esquema(Nada)),
                F("img_salvar", "Salva a arte pronta (PNG ou JPG) na pasta Imagens do Studio; com para_edicao, também põe na timeline da Edição.", Esquema(Nada, ("formato", En("formato", "png", "jpg")), ("para_edicao", T("boolean", ""))))
            });
        }

        public const string Instrucoes = "Ferramentas do Clara Studio (vídeos e artes da Pascom, no computador da pessoa): sem prefixo, a aba 🎞 Edição (editor de vídeo); com img_, a aba 🖼 Imagens (artes estilo Canva: posts, stories, cartazes). O Studio precisa estar aberto, com o 🤖 IA ligado. Comece por ver_projeto (ou img_ver); tempos em segundos; cada mudança pode ser desfeita (desfazer / img_desfazer ou Ctrl+Z). Confira com ver_tela / img_tela antes de gerar_video / img_salvar. O Studio pode ter várias contas (ex.: Paróquia, MiguelAngelus, Studio Martins): ver_projeto e img_ver dizem em qual conta a janela está; se não for a que a pessoa pediu, avise e peça para ela trocar no 👤 do alto.";

        // 🧩 extensão para o app Claude (.mcpb = zip com manifest.json): o repassador em Node (o app Claude traz o Node para extensões)
        public static string GerarExtensao(string pastaDestino)
        {
            var origem = Path.Combine(Program.Pasta, "ia", "index.js");
            if (!File.Exists(origem)) throw new Exception("falta ia\\index.js na pasta do programa");
            Directory.CreateDirectory(pastaDestino);
            var arq = Path.Combine(pastaDestino, "Clara Studio (extensão para o Claude).mcpb");
            var info = Obj(("versao", Program.Versao), ("protocolo", Protocolo), ("instrucoes", Instrucoes), ("ferramentas", Ferramentas()));
            var manifesto = Obj(
                ("manifest_version", "0.3"), ("name", "clara-studio"), ("display_name", "Clara Studio"), ("version", Program.Versao),
                ("description", "Deixa o Claude editar vídeos (🎞 Edição) e montar artes (🖼 Imagens) no Clara Studio: cortar, legendar, ajustar o som, posts, stories e cartazes."),
                ("long_description", "Funciona só com o Clara Studio aberto neste computador e o 🤖 IA ligado (botão no alto da janela). Tudo o que o Claude faz aparece na tela e pode ser desfeito com Ctrl+Z. O vídeo e o som não saem do computador; o Claude lê o resumo do projeto e os retratos da prévia que pedir."),
                ("author", Obj(("name", "Clara Studio (série MiguelAngelus)"))), ("license", "MIT"),
                ("server", Obj(("type", "node"), ("entry_point", "server/index.js"),
                    ("mcp_config", Obj(("command", "node"), ("args", new JsonArray(new JsonNode[] { "${__dirname}/server/index.js", Program.PastaDados })))))),
                ("tools", new JsonArray(Ferramentas().Select(f => (JsonNode)Obj(("name", f["name"].GetValue<string>()), ("description", f["description"].GetValue<string>()))).ToArray())),
                ("compatibility", Obj(("platforms", new JsonArray(new JsonNode[] { "win32" })), ("runtimes", Obj(("node", ">=16.0.0"))))));
            var tmp = arq + ".tmp"; if (File.Exists(tmp)) File.Delete(tmp);
            using (var z = System.IO.Compression.ZipFile.Open(tmp, System.IO.Compression.ZipArchiveMode.Create))
            {
                void Por(string nome, string conteudo) { using var w = new StreamWriter(z.CreateEntry(nome).Open(), new UTF8Encoding(false)); w.Write(conteudo); }
                var op = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
                Por("manifest.json", manifesto.ToJsonString(op));
                Por("server/ferramentas.json", info.ToJsonString(op));
                Por("server/index.js", File.ReadAllText(origem));
            }
            File.Move(tmp, arq, true);
            return arq;
        }
        // ------------------------------------------------------------------ no Studio: a porta local
        static HttpListener ouvinte; static string senha;
        static Func<string, JsonNode, Task<JsonNode>> executar;
        public static bool Ligado => ouvinte != null;
        public static int Porta { get; private set; }

        public static void Ligar(Func<string, JsonNode, Task<JsonNode>> exec)
        {
            if (ouvinte != null) return;
            executar = exec;
            senha = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
            for (int p = 47861; p < 47881 && ouvinte == null; p++)
            {
                var l = new HttpListener(); l.Prefixes.Add($"http://127.0.0.1:{p}/");
                try { l.Start(); ouvinte = l; Porta = p; } catch { try { l.Close(); } catch { } }
            }
            if (ouvinte == null) throw new Exception("nenhuma porta livre entre 47861 e 47880");
            Directory.CreateDirectory(PastaIA);
            var info = JsonSerializer.Serialize(new { porta = Porta, senha, pid = Environment.ProcessId });
            File.WriteAllText(ArqPorta, info, new UTF8Encoding(false));
            if (!DadosDeTeste) try { Directory.CreateDirectory(Path.GetDirectoryName(ArqPortaCasa)); File.WriteAllText(ArqPortaCasa, info, new UTF8Encoding(false)); } catch { }
            var l2 = ouvinte;
            Task.Run(async () =>
            {
                while (l2.IsListening)
                {
                    HttpListenerContext ctx;
                    try { ctx = await l2.GetContextAsync(); } catch { break; }
                    _ = Task.Run(() => Atender(ctx));
                }
            });
            Registro.Info($"🤖 conector de IA ligado (porta {Porta})");
        }
        public static void Desligar()
        {
            var l = ouvinte; ouvinte = null; if (l == null) return;
            try { l.Stop(); l.Close(); } catch { }
            try { File.Delete(ArqPorta); } catch { }
            if (!DadosDeTeste) try { File.Delete(ArqPortaCasa); } catch { }
            Registro.Info("🤖 conector de IA desligado");
        }

        static async Task Atender(HttpListenerContext ctx)
        {
            JsonNode resp; int cod = 200;
            try
            {
                if (ctx.Request.HttpMethod != "POST" || ctx.Request.Url.AbsolutePath != "/ferramenta" || ctx.Request.Headers["X-Senha"] != senha
                    || !(ctx.Request.RemoteEndPoint?.Address is IPAddress ip && IPAddress.IsLoopback(ip)))
                { cod = 403; resp = Obj(("erro", "não autorizado")); }
                else
                {
                    string corpo; using (var r = new StreamReader(ctx.Request.InputStream, Encoding.UTF8)) corpo = await r.ReadToEndAsync();
                    var j = JsonNode.Parse(corpo);
                    var nome = j?["nome"]?.GetValue<string>() ?? "";
                    if (!Ferramentas().Any(f => f["name"].GetValue<string>() == nome)) resp = Obj(("erro", "ferramenta desconhecida: " + nome));
                    else
                    {
                        Registro.Info("🤖 IA: " + nome);
                        resp = await executar(nome, j["args"]?.DeepClone() ?? new JsonObject());
                        // (1.0.6) 👤 diz em qual conta do Studio a IA está mexendo
                        if ((nome == "ver_projeto" || nome == "img_ver") && resp is JsonObject ro && ro["erro"] == null) ro["conta"] = Program.ContaNome;
                    }
                }
            }
            catch (Exception e) { resp = Obj(("erro", e.Message)); }
            try
            {
                var b = Encoding.UTF8.GetBytes(resp.ToJsonString());
                ctx.Response.StatusCode = cod; ctx.Response.ContentType = "application/json; charset=utf-8";
                ctx.Response.ContentLength64 = b.Length; await ctx.Response.OutputStream.WriteAsync(b); ctx.Response.Close();
            }
            catch { }
        }

        // pedidos que a tela da Edição responde: o Studio manda { tipo: 'iaPedido', pid, nome, args } e espera { tipo: 'iaResposta', pid, ... }
        static readonly ConcurrentDictionary<string, TaskCompletionSource<JsonNode>> pendentes = new();
        public static async Task<JsonNode> PedirTela(Action<string> mandar, int ms = 60000)
        {
            var pid = Guid.NewGuid().ToString("N"); var tcs = new TaskCompletionSource<JsonNode>(TaskCreationOptions.RunContinuationsAsynchronously);
            pendentes[pid] = tcs; mandar(pid);
            var pronto = await Task.WhenAny(tcs.Task, Task.Delay(ms));
            pendentes.TryRemove(pid, out _);
            return pronto == tcs.Task ? tcs.Task.Result : Obj(("erro", "a tela do Studio não respondeu a tempo"));
        }
        public static void RespostaDaTela(string pid, JsonNode r) { if (pid != null && pendentes.TryRemove(pid, out var t)) t.TrySetResult(r); }

        // ------------------------------------------------------------------ "ClaraStudio.exe --mcp": o repassador que o app da IA abre
        public static int Repassar()
        {
            var entrada = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
            var saida = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
            void Mandar(JsonNode id, JsonNode result = null, string erro = null, int codErro = -32603)
            {
                var o = Obj(("jsonrpc", "2.0"), ("id", id?.DeepClone()));
                if (erro != null) o["error"] = Obj(("code", codErro), ("message", erro)); else o["result"] = result ?? new JsonObject();
                lock (saida) saida.WriteLine(o.ToJsonString());
            }
            string linha;
            while ((linha = entrada.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(linha)) continue;
                JsonNode m; try { m = JsonNode.Parse(linha); } catch { Mandar(null, null, "JSON inválido", -32700); continue; }
                var metodo = m?["method"]?.GetValue<string>(); var id = m?["id"];
                if (id == null) continue;   // notificações (initialized, cancelled): nada a responder
                try
                {
                    switch (metodo)
                    {
                        case "initialize":
                            {
                                var pedida = m["params"]?["protocolVersion"]?.GetValue<string>();
                                Mandar(id, Obj(("protocolVersion", pedida ?? Protocolo), ("capabilities", Obj(("tools", new JsonObject()))),
                                    ("serverInfo", Obj(("name", "clara-studio"), ("title", "Clara Studio"), ("version", Program.Versao))),
                                    ("instructions", Instrucoes)));
                                break;
                            }
                        case "ping": Mandar(id, new JsonObject()); break;
                        case "tools/list": Mandar(id, Obj(("tools", Ferramentas()))); break;
                        case "tools/call":
                            {
                                var nome = m["params"]?["name"]?.GetValue<string>() ?? "";
                                var args = m["params"]?["arguments"]?.DeepClone() ?? new JsonObject();
                                Mandar(id, Chamar(http, nome, args));
                                break;
                            }
                        default: Mandar(id, null, "método não suportado: " + metodo, -32601); break;
                    }
                }
                catch (Exception e) { Mandar(id, null, e.Message); }
            }
            return 0;
        }

        static JsonNode Texto(string t, bool erro = false) => Obj(("content", new JsonArray(new JsonNode[] { Obj(("type", "text"), ("text", t)) })), ("isError", erro));
        static JsonNode Chamar(HttpClient http, string nome, JsonNode args)
        {
            JsonNode porta = null;
            // primeiro a cópia fora do AppData (a de dentro pode estar velha quando quem chama é o app Claude, empacotado)
            if (!DadosDeTeste) try { if (File.Exists(ArqPortaCasa)) porta = JsonNode.Parse(File.ReadAllText(ArqPortaCasa)); } catch { }
            if (porta == null) try { if (File.Exists(ArqPorta)) porta = JsonNode.Parse(File.ReadAllText(ArqPorta)); } catch { }
            if (porta == null) return Texto("O Clara Studio não está aberto, ou o 🤖 IA está desligado (botão no alto da janela do Studio). Peça à pessoa para abrir o Studio e ligar o 🤖 IA.", true);
            JsonNode r;
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{porta["porta"]}/ferramenta")
                { Content = new StringContent(Obj(("nome", nome), ("args", args)).ToJsonString(), Encoding.UTF8, "application/json") };
                req.Headers.Add("X-Senha", porta["senha"]?.GetValue<string>());
                var resp = http.Send(req);
                using var rd = new StreamReader(resp.Content.ReadAsStream(), Encoding.UTF8);
                r = JsonNode.Parse(rd.ReadToEnd());
            }
            catch (Exception e) { return Texto("Não consegui falar com o Clara Studio (" + e.Message + "). Ele está aberto com o 🤖 IA ligado?", true); }
            if (r?["erro"] is JsonNode er) return Texto(er.GetValue<string>(), true);
            var conteudo = new JsonArray();
            if (r?["imagem"] is JsonNode im)
            {
                var s = im.GetValue<string>(); var i = s.IndexOf(','); var tipo = s.StartsWith("data:image/png") ? "image/png" : "image/jpeg";
                conteudo.Add(Obj(("type", "image"), ("data", i >= 0 ? s[(i + 1)..] : s), ("mimeType", tipo)));
            }
            var txt = r?["resultado"];
            conteudo.Add(Obj(("type", "text"), ("text", txt == null ? "feito" : txt is JsonValue v && v.TryGetValue<string>(out var str) ? str : txt.ToJsonString(new JsonSerializerOptions { WriteIndented = false, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))));
            return Obj(("content", conteudo), ("isError", false));
        }
    }
}
