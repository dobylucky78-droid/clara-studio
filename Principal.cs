// Janela principal: a tela é HTML (pasta web\) num WebView2, como no MiguelAngelus e no Cast.
// A tela manda comandos em JSON; o programa responde. A aba ✂ Cortes usa o motor de cortes do Cast (Vertical e Cortes).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using MiguelAngelusCast;
using MiguelAngelusCast.Motor;

namespace MiguelAngelusStudio
{
    sealed class Principal : Form
    {
        readonly WebView2 web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(15, 20, 32) };
        readonly Timer relogio = new Timer { Interval = 1000 };
        string ultEstado = ""; bool ultOcupado; string transcreverDepois;
        string ultBq = ""; bool ultBqRodando; string bqAudio;
        string ultVoz = ""; bool ultVozOcupado;
        string ultCria = ""; bool ultCriaOcupado;
        string ultPar = ""; bool ultParOcupado; int ultParPc = -1;
        void EnviarPar() => Enviar(Paroquia.Lista());

        static Config Cfg => Config.Atual;
        static string PastaVideos => Cfg.PastaTrabalho;
        static string PastaCortes => Path.Combine(PastaVideos, "Cortes");
        static string PastaBonequinhos => Path.Combine(PastaVideos, "Bonequinhos");
        static string PastaEdicao => Path.Combine(PastaVideos, "Edição");
        static string PastaImagens => Path.Combine(PastaVideos, "Imagens");
        string ultEd = ""; bool ultEdRodando;

        public Principal()
        {
            Text = "Clara Studio " + Program.Versao + (Program.ContaPrincipal ? "" : " — " + Program.ContaNome);
            BackColor = Color.FromArgb(18, 14, 28);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            ClientSize = new Size(1440, 900);
            MinimumSize = new Size(1024, 700);
            WindowState = FormWindowState.Maximized;
            Controls.Add(web);
            Load += async (s, e) => await Iniciar();
            FormClosing += (s, e) =>
            {
                if ((Vertical.Rodando || Cortes.Rodando || Bonequinhos.Rodando || Edicao.Rodando) && MessageBox.Show(this, "Ainda está trabalhando:\n" + (Bonequinhos.Rodando ? Bonequinhos.Estado : Edicao.Rodando ? Edicao.Estado : Vertical.Estado) + "\n\nFechar assim mesmo? (o que está sendo feito para)", "Clara Studio", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                { e.Cancel = true; return; }
                ConectorIA.Desligar(); Gerador.Cancelar(); Tradutor.Fechar(); relogio.Stop(); Vertical.Parar(); Cortes.Parar(); Bonequinhos.Parar(); Edicao.Parar();
                Registro.Info("fechou");
            };
        }

        async System.Threading.Tasks.Task Iniciar()
        {
            try
            {
                Directory.CreateDirectory(PastaVideos);
                // (1.0.6) 👤 cada conta com o seu "navegador" (a última arte/projeto aberto não passa de uma conta para outra)
                var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Program.PastaConta, "WebView2"));
                await web.EnsureCoreWebView2Async(env);
                var cw = web.CoreWebView2;
                cw.Settings.AreDefaultContextMenusEnabled = false;
                cw.Settings.IsZoomControlEnabled = false;
                cw.Settings.AreDevToolsEnabled = Environment.GetEnvironmentVariable("STUDIO_DEVTOOLS") == "1";
                cw.SetVirtualHostNameToFolderMapping("studio.local", Path.Combine(Program.Pasta, "web"), CoreWebView2HostResourceAccessKind.Allow);
                // os vídeos tocam da pasta de trabalho (só leitura, só esta pasta)
                cw.SetVirtualHostNameToFolderMapping("videos.local", PastaVideos, CoreWebView2HostResourceAccessKind.Allow);
                // 🧑‍🎨 personagens: as folhas em criação e as imagens dos personagens (só leitura)
                Directory.CreateDirectory(CriarPersonagem.PastaCriacao); Directory.CreateDirectory(CriarPersonagem.PastaMeus);
                cw.SetVirtualHostNameToFolderMapping("criacao.local", CriarPersonagem.PastaCriacao, CoreWebView2HostResourceAccessKind.Allow);
                cw.SetVirtualHostNameToFolderMapping("meus.local", CriarPersonagem.PastaMeus, CoreWebView2HostResourceAccessKind.Allow);
                if (Directory.Exists(Bonequinhos.PastaPacotes)) cw.SetVirtualHostNameToFolderMapping("pacotes.local", Bonequinhos.PastaPacotes, CoreWebView2HostResourceAccessKind.Allow);
                // 🏞 cenários: os do programa e os da paróquia (só leitura, para as miniaturas)
                Directory.CreateDirectory(Cenarios.PastaMeus);
                if (Directory.Exists(Bonequinhos.PastaCenarios)) cw.SetVirtualHostNameToFolderMapping("cenarios.local", Bonequinhos.PastaCenarios, CoreWebView2HostResourceAccessKind.Allow);
                cw.SetVirtualHostNameToFolderMapping("meuscenarios.local", Cenarios.PastaMeus, CoreWebView2HostResourceAccessKind.Allow);
                // 🎞 Edição: as cópias leves (prévia) e as miniaturas
                Directory.CreateDirectory(Edicao.PastaProxies);
                cw.SetVirtualHostNameToFolderMapping("edicao.local", Edicao.Pasta, CoreWebView2HostResourceAccessKind.Allow);
                // 🖼 imagens: as fotos copiadas para as artes
                Directory.CreateDirectory(Imagens.PastaFotos);
                cw.SetVirtualHostNameToFolderMapping("imagens.local", Imagens.Pasta, CoreWebView2HostResourceAccessKind.Allow);
                Edicao.Mudou += md => Na(() => Enviar(new { tipo = "edMidia", midia = EdInfo(md) }));
                // (1.0.0) 📦 faltou um componente numa ação: a tela abre a lista com ele marcado
                Componentes.Faltou += id => Na(() => Enviar(new { tipo = "faltaComponente", id }));
                cw.WebMessageReceived += (s, e) =>
                {
                    try
                    {
                        // 🎞 arquivos soltos na Edição (arrastados do Explorer): o caminho vem junto da mensagem
                        var objs = e.AdditionalObjects;
                        if (objs != null && objs.Count > 0)
                        {
                            var caminhos = objs.OfType<CoreWebView2File>().Select(x => x.Path).Where(File.Exists).ToList();
                            if (e.WebMessageAsJson.Contains("\"imgSoltar\"")) ImgImportar(caminhos); else EdImportar(caminhos, false);
                            return;
                        }
                        Mensagem(e.WebMessageAsJson);
                    }
                    catch (Exception ex) { Registro.Erro("mensagem da tela", ex); }
                };
                relogio.Tick += (s, e) => Relogio();
                relogio.Start();
                _ = Config.CodificadorAoFundo();
                cw.Navigate("https://studio.local/index.html");
            }
            catch (Exception e)
            {
                Registro.Erro("iniciar a tela", e);
                MessageBox.Show(this, "Não foi possível abrir a tela do Clara Studio.\n\nVerifique se o \"Microsoft Edge WebView2\" está instalado.\n\n" + e.Message, "Clara Studio", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void Na(Action a)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(a); } catch (ObjectDisposedException) { } catch (InvalidOperationException) { }
        }
        void Enviar(object o) { if (web.CoreWebView2 != null) web.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(o)); }

        // a cada segundo: o andamento (versão em pé, transcrição, corte); quando termina, a lista volta atualizada
        void Relogio()
        {
            bool ocupado = Vertical.Rodando || Cortes.Rodando;
            var est = Vertical.Estado ?? "";
            if (est != ultEstado || ocupado != ultOcupado) { Enviar(new { tipo = "estado", texto = est, ocupado }); }
            if (ultOcupado && !ocupado) EnviarCortesLista();
            ultEstado = est; ultOcupado = ocupado;
            // 🎭 bonequinhos: andamento próprio
            var bq = Bonequinhos.Estado ?? ""; bool bqr = Bonequinhos.Rodando;
            if (bq != ultBq || bqr != ultBqRodando) Enviar(new { tipo = "bqEstado", texto = bq, rodando = bqr });
            if (ultBqRodando && !bqr) EnviarBqLista();
            ultBq = bq; ultBqRodando = bqr;
            // 🎞 edição: o andamento do vídeo pronto
            var ed = Edicao.Estado ?? ""; bool edr = Edicao.Rodando;
            if (ed != ultEd || edr != ultEdRodando) Enviar(new { tipo = "edEstado", texto = ed, rodando = edr });
            if (ultEdRodando && !edr) EnviarEdFeitos();
            ultEd = ed; ultEdRodando = edr;
            // 🎙 voz do personagem (instalar o motor, criar a voz)
            var vz = VozPersonagem.Estado ?? ""; bool vzo = VozPersonagem.Ocupado;
            if (vz != ultVoz || vzo != ultVozOcupado) EnviarVozP();
            ultVoz = vz; ultVozOcupado = vzo;
            // 🧑‍🎨 criar personagem (montar, instalar o montador)
            var cp = CriarPersonagem.Estado ?? ""; bool cpo = CriarPersonagem.Ocupado;
            if (cp != ultCria || cpo != ultCriaOcupado) EnviarPe();
            ultCria = cp; ultCriaOcupado = cpo;
            // ☁ paróquia: o andamento do envio/baixa
            var pe = Paroquia.Estado ?? ""; bool po = Paroquia.Ocupado; int pc = Paroquia.Porcento;
            if (pe != ultPar || po != ultParOcupado || pc != ultParPc) Enviar(Paroquia.Andamento());
            ultPar = pe; ultParOcupado = po; ultParPc = pc;
            // "transcrever depois de preparar": quando a versão em pé fica pronta
            if (transcreverDepois != null && !ocupado)
            {
                var f = transcreverDepois; transcreverDepois = null;
                if (File.Exists(f) && Cortes.TemModelo && Cortes.Ler(f) == null) Cortes.Iniciar(f, () => Na(EnviarCortesLista));
            }
        }

        // 🖼 Imagens: fotos para as artes, bonequinhos/brasão prontos para pôr, e as artes feitas
        void ImgImportar(List<string> caminhos, bool por = true)
        {
            var novas = new List<object>(); var fora = new List<string>();
            foreach (var c in caminhos) { var f = Imagens.Importar(c); if (f != null) novas.Add(new { id = f.Id, nome = f.Nome, url = f.Url }); else fora.Add(Path.GetFileName(c)); }
            Enviar(new { tipo = "imgFotos", fotos = Imagens.Fotos().Select(f => new { id = f.Id, nome = f.Nome, url = f.Url }), novas, por, fora });
        }
        List<(string nome, string caminho, string url)> ImgRecursos()
        {
            var l = new List<(string, string, string)>();
            try
            {
                if (File.Exists(Cfg.Brasao)) l.Add(("Brasão", Cfg.Brasao, null));
                foreach (var p in Bonequinhos.Pacotes())
                {
                    var corpo = p.J.TryGetProperty("corpo", out var cq) ? cq.GetString() : "corpo.png";
                    var criado = Bonequinhos.Criado(p);
                    var arq = Path.Combine(criado ? CriarPersonagem.PastaMeus : Bonequinhos.PastaPacotes, p.Id, criado ? "corpo.png" : corpo);
                    if (File.Exists(arq)) l.Add((p.Nome, arq, (criado ? "https://meus.local/" : "https://pacotes.local/") + Uri.EscapeDataString(p.Id) + "/" + (criado ? "corpo.png" : corpo)));
                }
            }
            catch (Exception ex) { Registro.Erro("recursos das imagens", ex); }
            return l;
        }
        void EnviarImgRecursos() => Enviar(new { tipo = "imgRecursos", recursos = ImgRecursos().Select((r, i) => new { i, nome = r.nome, url = r.url ?? "" }) });
        // 🎨 manda gerar a ilustração (o prompt já em inglês) e devolve a foto pronta para a aba 🖼 Imagens
        void ImgGerarAgora(string pid, string prompt, string negativo, int largura, int altura, long sem, int passos)
        {
            Gerador.Gerar(prompt, negativo, largura, altura, sem, passos,
                (p, t) => Na(() => Enviar(new { tipo = "imgGerando", pid, passo = p, total = t })),
                (arq, erro, s) => Na(() =>
                {
                    Imagens.Foto fo = null;
                    if (arq != null) { try { fo = Imagens.Importar(arq); File.Delete(arq); } catch (Exception ex) { erro = ex.Message; } }
                    if (fo != null) Enviar(new { tipo = "imgFotos", fotos = Imagens.Fotos().Select(f => new { id = f.Id, nome = f.Nome, url = f.Url }) });
                    Enviar(new { tipo = "imgGerada", pid, id = fo?.Id, erro = fo == null ? (erro ?? "não saiu imagem") : null, semente = s });
                }));
            Enviar(new { tipo = "imgGeradorEstado", estado = Gerador.Estado(), tradutor = Tradutor.Info() });
        }

