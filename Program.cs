using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using MiguelAngelusCast;
using MiguelAngelusCast.Motor;

namespace MiguelAngelusStudio
{
    static class Program
    {
        public static readonly string Pasta = AppDomain.CurrentDomain.BaseDirectory;
        // dados deste computador (ajustes, registro, modelo de fala): fora da pasta do programa.
        // (1.0.6) é também a pasta da conta principal e de tudo o que é EM COMUM entre as contas: componentes, personagens,
        // cenários, vozes, 3-D, coleções, motor de voz, registro, conector de IA e a nuvem da paróquia (☁ Paróquia, 📰 Tirinhas, 🧸 Infantil).
        public static readonly string PastaDados = Environment.GetEnvironmentVariable("STUDIO_DADOS") is string d && d != "" ? d   // só para testes
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClaraStudio");
        public static readonly string Versao = typeof(Program).Assembly.GetName().Version.ToString(3);

        // (1.0.6, pedido de 30/12/2026) 👤 contas separadas: Paróquia (a principal, na pasta de sempre), MiguelAngelus, Studio Martins…
        // Cada conta tem os SEUS projetos da 🎞 Edição, artes da 🖼 Imagens, Pasta do Studio e brasão; as outras ficam em contas\<id>\.
        public const string IdPrincipal = "principal";
        public static string ContaId { get; private set; } = IdPrincipal;
        public static bool ContaPrincipal => ContaId == IdPrincipal;
        public static string ContaNome => Contas.NomeDe(ContaId);
        public static string PastaConta => PastaDaConta(ContaId);
        public static string PastaDaConta(string id) => id == IdPrincipal ? PastaDados : Path.Combine(PastaDados, "contas", id);

