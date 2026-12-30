// 🎞 Edição (pedido do Marcio em 14/12/2026): editor de vídeo em camadas — mídias, timeline com faixas, prévia e render.
// Fase 1: importar (com cópia leve para a prévia), cortar/mover/aparar na timeline, posição/tamanho/giro/recorte/opacidade/volume
// por clipe e gerar o MP4 pelo FFmpeg com o codificador da placa de vídeo (Config.Cod: NVENC → QSV → AMF → OpenH264).
//
//   <dados>\edicao\midias.json            a biblioteca (cada arquivo importado, com a cópia leve)
//   <dados>\edicao\proxies\<id>.mp4|png|m4a + <id>.jpg (miniatura)   servidos em https://edicao.local/proxies/
//   <dados>\edicao\projetos\<nome>.json   os projetos (salvos sozinhos a cada mudança)
//   Vídeos\Clara Studio\Edição\<nome>.mp4  o vídeo pronto
// Tudo feito aqui (nada copiado de OBS/Shotcut/Kdenlive/Blender, que são GPL).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MiguelAngelusCast;
using MiguelAngelusCast.Motor;

namespace MiguelAngelusStudio
{
    static class Edicao
    {
        public static string Pasta => Path.Combine(Program.PastaConta, "edicao")   /* (1.0.6) 👤 de cada conta */;
        public static string PastaProxies => Path.Combine(Pasta, "proxies");
        public static string PastaProjetos => Path.Combine(Pasta, "projetos");
        static string ArqMidias => Path.Combine(Pasta, "midias.json");
        static readonly CultureInfo CI = CultureInfo.InvariantCulture;

        public static readonly string[] ExtVideo = { ".mp4", ".mov", ".mkv", ".webm", ".m4v", ".avi", ".ts", ".3gp", ".flv", ".wmv", ".mts" };
        public static readonly string[] ExtImagem = { ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif" };
        public static readonly string[] ExtAudio = { ".mp3", ".wav", ".m4a", ".aac", ".ogg", ".opus", ".flac", ".wma" };

        public class Midia
        {
            public string Id { get; set; } = "";
            public string Caminho { get; set; } = "";
            public string Nome { get; set; } = "";
            public string Tipo { get; set; } = "";       // video | imagem | audio
            public double Dur { get; set; }
            public int W { get; set; }
            public int H { get; set; }
            public bool TemAudio { get; set; }
            public string Proxy { get; set; } = "";      // nome do arquivo em proxies
            public string Miniatura { get; set; } = "";
            public string Picos { get; set; } = "";      // forma de onda: 50 valores por segundo (0–255), em base64
            public string Estado { get; set; } = "";     // "" = pronta; "preparando 40%"; "erro: …"
        }

        static readonly object trava = new object();
        static List<Midia> midias;
        public static event Action<Midia> Mudou;

        static List<Midia> Lista()
        {
            if (midias != null) return midias;
            try { midias = File.Exists(ArqMidias) ? JsonSerializer.Deserialize<List<Midia>>(File.ReadAllText(ArqMidias)) ?? new List<Midia>() : new List<Midia>(); }
            catch (Exception e) { Registro.Erro("edição: ler midias.json", e); midias = new List<Midia>(); }
            // as que ficaram pela metade (o programa fechou preparando) começam de novo
            foreach (var m in midias.Where(x => x.Estado.StartsWith("preparando") || x.Estado == "na fila")) { m.Estado = "na fila"; Fila(m); }
            return midias;
        }
        static void Gravar()
        {
            try { Directory.CreateDirectory(Pasta); lock (trava) File.WriteAllText(ArqMidias, JsonSerializer.Serialize(Lista())); }
            catch (Exception e) { Registro.Erro("edição: gravar midias.json", e); }
        }
        public static List<Midia> Todas() { lock (trava) return Lista().ToList(); }
        public static Midia Achar(string id) { lock (trava) return Lista().FirstOrDefault(m => m.Id == id); }

        static string IdDe(string caminho)
        {
            var fi = new FileInfo(caminho);
            var b = SHA1.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(caminho).ToLowerInvariant() + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks));
            return Convert.ToHexString(b)[..16].ToLowerInvariant();
        }

        // importar: entra na biblioteca na hora e a cópia leve é feita em segundo plano (uma de cada vez)
        public static Midia Importar(string caminho)
        {
            if (!File.Exists(caminho)) return null;
            var ext = Path.GetExtension(caminho).ToLowerInvariant();
            string tipo = ExtVideo.Contains(ext) ? "video" : ExtImagem.Contains(ext) ? "imagem" : ExtAudio.Contains(ext) ? "audio" : null;
            if (tipo == null) return null;
            var id = IdDe(caminho);
            Midia m;
            lock (trava)
            {
                m = Lista().FirstOrDefault(x => x.Id == id);
                if (m != null && (m.Estado == "" || m.Estado.StartsWith("preparando") || m.Estado == "na fila")) return m;
                if (m == null) { m = new Midia { Id = id }; Lista().Add(m); }
                m.Caminho = Path.GetFullPath(caminho); m.Nome = Path.GetFileName(caminho); m.Tipo = tipo; m.Estado = "na fila";
            }
            Gravar(); Mudou?.Invoke(m);
            Fila(m);
            return m;
        }

        static readonly Queue<Midia> fila = new Queue<Midia>();
        static bool trabalhando;
        static void Fila(Midia m)
        {
            lock (fila) { fila.Enqueue(m); if (trabalhando) return; trabalhando = true; }
            Task.Run(() =>
            {
                while (true)
                {
                    Midia x;
                    lock (fila) { if (fila.Count == 0) { trabalhando = false; return; } x = fila.Dequeue(); }
                    try { Preparar(x); x.Estado = ""; }
                    catch (Exception e) { Registro.Erro("edição: preparar " + x.Nome, e); x.Estado = "erro: " + (e.Message.Length > 160 ? e.Message[..160] : e.Message); }
                    Gravar(); Mudou?.Invoke(x);
                }
            });
        }

