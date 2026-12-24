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
        // dados deste computador (ajustes, registro, modelo de fala): fora da pasta do programa
        public static readonly string PastaDados = Environment.GetEnvironmentVariable("STUDIO_DADOS") is string d && d != "" ? d   // só para testes
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClaraStudio");
        public static readonly string Versao = typeof(Program).Assembly.GetName().Version.ToString(3);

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
            Config.Carregar();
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
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Principal());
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
        public static void Carregar()
        {
            try { if (File.Exists(Arquivo)) Atual = JsonSerializer.Deserialize<Config>(File.ReadAllText(Arquivo)) ?? new Config(); }
            catch (Exception e) { Registro.Erro("ler ajustes", e); }
        }
        public static void Salvar()
        {
            try { File.WriteAllText(Arquivo, JsonSerializer.Serialize(Atual, js)); } catch (Exception e) { Registro.Erro("salvar ajustes", e); }
        }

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
}