        [STAThread]
        static int Main(string[] args)
        {
            // teste da leitura de roteiro (📄 Abrir roteiro): Studio.exe --texto-roteiro <arquivo> <saída.txt>
            if (args.Length == 3 && args[0] == "--texto-roteiro") { File.WriteAllText(args[2], TextoRoteiro.Ler(args[1]), new System.Text.UTF8Encoding(false)); return 0; }
            // 🤖 o app da IA abre o Studio assim: só repassa os pedidos (MCP) para o Studio aberto
            if (args.Length >= 1 && args[0] == "--mcp") return ConectorIA.Repassar();
            Directory.CreateDirectory(PastaDados);
            Registro.Iniciar("Clara Studio " + Versao);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Registro.Erro("não tratado", e.ExceptionObject as Exception);
            Application.ThreadException += (s, e) => Registro.Erro("tela", e.Exception);
            // 👤 qual conta: a pedida (--conta <id>, ao trocar na tela) ou a última usada
            string pedida = null;
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "--conta") pedida = args[i + 1];
            pedida ??= Config.UltimaConta();
            if (Contas.IdValido(pedida) && pedida != IdPrincipal && Contas.Lista().Any(c => c.Id == pedida)) ContaId = pedida;
            Directory.CreateDirectory(PastaConta);
            Config.Carregar();
            if (args.Length == 0 || pedida != null) Config.GuardarUltimaConta(ContaId);
            // teste do 3-D sem a tela, só numa cópia dos dados (STUDIO_DADOS)
            if (args.Length == 2 && args[0] == "--teste-3d" && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STUDIO_DADOS"))) return Teste3D.Rodar(args[1]);
            // teste da 🎞 Edição sem a tela (importa, monta e gera), só numa cópia dos dados (STUDIO_DADOS)
            if (args.Length == 2 && args[0] == "--teste-edicao" && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STUDIO_DADOS"))) return TesteEdicao(args[1]);
            // (23/12) teste das 📰 Tirinhas sem a tela: desenha a do dia (aaaa-mm-dd) e diz onde ficou, só numa cópia dos dados
            if (args.Length == 2 && args[0] == "--teste-tirinha" && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STUDIO_DADOS")))
            {
                try { Console.WriteLine(Tirinhas.Desenhar(DateTime.ParseExact(args[1], "yyyy-MM-dd", null))); return 0; }
                catch (Exception e) { Console.WriteLine("ERRO: " + e.Message); return 1; }
            }
            ModeloDoCast();
            // 👤 uma janela por conta: se a desta conta já está aberta, não abre outra
            using var tela = new System.Threading.Mutex(true, Contas.TravaTela(ContaId), out var primeira);
            if (!primeira)
            {
                MessageBox.Show("O Clara Studio desta conta (" + ContaNome + ") já está aberto.\n\nProcure a janela na barra de tarefas.", "Clara Studio", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }
            if (!ContaPrincipal) Registro.Info("👤 conta " + ContaNome + " (" + ContaId + ")");
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Principal());
            GC.KeepAlive(tela);
            return 0;
        }

        // { "arquivos": [caminhos], "projeto": { ... clipes com "midia": "0", "1"… (a posição em arquivos) } } → <json>.resultado.txt
        static int TesteEdicao(string arq)
        {
            var log = new System.Text.StringBuilder();
            try
            {
                var j = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(arq));
                var ids = j["arquivos"].AsArray().Select(a => Edicao.Importar(a.GetValue<string>())?.Id).ToList();
                var t0 = DateTime.Now;
                while (ids.Any(i => i != null && Edicao.Achar(i).Estado is string e && (e == "na fila" || e.StartsWith("preparando"))) && (DateTime.Now - t0).TotalMinutes < 20) System.Threading.Thread.Sleep(500);
                foreach (var i in ids) { var m = i == null ? null : Edicao.Achar(i); log.AppendLine(m == null ? "não importou" : $"{m.Nome}: {m.Tipo} {m.Dur:0.00}s {m.W}x{m.H} audio={m.TemAudio} estado='{m.Estado}' picos={m.Picos.Length} ({(DateTime.Now - t0).TotalSeconds:0}s)"); }
                var pj = j["projeto"];
                foreach (var c in pj["clipes"].AsArray()) if (c["midia"] != null) c["midia"] = ids[int.Parse(c["midia"].GetValue<string>())];
                // "transcrever": [posição da mídia, de, dur] → as falas viram clipes na faixa "tt"
                if (j["transcrever"] is System.Text.Json.Nodes.JsonArray tr)
                {
                    var t2 = DateTime.Now; System.Collections.Generic.List<Edicao.FalaEd> falas = null; string erro = null; bool ok = false;
                    Edicao.Transcrever(ids[tr[0].GetValue<int>()], tr[1].GetValue<double>(), tr[2].GetValue<double>(), null, (f, e) => { falas = f; erro = e; ok = true; });
                    while (!ok) System.Threading.Thread.Sleep(300);
                    log.AppendLine($"transcrição: {(erro ?? (falas.Count + " pedaços"))} ({(DateTime.Now - t2).TotalSeconds:0}s)");
                    foreach (var f in falas ?? new System.Collections.Generic.List<Edicao.FalaEd>()) { log.AppendLine($"  {f.I:0.00}-{f.F:0.00} {f.T}"); pj["clipes"].AsArray().Add(new System.Text.Json.Nodes.JsonObject { ["id"] = Guid.NewGuid().ToString("N")[..8], ["faixa"] = "tt", ["ini"] = f.I, ["dur"] = f.F - f.I, ["texto"] = f.T }); }
                }
                if (j["preouvir"] is System.Text.Json.Nodes.JsonArray po)
                {
                    bool ok2 = false; string url = null, erro2 = null;
                    Edicao.PreouvirSom(pj.ToJsonString(), po[0].GetValue<double>(), po[1].GetValue<double>(), (u, e) => { url = u; erro2 = e; ok2 = true; });
                    while (!ok2) System.Threading.Thread.Sleep(200);
                    log.AppendLine("preouvir: " + (erro2 ?? url));
                }
                var saida = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(arq)), "saida");
                var t1 = DateTime.Now; bool fim = false;
                Edicao.Gerar(pj.ToJsonString(), saida, () => fim = true);
                while (!fim) System.Threading.Thread.Sleep(300);
                log.AppendLine($"render: {Edicao.Estado} ({(DateTime.Now - t1).TotalSeconds:0.0}s)");
            }
            catch (Exception e) { log.AppendLine("ERRO " + e); }
            File.WriteAllText(arq + ".resultado.txt", log.ToString(), new System.Text.UTF8Encoding(false));
            return 0;
        }