        static readonly Regex reDur = new Regex(@"Duration: (\d+):(\d+):(\d+(?:\.\d+)?)"), reTam = new Regex(@"Stream #[^\n]*Video:[^\n]*?, (\d{2,5})x(\d{2,5})"), reTempo = new Regex(@"time=(\d+):(\d+):(\d+(?:\.\d+)?)");
        static double Segs(Match t) => int.Parse(t.Groups[1].Value) * 3600 + int.Parse(t.Groups[2].Value) * 60 + double.Parse(t.Groups[3].Value, CI);

        // o que o FFmpeg diz do arquivo (o Studio não tem o ffprobe): duração, tamanho do quadro, se tem som
        static (double dur, int w, int h, bool audio, bool video) Sondar(string arq)
        {
            var e = Ff($"-hide_banner -i \"{arq}\"", 30000, null, true);
            var d = reDur.Match(e); var t = reTam.Match(e);
            return (d.Success ? Segs(d) : 0, t.Success ? int.Parse(t.Groups[1].Value) : 0, t.Success ? int.Parse(t.Groups[2].Value) : 0,
                    Regex.IsMatch(e, @"Stream #[^\n]*Audio:"), t.Success && !Regex.IsMatch(e, @"Video:[^\n]*\(attached pic\)"));
        }

