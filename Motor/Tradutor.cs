// 🌐 Tradutor português → inglês para o 🎨 gerador de ilustrações (15/12/2026, pedido do Marcio): a pessoa descreve a cena
// em português e o Studio traduz por trás antes de passar ao Stable Diffusion (que só entende inglês direito).
// Tudo no próprio computador: CTranslate2 (MIT) + SentencePiece (Apache 2.0) num ambiente do uv, com o modelo pt→en do
// Argos Translate (baixado uma vez de argos-net.com, ~80 MB). Sem o tradutor instalado, o JS usa o dicionário antigo.
// Um glossário da Igreja entra antes (termos raros: turíbulo, casula…) e depois (consertos: "Advent crown" → "Advent wreath").
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using MiguelAngelusCast;

namespace MiguelAngelusStudio
{
    static class Tradutor
    {
        public static volatile bool Ocupado;
        public static string Estado = "";
        const string UrlModelo = "https://argos-net.com/v1/translate-pt_en-1_9.argosmodel";

        static string PastaMotor => Path.Combine(Program.PastaDados, "motor-voz");
        static string Env => Path.Combine(PastaMotor, "tradutor");
        static string PastaModelo => Path.Combine(PastaMotor, "tradutor-pt-en");
        static string Python => Path.Combine(Env, "Scripts", "python.exe");
        static string Script => Path.Combine(Program.Pasta, "montador", "traduzir.py");
        static string Uv => Componentes.Uv;
        public static bool Pronto => File.Exists(Python) && File.Exists(Script) && File.Exists(Path.Combine(Env, "pronto.txt"))
            && File.Exists(Path.Combine(PastaModelo, "model", "model.bin")) && File.Exists(Path.Combine(PastaModelo, "sentencepiece.model"));
        public static object Info() => new { pronto = Pronto, ocupado = Ocupado, estado = Estado };