        // o modelo de fala (~540 MB) já baixado pelo Cast neste computador: o Studio usa o mesmo arquivo (ligação no disco, sem ocupar de novo)
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateHardLink(string novo, string existente, IntPtr seg);
        static void ModeloDoCast()
        {
            try
            {
                if (Cortes.TemModelo) return;
                var doCast = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiguelAngelusCast", "modelos", Cortes.NomeModelo);
                if (!File.Exists(doCast)) return;
                Directory.CreateDirectory(Path.GetDirectoryName(Cortes.CaminhoModelo));
                if (!CreateHardLink(Cortes.CaminhoModelo, doCast, IntPtr.Zero)) File.Copy(doCast, Cortes.CaminhoModelo);
                Registro.Info("modelo de fala: usando o que o Cast já baixou");
            }
            catch (Exception e) { Registro.Erro("modelo de fala do Cast", e); }
        }
    }

    // ajustes deste computador
    sealed class Config
    {
        public string PastaTrabalho { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Clara Studio");
        public string Brasao { get; set; } = "";
        public bool TranscreverSozinho { get; set; }
        public bool PermitirIA { get; set; }               // 🤖 conector de IA (desligado de fábrica)
        public string Codificador { get; set; } = "";      // achado no primeiro uso (placa de vídeo ou OpenH264)
        public System.Collections.Generic.List<string> CenariosDesligados { get; set; } = new System.Collections.Generic.List<string>();   // Animação › Cenários

        public static Config Atual = new Config();
        static string Arquivo => Path.Combine(Program.PastaDados, "ajustes.json");
        static readonly JsonSerializerOptions js = new JsonSerializerOptions { WriteIndented = true };

        // (1.0.6) 👤 numa conta que não é a principal, a Pasta do Studio e o brasão são da conta (contas\<id>\ajustes.json);
        // o resto (codificador, IA, transcrever sozinho, cenários desligados) é do computador, igual para todas.
        sealed class DaConta { public string PastaTrabalho { get; set; } public string Brasao { get; set; } }
        static string ArquivoConta => Path.Combine(Program.PastaConta, "ajustes.json");
        static string pastaPrincipal, brasaoPrincipal;
        public static string PastaPadrao(string nomeConta) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            "Clara Studio - " + string.Concat((nomeConta ?? "").Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)).Trim(' ', '.'));

        public static void Carregar()
        {
            try { if (File.Exists(Arquivo)) Atual = JsonSerializer.Deserialize<Config>(File.ReadAllText(Arquivo)) ?? new Config(); }
            catch (Exception e) { Registro.Erro("ler ajustes", e); }
            if (Program.ContaPrincipal) return;
            pastaPrincipal = Atual.PastaTrabalho; brasaoPrincipal = Atual.Brasao;
            DaConta c = null;
            try { if (File.Exists(ArquivoConta)) c = JsonSerializer.Deserialize<DaConta>(File.ReadAllText(ArquivoConta)); }
            catch (Exception e) { Registro.Erro("ler ajustes da conta", e); }
            Atual.PastaTrabalho = string.IsNullOrWhiteSpace(c?.PastaTrabalho) ? PastaPadrao(Program.ContaNome) : c.PastaTrabalho;
            Atual.Brasao = c?.Brasao ?? "";
        }
        public static void Salvar()
        {
            try
            {
                if (Program.ContaPrincipal) { File.WriteAllText(Arquivo, JsonSerializer.Serialize(Atual, js)); return; }
                File.WriteAllText(ArquivoConta, JsonSerializer.Serialize(new DaConta { PastaTrabalho = Atual.PastaTrabalho, Brasao = Atual.Brasao }, js));
                // os ajustes do computador continuam com a pasta e o brasão da principal
                var copia = JsonSerializer.Deserialize<Config>(JsonSerializer.Serialize(Atual, js));
                copia.PastaTrabalho = pastaPrincipal; copia.Brasao = brasaoPrincipal;
                File.WriteAllText(Arquivo, JsonSerializer.Serialize(copia, js));
            }
            catch (Exception e) { Registro.Erro("salvar ajustes", e); }
        }

        // a última conta aberta (o ícone do Studio abre nela)
        static string ArqUltima => Path.Combine(Program.PastaDados, "conta-atual.txt");
        public static string UltimaConta() { try { return File.Exists(ArqUltima) ? File.ReadAllText(ArqUltima).Trim() : null; } catch { return null; } }
        public static void GuardarUltimaConta(string id) { try { File.WriteAllText(ArqUltima, id); } catch { } }

        // o codificador de vídeo: a placa (NVIDIA, Intel, AMD) se funcionar, senão o OpenH264 (no processador). Testa uma vez e guarda.
        static readonly string[] Ordem = { "h264_nvenc", "h264_qsv", "h264_amf", "libopenh264" };
        static bool retestou;
        public static string Cod()
        {
            // (12/12/2026) placa de vídeo nova depois do primeiro teste: se tinha ficado no OpenH264 (processador), testa de novo uma vez
            if (Atual.Codificador == "libopenh264" && !retestou) { retestou = true; Atual.Codificador = ""; }
            if (!string.IsNullOrEmpty(Atual.Codificador)) return Atual.Codificador;
            if (!Componentes.Tem("ffmpeg")) return "libopenh264";   // (1.0.0) ainda sem o FFmpeg: testa quando ele chegar
            foreach (var c in Ordem)
            {
                try
                {
                    using var p = new Process { StartInfo = new ProcessStartInfo(Transmissor.Ffmpeg, $"-hide_banner -loglevel error -f lavfi -i color=c=black:s=640x360:d=0.3 {Transmissor.ArgsVideo(c, 2000)} -f null -") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true } };
                    p.Start(); p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(15000)) { try { p.Kill(); } catch { } continue; }
                    if (p.ExitCode == 0) { Atual.Codificador = c; Salvar(); Registro.Info("codificador de vídeo: " + c); return c; }
                }
                catch (Exception e) { Registro.Erro("testar codificador " + c, e); }
            }
            return "libopenh264";
        }
        public static Task<string> CodificadorAoFundo() => Task.Run(Cod);
    }

    // (1.0.6) 👤 contas: a lista fica em contas.json, na pasta da principal (o mesmo jeito do Clara Mídias 1.1.0)
    sealed class Conta
    {
        public string Id { get; set; } = "";
        public string Nome { get; set; } = "";
        public DateTime Criada { get; set; } = DateTime.Now;
    }
    // erro com texto para a pessoa ler
    sealed class AvisoConta : Exception { public AvisoConta(string m) : base(m) { } }

    static class Contas
    {
        static string Arq => Path.Combine(Program.PastaDados, "contas.json");
        static readonly JsonSerializerOptions js = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
        static readonly string Base = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Program.PastaDados.ToLowerInvariant())))[..12];
        public static string TravaTela(string id) => @"Local\ClaraStudio-" + Base + "-tela-" + id;
        public static bool Aberta(string id) { if (System.Threading.Mutex.TryOpenExisting(TravaTela(id), out var m)) { m.Dispose(); return true; } return false; }

        public static bool IdValido(string id) => !string.IsNullOrEmpty(id) && id.Length <= 40 && id.All(ch => ch is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');

        // a principal vem sempre primeiro (o nome pode ser trocado; o padrão é "Paróquia")
        public static System.Collections.Generic.List<Conta> Lista()
        {
            System.Collections.Generic.List<Conta> l = null;
            try { if (File.Exists(Arq)) l = JsonSerializer.Deserialize<System.Collections.Generic.List<Conta>>(File.ReadAllText(Arq), js); } catch { }
            l ??= new System.Collections.Generic.List<Conta>();
            l = l.Where(c => c != null && IdValido(c.Id)).GroupBy(c => c.Id).Select(g => g.First()).ToList();
            var p = l.FirstOrDefault(c => c.Id == Program.IdPrincipal);
            if (p == null) { p = new Conta { Id = Program.IdPrincipal, Nome = "Paróquia" }; l.Insert(0, p); }
            else { l.Remove(p); l.Insert(0, p); }
            if (string.IsNullOrWhiteSpace(p.Nome)) p.Nome = "Paróquia";
            return l;
        }
        static void Guardar(System.Collections.Generic.List<Conta> l)
        {
            Directory.CreateDirectory(Program.PastaDados);
            File.WriteAllText(Arq + ".novo", JsonSerializer.Serialize(l, js)); File.Move(Arq + ".novo", Arq, true);
        }
        public static string NomeDe(string id) => Lista().FirstOrDefault(c => c.Id == id)?.Nome ?? id;

        static string Limpo(string nome)
        {
            nome = (nome ?? "").Replace("<", "").Replace(">", "").Trim();
            if (nome.Length == 0) throw new AvisoConta("escreva o nome da conta");
            if (nome.Length > 40) nome = nome[..40].Trim();
            return nome;
        }

        public static Conta Criar(string nome)
        {
            nome = Limpo(nome);
            var l = Lista();
            if (l.Any(c => string.Equals(c.Nome, nome, StringComparison.CurrentCultureIgnoreCase))) throw new AvisoConta("já existe uma conta com esse nome");
            if (l.Count >= 8) throw new AvisoConta("o Clara Studio aceita até 8 contas");
            var semAc = new string(nome.Normalize(System.Text.NormalizationForm.FormD).Where(ch => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray()).ToLowerInvariant();
            var id = new string(semAc.Select(ch => ch is >= 'a' and <= 'z' or >= '0' and <= '9' ? ch : '-').ToArray()).Trim('-');
            while (id.Contains("--")) id = id.Replace("--", "-");
            if (id.Length > 24) id = id[..24].Trim('-');
            if (id == "" || id == Program.IdPrincipal) id = "conta";
            var b = id; for (int n = 2; l.Any(c => c.Id == id) || Directory.Exists(Program.PastaDaConta(id)); n++) id = b + "-" + n;
            var c = new Conta { Id = id, Nome = nome };
            l.Add(c); Guardar(l);
            Directory.CreateDirectory(Program.PastaDaConta(id));
            Registro.Info("👤 conta nova: " + nome + " (" + id + ")");
            return c;
        }

        public static void Renomear(string id, string nome)
        {
            nome = Limpo(nome);
            var l = Lista();
            var c = l.FirstOrDefault(x => x.Id == id) ?? throw new AvisoConta("conta não encontrada");
            if (l.Any(x => x.Id != id && string.Equals(x.Nome, nome, StringComparison.CurrentCultureIgnoreCase))) throw new AvisoConta("já existe uma conta com esse nome");
            c.Nome = nome; Guardar(l);
        }

        // tira da lista e manda a pasta da conta (projetos e artes) para a Lixeira do Windows; a Pasta do Studio dela fica onde está
        public static void Tirar(string id)
        {
            if (id == Program.IdPrincipal) throw new AvisoConta("a conta principal não pode ser tirada");
            if (id == Program.ContaId) throw new AvisoConta("troque para outra conta antes de tirar esta");
            if (Aberta(id)) throw new AvisoConta("esta conta está aberta em outra janela do Clara Studio — feche lá primeiro");
            var l = Lista();
            var c = l.FirstOrDefault(x => x.Id == id) ?? throw new AvisoConta("conta não encontrada");
            l.Remove(c); Guardar(l);
            var pasta = Program.PastaDaConta(id);
            if (Directory.Exists(pasta))
                try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(pasta, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); }
                catch (Exception e) { Registro.Erro("mandar a pasta da conta para a Lixeira", e); }
            if (Config.UltimaConta() == id) Config.GuardarUltimaConta(Program.ContaId);
            Registro.Info("👤 conta tirada: " + c.Nome + " (" + id + "; pasta na Lixeira)");
        }
    }
}