        static void Preparar(Midia m)
        {
            Directory.CreateDirectory(PastaProxies);
            if (!File.Exists(m.Caminho)) throw new Exception("o arquivo não existe mais");
            var s = Sondar(m.Caminho);
            if (m.Tipo == "audio" || (m.Tipo == "video" && !s.video && s.audio)) m.Tipo = "audio";
            m.TemAudio = s.audio; m.Dur = Math.Round(s.dur, 3);
            void Pct(double seg) { int p = (int)Math.Clamp(seg / Math.Max(0.1, m.Dur) * 100, 0, 99); var est = $"preparando {p}%"; if (est != m.Estado && p % 5 == 0) { m.Estado = est; Mudou?.Invoke(m); } }
            m.Estado = "preparando 0%"; Mudou?.Invoke(m);
            if (m.Tipo == "video")
            {
                // a cópia leve da prévia: 540 de altura, um quadro-chave a cada meio segundo (a agulha anda solta), pela placa de vídeo
                var px = Path.Combine(PastaProxies, m.Id + ".mp4");
                var cod = Config.Cod();
                var cv = cod == "libopenh264" ? "-c:v libopenh264 -b:v 1800k" : Transmissor.ArgsVideo(cod, 2500);
                Ff($"-hide_banner -y -hwaccel auto -i \"{m.Caminho}\" -map 0:v:0 -map 0:a:0? -vf \"scale=-2:'2*trunc(min(540,ih)/2)',fps=30,format=yuv420p\" {cv} -g 15 -bf 0 -af aformat=sample_fmts=s16 -c:a aac -b:a 128k -ac 2 -ar 48000 -movflags +faststart \"{px}\"", 6 * 3600 * 1000, Pct);
                var sp = Sondar(px); m.W = sp.w; m.H = sp.h; m.Proxy = Path.GetFileName(px);
                Ff($"-hide_banner -y -ss {Math.Min(1, m.Dur / 2).ToString("0.###", CI)} -i \"{px}\" -frames:v 1 -vf scale=-2:120 \"{Path.Combine(PastaProxies, m.Id + ".jpg")}\"", 60000, null);
                m.Miniatura = m.Id + ".jpg";
            }
            else if (m.Tipo == "imagem")
            {
                var px = Path.Combine(PastaProxies, m.Id + ".png");
                Ff($"-hide_banner -y -i \"{m.Caminho}\" -frames:v 1 -vf \"scale=w='min(2160,iw)':h='min(2160,ih)':force_original_aspect_ratio=decrease,format=rgba\" \"{px}\"", 120000, null);
                var sp = Sondar(px); m.W = sp.w; m.H = sp.h; m.Proxy = Path.GetFileName(px); m.Dur = 0; m.TemAudio = false;
                Ff($"-hide_banner -y -i \"{px}\" -frames:v 1 -vf scale=-2:120 \"{Path.Combine(PastaProxies, m.Id + ".jpg")}\"", 60000, null);
                m.Miniatura = m.Id + ".jpg";
            }
            else
            {
                var px = Path.Combine(PastaProxies, m.Id + ".m4a");
                Ff($"-hide_banner -y -i \"{m.Caminho}\" -vn -af aformat=sample_fmts=s16 -c:a aac -b:a 160k -ac 2 -ar 48000 \"{px}\"", 3 * 3600 * 1000, Pct);
                m.Proxy = Path.GetFileName(px); m.Miniatura = ""; m.W = m.H = 0;
            }
            if (m.TemAudio) m.Picos = Picos(Path.Combine(PastaProxies, m.Proxy));
        }

        // forma de onda: o maior valor a cada 1/50 s
        static string Picos(string arq)
        {
            var psi = new ProcessStartInfo(Transmissor.Ffmpeg, $"-hide_banner -loglevel error -i \"{arq}\" -vn -ac 1 -ar 8000 -f s16le -") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using var p = Process.Start(psi);
            p.ErrorDataReceived += (_, __) => { }; p.BeginErrorReadLine();
            var saida = new List<byte>(); var buf = new byte[320]; var st = p.StandardOutput.BaseStream;
            while (true)
            {
                int n = 0; while (n < buf.Length) { int r = st.Read(buf, n, buf.Length - n); if (r <= 0) break; n += r; }
                if (n < 2) break;
                int mx = 0; for (int i = 0; i + 1 < n; i += 2) { int v = Math.Abs((int)BitConverter.ToInt16(buf, i)); if (v > mx) mx = v; }
                saida.Add((byte)Math.Min(255, Math.Sqrt(mx / 32768.0) * 255));
                if (n < buf.Length) break;
            }
            p.WaitForExit(30000);
            return Convert.ToBase64String(saida.ToArray());
        }

        // roda o FFmpeg; devolve o que ele escreveu no stderr. progresso(segundos) pela linha "time=".
        static string Ff(string args, int msMax, Action<double> progresso, bool aceitaErro = false, CancellationToken ct = default, Action<Process> comecou = null, string pasta = null)
        {
            var psi = new ProcessStartInfo(Transmissor.Ffmpeg, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true, StandardErrorEncoding = Encoding.UTF8 };
            if (pasta != null) psi.WorkingDirectory = pasta;
            using var p = Process.Start(psi);
            comecou?.Invoke(p);
            var sb = new StringBuilder();
            p.OutputDataReceived += (_, __) => { };
            p.ErrorDataReceived += (_, e) =>
            {
                if (e.Data == null) return;
                lock (sb) { sb.AppendLine(e.Data); if (sb.Length > 200000) sb.Remove(0, 100000); }
                if (progresso != null) { var t = reTempo.Match(e.Data); if (t.Success) try { progresso(Segs(t)); } catch { } }
            };
            p.BeginErrorReadLine(); p.BeginOutputReadLine();
            var t0 = DateTime.Now;
            while (!p.WaitForExit(300))
            {
                if (ct.IsCancellationRequested || (DateTime.Now - t0).TotalMilliseconds > msMax)
                {
                    try { p.Kill(true); } catch { }
                    ct.ThrowIfCancellationRequested();
                    throw new Exception("demorou demais");
                }
            }
            p.WaitForExit();
            string txt; lock (sb) txt = sb.ToString();
            if (p.ExitCode != 0 && !aceitaErro)
            {
                Registro.Info("ffmpeg " + args + "\n" + (txt.Length > 6000 ? txt[^6000..] : txt));
                var ult = txt.Split('\n').Select(x => x.Trim()).Where(x => x != "").LastOrDefault() ?? "código " + p.ExitCode;
                throw new Exception(ult.Length > 200 ? ult[..200] : ult);
            }
            return txt;
        }

        // ------------------------------------------------------------------ projetos
        public static string NomeSeguro(string n)
        {
            n = (n ?? "").Trim();
            foreach (var c in Path.GetInvalidFileNameChars()) n = n.Replace(c, ' ');
            n = Regex.Replace(n, @"\s+", " ").Trim().TrimEnd('.');
            return n.Length > 80 ? n[..80] : n;
        }
        public static List<object> Projetos()
        {
            try
            {
                if (!Directory.Exists(PastaProjetos)) return new List<object>();
                return Directory.GetFiles(PastaProjetos, "*.json").OrderByDescending(File.GetLastWriteTime)
                    .Select(f => (object)new { nome = Path.GetFileNameWithoutExtension(f), quando = File.GetLastWriteTime(f).ToString("dd/MM HH:mm") }).ToList();
            }
            catch { return new List<object>(); }
        }
        public static void Salvar(string nome, string json)
        {
            nome = NomeSeguro(nome); if (nome == "") return;
            Directory.CreateDirectory(PastaProjetos);
            File.WriteAllText(Path.Combine(PastaProjetos, nome + ".json"), json, new UTF8Encoding(false));
        }
        public static string Abrir(string nome)
        {
            nome = NomeSeguro(nome); var f = Path.Combine(PastaProjetos, nome + ".json");
            return File.Exists(f) ? File.ReadAllText(f) : null;
        }

        // ------------------------------------------------------------------ o vídeo pronto
        public static volatile string Estado = "";
        public static volatile bool Rodando;
        public static string UltimoFeito;
        static CancellationTokenSource cts;
        public static void Parar() { try { cts?.Cancel(); } catch { } }

        // ---------------------------------------------------------------- 🔤 legendas e textos (14/12)
        // faixa { tipo "t", oculta, estilo { fonte, negrito, tam (px numa tela de 1080), cor, contorno, borda, sombra,
        //   caixa, corCaixa, opCaixa, maiusc, x, y (centro, 0–1), largura (0–1) } }; clipe { faixa, ini, dur, texto }.
        // A prévia (edPintarTextos em edicao.js) desenha com as mesmas contas.
        static string CorAss(string hex, double opac = 1)
        {
            hex = (hex ?? "").TrimStart('#'); if (hex.Length != 6) hex = "FFFFFF";
            int a = (int)Math.Round((1 - Math.Clamp(opac, 0, 1)) * 255);
            return $"&H{a:X2}{hex.Substring(4, 2)}{hex.Substring(2, 2)}{hex.Substring(0, 2)}".ToUpperInvariant();
        }
        static string TempoAss(double s) { var t = TimeSpan.FromSeconds(Math.Max(0, s)); return $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}.{t.Milliseconds / 10:00}"; }
        public const double FatorFonteAss = 1.25;   // o "tamanho" do .ass conta a altura da linha; na tela (CSS) é a altura da letra
        static string Legendas(List<JsonNode> faixas, List<JsonNode> clipes, int W, int H)
        {
            var estilos = new StringBuilder(); var ev = new StringBuilder(); double k = Math.Min(W, H) / 1080.0; int n = 0;
            // a de cima na lista fica por cima: desenha de baixo para cima (camada maior = por cima)
            var lista = faixas.Where(f => S(f, "tipo") == "t" && !B(f, "oculta")).ToList();
            for (int fi = lista.Count - 1; fi >= 0; fi--)
            {
                var f = lista[fi]; var e = f["estilo"]; var nome = "T" + n;
                double tam = Math.Clamp(N(e, "tam", 64), 10, 400) * k, borda = Math.Clamp(N(e, "borda", 5), 0, 40) * k, sombra = Math.Clamp(N(e, "sombra", 2), 0, 30) * k;
                bool caixa = B(e, "caixa"), maiusc = B(e, "maiusc");
                double larg = Math.Clamp(N(e, "largura", .86), .2, 1), mg = W * (1 - larg) / 2;
                var fonte = (S(e, "fonte") ?? "Segoe UI").Replace(",", " ");
                string prim = CorAss(S(e, "cor") ?? "#FFFFFF"), cont = caixa ? CorAss(S(e, "corCaixa") ?? "#000000", N(e, "opCaixa", .6)) : CorAss(S(e, "contorno") ?? "#000000");
                string fundo = caixa ? cont : CorAss("#000000", 0.55);
                double contorno = caixa ? tam * 0.28 : borda;
                estilos.Append(FormattableString.Invariant($"Style: {nome},{fonte},{tam * FatorFonteAss:0.#},{prim},{prim},{cont},{fundo},{((e?["negrito"] == null || B(e, "negrito")) ? -1 : 0)},0,0,0,100,100,0,0,{(caixa ? 3 : 1)},{contorno:0.#},{(caixa ? 0 : sombra):0.#},5,{mg:0},{mg:0},0,1\n"));
                double x = Math.Clamp(N(e, "x", .5), 0, 1) * W, y = Math.Clamp(N(e, "y", .8), 0, 1) * H;
                foreach (var c in clipes.Where(c => S(c, "faixa") == S(f, "id")).OrderBy(c => N(c, "ini", 0)))
                {
                    var txt = (S(c, "texto") ?? "").Trim(); if (txt == "") continue;
                    if (maiusc) txt = txt.ToUpper(new CultureInfo("pt-BR"));
                    txt = txt.Replace("\\", "/").Replace("{", "(").Replace("}", ")").Replace("\r", "").Replace("\n", "\\N");
                    double a = N(c, "ini", 0), z = a + N(c, "dur", 0); if (z - a < 0.05) continue;
                    ev.Append(FormattableString.Invariant($"Dialogue: {lista.Count - fi},{TempoAss(a)},{TempoAss(z)},{nome},,0,0,0,,{{\\an5\\pos({x:0},{y:0})}}{txt}\n"));
                }
                n++;
            }
            if (ev.Length == 0) return null;
            return $"[Script Info]\nScriptType: v4.00+\nPlayResX: {W}\nPlayResY: {H}\nWrapStyle: 0\nScaledBorderAndShadow: yes\n\n[V4+ Styles]\n" +
                "Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding\n" +
                estilos + "\n[Events]\nFormat: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text\n" + ev;
        }

        // ---------------------------------------------------------------- 📝 transcrever um trecho (14/12)
        // o mesmo modelo de fala dos Cortes (Whisper medium, no computador); devolve as falas com o tempo contado do começo do trecho,
        // em pedaços curtos (até ~42 letras) para caber como legenda
        public sealed class FalaEd { public double I, F; public string T; }
        // fala comprida → pedaços de até ~42 letras (de preferência depois de pontuação), com o tempo dividido pelo tamanho
        static IEnumerable<FalaEd> Quebrar(double ini, double fim, string t)
        {
            const int Max = 42;
            if (t.Length <= Max + 8 || fim - ini < 1.2) { yield return new FalaEd { I = Math.Round(ini, 2), F = Math.Round(fim, 2), T = t }; yield break; }
            var partes = new List<string>(); var atual = new StringBuilder();
            foreach (var w in t.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (atual.Length > 0 && atual.Length + 1 + w.Length > Max) { partes.Add(atual.ToString()); atual.Clear(); }
                if (atual.Length > 0) atual.Append(' ');
                atual.Append(w);
                if (atual.Length >= Max * 0.55 && ".!?;:".Contains(w[^1])) { partes.Add(atual.ToString()); atual.Clear(); }
            }
            if (atual.Length > 0) partes.Add(atual.ToString());
            double total = partes.Sum(p => p.Length + 1), t0 = ini;
            foreach (var p in partes)
            {
                double t1 = t0 + (fim - ini) * (p.Length + 1) / total;
                yield return new FalaEd { I = Math.Round(t0, 2), F = Math.Round(t1, 2), T = p };
                t0 = t1;
            }
        }
        static volatile bool transcrevendo;
        public static bool Transcrevendo => transcrevendo;
        public static void Transcrever(string midiaId, double de, double dur, Action<int> andamento, Action<List<FalaEd>, string> fim)
        {
            var m = Achar(midiaId);
            if (m == null || m.Tipo == "imagem") { fim(null, "Esse clipe não tem som."); return; }
            if (transcrevendo) { fim(null, "Já estou transcrevendo outro trecho."); return; }
            transcrevendo = true;
            Task.Run(async () =>
            {
                try
                {
                    var arq = File.Exists(m.Caminho) ? m.Caminho : Path.Combine(PastaProxies, m.Proxy);
                    dur = Math.Clamp(dur, 0.5, 3 * 3600);
                    var amostras = new List<float>((int)(16000 * dur) + 16000);
                    var a = $"-hide_banner -loglevel error -ss {F(Math.Max(0, de))} -t {F(dur)} -i \"{arq}\" -vn -ac 1 -ar 16000 -f f32le pipe:1";
                    using (var p = new Process { StartInfo = new ProcessStartInfo(Transmissor.Ffmpeg, a) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true } })
                    {
                        p.Start(); var s = p.StandardOutput.BaseStream; var buf = new byte[1 << 16]; int lidos, sobra = 0; var resto = new byte[4];
                        while ((lidos = s.Read(buf, 0, buf.Length)) > 0)
                        {
                            int i = 0;
                            if (sobra > 0) { while (sobra < 4 && i < lidos) resto[sobra++] = buf[i++]; if (sobra == 4) { amostras.Add(BitConverter.ToSingle(resto, 0)); sobra = 0; } }
                            for (; i + 4 <= lidos; i += 4) amostras.Add(BitConverter.ToSingle(buf, i));
                            while (i < lidos) resto[sobra++] = buf[i++];
                        }
                        p.WaitForExit(5000);
                    }
                    if (amostras.Count < 8000) throw new Exception("o trecho não tem som");
                    var falas = new List<FalaEd>();
                    int threads = Math.Clamp(Environment.ProcessorCount - 1, 2, 8);
                    using (var fab = Whisper.net.WhisperFactory.FromPath(Cortes.CaminhoModelo))
                    await using (var proc = fab.CreateBuilder().WithLanguage("pt").WithThreads(threads).SplitOnWord().WithMaxSegmentLength(42)
                        .WithProgressHandler(pc => andamento?.Invoke(pc)).Build())
                    {
                        await foreach (var seg in proc.ProcessAsync(amostras.ToArray()))
                        {
                            var t = (seg.Text ?? "").Trim();
                            if (t == "" || t.StartsWith("[") || t.StartsWith("(")) continue;
                            falas.AddRange(Quebrar(seg.Start.TotalSeconds, Math.Min(dur, seg.End.TotalSeconds), t));
                        }
                    }
                    if (falas.Count == 0) throw new Exception("não reconheci fala nesse trecho");
                    Registro.Info($"edição: transcrição de {m.Nome} ({dur:0} s): {falas.Count} pedaços");
                    fim(falas, null);
                }
                catch (Exception e) { Registro.Erro("edição: transcrever", e); fim(null, "Não deu para transcrever: " + e.Message); }
                finally { transcrevendo = false; }
            });
        }