        // ------------------------------------------------------------------ glossário
        // Testado em 15/12: trocar antes só os termos raros que o modelo não conhece (os comuns, como "coroinha" e "túnica",
        // ele traduz melhor sozinho; trocar antes bagunça a ordem: "boy altar of white alb"). Depois, consertos fixos.
        static readonly (string de, string para)[] Antes =
        {
            ("são josé operário", "Saint Joseph the Worker"), ("são josé", "Saint Joseph"), ("sagrado coração de jesus", "Sacred Heart of Jesus"),
            ("sagrado coração", "Sacred Heart"), ("santíssima trindade", "Holy Trinity"), ("via sacra", "Stations of the Cross"),
            ("ancilas", "altar girls"), ("ancila", "altar girl"), ("casula", "chasuble"), ("estola", "stole"), ("alva", "alb"),
            ("turíbulo", "thurible"), ("naveta", "incense boat"), ("patena", "paten"), ("custódia", "monstrance"), ("ostensório", "monstrance"),
            ("sacrário", "tabernacle"), ("círio pascal", "Paschal candle"), ("pia batismal", "baptismal font"), ("galhetas", "cruets"),
            ("sineta", "altar bell"), ("credência", "credence table"), ("andor", "religious float"), ("padres", "priests"), ("padre", "priest")
        };
        static readonly (string de, string para)[] Depois =
        {
            ("Advent crown", "Advent wreath"), ("crown of advent", "Advent wreath"), ("white dawn", "white alb"), ("monsters", "monstrances"),
            ("monster", "monstrance"), ("tavernacle", "tabernacle"), ("bell altar", "altar bell"), ("Magi kings", "three wise men"),
            ("turibule", "thurible"), ("ostentatory", "monstrance"), ("purples and a rose", "purple and one pink"), ("purple and a rose", "purple and one pink"),
            ("purples and one rose", "purple and one pink"), ("a rose candle", "a pink candle"), ("purples", "purple")
        };
        static (Regex rx, string para)[] Regras((string de, string para)[] l) => l.OrderByDescending(g => g.de.Length)
            .Select(g => (new Regex(@"(?<![\p{L}])" + Regex.Escape(g.de) + @"(?![\p{L}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), g.para)).ToArray();
        static readonly (Regex rx, string para)[] RegrasAntes = Regras(Antes), RegrasDepois = Regras(Depois);
        static string Aplicar((Regex rx, string para)[] l, string t) { foreach (var (rx, para) in l) t = rx.Replace(t, para); return t; }
        // ------------------------------------------------------------------ traduzir (processo Python que fica aberto)
        static Process proc; static readonly object trava = new();

        /// <summary>Traduz para o inglês; devolve null se o tradutor não estiver pronto ou falhar (quem chama usa o dicionário).</summary>
        public static string Traduzir(string pt)
        {
            if (string.IsNullOrWhiteSpace(pt) || !Pronto) return null;
            var t = Aplicar(RegrasAntes, pt.Replace('\n', ' ').Trim());
            lock (trava)
            {
                for (int tentativa = 0; tentativa < 2; tentativa++)
                {
                    try
                    {
                        if (proc == null || proc.HasExited) Abrir();
                        proc.StandardInput.WriteLine(JsonSerializer.Serialize(new { t }));
                        proc.StandardInput.Flush();
                        var resp = Ler(60000);
                        if (resp == null) throw new Exception("o tradutor não respondeu");
                        using var j = JsonDocument.Parse(resp);
                        if (j.RootElement.TryGetProperty("en", out var en)) { var s = en.GetString()?.Trim(); return string.IsNullOrEmpty(s) ? null : Aplicar(RegrasDepois, s); }
                        throw new Exception(j.RootElement.TryGetProperty("erro", out var e) ? e.GetString() : "resposta estranha");
                    }
                    catch (Exception ex) { Registro.Erro("tradutor", ex); Fechar(); }
                }
            }
            return null;
        }

        static void Abrir()
        {
            var (exeReal, ambiente) = VozPersonagem.PythonReal(Python);
            var psi = new ProcessStartInfo(exeReal)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, StandardInputEncoding = new UTF8Encoding(false)
            };
            psi.ArgumentList.Add("-I"); psi.ArgumentList.Add(Script); psi.ArgumentList.Add(PastaModelo);
            psi.Environment["PYTHONIOENCODING"] = "utf-8"; psi.Environment["PYTHONNOUSERSITE"] = "1";
            if (ambiente != null) psi.Environment["__PYVENV_LAUNCHER__"] = ambiente;
            proc = Process.Start(psi);
            proc.ErrorDataReceived += (_, e) => { };
            proc.BeginErrorReadLine();
            var ok = Ler(60000);
            if (ok == null || !ok.Contains("pronto")) throw new Exception("o tradutor não abriu");
        }

        static string Ler(int ms)
        {
            var t = proc.StandardOutput.ReadLineAsync();
            return t.Wait(ms) ? t.Result : null;
        }

        public static void Fechar() { try { if (proc != null && !proc.HasExited) proc.Kill(true); } catch { } proc = null; }

        // ------------------------------------------------------------------ instalar (uma vez, ~190 MB)
        public static void Instalar(Action fim)
        {
            if (Ocupado) return;
            Ocupado = true; Estado = "Instalando o tradutor…";
            Task.Run(async () =>
            {
                var tmp = Path.Combine(Path.GetTempPath(), "clara-tradutor");
                try
                {
                    var amb = new Dictionary<string, string>
                    {
                        ["UV_PYTHON_INSTALL_DIR"] = Path.Combine(PastaMotor, "python"),
                        ["UV_CACHE_DIR"] = Path.Combine(PastaMotor, "cache"),
                        ["UV_NO_CONFIG"] = "1"
                    };
                    // o Python 3.12 do motor de voz/montador já pode estar lá: usa a pasta real (cpython-3.12.N-…), sem reinstalar
                    // e sem passar pela junção "cpython-3.12-…" (o uv tenta recriá-la e o Windows recusa: os error 145 / 448)
                    var py = Python312();
                    if (py == null)
                    {
                        Estado = "Tradutor 1/4: baixando o Python…";
                        Rodar(Uv, "python install 3.12 --no-bin", 20 * 60000, amb);
                        py = Python312() ?? throw new Exception("o Python 3.12 não ficou instalado");
                    }
                    Estado = "Tradutor 2/4: criando o ambiente…";
                    Rodar(Uv, $"venv \"{Env}\" --python \"{py}\" --allow-existing", 5 * 60000, amb);
                    Estado = "Tradutor 3/4: baixando o CTranslate2 e o SentencePiece…";
                    Rodar(Uv, $"pip install --python \"{Python}\" ctranslate2 sentencepiece", 30 * 60000, amb);
                    Estado = "Tradutor 4/4: baixando o modelo português → inglês (~80 MB)…";
                    if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                    Directory.CreateDirectory(tmp);
                    var zip = Path.Combine(tmp, "pt_en.argosmodel");
                    using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) })
                    {
                        http.DefaultRequestHeaders.UserAgent.ParseAdd("ClaraStudio");
                        using var r = await http.GetAsync(UrlModelo, HttpCompletionOption.ResponseHeadersRead);
                        r.EnsureSuccessStatusCode();
                        await using var fs = File.Create(zip);
                        await r.Content.CopyToAsync(fs);
                    }
                    // extrai ao lado da pasta final (mesmo disco: Directory.Move não atravessa discos)
                    var ext = Path.Combine(PastaMotor, "tradutor-baixando");
                    if (Directory.Exists(ext)) Directory.Delete(ext, true);
                    ZipFile.ExtractToDirectory(zip, ext);
                    var raiz = Directory.GetFiles(ext, "sentencepiece.model", SearchOption.AllDirectories).Select(Path.GetDirectoryName).FirstOrDefault()
                        ?? throw new Exception("o pacote do modelo veio sem o sentencepiece.model");
                    if (!File.Exists(Path.Combine(raiz, "model", "model.bin"))) throw new Exception("o pacote do modelo veio sem o model.bin");
                    if (Directory.Exists(PastaModelo)) Directory.Delete(PastaModelo, true);
                    Directory.Move(raiz, PastaModelo);
                    try { Directory.Delete(ext, true); } catch { }
                    File.WriteAllText(Path.Combine(Env, "pronto.txt"), DateTime.Now.ToString("s"));
                    try { Directory.Delete(Path.Combine(PastaMotor, "cache"), true); } catch { }
                    Estado = Traduzir("teste do tradutor") != null ? "✅ Tradutor instalado." : "⚠ O tradutor instalou mas não respondeu ao teste.";
                }
                catch (Exception e) { Registro.Erro("instalar tradutor", e); Estado = "⚠ Tradutor: " + e.Message; }
                try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
                Ocupado = false;
                fim?.Invoke();
            });
        }