        void EnviarImgFeitas()
        {
            var l = new List<object>();
            try
            {
                if (Directory.Exists(PastaImagens))
                    foreach (var f in Directory.GetFiles(PastaImagens).Where(x => x.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || x.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)).OrderByDescending(File.GetLastWriteTime).Take(30))
                        l.Add(new { nome = Path.GetFileName(f), quando = File.GetLastWriteTime(f).ToString("dd/MM HH:mm"), tamanho = Tam(f) });
            }
            catch (Exception ex) { Registro.Erro("lista de artes", ex); }
            Enviar(new { tipo = "imgFeitas", artes = l });
        }

        // 🤖 cada pedido da IA: importar é aqui; o resto a tela da Edição faz (com Ctrl+Z) e responde
        void LigarIA() => ConectorIA.Ligar(async (nome, args) =>
        {
            if (nome == "img_importar_fotos")
            {
                var l = (args["caminhos"] as System.Text.Json.Nodes.JsonArray)?.Select(x => x?.GetValue<string>()).Where(x => !string.IsNullOrWhiteSpace(x)).ToList() ?? new List<string>();
                var achados = l.Where(File.Exists).ToList();
                if (achados.Count == 0) return new System.Text.Json.Nodes.JsonObject { ["erro"] = "nenhum destes arquivos existe: " + string.Join("; ", l) };
                await ConectorIA.PedirTela(pid => Na(() => Enviar(new { tipo = "iaPedido", pid, nome = "mostrar_imagens" })), 10000);
                var ids = new List<string>(); var fora = new List<string>();
                foreach (var c in achados) { var fo = Imagens.Importar(c); if (fo != null) ids.Add(fo.Id); else fora.Add(Path.GetFileName(c)); }
                Na(() => Enviar(new { tipo = "imgFotos", fotos = Imagens.Fotos().Select(f => new { id = f.Id, nome = f.Nome, url = f.Url }) }));
                return new System.Text.Json.Nodes.JsonObject { ["resultado"] = "fotos prontas, ids: " + string.Join(", ", ids) + (fora.Count > 0 ? " · não são imagens: " + string.Join("; ", fora) : "") };
            }
            if (nome == "importar_arquivos")
            {
                var l = (args["caminhos"] as System.Text.Json.Nodes.JsonArray)?.Select(x => x?.GetValue<string>()).Where(x => !string.IsNullOrWhiteSpace(x)).ToList() ?? new List<string>();
                var achados = l.Where(File.Exists).ToList(); var faltam = l.Except(achados).ToList();
                if (achados.Count == 0) return new System.Text.Json.Nodes.JsonObject { ["erro"] = "nenhum destes arquivos existe: " + string.Join("; ", l) };
                await ConectorIA.PedirTela(pid => Na(() => Enviar(new { tipo = "iaPedido", pid, nome = "mostrar_edicao" })), 10000);
                Na(() => EdImportar(achados, false));
                return new System.Text.Json.Nodes.JsonObject { ["resultado"] = $"importando {achados.Count} arquivo(s); veja 'pronta' em ver_projeto" + (faltam.Count > 0 ? " · não achei: " + string.Join("; ", faltam) : "") };
            }
            return await ConectorIA.PedirTela(pid => Na(() => Enviar(new { tipo = "iaPedido", pid, nome, args })), nome == "ver_tela" ? 20000 : nome == "img_gerar" ? 16 * 60000 : 60000);
        });

        // arquivo pedido pela tela: só nomes de dentro da pasta de trabalho
        static string NaPasta(string nome, string pasta = null)
        {
            if (string.IsNullOrWhiteSpace(nome) || nome.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
            var f = Path.Combine(pasta ?? PastaVideos, nome); return File.Exists(f) ? f : null;
        }
        static long Tam(string f) { try { return new FileInfo(f).Length; } catch { return 0; } }

        void EnviarCortesLista()
        {
            var l = new List<object>();
            try
            {
                if (Directory.Exists(PastaVideos))
                    foreach (var f in Directory.GetFiles(PastaVideos, "*" + Vertical.Sufixo + ".mp4").OrderByDescending(File.GetLastWriteTime))
                    {
                        var t = Cortes.Ler(f);
                        l.Add(new { arquivo = Path.GetFileName(f), nome = Path.GetFileNameWithoutExtension(f).Replace(Vertical.Sufixo, ""), quando = File.GetLastWriteTime(f).ToString("dd/MM HH:mm"), transcrito = t != null, candidatos = t?.Candidatos.Count ?? 0, tamanho = Tam(f) });
                    }
            }
            catch (Exception ex) { Registro.Erro("lista de vídeos", ex); }
            var cortes = new List<string>();
            try { if (Directory.Exists(PastaCortes)) cortes = Directory.GetFiles(PastaCortes, "*.mp4").Where(x => !x.EndsWith(".parcial.mp4")).OrderByDescending(File.GetLastWriteTime).Select(Path.GetFileName).ToList(); } catch { }
            Enviar(new
            {
                tipo = "cortesLista", videos = l, cortes = cortes.Select(c => new { nome = c, tamanho = Tam(Path.Combine(PastaCortes, c)) }),
                musicas = Cortes.Musicas(PastaVideos), vinhetas = Cortes.Vinhetas(PastaVideos), temModelo = Cortes.TemModelo, estado = Cortes.Estado, rodando = Cortes.Rodando || Vertical.Rodando
            });
        }
        void EnviarInicio() => Enviar(new
        {
            tipo = "inicio", versao = Program.Versao, pasta = PastaVideos, brasao = File.Exists(Cfg.Brasao) ? Path.GetFileName(Cfg.Brasao) : "",
            transcreverSozinho = Cfg.TranscreverSozinho, temModelo = Cortes.TemModelo,
            conta = DadosContas()
        });
        // (1.0.6) 👤 a conta aberta e a lista (para o seletor no alto e a janela Contas)
        static object DadosContas() => new
        {
            id = Program.ContaId, nome = Program.ContaNome, principal = Program.ContaPrincipal,
            lista = Contas.Lista().Select(c => new { id = c.Id, nome = c.Nome, principal = c.Id == Program.IdPrincipal, atual = c.Id == Program.ContaId, aberta = c.Id != Program.ContaId && Contas.Aberta(c.Id) })
        };
        // as abas e ações que usam a nuvem da paróquia: só na conta principal
        // (1.0.7) o ☁ ("par…") vale em todas: nas outras contas ele usa o Google Drive da própria conta (Paroquia.cs)
        static bool SoDaPrincipal(string tipo) => tipo != null && (tipo.StartsWith("ti") || tipo == "bqInfantil" || tipo == "bqInfantilEstados");
        // abre o Studio de outra conta e fecha esta janela
        void AbrirConta(string id)
        {
            if (id == Program.ContaId) return;
            if (!Contas.Lista().Any(c => c.Id == id)) throw new AvisoConta("conta não encontrada");
            if (Vertical.Rodando || Cortes.Rodando || Bonequinhos.Rodando || Edicao.Rodando || CriarPersonagem.Ocupado || VozPersonagem.Ocupado)
                throw new AvisoConta("o Studio ainda está trabalhando nesta conta (vídeo, corte, voz ou personagem): espere terminar para trocar");
            Config.GuardarUltimaConta(id);
            if (!Contas.Aberta(id))
            {
                var psi = new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = false };
                psi.ArgumentList.Add("--conta"); psi.ArgumentList.Add(id);
                System.Diagnostics.Process.Start(psi);
            }
            Registro.Info("👤 trocou para a conta " + Contas.NomeDe(id));
            BeginInvoke(new Action(Close));
        }

        // 🎞 Edição
        static object EdInfo(Edicao.Midia m) => new { id = m.Id, nome = m.Nome, tipo = m.Tipo, dur = m.Dur, w = m.W, h = m.H, temAudio = m.TemAudio, proxy = m.Proxy, miniatura = m.Miniatura, picos = m.Picos, estado = m.Estado, existe = File.Exists(m.Caminho) };
        void EnviarEdFeitos()
        {
            var l = new List<object>();
            try { if (Directory.Exists(PastaEdicao)) l = Directory.GetFiles(PastaEdicao, "*.mp4").Where(x => !x.EndsWith(".parcial.mp4")).OrderByDescending(File.GetLastWriteTime).Take(60).Select(x => (object)new { nome = Path.GetFileName(x), quando = File.GetLastWriteTime(x).ToString("dd/MM HH:mm"), tamanho = Tam(x) }).ToList(); } catch { }
            Enviar(new { tipo = "edFeitos", videos = l, ultimo = Edicao.UltimoFeito != null ? Path.GetFileName(Edicao.UltimoFeito) : null });
        }
        void EdImportar(List<string> caminhos, bool novo)
        {
            var ids = new List<string>(); var fora = new List<string>();
            foreach (var c in caminhos) { var md = Edicao.Importar(c); if (md != null) ids.Add(md.Id); else fora.Add(Path.GetFileName(c)); }
            Enviar(new { tipo = "edImportadas", ids, novo, midias = ids.Select(i => EdInfo(Edicao.Achar(i))), fora });
        }

        static void AbrirPasta(string p) { try { Directory.CreateDirectory(p); System.Diagnostics.Process.Start("explorer.exe", "\"" + p + "\""); } catch (Exception ex) { Registro.Erro("abrir pasta", ex); } }

        // ---------- aba 📰 Tirinhas (23/12/2026) ----------
        string tiEstado = ""; volatile bool tiDesenhando;
        void EnviarTi() => Enviar(new { tipo = "tiLista", dias = Tirinhas.Lista(14), estado = tiEstado, ocupado = tiDesenhando || Paroquia.Ocupado, conectado = Paroquia.Conectado, pasta = Tirinhas.Pasta });
        void TiDesenhar(DateTime[] datas)
        {
            if (tiDesenhando) return;
            if (datas.Length == 0) { tiEstado = "Nenhum dos próximos 7 dias tem história no banco: escreva uma em 📝 Escrever."; EnviarTi(); return; }
            tiDesenhando = true; tiEstado = "🎨 Desenhando…"; EnviarTi();
            System.Threading.Tasks.Task.Run(() =>
            {
                int ok = 0; var erros = new List<string>();
                foreach (var d in datas)
                {
                    try { Tirinhas.Desenhar(d); ok++; Na(() => { tiEstado = $"🎨 Desenhando… {ok} de {datas.Length}"; EnviarTi(); }); }
                    catch (Exception ex) { erros.Add($"{d:dd/MM}: {ex.Message}"); Registro.Erro("tirinha " + d.ToString("dd/MM"), ex); }
                }
                Na(() => { tiDesenhando = false; tiEstado = (ok > 0 ? $"🎨 {ok} tirinha(s) desenhada(s). Confira e clique em ✅ Aprovar nas que podem ir ao ar." : "") + (erros.Count > 0 ? " ⚠ " + string.Join("; ", erros) : ""); EnviarTi(); });
            });
        }

        // ---------- aba 🎭 Bonequinhos ----------
        void EnviarBqLista()
        {
            var vids = new List<object>();
            var enviadosInf = Paroquia.InfantilEnviados();   // (23/12/2026) 🧸 os que já foram para o site
            try
            {
                if (Directory.Exists(PastaBonequinhos))
                    foreach (var f in Directory.GetFiles(PastaBonequinhos, "*.mp4").Where(x => !x.EndsWith(".parcial.mp4")).OrderByDescending(File.GetLastWriteTime))
                        vids.Add(new { nome = Path.GetFileName(f), quando = File.GetLastWriteTime(f).ToString("dd/MM HH:mm"), tamanho = Tam(f), infantil = enviadosInf.GetValueOrDefault(Path.GetFileName(f)) ?? "" });
            }
            catch (Exception ex) { Registro.Erro("lista de bonequinhos", ex); }
            Enviar(new
            {
                tipo = "bqLista", pacotes = Bonequinhos.Pacotes().Where(p => Bonequinhos.Criado(p) || Anima3D.Tem(p.Id)).Select(p => new { id = p.Id, nome = p.Nome, descricao = p.Descricao, acenar = Bonequinhos.PodeAcenar(p), poses = Bonequinhos.Poses(p), tem3d = Anima3D.Tem(p.Id), poses3d = Anima3D.Gestos(p.Id),
                    // (14/12/2026) a foto do bonequinho em pé, para a escolha no vídeo e no elenco
                    imagem = (Bonequinhos.Criado(p) ? "https://meus.local/" : "https://pacotes.local/") + Uri.EscapeDataString(p.Id) + "/" + (p.J.TryGetProperty("corpo", out var cq) ? cq.GetString() : "corpo.png") }),
                cenarios = Bonequinhos.Cenarios().Select(c => new { id = c.Id, nome = c.Nome, vivo = Bonequinhos.TemVivo(c, null), tempos = Bonequinhos.Tempos(c).Select(t => new { id = t.Id, nome = t.Nome, vivo = Bonequinhos.TemVivo(c, t.Id) }) }),
                tempoHoje = Bonequinhos.TempoDoDia(DateTime.Today),
                videos = vids, audio = bqAudio == null ? "" : Path.GetFileName(bqAudio), rodando = Bonequinhos.Rodando, estado = Bonequinhos.Estado,
                colecoes = LerColecoes()
            });
        }

        // 📚 (12/12/2026) coleções de personagens (ex.: 🧸 Animação Infantil, ⛪ Coroinhas e Acólitos): só agrupam para escolher mais rápido;
        // um personagem pode estar em várias. Ficam em <dados>\colecoes.json: [ { id, nome, membros: [ids] } ]
        static string ArqColecoes => Path.Combine(Program.PastaDados, "colecoes.json");
        static string Tc(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        static JsonElement LerColecoes()
        {
            try { if (File.Exists(ArqColecoes)) using (var d = JsonDocument.Parse(File.ReadAllText(ArqColecoes))) if (d.RootElement.ValueKind == JsonValueKind.Array) return d.RootElement.Clone(); }
            catch (Exception e) { Registro.Erro("ler coleções", e); }
            using var v = JsonDocument.Parse("[]"); return v.RootElement.Clone();
        }

        // 🎙 vozes dos personagens: motor instalado? e as amostras de cada um (qual vale)
        void EnviarVozP()
        {
            var por = new Dictionary<string, object>();
            try
            {
                foreach (var p in Bonequinhos.Pacotes())
                    por[p.Id] = new { ativa = VozPersonagem.Ativa(p.Id), motor = VozPersonagem.Motor(p.Id), usaRvc = VozPersonagem.UsaRvc(p.Id),
                                      amostras = VozPersonagem.Amostras(p.Id).Select(a => new { nome = a.Nome, quando = a.Quando, segundos = a.Segundos, prontas = a.Prontas, rvc = a.Rvc }) };
            }
            catch (Exception ex) { Registro.Erro("vozes dos personagens", ex); }
            Enviar(new { tipo = "bqVozP", motores = VozPersonagem.Motores.ToDictionary(x => x, VozPersonagem.Pronto), ocupado = VozPersonagem.Ocupado, estado = VozPersonagem.Estado, por,
                         rvc = new { placa = VozRvc.TemPlaca, pronto = VozRvc.Pronto(), pasta = VozRvc.Pasta } });
        }

        // 🧑‍🎨 personagens: os do programa, os criados (montados ou em criação) e o andamento
        void EnviarPe()
        {
            var lista = new List<object>();
            try
            {
                var cria = CriarPersonagem.Ids();
                foreach (var p in Bonequinhos.Pacotes())
                {
                    if (cria.Contains(p.Id)) continue;
                    // (14/12/2026) os do programa sem o 3-D (Pedrinho, Vovô) saem da lista: ficam só os prontos para o 3-D
                    if (!Bonequinhos.Criado(p) && !Anima3D.Tem(p.Id)) continue;
                    var corpo = p.J.TryGetProperty("corpo", out var c) ? c.GetString() : "corpo.png";
                    lista.Add(new { id = p.Id, nome = p.Nome, descricao = p.Descricao, doPrograma = !Bonequinhos.Criado(p), montado = true, tem3d = Anima3D.Tem(p.Id), criacao3d = cria.Contains(p.Id + "__3d") ? p.Id + "__3d" : null,
                                    imagem = (Bonequinhos.Criado(p) ? "https://meus.local/" : "https://pacotes.local/") + Uri.EscapeDataString(p.Id) + "/" + corpo });
                }
                foreach (var id in cria)
                {
                    var j = CriarPersonagem.Ler(id);
                    // 🧊 criação só do 3-D de um personagem que já existe
                    var so3d = CriarPersonagem.So3D(j); var para = so3d ? CriarPersonagem.Para(id) : id;
                    var montado = so3d ? Anima3D.Tem(para) : File.Exists(Path.Combine(CriarPersonagem.PastaMeus, id, "personagem.json"));
                    lista.Add(new
                    {
                        id, nome = j["nome"]?.GetValue<string>() ?? id, descricao = so3d ? "desenho 3-D" : j["descricao"]?.GetValue<string>() ?? "", doPrograma = false, montado, so3d, para, tem3d = Anima3D.Tem(para),
                        // (14/12/2026) um cartão por personagem: a criação só do 3-D abre pela ficha do personagem, não aparece na lista
                        criacao3d = !so3d && cria.Contains(id + "__3d") ? id + "__3d" : null,
                        imagem = so3d ? (j["parado"] != null ? $"https://criacao.local/{Uri.EscapeDataString(id)}/parado.png?t={File.GetLastWriteTime(Path.Combine(CriarPersonagem.Pasta(id), "parado.png")).Ticks}" : null)
                               : montado ? $"https://meus.local/{Uri.EscapeDataString(id)}/corpo.png?t={File.GetLastWriteTime(Path.Combine(CriarPersonagem.PastaMeus, id, "personagem.json")).Ticks}" : null,
                        criacao = j, falta = CriarPersonagem.Falta(id)
                    });
                }
            }
            catch (Exception ex) { Registro.Erro("lista de personagens", ex); }
            Enviar(new { tipo = "peLista", lista, montador = CriarPersonagem.MontadorPronto, ocupado = CriarPersonagem.Ocupado, estado = CriarPersonagem.Estado, gestos = CriarPersonagem.Gestos });
        }

        // 🏞 cenários: todos (ligados e desligados), com as miniaturas e o que cada um tem
        void EnviarCn()
        {
            var lista = new List<object>();
            try
            {
                foreach (var c in Bonequinhos.Cenarios(true))
                {
                    var meu = Cenarios.DaParoquia(c);
                    var host = (meu ? "https://meuscenarios.local/" : "https://cenarios.local/") + Uri.EscapeDataString(c.Id) + "/";
                    string Arq(string k) => c.J.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String && File.Exists(Path.Combine(c.Pasta, v.GetString())) ? v.GetString() : null;
                    string Url(string k) { var a = Arq(k); return a == null ? null : host + a + "?t=" + File.GetLastWriteTime(Path.Combine(c.Pasta, a)).Ticks; }
                    lista.Add(new
                    {
                        id = c.Id, nome = c.Nome, daParoquia = meu, ligado = Cenarios.Ligado(c.Id),
                        fundo169 = Url("fundo169"), fundo = Url("fundo"), vivo169 = Url("vivo169"), vivo = Url("vivo"),
                        tempos = Bonequinhos.Tempos(c).Count
                    });
                }
            }
            catch (Exception ex) { Registro.Erro("lista de cenários", ex); }
            Enviar(new { tipo = "cnLista", lista, ocupado = Cenarios.Ocupado, estado = Cenarios.Estado });
        }

        static string NomeLivre(string pasta, string nome)
        {
            nome = string.Concat((nome ?? "").Trim().Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)).Trim(' ', '.');
            if (nome.Length > 80) nome = nome[..80].Trim();
            if (nome == "") nome = "Bonequinhos " + DateTime.Now.ToString("dd-MM HH'h'mm");
            var f = Path.Combine(pasta, nome + ".mp4");
            for (int i = 2; File.Exists(f); i++) f = Path.Combine(pasta, $"{nome} ({i}).mp4");
            return f;
        }

        void Mensagem(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var m = doc.RootElement;
            string Txt(string k) => m.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            int Num(string k, int padrao) => m.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? (int)Math.Round(v.GetDouble()) : padrao;
            double D(string k, double padrao) => m.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : padrao;
            bool Sim(string k) => m.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
            if (!Program.ContaPrincipal && SoDaPrincipal(Txt("tipo")))
            {
                // a aba 📰 Tirinhas nem aparece; o 🧸 responde com o motivo
                if (Txt("tipo") == "bqInfantil") Enviar(new { tipo = "bqInfantilFeito", erro = "a área Infantil do site é da nuvem da paróquia: só na conta " + Contas.NomeDe(Program.IdPrincipal) });
                return;
            }
            switch (Txt("tipo"))
            {
                // ---------- (1.0.6) 👤 contas ----------
                case "contas": Enviar(new { tipo = "contas", conta = DadosContas() }); break;
                case "contaCriar":
                case "contaRenomear":
                case "contaTirar":
                case "contaAbrir":
                    {
                        var t = Txt("tipo");
                        try
                        {
                            if (t == "contaCriar") { var c = Contas.Criar(Txt("nome")); if (Sim("abrir")) { AbrirConta(c.Id); break; } }
                            else if (t == "contaRenomear") { Contas.Renomear(Txt("id"), Txt("nome")); if (Txt("id") == Program.ContaId) Text = "Clara Studio " + Program.Versao + (Program.ContaPrincipal ? "" : " — " + Program.ContaNome); }
                            else if (t == "contaTirar") Contas.Tirar(Txt("id"));
                            else { AbrirConta(Txt("id")); break; }
                            Enviar(new { tipo = "contas", conta = DadosContas() });
                        }
                        catch (AvisoConta ex) { Enviar(new { tipo = "contas", conta = DadosContas(), erro = ex.Message }); }
                        catch (Exception ex) { Registro.Erro("contas", ex); Enviar(new { tipo = "contas", conta = DadosContas(), erro = ex.Message }); }
                        break;
                    }

                case "pronto":
                    try { if (Cfg.PermitirIA) LigarIA(); } catch (Exception ex) { Registro.Erro("conector de IA", ex); }
                    Enviar(new { tipo = "iaEstado", ligado = ConectorIA.Ligado, exe = Application.ExecutablePath, dados = Program.PastaDados });
                    Enviar(Componentes.Estado());
                    EnviarInicio(); EnviarCortesLista(); Enviar(new { tipo = "estado", texto = Vertical.Estado ?? "", ocupado = Vertical.Rodando || Cortes.Rodando });
                    break;

                // ---------- (1.0.0) 📦 componentes: baixados quando a pessoa quiser ----------
                case "componentes":
                    Enviar(Componentes.Estado());
                    break;
                case "componenteBaixar":
                    {
                        var id = Txt("id");
                        System.Threading.Tasks.Task.Run(() => Componentes.Baixar(id, () => Na(() => Enviar(Componentes.Estado()))));
                        break;
                    }

                // ---------- (1.0.0) atualização automática pelo GitHub (só na cópia instalada e assinada) ----------
                case "atualizacao":
                    System.Threading.Tasks.Task.Run(async () => { var r = await Atualizacao.Verificar(); Na(() => Enviar(r)); });
                    break;
                case "atualizar":
                    {
                        var url = Txt("url");
                        System.Threading.Tasks.Task.Run(async () =>
                        {
                            try
                            {
                                int ult = -1;
                                var arq = await Atualizacao.BaixarEConferir(url, (feito, total) =>
                                {
                                    var p = total > 0 ? (int)(feito * 100 / total) : -1;
                                    if (p != ult && p % 5 == 0) { ult = p; Na(() => Enviar(new { tipo = "atualizando", texto = $"Baixando a versão nova… {p}%" })); }
                                });
                                Registro.Info("atualização: instalando " + Path.GetFileName(url));
                                Atualizacao.Instalar(arq);
                                Na(() => { Enviar(new { tipo = "atualizando", texto = "Instalando… o Clara Studio vai fechar e abrir de novo." }); if (!Atualizacao.Teste) BeginInvoke(new Action(Close)); });
                            }
                            catch (Exception ex) { Registro.Erro("atualizar", ex); Na(() => Enviar(new { tipo = "atualizando", erro = ex.Message })); }
                        });
                        break;
                    }

                // ---------- trazer um vídeo: deitado = versão em pé seguindo o rosto; já em pé = só ajusta (o motor do Cast) ----------
                case "emPeArquivo":
                    {
                        if (Vertical.Rodando || Cortes.Rodando) { Enviar(new { tipo = "cortesMsg", texto = "Espere terminar: " + Vertical.Estado }); break; }
                        double ini = D("ini", -1), fim = D("fim", -1);
                        if (fim > 0 && ini > 0 && fim <= ini) { Enviar(new { tipo = "cortesMsg", texto = "O fim do trecho precisa ser depois do início." }); break; }
                        using var od = new OpenFileDialog { Title = "Vídeo para preparar", Filter = "Vídeos|*.mp4;*.mkv;*.mov;*.webm;*.ts;*.flv;*.m4v;*.3gp|Todos|*.*" };
                        // só em cópia de teste (STUDIO_DADOS): o arquivo vem na mensagem, sem a janela de escolher
                        var doTeste = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STUDIO_DADOS")) ? Txt("caminhoTeste") : null;
                        if (doTeste != null && File.Exists(doTeste)) od.FileName = doTeste;
                        else if (od.ShowDialog(this) != DialogResult.OK) break;
                        Directory.CreateDirectory(PastaVideos);
                        string Hm(double s) => s < 0 ? "" : $"{(int)(s / 3600)}h{(int)(s % 3600 / 60):00}m{(int)(s % 60):00}";
                        var trecho = ini > 0 || fim > 0 ? $" {(ini > 0 ? Hm(ini) : "início")}-{(fim > 0 ? Hm(fim) : "fim")}" : "";
                        var dest = Path.Combine(PastaVideos, Path.GetFileNameWithoutExtension(od.FileName) + trecho + Vertical.Sufixo + ".mp4");
                        int atraso = Math.Clamp(Num("atraso", 0), -5000, 5000);
                        transcreverDepois = Sim("transcrever") ? dest : null;
                        if (Sim("transcrever") != Cfg.TranscreverSozinho) { Cfg.TranscreverSozinho = Sim("transcrever"); Config.Salvar(); }
                        var cod = Config.Cod();
                        Vertical.Iniciar(od.FileName, cod, () => Na(() => Enviar(new { tipo = "estado", texto = Vertical.Estado ?? "", ocupado = true })), ini, fim, dest, atraso);
                        Enviar(new { tipo = "cortesMsg", texto = "Preparando \"" + Path.GetFileName(od.FileName) + "\"…" });
                        break;
                    }

                // ---------- aba ✂ Cortes (o mesmo protocolo do Cast) ----------
                case "cortesLista": EnviarCortesLista(); break;
                case "cortesAbrir":
                    {
                        var f = NaPasta(Txt("arquivo")); var t = f == null ? null : Cortes.Ler(f);
                        Enviar(new { tipo = "cortesTexto", arquivo = Txt("arquivo"), falas = t?.Falas, candidatos = t?.Candidatos, quando = t?.Quando });
                        break;
                    }
                // transcrição: opcional, só quando a pessoa pede (legenda e sugestões de corte)
                case "cortesTranscrever":
                    {
                        var f = NaPasta(Txt("arquivo"));
                        if (f == null) break;
                        if (!Cortes.TemModelo) { Enviar(new { tipo = "cortesMsg", texto = "Baixe antes o modelo de fala (botão abaixo da lista de vídeos)." }); break; }
                        if (Vertical.Rodando || Cortes.Rodando) { Enviar(new { tipo = "cortesMsg", texto = "Espere terminar: " + Vertical.Estado }); break; }
                        Cortes.Iniciar(f, () => Na(EnviarCortesLista));
                        break;
                    }
                case "cortesSugerir":
                    {
                        var f = NaPasta(Txt("arquivo")); var t = f == null ? null : Cortes.Ler(f);
                        if (t == null || t.Falas.Count == 0) { Enviar(new { tipo = "cortesMais", arquivo = Txt("arquivo"), candidatos = Array.Empty<object>(), novo = Sim("novo") }); break; }
                        var p = new Cortes.PedidoSugestao { Min = Math.Clamp(D("min", 30), 10, 170), Quantos = Math.Clamp(Num("quantos", 5), 1, 20) };
                        p.Max = Math.Clamp(D("max", 90), p.Min + 5, 180);
                        if (m.TryGetProperty("de", out var gde) && gde.ValueKind == JsonValueKind.Number) p.De = gde.GetDouble();
                        if (m.TryGetProperty("ate", out var gat) && gat.ValueKind == JsonValueKind.Number) p.Ate = gat.GetDouble();
                        p.Palavras = (Txt("palavras") ?? "").Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim()).Where(w => w.Length > 0).Take(10).ToList();
                        if (m.TryGetProperty("excluir", out var gex) && gex.ValueKind == JsonValueKind.Array)
                            foreach (var x in gex.EnumerateArray())
                                if (x.ValueKind == JsonValueKind.Array && x.GetArrayLength() == 2 && x[0].ValueKind == JsonValueKind.Number && x[1].ValueKind == JsonValueKind.Number)
                                    p.Excluir.Add((x[0].GetDouble(), x[1].GetDouble()));
                        Enviar(new { tipo = "cortesMais", arquivo = Txt("arquivo"), candidatos = Cortes.Sugerir(t, p), novo = Sim("novo") });
                        break;
                    }
                case "corteFala":
                    {
                        var f = NaPasta(Txt("arquivo")); var t = f == null ? null : Cortes.Ler(f); int i = Num("i", -1);
                        if (t != null && i >= 0 && i < t.Falas.Count && Txt("texto") is string novoTexto) { t.Falas[i].T = novoTexto.Trim(); Cortes.Gravar(f, t); }
                        break;
                    }
                case "corteGerar":
                    {
                        var f = NaPasta(Txt("arquivo"));
                        if (f == null) { Enviar(new { tipo = "cortesMsg", texto = "Vídeo não encontrado na pasta do Studio." }); break; }
                        if (Vertical.Rodando || Cortes.Rodando) { Enviar(new { tipo = "cortesMsg", texto = "Espere terminar: " + Vertical.Estado }); break; }
                        double ini = D("ini", 0), fim = D("fim", 0);
                        var mus = Txt("musica"); string musArq = null;
                        if (!string.IsNullOrWhiteSpace(mus)) musArq = NaPasta(mus, Cortes.PastaMusicas(PastaVideos));
                        string Vinheta(string campo) { var v = Txt(campo); return string.IsNullOrWhiteSpace(v) ? null : NaPasta(v, Cortes.PastaVinhetas(PastaVideos)); }
                        var ext = new Cortes.Extras();
                        if (m.TryGetProperty("tirar", out var gt) && gt.ValueKind == JsonValueKind.Array)
                            foreach (var x in gt.EnumerateArray())
                                if (x.ValueKind == JsonValueKind.Array && x.GetArrayLength() == 2 && x[0].ValueKind == JsonValueKind.Number && x[1].ValueKind == JsonValueKind.Number)
                                    ext.Tirar.Add((x[0].GetDouble(), x[1].GetDouble()));
                        if (m.TryGetProperty("nomes", out var gn) && gn.ValueKind == JsonValueKind.Array)
                            foreach (var x in gn.EnumerateArray().Take(6))
                            {
                                string S(string k) => x.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : "";
                                double tt = x.TryGetProperty("t", out var tv) && tv.ValueKind == JsonValueKind.Number ? tv.GetDouble() : -1;
                                var nome = S("nome").Trim(); var funcao = S("funcao").Trim();
                                if (nome != "" && tt >= 0) ext.Nomes.Add(new Cortes.NomeTela { Nome = nome[..Math.Min(60, nome.Length)], Funcao = funcao[..Math.Min(80, funcao.Length)], T = tt });
                            }
                        if (Sim("brasao") && File.Exists(Cfg.Brasao)) ext.Brasao = Cfg.Brasao;
                        ext.Caber3Min = Sim("caber");
                        Cortes.Gerar(f, ini, fim, Config.Cod(), (saidaArq, erro) => Na(() => { EnviarCortesLista(); if (saidaArq != null) System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + saidaArq + "\""); }),
                            () => Na(EnviarCortesLista), musArq, Num("volume", 10), Vinheta("abertura"), Vinheta("encerramento"), ext);
                        break;
                    }
                case "cortesModelo":
                    if (MessageBox.Show(this, "Baixar o modelo de fala (Whisper, ~540 MB, do Hugging Face)?\n\nÉ baixado uma vez; depois a transcrição funciona sem internet e nada sai do computador.", "Clara Studio", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) break;
                    Cortes.BaixarModelo(() => Na(() => { EnviarCortesLista(); EnviarInicio(); }));
                    EnviarCortesLista();
                    break;
                case "cortesMusicasPasta": AbrirPasta(Cortes.PastaMusicas(PastaVideos)); break;
                case "cortesVinhetasPasta": AbrirPasta(Cortes.PastaVinhetas(PastaVideos)); break;
                case "cortesPasta": AbrirPasta(PastaCortes); break;
                // (25/12/2026) acertar o som de um corte pronto (sem refazer o corte): + atrasa a voz, − adianta
                case "corteSom":
                    {
                        var arq = NaPasta(Txt("nome"), PastaCortes); int ms = Num("ms", 0);
                        if (arq == null) { Enviar(new { tipo = "cortesMsg", texto = "Corte não encontrado na pasta Cortes." }); break; }
                        if (ms == 0) break;
                        if (Vertical.Rodando || Cortes.Rodando) { Enviar(new { tipo = "cortesMsg", texto = "Espere terminar: " + Vertical.Estado }); break; }
                        Vertical.AjustarSom(arq, ms, (f, erro) => Na(() =>
                        {
                            Enviar(new { tipo = "corteSomPronto", nome = Path.GetFileName(f), ms, erro });
                            EnviarCortesLista();
                        }));
                        Enviar(new { tipo = "cortesMsg", texto = $"Acertando o som ({(ms > 0 ? "+" : "")}{ms} ms)…" });
                        break;
                    }
                case "abrirPastaTrabalho": AbrirPasta(PastaVideos); break;

                // publicar à mão no Instagram/Facebook (Meta Business Suite) ou no YouTube Studio: copia a legenda, abre a página e mostra o arquivo
                case "cortePublicar":
                    {
                        var arq = NaPasta(Txt("nome"), PastaCortes);
                        if (arq == null) { Enviar(new { tipo = "cortesMsg", texto = "Corte não encontrado na pasta Cortes." }); break; }
                        var legenda = Txt("legenda") ?? "";
                        try { if (legenda.Trim() != "") Clipboard.SetText(legenda); } catch (Exception ex) { Registro.Erro("copiar legenda", ex); }
                        var url = Txt("onde") == "youtube" ? "https://studio.youtube.com/" : "https://business.facebook.com/latest/reels_composer";
                        try
                        {
                            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
                            System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + arq + "\"");
                        }
                        catch (Exception ex) { Registro.Erro("publicar corte", ex); }
                        Enviar(new { tipo = "cortesMsg", texto = (legenda.Trim() != "" ? "Legenda copiada (Ctrl+V). " : "") + "Arraste o vídeo da pasta que abriu para a página." });
                        break;
                    }

                // 🗑 apagar: vai para a Lixeira do Windows (o vídeo leva a transcrição); os cortes de um vídeo só vão junto se pedido
                case "cortesApagar":
                    {
                        bool junto = Sim("cortesJunto");
                        var vid = new List<string>(); var cor = new List<string>();
                        if (m.TryGetProperty("itens", out var gap) && gap.ValueKind == JsonValueKind.Array)
                            foreach (var x in gap.EnumerateArray())
                            {
                                var n = x.TryGetProperty("nome", out var nv) && nv.ValueKind == JsonValueKind.String ? nv.GetString() : null;
                                if (string.IsNullOrWhiteSpace(n) || n.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || !n.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)) continue;
                                (x.TryGetProperty("corte", out var cv) && cv.ValueKind == JsonValueKind.True ? cor : vid).Add(n);
                            }
                        if (vid.Count + cor.Count == 0) break;
                        if (Vertical.Rodando || Cortes.Rodando) { Enviar(new { tipo = "cortesApagado", texto = "Espere terminar o que está sendo feito (" + Vertical.Estado + ") e apague depois." }); break; }
                        if (junto)
                        {
                            var pre = vid.Select(h => Path.GetFileNameWithoutExtension(h).Replace(Vertical.Sufixo, "") + " - corte ").ToList();
                            try { if (Directory.Exists(PastaCortes)) cor.AddRange(Directory.GetFiles(PastaCortes, "*.mp4").Select(Path.GetFileName).Where(c => pre.Any(p => c.StartsWith(p, StringComparison.OrdinalIgnoreCase)))); } catch { }
                            cor = cor.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                        }
                        int nPc = 0; var falhas = new List<string>();
                        void Lixeira(string f) { if (File.Exists(f)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); }
                        foreach (var (n, corte) in vid.Select(h => (h, false)).Concat(cor.Select(c => (c, true))))
                        {
                            var f = corte ? Path.Combine(PastaCortes, n) : Path.Combine(PastaVideos, n);
                            if (!File.Exists(f)) continue;
                            try { Lixeira(f); nPc++; if (!corte) Lixeira(Cortes.ArquivoTexto(f)); Registro.Info("para a Lixeira do Windows: " + n); }
                            catch (Exception ex) { falhas.Add(Path.GetFileNameWithoutExtension(n)); Registro.Erro("apagar " + n, ex); }
                        }
                        EnviarCortesLista();
                        Enviar(new { tipo = "cortesApagado", texto = "🗑 " + (nPc == 0 ? "nada para apagar" : $"{nPc} vídeo(s) foram para a Lixeira do Windows") + (falhas.Count > 0 ? " · não deu para apagar (em uso?): " + string.Join(", ", falhas) : "") });
                        break;
                    }

                // ---------- 🏞 cenários ----------
                case "cnLista": EnviarCn(); break;
                case "cnNovo":
                    try { var nid = Cenarios.Novo(Txt("nome")); Cenarios.Estado = "Cenário criado: agora mande a imagem deitada e/ou em pé."; EnviarCn(); Enviar(new { tipo = "cnAbrir", id = nid }); }
                    catch (Exception ex) { Cenarios.Estado = "⚠ " + ex.Message; EnviarCn(); }
                    break;
                case "cnNome":
                    try { Cenarios.Renomear(Txt("id"), Txt("nome")); } catch (Exception ex) { Cenarios.Estado = "⚠ " + ex.Message; }
                    EnviarCn(); EnviarBqLista();
                    break;
                case "cnLigar":
                    Cenarios.Ligar(Txt("id"), Sim("ligado"));
                    EnviarCn(); EnviarBqLista();
                    break;
                case "cnArquivo":
                    {
                        var qual = Txt("qual") ?? "";
                        bool video = qual.StartsWith("vivo");
                        using var od = new OpenFileDialog
                        {
                            Title = (video ? "Vídeo do cenário " : "Imagem do cenário ") + (qual.EndsWith("169") ? "(deitado, 16:9)" : "(em pé, 9:16)"),
                            Filter = video ? "Vídeo|*.mp4;*.mov;*.webm;*.mkv;*.avi;*.gif|Todos|*.*" : "Imagem|*.png;*.jpg;*.jpeg;*.webp;*.bmp|Todos|*.*"
                        };
                        var doTeste = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STUDIO_DADOS")) ? Txt("caminhoTeste") : null;
                        string arq = null;
                        if (doTeste != null && File.Exists(doTeste)) arq = doTeste;
                        else if (od.ShowDialog(this) == DialogResult.OK) arq = od.FileName;
                        if (arq == null) break;
                        try { Cenarios.Estado = "Lendo o arquivo…"; EnviarCn(); Cenarios.Arquivo(Txt("id"), qual, arq, () => Na(() => { EnviarCn(); EnviarBqLista(); })); }
                        catch (Exception ex) { Cenarios.Estado = "⚠ " + ex.Message; Registro.Erro("arquivo do cenário", ex); }
                        EnviarCn(); EnviarBqLista();
                        break;
                    }
                case "cnPacote":
                    {
                        // (0.0.12) 📦 o pacote do Grok (.zip) com as imagens e os vídeos do cenário, de uma vez
                        using var od = new OpenFileDialog { Title = "Pacote do cenário (.zip do Grok)", Filter = "Pacote|*.zip|Todos|*.*" };
                        var doTeste = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STUDIO_DADOS")) ? Txt("caminhoTeste") : null;
                        string arq = null;
                        if (doTeste != null && (File.Exists(doTeste) || Directory.Exists(doTeste))) arq = doTeste;
                        else if (od.ShowDialog(this) == DialogResult.OK) arq = od.FileName;
                        if (arq == null) break;
                        try { Cenarios.Pacote(Txt("id"), arq, () => Na(() => { EnviarCn(); EnviarBqLista(); })); }
                        catch (Exception ex) { Cenarios.Estado = "⚠ " + ex.Message; Registro.Erro("pacote do cenário", ex); }
                        EnviarCn();
                        break;
                    }
                case "cnPedido":
                    {
                        // (0.0.12) ⬇ o pedido ao Grok num .txt (Vídeos\Clara Studio\Kit do cenário), já com o lugar, a época e o que mexe
                        try
                        {
                            var destino = Path.Combine(PastaVideos, "Kit do cenário");
                            Directory.CreateDirectory(destino);
                            var nome = string.Concat((Txt("nome") ?? "cenário").Split(Path.GetInvalidFileNameChars())).Trim();
                            var arq = Path.Combine(destino, $"Pedido ao Grok - {(nome == "" ? "cenário" : nome)}.txt");
                            File.WriteAllText(arq, (Txt("texto") ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n"), new System.Text.UTF8Encoding(true));
                            System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + arq + "\"");
                            Cenarios.Estado = "⬇ Pedido salvo em Vídeos\\Clara Studio\\Kit do cenário (e copiado): cole no Grok e traga o .zip pelo 📦.";
                        }
                        catch (Exception ex) { Cenarios.Estado = "⚠ " + ex.Message; Registro.Erro("pedido do cenário", ex); }
                        EnviarCn();
                        break;
                    }
                case "cnTirar":
                    try { Cenarios.Tirar(Txt("id"), Txt("qual")); } catch (Exception ex) { Cenarios.Estado = "⚠ " + ex.Message; }
                    EnviarCn(); EnviarBqLista();
                    break;
                case "cnApagar":
                    try
                    {
                        Cenarios.Apagar(Txt("id"), d => Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(d, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin));
                        Cenarios.Estado = "🗑 Cenário foi para a Lixeira do Windows.";
                    }
                    catch (Exception ex) { Cenarios.Estado = "⚠ " + ex.Message; Registro.Erro("apagar cenário", ex); }
                    EnviarCn(); EnviarBqLista();
                    break;
                case "cnKit":
                    {
                        var destino = Path.Combine(PastaVideos, "Kit do cenário");
                        try
                        {
                            Directory.CreateDirectory(destino);
                            foreach (var f in Directory.GetFiles(Path.Combine(Program.Pasta, "kit-cenario"))) File.Copy(f, Path.Combine(destino, Path.GetFileName(f)), true);
                            AbrirPasta(destino);
                        }
                        catch (Exception ex) { Cenarios.Estado = "⚠ " + ex.Message; Registro.Erro("kit do cenário", ex); EnviarCn(); }
                        break;
                    }

                // ---------- 🧑‍🎨 criar personagem ----------
                case "peLista": EnviarPe(); break;
                case "bqVozP": EnviarVozP(); break;
                case "peKit":
                    {
                        // o modelo de folha + instruções numa pasta à vista (Vídeos\Clara Studio\Kit do personagem)
                        var destino = Path.Combine(PastaVideos, "Kit do personagem");
                        try
                        {
                            Directory.CreateDirectory(destino);
                            foreach (var f in Directory.GetFiles(Path.Combine(Program.Pasta, "kit-personagem"))) File.Copy(f, Path.Combine(destino, Path.GetFileName(f)), true);
                            AbrirPasta(destino);
                        }
                        catch (Exception ex) { CriarPersonagem.Estado = "⚠ " + ex.Message; Registro.Erro("kit do personagem", ex); }
                        break;
                    }
                case "pe3d":
                    // 🧊 fazer o 3-D de um personagem que já existe (abre a criação só do 3-D)
                    try { var nid = CriarPersonagem.Novo3D(Txt("id")); EnviarPe(); Enviar(new { tipo = "peAbrir", id = nid }); }
                    catch (Exception ex) { CriarPersonagem.Estado = "⚠ " + ex.Message; EnviarPe(); }
                    break;
                case "pePacote":
                    {
                        // 📦 o pacote do Grok (.zip) de uma vez: parado, falando, gestos e olhos fechados
                        using var od = new OpenFileDialog { Title = "Pacote do personagem (.zip do Grok)", Filter = "Pacote|*.zip|Todos|*.*" };
                        var doTeste = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STUDIO_DADOS")) ? Txt("caminhoTeste") : null;
                        string arq = null;
                        if (doTeste != null && (File.Exists(doTeste) || Directory.Exists(doTeste))) arq = doTeste;
                        else if (od.ShowDialog(this) == DialogResult.OK) arq = od.FileName;
                        if (arq == null) break;
                        try { CriarPersonagem.Estado = "Lendo o pacote…"; EnviarPe(); var lido = CriarPersonagem.Pacote(Txt("id"), arq); CriarPersonagem.Estado = "✔ Pacote lido: " + lido + ". Confira os olhos e a boca e monte."; }
                        catch (Exception ex) { CriarPersonagem.Estado = "⚠ " + ex.Message; Registro.Erro("pacote do personagem", ex); }
                        EnviarPe();
                        break;
                    }
                case "peNovo":
                    try { var nid = CriarPersonagem.Novo(Txt("nome"), Txt("descricao")); EnviarPe(); Enviar(new { tipo = "peAbrir", id = nid }); }
                    catch (Exception ex) { CriarPersonagem.Estado = "⚠ " + ex.Message; EnviarPe(); }
                    break;
                case "peDados":
                    try { CriarPersonagem.Dados(Txt("id"), Txt("nome"), Txt("descricao"), Txt("tamanho")); } catch (Exception ex) { CriarPersonagem.Estado = "⚠ " + ex.Message; }
                    EnviarPe();
                    break;
                case "peFolha":
                    {
                        var qual = Txt("qual") ?? "";
                        bool video = qual == "boca" || qual.StartsWith("gestoVideo:");
                        using var od = new OpenFileDialog
                        {
                            Title = video ? "Vídeo do personagem (fundo verde, em pé)" : "Imagem do personagem (fundo verde ou transparente, em pé)",
                            Filter = video ? "Vídeo|*.mp4;*.mov;*.webm;*.mkv;*.avi;*.gif|Todos|*.*" : "Imagem|*.png;*.jpg;*.jpeg;*.webp;*.bmp|Todos|*.*"
                        };
                        var doTeste = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STUDIO_DADOS")) ? Txt("caminhoTeste") : null;
                        string arq = null;
                        if (doTeste != null && File.Exists(doTeste)) arq = doTeste;
                        else if (od.ShowDialog(this) == DialogResult.OK) arq = od.FileName;
                        if (arq == null) break;
                        try { CriarPersonagem.Estado = "Lendo o arquivo…"; EnviarPe(); CriarPersonagem.Folha(Txt("id"), qual, arq); CriarPersonagem.Estado = "✔ Folha recebida: " + Path.GetFileName(arq); }
                        catch (Exception ex) { CriarPersonagem.Estado = "⚠ " + ex.Message; Registro.Erro("folha do personagem", ex); }
                        EnviarPe();
                        break;
                    }
                case "peTirarGesto":
                    try { CriarPersonagem.TirarGesto(Txt("id"), Txt("gesto")); } catch (Exception ex) { CriarPersonagem.Estado = "⚠ " + ex.Message; }
                    EnviarPe();
                    break;
                case "peSemBoca":
                    try { CriarPersonagem.SemBoca(Txt("id"), Txt("gesto"), Sim("sem")); } catch (Exception ex) { CriarPersonagem.Estado = "⚠ " + ex.Message; }
                    EnviarPe();
                    break;
                case "peMarcar":
                    try
                    {
                        double[] Nums(string k) => m.TryGetProperty(k, out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray().Select(x => x.GetDouble()).ToArray() : Array.Empty<double>();
                        CriarPersonagem.Marcar(Txt("id"), Nums("olhos"), Nums("boca"));
                        CriarPersonagem.Estado = "✔ Olhos e boca marcados.";
                    }
                    catch (Exception ex) { CriarPersonagem.Estado = "⚠ " + ex.Message; }
                    EnviarPe();
                    break;
                case "peMontar":
                    try { CriarPersonagem.Montar(Txt("id"), () => Na(() => { EnviarPe(); EnviarBqLista(); EnviarVozP(); })); }
                    catch (Exception ex) { CriarPersonagem.Estado = "⚠ " + ex.Message; }
                    EnviarPe();
                    break;
                case "peInstalarMontador":
                    CriarPersonagem.Instalar(() => Na(EnviarPe));
                    EnviarPe();
                    break;
                case "peApagar":
                    try
                    {
                        CriarPersonagem.Apagar(Txt("id"), d => Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(d, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin));
                        CriarPersonagem.Estado = "🗑 Personagem foi para a Lixeira do Windows.";
                    }
                    catch (Exception ex) { CriarPersonagem.Estado = "⚠ " + ex.Message; Registro.Erro("apagar personagem", ex); }
                    EnviarPe(); EnviarBqLista(); EnviarVozP();
                    break;
                case "bqVozInstalar":
                    VozPersonagem.Instalar(Txt("motor"), () => Na(EnviarVozP));
                    EnviarVozP();
                    break;
                case "bqVozAmostra":
                    {
                        var quem = Txt("personagem");
                        if (!Bonequinhos.Pacotes().Any(x => x.Id == quem)) break;
                        // 🎙 pode escolher vários áudios de uma vez (Ctrl+clique): viram uma gravação só
                        using var od = new OpenFileDialog { Title = "Gravação da voz (um ou vários áudios: segure Ctrl para escolher mais de um)", Filter = "Áudio|*.wav;*.mp3;*.m4a;*.ogg;*.opus;*.aac;*.wma;*.flac;*.mp4|Todos|*.*", Multiselect = true };
                        var doTeste = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STUDIO_DADOS")) ? Txt("caminhoTeste") : null;
                        string[] arqs = null;
                        if (doTeste != null) { var l = doTeste.Split('|').Where(File.Exists).ToArray(); if (l.Length > 0) arqs = l; }
                        if (arqs == null && od.ShowDialog(this) == DialogResult.OK) arqs = od.FileNames.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
                        if (arqs == null || arqs.Length == 0) break;
                        try { VozPersonagem.NovaAmostra(quem, arqs, () => Na(EnviarVozP)); }
                        catch (Exception ex) { VozPersonagem.Estado = "⚠ " + ex.Message; }
                        EnviarVozP();
                        break;
                    }
                case "bqVozEscolher":
                    try { VozPersonagem.Escolher(Txt("personagem"), Txt("nome"), Txt("motor")); } catch (Exception ex) { VozPersonagem.Estado = "⚠ " + ex.Message; }
                    EnviarVozP();
                    break;
                case "bqVozRecriar":
                    try { VozPersonagem.Recriar(Txt("personagem"), Txt("nome"), VozPersonagem.Motor(Txt("personagem")), () => Na(EnviarVozP)); }
                    catch (Exception ex) { VozPersonagem.Estado = "⚠ " + ex.Message; }
                    EnviarVozP();
                    break;
                // ✨ (0.0.8) RVC
                case "bqRvcInstalar":
                    {
                        using var fd = new FolderBrowserDialog { Description = "Pasta para o RVC (uns 12 GB; pode ser um HD grande). Se já houver um RVC instalado nela, o Studio só passa a usar.", UseDescriptionForTitle = true, ShowNewFolderButton = true };
                        var doTeste = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STUDIO_DADOS")) ? Txt("caminhoTeste") : null;
                        string pasta = null;
                        if (!string.IsNullOrEmpty(doTeste)) pasta = doTeste;
                        else if (fd.ShowDialog(this) == DialogResult.OK) pasta = fd.SelectedPath;
                        if (pasta == null) break;
                        VozRvc.Instalar(pasta, () => Na(EnviarVozP));
                        EnviarVozP();
                        break;
                    }
                case "bqRvcTreinar":
                    try { VozRvc.Treinar(Txt("personagem"), Txt("nome"), () => Na(EnviarVozP)); }
                    catch (Exception ex) { VozPersonagem.Estado = "⚠ " + ex.Message; }
                    EnviarVozP();
                    break;
                case "bqRvcUsar":
                    try { VozPersonagem.UsarRvc(Txt("personagem"), Sim("sim")); } catch (Exception ex) { VozPersonagem.Estado = "⚠ " + ex.Message; }
                    EnviarVozP();
                    break;
                case "bqVozApagar":
                    try { VozPersonagem.Apagar(Txt("personagem"), Txt("nome"), f => Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin)); VozPersonagem.Estado = "🗑 Amostra foi para a Lixeira do Windows."; }
                    catch (Exception ex) { VozPersonagem.Estado = "⚠ " + ex.Message; Registro.Erro("apagar amostra de voz", ex); }
                    EnviarVozP();
                    break;
                case "bqLista":
                    EnviarBqLista();
                    EnviarVozP();
                    System.Threading.Tasks.Task.Run(() => { var v = Bonequinhos.VozesWindows(); Na(() => Enviar(new { tipo = "bqVozes", vozes = v.Select(x => new { nome = x.nome, cultura = x.cultura }) })); });
                    break;
                case "bqEscolherAudio":
                    {
                        using var od = new OpenFileDialog { Title = "Áudio com a fala gravada", Filter = "Áudio|*.wav;*.mp3;*.m4a;*.ogg;*.opus;*.aac;*.wma;*.flac;*.mp4|Todos|*.*" };
                        var doTeste = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STUDIO_DADOS")) ? Txt("caminhoTeste") : null;
                        if (doTeste != null && File.Exists(doTeste)) bqAudio = doTeste;
                        else if (od.ShowDialog(this) == DialogResult.OK) bqAudio = od.FileName;
                        EnviarBqLista();
                        break;
                    }
                case "bqColecoes":
                    try
                    {
                        // só id, nome e membros; nada mais entra no arquivo
                        var lista = new List<object>();
                        if (m.TryGetProperty("colecoes", out var cl) && cl.ValueKind == JsonValueKind.Array)
                            foreach (var c in cl.EnumerateArray().Take(30))
                            {
                                var nome = (Tc(c, "nome") ?? "").Trim(); if (nome == "") continue;
                                var membros = c.TryGetProperty("membros", out var mb) && mb.ValueKind == JsonValueKind.Array ? mb.EnumerateArray().Select(x => x.GetString()).Where(x => !string.IsNullOrEmpty(x)).Distinct().Take(200).ToList() : new List<string>();
                                lista.Add(new { id = Tc(c, "id") ?? Guid.NewGuid().ToString("N")[..8], nome = nome.Length > 40 ? nome[..40] : nome, membros });
                            }
                        File.WriteAllText(ArqColecoes, JsonSerializer.Serialize(lista, new JsonSerializerOptions { WriteIndented = true }), new System.Text.UTF8Encoding(false));
                    }
                    catch (Exception ex) { Registro.Erro("salvar coleções", ex); }
                    EnviarBqLista();
                    break;
                case "bqRoteiroArquivo":
                    {
                        // 📄 roteiro de um arquivo: o texto vai para a tela, que separa as falas
                        using var od = new OpenFileDialog { Title = "Roteiro (PDF, Word ou texto)", Filter = "Roteiro|*.pdf;*.docx;*.txt|Todos|*.*" };
                        var doTeste = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STUDIO_DADOS")) ? Txt("caminhoTeste") : null;
                        string arq = doTeste != null && File.Exists(doTeste) ? doTeste : od.ShowDialog(this) == DialogResult.OK ? od.FileName : null;
                        if (arq == null) break;
                        try
                        {
                            var tx = TextoRoteiro.Ler(arq);
                            if (tx.Trim().Length < 5) Enviar(new { tipo = "bqRoteiroTexto", erro = "Não consegui ler o texto deste arquivo (pode ser um PDF de imagem, escaneado). Abra o arquivo, copie o texto e use 📋 Colar texto pronto." });
                            else Enviar(new { tipo = "bqRoteiroTexto", texto = tx, nome = Path.GetFileName(arq) });
                        }
                        catch (Exception ex) { Registro.Erro("ler roteiro", ex); Enviar(new { tipo = "bqRoteiroTexto", erro = "Não consegui ler o arquivo: " + ex.Message }); }
                        break;
                    }
                case "bqEscolherAudioFala":
                    {
                        // 💬 conversa: um áudio gravado para cada fala (volta para a tela, que guarda no roteiro)
                        using var od = new OpenFileDialog { Title = "Áudio gravado desta fala", Filter = "Áudio|*.wav;*.mp3;*.m4a;*.ogg;*.opus;*.aac;*.wma;*.flac;*.mp4|Todos|*.*" };
                        var doTeste = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STUDIO_DADOS")) ? Txt("caminhoTeste") : null;
                        string escolhido = doTeste != null && File.Exists(doTeste) ? doTeste : od.ShowDialog(this) == DialogResult.OK ? od.FileName : null;
                        if (escolhido != null) Enviar(new { tipo = "bqAudioFala", i = Num("i", -1), caminho = escolhido, nome = Path.GetFileName(escolhido) });
                        break;
                    }
                case "bqGerar":
                    {
                        if (Bonequinhos.Rodando) { Enviar(new { tipo = "bqEstado", texto = "Espere terminar: " + Bonequinhos.Estado, rodando = true }); break; }
                        // 💬 conversa: o roteiro vem fala por fala (quem, gesto, texto, voz e, se for gravada, o áudio de cada fala)
                        if (m.TryGetProperty("falas", out var gfa) && gfa.ValueKind == JsonValueKind.Array)
                        {
                            string T(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                            var falas = new List<Bonequinhos.Fala>();
                            foreach (var e in gfa.EnumerateArray().Take(200))
                            {
                                var tx = (T(e, "texto") ?? "").Trim();
                                if (tx == "" || T(e, "quem") == null) continue;
                                if (tx.Length > 1000) tx = tx[..1000];
                                var vz = T(e, "voz") is "personagem" or "arquivo" ? T(e, "voz") : "windows";
                                var ex = e.TryGetProperty("expressao", out var exj) && exj.ValueKind == JsonValueKind.Number ? Math.Clamp(exj.GetDouble(), 0.25, 1.5) : 0.5;
                                var fala = new Bonequinhos.Fala { Quem = T(e, "quem"), Texto = tx, Gesto = T(e, "gesto") ?? "", Voz = vz, VozWindows = T(e, "vozWindows"), Arquivo = vz == "arquivo" ? T(e, "audio") : null, Expressao = ex };
                                // 👥 quem fala junto (mesmo texto, ao mesmo tempo), cada um com a sua voz
                                if (e.TryGetProperty("juntos", out var ju) && ju.ValueKind == JsonValueKind.Array)
                                    foreach (var x in ju.EnumerateArray().Take(2))
                                    {
                                        var jq = T(x, "quem"); if (string.IsNullOrEmpty(jq) || jq == fala.Quem) continue;
                                        var jv = T(x, "voz") is "personagem" or "arquivo" ? T(x, "voz") : "windows";
                                        fala.Juntos.Add(new Bonequinhos.Fala { Quem = jq, Texto = tx, Voz = jv, VozWindows = T(x, "vozWindows"), Arquivo = jv == "arquivo" ? T(x, "audio") : null, Expressao = ex });
                                    }
                                falas.Add(fala);
                            }
                            string aviso = null;
                            if (falas.Count == 0) aviso = "⚠ Escreva as falas da conversa.";
                            else if (falas.SelectMany(f => new[] { f.Quem }.Concat(f.Juntos.Select(x => x.Quem))).Distinct().Count() > 3) aviso = "⚠ No máximo 3 personagens na conversa.";
                            else
                            {
                                var nomes = Bonequinhos.Pacotes().ToDictionary(x => x.Id, x => x.Nome);
                                string Nome(string id) => nomes.TryGetValue(id, out var nm) ? nm : id;
                                foreach (var id in falas.SelectMany(f => new[] { f }.Concat(f.Juntos)).Where(f => f.Voz == "personagem").Select(f => f.Quem).Distinct())
                                {
                                    if (!VozPersonagem.Pronto(VozPersonagem.Motor(id))) { aviso = $"⚠ Instale antes o motor de voz do {Nome(id)} (Animação › 🧑‍🎨 Personagens)."; break; }
                                    if (VozPersonagem.Voz(id) == null) { aviso = $"⚠ O {Nome(id)} ainda não tem voz: mande uma amostra em Personagens, ou escolha outra voz para ele."; break; }
                                }
                                if (aviso == null && falas.Any(f => f.Voz == "personagem") && VozPersonagem.Ocupado) aviso = "⚠ Espere terminar: " + VozPersonagem.Estado;
                                var semAudio = falas.FindIndex(f => f.Voz == "arquivo" && (string.IsNullOrEmpty(f.Arquivo) || !File.Exists(f.Arquivo)));
                                if (aviso == null && semAudio >= 0) aviso = $"⚠ Falta escolher o áudio gravado da fala {semAudio + 1} ({Nome(falas[semAudio].Quem)}).";
                            }
                            if (aviso != null) { Enviar(new { tipo = "bqEstado", texto = aviso, rodando = false }); break; }
                            Directory.CreateDirectory(PastaBonequinhos);
                            var pedC = new Bonequinhos.Pedido
                            {
                                Falas = falas, Falante = falas[0].Quem, Texto = string.Join(" ", falas.Select(f => f.Texto)),
                                Cenario = Txt("cenario"), Deitado = Txt("formato") == "169", Vivo = Sim("vivo"), Velocidade = Num("velocidade", 0),
                                Tempo = Txt("tempo") ?? "", Expressao = m.TryGetProperty("expressao", out var gexc) && gexc.ValueKind == JsonValueKind.Number ? gexc.GetDouble() : 0.5,
                                Saida = NomeLivre(PastaBonequinhos, Txt("nome")), Em3D = Sim("em3d"), SemSelo = Sim("semSelo"), SemLegenda = Sim("semLegenda")
                            };
                            Bonequinhos.Iniciar(pedC, Config.Cod(), (arq, erro) => Na(() => { EnviarBqLista(); if (arq != null) Enviar(new { tipo = "bqPronto", nome = Path.GetFileName(arq) }); }));
                            Enviar(new { tipo = "bqEstado", texto = Bonequinhos.Estado, rodando = true });
                            break;
                        }
                        var texto = (Txt("texto") ?? "").Trim();
                        if (texto.Length > 3000) texto = texto[..3000];
                        var voz = Txt("voz") is "windows" or "personagem" ? Txt("voz") : "arquivo";
                        if (texto == "") { Enviar(new { tipo = "bqEstado", texto = "⚠ Escreva a fala.", rodando = false }); break; }
                        if (voz == "personagem" && !VozPersonagem.Pronto(VozPersonagem.Motor(Txt("falante")))) { Enviar(new { tipo = "bqEstado", texto = "⚠ Instale antes o motor de voz (Animação › 🧸 Bonequinhos).", rodando = false }); break; }
                        if (voz == "personagem" && VozPersonagem.Ocupado) { Enviar(new { tipo = "bqEstado", texto = "⚠ Espere terminar: " + VozPersonagem.Estado, rodando = false }); break; }
                        if (voz == "personagem" && VozPersonagem.Voz(Txt("falante")) == null) { Enviar(new { tipo = "bqEstado", texto = "⚠ Este personagem ainda não tem voz: mande uma amostra em Animação › 🧸 Bonequinhos.", rodando = false }); break; }
                        if (voz == "arquivo" && (bqAudio == null || !File.Exists(bqAudio))) { Enviar(new { tipo = "bqEstado", texto = "⚠ Escolha o áudio gravado (ou use a voz do Windows).", rodando = false }); break; }
                        Directory.CreateDirectory(PastaBonequinhos);
                        var presentes = new List<string>();
                        if (m.TryGetProperty("presentes", out var gpr) && gpr.ValueKind == JsonValueKind.Array)
                            foreach (var x in gpr.EnumerateArray().Take(6)) if (x.ValueKind == JsonValueKind.String) presentes.Add(x.GetString());
                        var gestos = new List<string>();
                        if (m.TryGetProperty("gestos", out var gge) && gge.ValueKind == JsonValueKind.Array)
                            foreach (var x in gge.EnumerateArray().Take(200)) gestos.Add(x.ValueKind == JsonValueKind.String ? x.GetString() : "");
                        var pedido = new Bonequinhos.Pedido
                        {
                            Gestos = gestos,
                            Falante = Txt("falante"), Cenario = Txt("cenario"), Acenar = Sim("acenar"), Deitado = Txt("formato") == "169", Vivo = Sim("vivo"), Texto = texto, Voz = voz, VozWindows = Txt("vozWindows"), Velocidade = Num("velocidade", 0),
                            Tempo = Txt("tempo") ?? "", Expressao = m.TryGetProperty("expressao", out var gex) && gex.ValueKind == JsonValueKind.Number ? gex.GetDouble() : 0.5,
                            Arquivo = bqAudio, Saida = NomeLivre(PastaBonequinhos, Txt("nome")), Presentes = presentes, Em3D = Sim("em3d"), SemSelo = Sim("semSelo"), SemLegenda = Sim("semLegenda")
                        };
                        Bonequinhos.Iniciar(pedido, Config.Cod(), (arq, erro) => Na(() => { EnviarBqLista(); if (arq != null) Enviar(new { tipo = "bqPronto", nome = Path.GetFileName(arq) }); }));
                        Enviar(new { tipo = "bqEstado", texto = Bonequinhos.Estado, rodando = true });
                        break;
                    }
                case "bqParar": Bonequinhos.Parar(); break;
                // 🗑 vídeos feitos: para a Lixeira do Windows (dá para recuperar de lá)
                case "bqApagar":
                    {
                        int nPc = 0; var falhas = new List<string>();
                        if (m.TryGetProperty("nomes", out var gn) && gn.ValueKind == JsonValueKind.Array)
                            foreach (var x in gn.EnumerateArray().Take(200))
                            {
                                var nome = x.ValueKind == JsonValueKind.String ? x.GetString() : null;
                                if (nome == null || !nome.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)) continue;
                                var f = NaPasta(nome, PastaBonequinhos);
                                if (f == null) continue;
                                try
                                {
                                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                                    nPc++; Registro.Info("bonequinhos para a Lixeira do Windows: " + nome);
                                }
                                catch (Exception ex) { falhas.Add(Path.GetFileNameWithoutExtension(nome)); Registro.Erro("apagar " + nome, ex); }
                            }
                        EnviarBqLista();
                        Enviar(new { tipo = "bqEstado", texto = "🗑 " + (nPc == 0 ? "nada para apagar" : $"{nPc} vídeo(s) foram para a Lixeira do Windows") + (falhas.Count > 0 ? " · não deu para apagar (em uso?): " + string.Join(", ", falhas) : ""), rodando = Bonequinhos.Rodando });
                        break;
                    }
                case "bqPasta": AbrirPasta(PastaBonequinhos); break;

                // ---------- 🎞 Edição (editor em camadas) ----------
                case "edIniciar":
                    Enviar(new { tipo = "edMidias", midias = Edicao.Todas().Select(EdInfo) });
                    Enviar(new { tipo = "edProjetos", projetos = Edicao.Projetos() });
                    Enviar(new { tipo = "edEstado", texto = Edicao.Estado ?? "", rodando = Edicao.Rodando });
                    EnviarEdFeitos();
                    break;
                case "edImportar":
                    {
                        using var od = new OpenFileDialog
                        {
                            Title = "Mídias para a edição (segure Ctrl para escolher várias)", Multiselect = true,
                            Filter = "Vídeos, imagens e áudios|" + string.Join(";", Edicao.ExtVideo.Concat(Edicao.ExtImagem).Concat(Edicao.ExtAudio).Select(x => "*" + x)) + "|Todos|*.*"
                        };
                        if (od.ShowDialog(this) != DialogResult.OK) break;
                        EdImportar(od.FileNames.ToList(), false);
                        break;
                    }
                case "edReimportar":
                    {
                        var md = Edicao.Achar(Txt("id"));
                        if (md != null && File.Exists(md.Caminho)) EdImportar(new List<string> { md.Caminho }, false);
                        break;
                    }
                // ✏ Editar: um vídeo pronto do Bonequinhos ou dos Cortes abre na Edição
                case "edAbrirVideo":
                    {
                        var pasta = Txt("de") switch { "bq" => PastaBonequinhos, "cortes" => PastaCortes, "edicao" => PastaEdicao, _ => PastaVideos };
                        var f = NaPasta(Txt("nome"), pasta);
                        if (f != null) EdImportar(new List<string> { f }, true);
                        break;
                    }
                case "edSalvar":
                    {
                        if (m.TryGetProperty("projeto", out var pj) && pj.ValueKind == JsonValueKind.Object) Edicao.Salvar(Txt("nome"), pj.GetRawText());
                        if (Sim("lista")) Enviar(new { tipo = "edProjetos", projetos = Edicao.Projetos() });
                        break;
                    }
                case "edAbrir":
                    {
                        var js = Edicao.Abrir(Txt("nome"));
                        Enviar(new { tipo = "edProjeto", nome = Txt("nome"), projeto = js });
                        break;
                    }
                case "edGerar":
                    {
                        if (Edicao.Rodando) break;
                        if (!m.TryGetProperty("projeto", out var pj) || pj.ValueKind != JsonValueKind.Object) break;
                        Edicao.Gerar(pj.GetRawText(), PastaEdicao, () => Na(EnviarEdFeitos));
                        break;
                    }
                // 📝 transcrever um trecho (o mesmo modelo de fala dos Cortes; nada sai do computador)
                case "edTranscrever":
                    {
                        var clipe = Txt("clipe");
                        if (!Cortes.TemModelo) { Enviar(new { tipo = "edTranscrito", clipe, erro = "Falta o modelo de fala: baixe uma vez na aba ✂ Cortes (botão abaixo da lista de vídeos)." }); break; }
                        if (Edicao.Transcrevendo) { Enviar(new { tipo = "edTranscrito", clipe, erro = "Já estou transcrevendo outro trecho: espere terminar." }); break; }
                        Edicao.Transcrever(Txt("midia"), D("de", 0), D("dur", 0),
                            pc => Na(() => Enviar(new { tipo = "edTranscrevendo", clipe, pc })),
                            (falas, erro) => Na(() => Enviar(new { tipo = "edTranscrito", clipe, erro, falas = falas?.Select(f => new { i = f.I, f = f.F, t = f.T }) })));
                        break;
                    }
                // 🎧 ouvir um trecho com os filtros de som das faixas
                case "edPreouvir":
                    {
                        if (!m.TryGetProperty("projeto", out var pj) || pj.ValueKind != JsonValueKind.Object) break;
                        Edicao.PreouvirSom(pj.GetRawText(), D("de", 0), D("dur", 15), (url, erro) => Na(() => Enviar(new { tipo = "edPreouvido", url, erro })));
                        break;
                    }
                case "edParar": Edicao.Parar(); break;
                case "edPasta": AbrirPasta(PastaEdicao); break;
                case "edMostrar":
                    {
                        var f = NaPasta(Txt("nome"), PastaEdicao);
                        if (f != null) System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + f + "\"");
                        break;
                    }
                case "bqInfantil":
                    {
                        // (23/12/2026) 🧸 Publicar no site: o vídeo vai pela nuvem para o Clara Mídias (YouTube "feito para crianças") e o Press
                        var f = NaPasta(Txt("nome"), PastaBonequinhos);
                        if (f == null) { Enviar(new { tipo = "bqInfantilFeito", erro = "o vídeo não está mais na pasta" }); break; }
                        if (!Paroquia.Conectado) { Enviar(new { tipo = "bqInfantilFeito", erro = "este computador não está ligado à nuvem da paróquia (aba ☁ Paróquia › Conectar)" }); break; }
                        _ = Paroquia.MandarInfantil(f, Txt("titulo"), Txt("descricao"), () => Na(() => { Enviar(new { tipo = "bqInfantilFeito", ok = Paroquia.UltimoOk, erro = Paroquia.UltimoErro }); EnviarBqLista(); }));
                        Enviar(new { tipo = "bqInfantilFeito", andando = true });
                        break;
                    }
                // (23/12/2026) 📰 Tirinhas do santo do dia
                case "tiLista": EnviarTi(); break;
                case "tiHistoria":
                    {
                        var h = Tirinhas.Banco().FirstOrDefault(x => x.Dia == Txt("dia"));
                        Enviar(new { tipo = "tiHistoria", dia = Txt("dia"), historia = h == null ? (object)null : Tirinhas.ParaTela(h), original = Tirinhas.DoPrograma().Any(x => x.Dia == Txt("dia")), editada = Tirinhas.Editada(Txt("dia") ?? ""),
                            personagens = Bonequinhos.Pacotes().Select(p => new { id = p.Id, nome = p.Nome, poses = Bonequinhos.Poses(p) }),
                            cenarios = Bonequinhos.Cenarios(true).Select(c => new { id = c.Id, nome = c.Nome }) });
                        break;
                    }
                case "tiSalvar":
                    try
                    {
                        var h = JsonSerializer.Deserialize<Tirinhas.Historia>(m.GetProperty("historia").GetRawText(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                        Tirinhas.Salvar(h); tiEstado = "💾 História guardada" + (Txt("data") != null ? "; desenhando…" : ".");
                        if (DateTime.TryParse(Txt("data"), out var dd)) { TiDesenhar(new[] { dd }); break; }
                    }
                    catch (Exception ex) { tiEstado = "⚠ " + ex.Message; }
                    EnviarTi();
                    break;
                case "tiOriginal": Tirinhas.VoltarAoOriginal(Txt("dia") ?? ""); tiEstado = "↩ Voltou ao texto que vem com o programa."; EnviarTi(); break;
                case "tiDesenhar":
                    {
                        var datas = Txt("data") is string ds && DateTime.TryParse(ds, out var d1) ? new[] { d1 }
                            : Enumerable.Range(0, 7).Select(i => DateTime.Today.AddDays(i)).Where(d => Tirinhas.Do(d) != null).ToArray();
                        TiDesenhar(datas);
                        break;
                    }
                case "tiAprovar":
                case "tiDesaprovar":
                    {
                        if (!DateTime.TryParse(Txt("data"), out var d)) break;
                        if (!Paroquia.Conectado) { tiEstado = "⚠ este computador não está ligado à nuvem da paróquia (aba ☁ Paróquia › Entrar)"; EnviarTi(); break; }
                        var aprovar = Txt("tipo") == "tiAprovar";
                        if (aprovar)
                        {
                            var h = Tirinhas.Do(d); var s = Tirinhas.Situacoes().GetValueOrDefault(d.ToString("yyyy-MM-dd"));
                            if (h == null || s == null || s.Desenho != Tirinhas.Assinatura(h, d) || !File.Exists(Tirinhas.ArqDesenho(d))) { tiEstado = "⚠ a história mudou depois do desenho: desenhe de novo e confira antes de aprovar"; EnviarTi(); break; }
                            string jpg;
                            try { jpg = Tirinhas.Jpg(d); } catch (Exception ex) { tiEstado = "⚠ " + ex.Message; EnviarTi(); break; }
                            tiEstado = "☁ Mandando a tirinha…"; EnviarTi();
                            _ = Paroquia.MandarTirinha(d, jpg, h.Santo, h.Titulo, Tirinhas.TextoAlt(h), () => Na(() =>
                            {
                                try { File.Delete(jpg); } catch { }
                                if (Paroquia.UltimoErro == "") Tirinhas.Mudar(d, x => { x.Aprovada = true; x.Enviada = DateTime.Now.ToString("dd/MM HH:mm"); });
                                tiEstado = Paroquia.UltimoErro != "" ? "⚠ " + Paroquia.UltimoErro : Paroquia.UltimoOk; EnviarTi();
                            }));
                        }
                        else
                        {
                            tiEstado = "☁ Tirando da nuvem…"; EnviarTi();
                            _ = Paroquia.TirarTirinha(d, () => Na(() =>
                            {
                                if (Paroquia.UltimoErro == "") Tirinhas.Mudar(d, x => { x.Aprovada = false; x.Enviada = ""; });
                                tiEstado = Paroquia.UltimoErro != "" ? "⚠ " + Paroquia.UltimoErro : Paroquia.UltimoOk; EnviarTi();
                            }));
                        }
                        break;
                    }
                case "tiPasta": AbrirPasta(Tirinhas.Pasta); break;
                case "bqInfantilEstados":
                    System.Threading.Tasks.Task.Run(async () =>
                    {
                        try
                        {
                            var est = await Paroquia.InfantilEstados();
                            var porNome = Paroquia.InfantilEnviados().ToDictionary(kv => kv.Key, kv => est.GetValueOrDefault(kv.Value) ?? "");
                            Na(() => Enviar(new { tipo = "bqInfantilEstados", estados = porNome }));
                        }
                        catch (Exception ex) { Registro.Info("🧸 estados: " + ex.Message); }
                    });
                    break;
                case "bqMostrar":
                    {
                        var f = NaPasta(Txt("nome"), PastaBonequinhos);
                        if (f != null) System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + f + "\"");
                        break;
                    }

                // ---------- ajustes ----------
                case "escolherBrasao":
                    {
                        using var od = new OpenFileDialog { Title = "Brasão ou logotipo (de preferência PNG com fundo transparente)", Filter = "Imagens|*.png;*.jpg;*.jpeg;*.webp|Todos|*.*" };
                        if (od.ShowDialog(this) != DialogResult.OK) break;
                        try
                        {
                            var dest = Path.Combine(Program.PastaConta, "brasao" + Path.GetExtension(od.FileName).ToLowerInvariant());   // (1.0.6) 👤 cada conta com o seu
                            File.Copy(od.FileName, dest, true); Cfg.Brasao = dest; Config.Salvar();
                        }
                        catch (Exception ex) { Registro.Erro("brasão", ex); }
                        EnviarInicio();
                        break;
                    }
                // ---------- 🖼 Imagens (editor de artes) ----------
                case "imgIniciar":
                    Enviar(new { tipo = "imgFotos", fotos = Imagens.Fotos().Select(f => new { id = f.Id, nome = f.Nome, url = f.Url }) });
                    Enviar(new { tipo = "imgProjetos", projetos = Imagens.Projetos() });
                    EnviarImgRecursos(); EnviarImgFeitas();
                    Enviar(new { tipo = "imgGeradorEstado", estado = Gerador.Estado(), tradutor = Tradutor.Info() });
                    break;
                case "imgGeradorEstado":
                    Enviar(new { tipo = "imgGeradorEstado", estado = Gerador.Estado(), tradutor = Tradutor.Info() });
                    break;
                case "imgGerarCancelar":
                    Gerador.Cancelar();
                    break;
                case "imgTradutorInstalar":
                    Tradutor.Instalar(() => Na(() => Enviar(new { tipo = "imgGeradorEstado", estado = Gerador.Estado(), tradutor = Tradutor.Info() })));
                    Enviar(new { tipo = "imgGeradorEstado", estado = Gerador.Estado(), tradutor = Tradutor.Info() });
                    break;
                case "imgGerar":
                    {
                        var pid = Txt("pid"); long sem = m.TryGetProperty("semente", out var vs) && vs.ValueKind == JsonValueKind.Number ? vs.GetInt64() : -1;
                        // 🌐 texto em português: traduz por trás (se o tradutor estiver instalado); senão vai o "prompt" do dicionário do JS
                        string pt = Txt("pt"), sufixo = Txt("sufixo"), prompt = Txt("prompt"), neg = Txt("negativo");
                        int larg = Num("largura", 1080), alt = Num("altura", 1080), passos = Num("passos", 25);
                        if (!string.IsNullOrWhiteSpace(pt) && Tradutor.Pronto)
                        {
                            Enviar(new { tipo = "imgGerando", pid, passo = 0, total = 0, texto = "🌐 traduzindo…" });
                            System.Threading.Tasks.Task.Run(() =>
                            {
                                var en = Tradutor.Traduzir(pt);
                                Na(() =>
                                {
                                    if (en != null) { prompt = string.IsNullOrWhiteSpace(sufixo) ? en : en + ", " + sufixo; Enviar(new { tipo = "imgTraduzido", pid, texto = en }); }
                                    ImgGerarAgora(pid, prompt, neg, larg, alt, sem, passos);
                                });
                            });
                        }
                        else ImgGerarAgora(pid, prompt, neg, larg, alt, sem, passos);
                    }
                    break;
                case "imgImportar":
                    {
                        using var od = new OpenFileDialog { Title = "Fotos e imagens para a arte (segure Ctrl para escolher várias)", Multiselect = true, Filter = "Imagens|" + string.Join(";", Imagens.Ext.Select(x => "*" + x)) + "|Todos|*.*" };
                        if (od.ShowDialog(this) != DialogResult.OK) break;
                        ImgImportar(od.FileNames.ToList(), Sim("por"));
                        break;
                    }
                case "imgRecurso":
                    {
                        // bonequinho ou brasão: só os da lista que o programa mandou (pelo número)
                        var l = ImgRecursos(); int i = Num("i", -1);
                        if (i >= 0 && i < l.Count) ImgImportar(new List<string> { l[i].caminho }, true);
                        break;
                    }
                case "imgEsquecer": Imagens.Esquecer(Txt("id")); Enviar(new { tipo = "imgFotos", fotos = Imagens.Fotos().Select(f => new { id = f.Id, nome = f.Nome, url = f.Url }) }); break;
                case "imgSalvar":
                    {
                        if (m.TryGetProperty("projeto", out var pj) && pj.ValueKind == JsonValueKind.Object) Imagens.Salvar(Txt("nome"), pj.GetRawText());
                        if (Sim("lista")) Enviar(new { tipo = "imgProjetos", projetos = Imagens.Projetos() });
                        break;
                    }
                case "imgAbrir": Enviar(new { tipo = "imgProjeto", nome = Txt("nome"), projeto = Imagens.Abrir(Txt("nome")) }); break;
                case "imgExportar":
                    {
                        try
                        {
                            var arq = Imagens.Exportar(PastaImagens, Txt("nome"), Txt("dados"));
                            Registro.Info("arte: " + Path.GetFileName(arq));
                            EnviarImgFeitas();
                            Enviar(new { tipo = "imgExportada", nome = Path.GetFileName(arq), pid = Txt("pid") });
                            if (Sim("edicao")) { Enviar(new { tipo = "imgParaEdicao" }); EdImportar(new List<string> { arq }, true); }
                        }
                        catch (Exception ex) { Registro.Erro("exportar arte", ex); Enviar(new { tipo = "imgExportada", erro = ex.Message, pid = Txt("pid") }); }
                        break;
                    }
                case "imgPasta": AbrirPasta(PastaImagens); break;
                case "imgMostrar":
                    {
                        var f = NaPasta(Txt("nome"), PastaImagens);
                        if (f != null) System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + f + "\"");
                        break;
                    }

                // ---------- 🤖 conector de IA ----------
                case "iaLigar":
                    {
                        Cfg.PermitirIA = Sim("on"); Config.Salvar();
                        try { if (Cfg.PermitirIA) LigarIA(); else ConectorIA.Desligar(); }
                        catch (Exception ex) { Registro.Erro("conector de IA", ex); Cfg.PermitirIA = false; Enviar(new { tipo = "iaEstado", ligado = false, erro = ex.Message }); break; }
                        Enviar(new { tipo = "iaEstado", ligado = ConectorIA.Ligado });
                        break;
                    }
                case "iaResposta":
                    ConectorIA.RespostaDaTela(Txt("pid"), System.Text.Json.Nodes.JsonNode.Parse(m.GetRawText()));
                    break;
                case "iaExtensao":
                    {
                        try
                        {
                            var arq = ConectorIA.GerarExtensao(Path.Combine(PastaVideos, "Extensão para o Claude"));
                            System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + arq + "\"");
                            Enviar(new { tipo = "iaEstado", ligado = ConectorIA.Ligado, extensao = arq });
                        }
                        catch (Exception ex) { Registro.Erro("extensão para o Claude", ex); Enviar(new { tipo = "iaEstado", ligado = ConectorIA.Ligado, erro = ex.Message }); }
                        break;
                    }
                case "transcreverSozinho": Cfg.TranscreverSozinho = Sim("on"); Config.Salvar(); break;

                // ---------- (1.0.1) ☁ Paróquia: compartilhar pela nuvem da paróquia (Google Drive) ----------
                case "parLista":
                    Enviar(Paroquia.Lista());
                    if (Paroquia.Lida == null && Paroquia.Conectado && !Paroquia.Ocupado) _ = Paroquia.Ler(() => Na(EnviarPar));
                    break;
                case "parLer": _ = Paroquia.Ler(() => Na(EnviarPar)); break;
                case "parArquivoCliente":
                case "parConectar":
                    {
                        if (Txt("tipo") == "parArquivoCliente")
                        {
                            using var od = new OpenFileDialog { Title = "Arquivo JSON do ID do cliente (Google Cloud)", Filter = "JSON|*.json" };
                            if (od.ShowDialog(this) != DialogResult.OK) break;
                            try { Paroquia.DefinirCliente(File.ReadAllText(od.FileName)); }
                            catch (Exception ex) { Enviar(new { tipo = "parMsg", erro = ex.Message }); break; }
                        }
                        Enviar(new { tipo = "parMsg", texto = Program.ContaPrincipal ? "Termine a entrada na conta da paróquia no navegador…" : "Termine a entrada na conta Google de " + Program.ContaNome + " no navegador…" });
                        _ = System.Threading.Tasks.Task.Run(async () =>
                        {
                            try { await Paroquia.Conectar(); Na(() => { Activate(); Enviar(new { tipo = "parMsg", texto = "Ligado " + (Program.ContaPrincipal ? "à " : "ao ") + Paroquia.NomeNuvem + "." }); EnviarPar(); _ = Paroquia.Ler(() => Na(EnviarPar)); }); }
                            catch (Exception ex) { Na(() => Enviar(new { tipo = "parMsg", erro = ex.Message })); }
                        });
                        break;
                    }
                case "parDesconectar": Paroquia.Desconectar(); EnviarPar(); break;
                case "parMandar":
                case "parBaixar":
                case "parTirar":
                    {
                        var t = Txt("item"); var id = Txt("id");
                        var partes = m.TryGetProperty("partes", out var pp) && pp.ValueKind == JsonValueKind.Array ? pp.EnumerateArray().Select(x => x.GetString() ?? "").ToArray() : new[] { "" };
                        if (!Paroquia.Tipos.Contains(t) || string.IsNullOrEmpty(id) || partes.Length == 0) break;
                        var tipoMsg = Txt("tipo");                   // (a mensagem some depois daqui: o fim roda mais tarde)
                        Action fim = () => Na(() =>
                        {
                            Enviar(new { tipo = "parMsg", texto = Paroquia.UltimoOk, erro = Paroquia.UltimoErro });
                            EnviarPar();
                            if (tipoMsg == "parBaixar") { EnviarPe(); EnviarBqLista(); EnviarCn(); EnviarImgFeitas(); EnviarCortesLista(); Enviar(new { tipo = "imgFotos", fotos = Imagens.Fotos().Select(f => new { id = f.Id, nome = f.Nome, url = f.Url }) }); Enviar(new { tipo = "imgProjetos", projetos = Imagens.Projetos() }); }
                        });
                        _ = tipoMsg == "parMandar" ? Paroquia.Mandar(t, id, partes, fim) : tipoMsg == "parBaixar" ? Paroquia.Baixar(t, id, partes, fim) : Paroquia.Tirar(t, id, partes, fim);
                        EnviarPar();
                        break;
                    }
                case "abrirLink":
                    {
                        var u = Txt("url");
                        if (u != null && (u.StartsWith("https://") || u == "mailto:contato.miguelangelus@gmail.com")) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(u) { UseShellExecute = true });
                        break;
                    }
            }
        }
    }
}