        // ---------------------------------------------------------------- transições (14/12)
        // o clipe pode ter "tr": { "tipo": "dissolver" | "preto", "d": segundos } — vale na emenda com o clipe anterior da
        // mesma faixa. Usa a sobra do arquivo depois do fim do anterior (ou, se faltar, antes do começo deste); a timeline
        // não muda de tamanho. Mesma conta da prévia (edEfetivos em edicao.js).
        sealed class Ef { public double Ini, De, Dur, AIn, AOut; public (double, double)? VIn, VOut; }
        static Dictionary<JsonNode, Ef> Efetivos(List<JsonNode> faixas, List<JsonNode> clipes)
        {
            var ef = clipes.ToDictionary(c => c, c => new Ef { Ini = N(c, "ini", 0), De = Math.Max(0, N(c, "de", 0)), Dur = N(c, "dur", 0) });
            foreach (var fx in faixas)
            {
                var l = clipes.Where(c => S(c, "faixa") == S(fx, "id")).OrderBy(c => N(c, "ini", 0)).ToList();
                for (int i = 1; i < l.Count; i++)
                {
                    JsonNode c = l[i], p = l[i - 1], tr = c["tr"];
                    double d = Math.Min(N(tr, "d", 0), 10);
                    if (d < 0.05 || Math.Abs(N(p, "ini", 0) + N(p, "dur", 0) - N(c, "ini", 0)) > 0.05) continue;
                    Midia mp = Achar(S(p, "midia")), mc = Achar(S(c, "midia")); if (mp == null || mc == null) continue;
                    double cauda = mp.Tipo == "imagem" ? double.MaxValue : Math.Max(0, mp.Dur - Math.Max(0, N(p, "de", 0)) - N(p, "dur", 0));
                    double cabeca = mc.Tipo == "imagem" ? double.MaxValue : Math.Max(0, N(c, "de", 0));
                    double b = Math.Min(d, cauda), a = Math.Min(d - b, cabeca), L = a + b; if (L < 0.05) continue;
                    Ef ep = ef[p], ec = ef[c];
                    ep.Dur += b; ec.Ini -= a; ec.De = Math.Max(0, ec.De - a); ec.Dur += a;
                    if (S(tr, "tipo") == "preto") { ep.VOut = (ep.Dur - L, L / 2); ec.VIn = (L / 2, L / 2); }
                    else ec.VIn = (0, L);
                    ep.AOut = L; ec.AIn = L;
                }
            }
            return ef;
        }