        // python.exe de uma pasta real cpython-3.12.N-windows-x86_64-none (não a junção sem o número)
        static string Python312()
        {
            var d = Path.Combine(PastaMotor, "python");
            if (!Directory.Exists(d)) return null;
            return Directory.GetDirectories(d, "cpython-3.12.*-windows-x86_64-none")
                .Where(x => (new DirectoryInfo(x).Attributes & FileAttributes.ReparsePoint) == 0)
                .Select(x => Path.Combine(x, "python.exe")).Where(File.Exists).OrderByDescending(x => x).FirstOrDefault();
        }

        static void Rodar(string exe, string args, int msMax, Dictionary<string, string> amb)
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            foreach (var kv in amb) psi.Environment[kv.Key] = kv.Value;
            using var p = Process.Start(psi);
            var erro = new StringBuilder();
            p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (erro) { erro.AppendLine(e.Data); if (erro.Length > 20000) erro.Remove(0, 10000); } };
            p.OutputDataReceived += (_, e) => { };
            p.BeginErrorReadLine(); p.BeginOutputReadLine();
            if (!p.WaitForExit(msMax)) { try { p.Kill(true); } catch { } throw new Exception("demorou demais"); }
            p.WaitForExit();
            if (p.ExitCode != 0)
            {
                string e; lock (erro) e = erro.ToString();
                Registro.Info($"{Path.GetFileName(exe)} {args}\n{e}");
                var ult = e.Split('\n').Select(x => x.Trim()).Where(x => x != "").LastOrDefault() ?? $"código {p.ExitCode}";
                throw new Exception(ult.Length > 300 ? ult[..300] : ult);
            }
        }
    }
}