        static double N(JsonNode n, string k, double padrao) { try { var v = n?[k]; return v == null ? padrao : v.GetValue<double>(); } catch { return padrao; } }
        static string S(JsonNode n, string k) { try { return n?[k]?.GetValue<string>(); } catch { return null; } }
        static bool B(JsonNode n, string k) { try { return n?[k]?.GetValue<bool>() ?? false; } catch { return false; } }
        static string F(double v) => v.ToString("0.####", CI);

        public static void Gerar(string json, string pastaSaida, Action fim)
        {
            if (Rodando) return;
            Rodando = true; Estado = "🎬 Preparando o vídeo…";
            cts = new CancellationTokenSource(); var ct = cts.Token;
            Task.Run(() =>
            {
                string parcial = null;
                try
                {
                    var pj = JsonNode.Parse(json);
                    bool deitado = S(pj, "formato") == "169";
                    int W = deitado ? 1920 : 1080, H = deitado ? 1080 : 1920;
                    var faixas = pj["faixas"]?.AsArray().Select(x => x).ToList() ?? new List<JsonNode>();
                    var clipes = pj["clipes"]?.AsArray().Select(x => x).ToList() ?? new List<JsonNode>();
                    if (clipes.Count == 0) throw new Exception("a timeline está vazia");
                    var nome = NomeSeguro(S(pj, "nome")); if (nome == "") nome = "Edição " + DateTime.Now.ToString("dd-MM HH'h'mm");
                    double total = clipes.Max(c => N(c, "ini", 0) + N(c, "dur", 0));
                    if (total <= 0.05) throw new Exception("a timeline está vazia");
                    Directory.CreateDirectory(pastaSaida);
                    var saida = Path.Combine(pastaSaida, nome + ".mp4");
                    for (int k = 2; File.Exists(saida); k++) saida = Path.Combine(pastaSaida, $"{nome} ({k}).mp4");
                    parcial = Path.ChangeExtension(saida, ".parcial.mp4");

                    var dir = Path.Combine(Pasta, "render"); Directory.CreateDirectory(dir);
                    var ent = new StringBuilder(); var fc = new StringBuilder();
                    Montar(faixas, clipes, W, H, total, true, ent, fc, dir);
                    var script = Path.Combine(dir, "filtros.txt"); File.WriteAllText(script, fc.ToString(), new UTF8Encoding(false));
                    var cod = Config.Cod();
                    var cv = cod == "h264_nvenc" ? "-c:v h264_nvenc -preset p5 -cq 21 -b:v 0" : $"-c:v {cod} -b:v {(deitado ? "8M" : "10M")}";
                    var args = $"-hide_banner -y{ent} -/filter_complex \"{script}\" -map \"[vout]\" -map \"[aout]\" -r 30 {cv} -pix_fmt yuv420p -c:a aac -b:a 192k -ar 48000 -t {F(total)} -movflags +faststart \"{parcial}\"";
                    var t0 = DateTime.Now;
                    Ff(args, 12 * 3600 * 1000, s =>
                    {
                        var p = Math.Clamp(s / total, 0, 1); var gasto = (DateTime.Now - t0).TotalSeconds;
                        var falta = p > 0.05 ? gasto / p * (1 - p) : -1;
                        Estado = $"🎬 Gerando o vídeo: {p * 100:0}%" + (falta > 0 ? $" (faltam uns {(falta >= 60 ? Math.Ceiling(falta / 60) + " min" : Math.Ceiling(falta) + " s")})" : "");
                    }, false, ct, null, dir);
                    File.Move(parcial, saida); parcial = null;
                    UltimoFeito = saida;
                    Estado = "✅ Pronto: " + Path.GetFileName(saida) + $" ({total:0.0} s, {cod})";
                    Registro.Info("edição: " + Path.GetFileName(saida) + $" ({total:0.0} s, {clipes.Count} clipe(s), {cod})");
                }
                catch (OperationCanceledException) { Estado = "⏹ Parado."; }
                catch (Exception e) { Registro.Erro("edição: gerar", e); Estado = "⚠ Não deu para gerar: " + e.Message; }
                finally
                {
                    try { if (parcial != null && File.Exists(parcial)) File.Delete(parcial); } catch { }
                    Rodando = false; fim?.Invoke();
                }
            });
        }

        // 🎧 ouvir um trecho do som já com os filtros (a prévia da tela toca sem eles): gera só o áudio de [de, de+dur]
        static volatile bool preouvindo;
        public static void PreouvirSom(string json, double de, double dur, Action<string, string> fim)
        {
            if (preouvindo) { fim(null, "Espere: já estou preparando um trecho."); return; }
            preouvindo = true;
            Task.Run(() =>
            {
                try
                {
                    var pj = JsonNode.Parse(json);
                    int W = S(pj, "formato") == "169" ? 1920 : 1080, H = W == 1920 ? 1080 : 1920;
                    var faixas = pj["faixas"]?.AsArray().Select(x => x).ToList() ?? new List<JsonNode>();
                    var clipes = pj["clipes"]?.AsArray().Select(x => x).ToList() ?? new List<JsonNode>();
                    double total = clipes.Count == 0 ? 0 : clipes.Max(c => N(c, "ini", 0) + N(c, "dur", 0));
                    if (total <= 0.05) throw new Exception("a timeline está vazia");
                    de = Math.Clamp(de, 0, Math.Max(0, total - 0.5)); dur = Math.Clamp(Math.Min(dur, total - de), 0.5, 60);
                    var dir = Path.Combine(Pasta, "render"); Directory.CreateDirectory(dir);
                    foreach (var velho in Directory.GetFiles(dir, "previa-*.m4a")) try { File.Delete(velho); } catch { }
                    var ent = new StringBuilder(); var fc = new StringBuilder();
                    Montar(faixas, clipes, W, H, total, false, ent, fc, dir);
                    fc.Append($";[aout]atrim=start={F(de)}:end={F(de + dur)},asetpts=PTS-STARTPTS[ap]");
                    var script = Path.Combine(dir, "filtros-som.txt"); File.WriteAllText(script, fc.ToString(), new UTF8Encoding(false));
                    var nome = $"previa-{DateTime.Now.Ticks}.m4a";
                    Ff($"-hide_banner -y{ent} -/filter_complex \"{script}\" -map \"[ap]\" -c:a aac -b:a 192k \"{Path.Combine(dir, nome)}\"", 10 * 60 * 1000, null, false, default, null, dir);
                    fim("https://edicao.local/render/" + nome, null);
                }
                catch (Exception e) { Registro.Erro("edição: ouvir com filtros", e); fim(null, "Não deu para preparar o som: " + e.Message); }
                finally { preouvindo = false; }
            });
        }

        // monta as entradas e o grafo do FFmpeg: [vout] (se comVideo) e [aout]
        static void Montar(List<JsonNode> faixas, List<JsonNode> clipes, int W, int H, double total, bool comVideo, StringBuilder ent, StringBuilder fc, string dir)
        {
                    var ef = Efetivos(faixas, clipes);
                    int nIn = 0; var porFaixa = new Dictionary<string, List<string>>(); int nA = 0;
                    if (comVideo) fc.Append($"color=c=black:s={W}x{H}:r=30:d={F(total)},format=yuv420p[b0];");
                    string baseAtual = "b0"; int nV = 0;
                    // faixas: a de cima na lista fica por cima no vídeo → desenha de baixo para cima
                    var ordem = faixas.Select((f, i) => (f, i)).ToList();
                    foreach (var (fx, fi) in Enumerable.Reverse(ordem))
                    {
                        var fid = S(fx, "id"); bool fv = S(fx, "tipo") != "a", oculta = B(fx, "oculta"), muda = B(fx, "mudo");
                        foreach (var c in clipes.Where(c => S(c, "faixa") == fid).OrderBy(c => N(c, "ini", 0)))
                        {
                            var m = Achar(S(c, "midia")); if (m == null || m.Estado != "") continue;
                            var e = ef[c]; double ini = e.Ini, de = e.De, dur = e.Dur;
                            if (dur <= 0.02) continue;
                            bool img = m.Tipo == "imagem", vid = m.Tipo == "video";
                            bool usaV = comVideo && fv && !oculta && (vid || img);
                            bool usaA = !muda && !B(c, "mudo") && N(c, "vol", 1) > 0.001 && m.TemAudio && (m.Tipo == "audio" || (vid && fv));
                            if (!usaV && !usaA) continue;
                            // imagens: a cópia (já virada certa); vídeo e áudio: o original (se sumiu, a cópia leve)
                            var arq = img || !File.Exists(m.Caminho) ? Path.Combine(PastaProxies, m.Proxy) : m.Caminho;
                            if (img) ent.Append($" -loop 1 -framerate 30 -t {F(dur)} -i \"{arq}\"");
                            else ent.Append($" {(vid && usaV ? "-hwaccel auto " : "")}-ss {F(de)} -t {F(dur)} -i \"{arq}\"");
                            int n = nIn++;
                            if (usaV)
                            {
                                double ce = Math.Clamp(N(c, "ce", 0), 0, .45), cc = Math.Clamp(N(c, "cc", 0), 0, .45), cd = Math.Clamp(N(c, "cd", 0), 0, .45), cb = Math.Clamp(N(c, "cb", 0), 0, .45);
                                double cw = 1 - ce - cd, ch = 1 - cc - cb;
                                double a = m.W * cw / Math.Max(1, m.H * ch), esc = Math.Clamp(N(c, "escala", 1), 0.02, 20);
                                double sw, sh; if (a > (double)W / H) { sw = W * esc; sh = sw / a; } else { sh = H * esc; sw = sh * a; }
                                int iw = Math.Max(2, (int)Math.Round(sw / 2) * 2), ih = Math.Max(2, (int)Math.Round(sh / 2) * 2);
                                double rot = N(c, "rot", 0) * Math.PI / 180, op = Math.Clamp(N(c, "opac", 1), 0, 1);
                                var v = new StringBuilder($"[{n}:v]setpts=PTS-STARTPTS,fps=30");
                                if (ce + cc + cd + cb > 0.0001) v.Append($",crop=w=iw*{F(cw)}:h=ih*{F(ch)}:x=iw*{F(ce)}:y=ih*{F(cc)}");
                                v.Append($",scale={iw}:{ih},format=rgba");
                                if (op < 0.999) v.Append($",colorchannelmixer=aa={F(op)}");
                                if (e.VIn is var (si, di)) v.Append($",fade=t=in:st={F(si)}:d={F(di)}:alpha=1");
                                if (e.VOut is var (so, dso)) v.Append($",fade=t=out:st={F(so)}:d={F(dso)}:alpha=1");
                                if (Math.Abs(rot) > 0.0001) v.Append($",rotate={F(rot)}:c=none:ow=rotw({F(rot)}):oh=roth({F(rot)})");
                                v.Append($",setpts=PTS+{F(ini)}/TB[v{nV}];");
                                fc.Append(v);
                                double X = N(c, "x", .5) * W, Y = N(c, "y", .5) * H;
                                fc.Append($"[{baseAtual}][v{nV}]overlay=x={F(X)}-w/2:y={F(Y)}-h/2:eof_action=pass:enable='between(t,{F(ini)},{F(ini + dur)})'[b{nV + 1}];");
                                baseAtual = "b" + (nV + 1); nV++;
                            }
                            if (usaA)
                            {
                                long ms = (long)Math.Round(ini * 1000); var tag = "a" + nA++;
                                fc.Append($"[{n}:a]aformat=sample_fmts=s16,aresample=48000,aformat=channel_layouts=stereo,asetpts=PTS-STARTPTS,volume={F(Math.Clamp(N(c, "vol", 1), 0, 4))}");
                                double fi_ = Math.Clamp(N(c, "fadeIn", 0), 0, dur / 2), fo = Math.Clamp(N(c, "fadeOut", 0), 0, dur / 2);
                                if (fi_ > 0.01) fc.Append($",afade=t=in:st=0:d={F(fi_)}");
                                if (fo > 0.01) fc.Append($",afade=t=out:st={F(dur - fo)}:d={F(fo)}");
                                // transição: o som de um vai baixando enquanto o do outro sobe (mixagem cruzada)
                                if (e.AIn > 0.01) fc.Append($",afade=t=in:st=0:d={F(e.AIn)}:curve=qsin");
                                if (e.AOut > 0.01) fc.Append($",afade=t=out:st={F(dur - e.AOut)}:d={F(e.AOut)}:curve=qsin");
                                fc.Append($",adelay={ms}|{ms}[{tag}];");
                                if (!porFaixa.TryGetValue(fid, out var lf)) porFaixa[fid] = lf = new List<string>();
                                lf.Add(tag);
                            }
                        }
                    }
                    if (comVideo)
                    {
                        // 🔤 legendas e textos: um .ass com o estilo de cada faixa de texto, desenhado por cima de tudo
                        var ass = Legendas(faixas, clipes, W, H);
                        if (ass != null)
                        {
                            File.WriteAllText(Path.Combine(dir, "legendas.ass"), ass, new UTF8Encoding(false));
                            var fontes = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts").Replace("\\", "/").Replace(":", "\\\\:");
                            fc.Append($"[{baseAtual}]subtitles=legendas.ass:fontsdir={fontes}[bt];"); baseAtual = "bt";
                        }
                        fc.Append($"[{baseAtual}]format=yuv420p[vout];");
                    }
                    MixarSom(fc, faixas, porFaixa, total);
        }

        // ---------------------------------------------------------------- 🎚 som por faixa (14/12)
        // faixa.som = { ruido 0|1|2, gate, eq ''|voz|musica|grave|brilho|vento, nivelar, abaixar (dB; 0 = não) }.
        // Cada faixa vira uma trilha (os clipes dela somados) com os seus efeitos; as que "abaixam" descem X dB
        // enquanto as outras (a voz) estão soando — feito com um portão guiado pela voz que subtrai a parte certa
        // da música, então a descida é exata em dB.
        static string EfeitosSom(JsonNode s)
        {
            if (s == null) return "";
            var b = new StringBuilder(); var eq = S(s, "eq") ?? ""; int ruido = (int)N(s, "ruido", 0);
            if (eq == "voz") b.Append(",highpass=f=90"); else if (eq == "vento") b.Append(",highpass=f=160");
            if (ruido == 1) b.Append(",afftdn=nr=10:nf=-45"); else if (ruido >= 2) b.Append(",afftdn=nr=22:nf=-38");
            if (B(s, "gate")) b.Append(",agate=threshold=0.012:ratio=2.5:range=0.25:attack=8:release=350");
            switch (eq)
            {
                case "voz": b.Append(",equalizer=f=300:t=q:w=1.2:g=-2,equalizer=f=3500:t=q:w=1:g=3"); break;
                case "musica": b.Append(",bass=g=2:f=100,treble=g=1.5:f=9000"); break;
                case "grave": b.Append(",bass=g=5:f=120"); break;
                case "brilho": b.Append(",treble=g=4:f=6000"); break;
            }
            if (B(s, "nivelar")) b.Append(",dynaudnorm=f=250:g=15:p=0.9:m=10");
            double ganho = Math.Clamp(N(s, "ganho", 0), -20, 20);
            if (Math.Abs(ganho) > 0.05) b.Append($",volume={F(ganho)}dB");
            return b.ToString();
        }
        static void MixarSom(StringBuilder fc, List<JsonNode> faixas, Dictionary<string, List<string>> porFaixa, double total)
        {
            var trilhas = new List<(string tag, double abaixar)>(); int k = 0;
            string Somar(List<string> l) => string.Concat(l.Select(x => $"[{x}]")) + (l.Count > 1 ? $"amix=inputs={l.Count}:duration=longest:normalize=0," : "anull,");
            foreach (var f in faixas)
            {
                if (!porFaixa.TryGetValue(S(f, "id") ?? "", out var l) || l.Count == 0) continue;
                var tag = "f" + k++;
                fc.Append(Somar(l) + $"apad,atrim=0:{F(total)}{EfeitosSom(f["som"])}[{tag}];");
                trilhas.Add((tag, Math.Clamp(N(f["som"], "abaixar", 0), 0, 40)));
            }
            if (trilhas.Count == 0) { fc.Append($"anullsrc=r=48000:cl=stereo,atrim=0:{F(total)}[aout]"); return; }
            var fontes = trilhas.Where(t => t.abaixar < 0.5).Select(t => t.tag).ToList();
            var abaixa = trilhas.Where(t => t.abaixar >= 0.5).ToList();
            var finais = new List<string>();
            if (abaixa.Count > 0 && fontes.Count > 0)
            {
                fc.Append(Somar(fontes) + $"asplit={abaixa.Count + 1}[kmix]" + string.Concat(Enumerable.Range(0, abaixa.Count).Select(i => $"[k{i}]")) + ";");
                finais.Add("kmix");
                for (int i = 0; i < abaixa.Count; i++)
                {
                    double a = 1 - Math.Pow(10, -abaixa[i].abaixar / 20);
                    // (o amix ignora peso negativo: a parte a tirar é invertida com o pan e depois somada)
                    fc.Append($"[{abaixa[i].tag}]asplit=2[d{i}a][d{i}b];[d{i}b][k{i}]sidechaingate=threshold=0.02:ratio=20:range=0:attack=40:release=700:knee=2,pan=stereo|c0=-{F(a)}*c0|c1=-{F(a)}*c1[d{i}g];");
                    fc.Append($"[d{i}a][d{i}g]amix=inputs=2:normalize=0[d{i}];");
                    finais.Add("d" + i);
                }
            }
            else finais.AddRange(trilhas.Select(t => t.tag));
            fc.Append(Somar(finais) + $"atrim=0:{F(total)},alimiter=limit=0.97,aformat=sample_fmts=s16[aout]");
        }
    }
}
