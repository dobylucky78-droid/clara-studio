// 🎭 Bonequinhos: a pessoa escreve a fala, o Studio faz o vídeo em pé com o personagem falando — boca pela voz,
// piscadas, câmera (grupo ↔ close em quem fala) e legenda. É a prova de 10 s (studio\prova-bonequinhos\anima_prova.py)
// passada para C#, sem precisar de Python. Tudo é feito neste computador: a voz vem de um áudio gravado ou das
// vozes instaladas no Windows; nada sai do computador.
//
// Pacotes em <programa>\personagens\<id>\personagem.json. Hoje: "cena pronta" (um quadro inteiro com o personagem
// desenhado + as bocas por cima). Quando chegar a folha de personagens (recortados), entra o tipo "camadas".
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MiguelAngelusCast;
using MiguelAngelusCast.Motor;

namespace MiguelAngelusStudio
{
    static partial class Bonequinhos
    {
        public const int Qps = 24, Sr = 48000;
        // tamanho do quadro do vídeo em produção: 1080x1920 (em pé, 9:16) ou 1920x1080 (deitado, 16:9). Um vídeo por vez (Rodando).
        static int W = 1080, H = 1920;
        static bool Deitado => W > H;
        const double Antes = 0.5, PausaEntreFrases = 0.35, PausaTroca = 0.5;
        static double Depois = 0.8;   // na conversa fica mais (plano geral com todos no fim)
        public static volatile bool Rodando;
        public static string Estado = "";
        static CancellationTokenSource cancelar;

        public static string PastaPacotes => Path.Combine(Program.Pasta, "personagens");

        // ------------------------------------------------------------------ pacotes
        public sealed class Pacote
        {
            public string Id, Nome, Descricao, Pasta;
            public JsonElement J;
        }

        public static string PastaCenarios => Path.Combine(Program.Pasta, "cenarios");

        // personagens (recortados, em camadas), na ordem em que ficam da esquerda para a direita
        // os que vêm com o programa + os criados na aba 🧑‍🎨 Personagens (<dados>\personagens); o mesmo id: vale o do programa
        public static List<Pacote> Pacotes()
        {
            var l = Ler(PastaPacotes, "personagem.json", j => Txt(j, "corpo") != null);
            l.AddRange(Ler(CriarPersonagem.PastaMeus, "personagem.json", j => Txt(j, "corpo") != null).Where(m => !l.Any(p => p.Id == m.Id)));
            return l.OrderBy(p => Num(p.J, "ordem", 9)).ThenBy(p => p.Nome, StringComparer.CurrentCulture).ToList();
        }
        public static bool Criado(Pacote p) => p.Pasta.StartsWith(CriarPersonagem.PastaMeus, StringComparison.OrdinalIgnoreCase);
        // cenários: os do programa + os da paróquia (Animação › Cenários, <dados>\cenarios); o mesmo id: vale o do programa.
        // todos = false: só os ligados (a lista do 2-D); todos = true: inclusive os desligados e os ainda sem imagem (a aba Cenários)
        public static List<Pacote> Cenarios(bool todos = false)
        {
            bool temImagem(JsonElement j) => Txt(j, "fundo") != null || Txt(j, "fundo169") != null;
            var l = Ler(PastaCenarios, "cenario.json", temImagem);
            l.AddRange(Ler(MiguelAngelusStudio.Cenarios.PastaMeus, "cenario.json", j => todos || temImagem(j)).Where(m => !l.Any(p => p.Id == m.Id)));
            if (!todos) l = l.Where(c => MiguelAngelusStudio.Cenarios.Ligado(c.Id)).ToList();
            return l.OrderBy(c => Num(c.J, "ordem", 99)).ThenBy(c => c.Nome, StringComparer.CurrentCulture).ToList();
        }
        public static bool PodeAcenar(Pacote p) => Poses(p).Contains("acenando");
        public static List<string> Poses(Pacote p) => p.J.TryGetProperty("poses", out var po) && po.ValueKind == JsonValueKind.Object ? po.EnumerateObject().Select(x => x.Name).ToList() : new List<string>();

        static List<Pacote> Ler(string pasta, string nomeJson, Func<JsonElement, bool> valido)
        {
            var l = new List<Pacote>();
            try
            {
                if (!Directory.Exists(pasta)) return l;
                foreach (var d in Directory.GetDirectories(pasta).OrderBy(x => x))
                {
                    var arq = Path.Combine(d, nomeJson);
                    if (!File.Exists(arq)) continue;
                    try
                    {
                        var j = JsonDocument.Parse(File.ReadAllText(arq, Encoding.UTF8)).RootElement.Clone();
                        if (valido(j)) l.Add(new Pacote { Id = Path.GetFileName(d), Nome = Txt(j, "nome") ?? Path.GetFileName(d), Descricao = Txt(j, "descricao") ?? "", Pasta = d, J = j });
                    }
                    catch (Exception e) { Registro.Erro("pacote " + d, e); }
                }
            }
            catch (Exception e) { Registro.Erro("pacotes", e); }
            return l;
        }

        static string Txt(JsonElement j, string k) => j.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        static double Num(JsonElement j, string k, double p) => j.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : p;
        static JsonElement Obj(JsonElement j, string k) => j.TryGetProperty(k, out var v) ? v : default;

        // ------------------------------------------------------------------ vozes do Windows (pelo System.Speech do Windows PowerShell)
        static List<(string nome, string cultura)> vozes;
        public static List<(string nome, string cultura)> VozesWindows()
        {
            if (vozes != null) return vozes;
            var l = new List<(string, string)>();
            try
            {
                var saida = PowerShell("Add-Type -AssemblyName System.Speech; $s = New-Object System.Speech.Synthesis.SpeechSynthesizer; " +
                                       "$s.GetInstalledVoices() | Where-Object { $_.Enabled } | ForEach-Object { $_.VoiceInfo.Name + '|' + $_.VoiceInfo.Culture.Name }; $s.Dispose()", 20000);
                foreach (var ln in saida.Split('\n'))
                {
                    var p = ln.Trim().Split('|');
                    if (p.Length == 2 && p[0] != "") l.Add((p[0], p[1]));
                }
            }
            catch (Exception e) { Registro.Erro("vozes do Windows", e); }
            // português primeiro
            vozes = l.OrderBy(v => v.Item2.StartsWith("pt", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(v => v.Item1).ToList();
            return vozes;
        }

        static string PowerShell(string script, int msMax)
        {
            var b64 = Convert.ToBase64String(Encoding.Unicode.GetBytes("$ProgressPreference='SilentlyContinue'; [Console]::OutputEncoding = [Text.Encoding]::UTF8; " + script));
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + b64)
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
            using var p = Process.Start(psi);
            var erro = p.StandardError.ReadToEndAsync();
            var saida = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(msMax)) { try { p.Kill(true); } catch { } throw new Exception("a voz do Windows demorou demais"); }
            if (p.ExitCode != 0) throw new Exception("voz do Windows: " + erro.Result.Trim());
            return saida;
        }

        static string Aspas(string s) => "'" + s.Replace("'", "''") + "'";

        // ------------------------------------------------------------------ pedido
        public sealed class Pedido
        {
            public string Falante, Cenario, Texto, Voz, VozWindows, Arquivo, Saida;
            public string Tempo = "";   // decoração do cenário (ex.: igreja no Advento); "" = pela data de hoje; "nenhum" = a imagem comum
            public List<string> Presentes = new List<string>();
            public List<string> Gestos = new List<string>();   // pose de quem fala em cada frase ("" = parado)
            public bool Acenar, Deitado, Vivo;
            public bool Em3D;   // 🧊 3-D (1ª geração): o desenho é do anima3d.py (Anima3D.cs)
            public bool SemSelo, SemLegenda;   // (13/12) tirar o selo do Clara Studio (canto de cima) e a legenda (embaixo)
            public int Velocidade;
            public double Expressao = 0.5;   // voz do personagem: 0,3 calma … 1,0 bem animada
            // 💬 conversa entre 2 ou 3 personagens (decidido 05/12): o roteiro fala por fala; null = um personagem fala (Texto)
            public List<Fala> Falas;
        }
        public sealed class Fala
        {
            public string Quem, Texto, Gesto = "";
            public string Voz = "windows";   // "personagem" (amostra), "windows" ou "arquivo" (um áudio gravado por fala)
            public string VozWindows, Arquivo;
            public double Expressao = 0.5;   // voz do personagem no Chatterbox: 0,3 calma … 0,9 bem animada (cada fala a sua)
            public List<Fala> Juntos = new List<Fala>();   // 👥 (12/12/2026) quem fala junto, o mesmo texto ao mesmo tempo ("CHANTY LEE E LUNA:")
        }

        // ------------------------------------------------------------------ tempo litúrgico
        // os cenários podem ter "tempos": { "advento1": { "nome", "fundo", "fundo169" }, … } — o Studio escolhe pela data
        public static List<(string Id, string Nome)> Tempos(Pacote cen)
        {
            var l = new List<(string, string)>();
            if (cen != null && cen.J.TryGetProperty("tempos", out var t) && t.ValueKind == JsonValueKind.Object)
                foreach (var p in t.EnumerateObject()) l.Add((p.Name, Txt(p.Value, "nome") ?? p.Name));
            return l;
        }

        static DateTime Pascoa(int a)
        {
            // computus (algoritmo de Meeus/Jones/Butcher, calendário gregoriano)
            int y = a % 19, b = a / 100, c = a % 100, d = b / 4, e = b % 4, f = (b + 8) / 25, g = (b - f + 1) / 3,
                h = (19 * y + b - d - g + 15) % 30, i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7, m = (y + 11 * h + 22 * l) / 451;
            int mes = (h + l - 7 * m + 114) / 31, dia = (h + l - 7 * m + 114) % 31 + 1;
            return new DateTime(a, mes, dia);
        }

        // 1º domingo do Advento: o domingo entre 27/11 e 03/12
        static DateTime Advento1(int a) { var d = new DateTime(a, 12, 3); return d.AddDays(-(int)d.DayOfWeek); }

        // fim do tempo do Natal: Batismo do Senhor (domingo depois da Epifania; no Brasil a Epifania é no domingo entre 2 e 8/1,
        // e se cair em 7 ou 8 o Batismo vai para a segunda-feira seguinte)
        static DateTime Batismo(int a)
        {
            var epi = new DateTime(a, 1, 2); while (epi.DayOfWeek != DayOfWeek.Sunday) epi = epi.AddDays(1);
            return epi.Day >= 7 ? epi.AddDays(1) : epi.AddDays(7);
        }

        public static string TempoDoDia(DateTime dia)
        {
            dia = dia.Date; int a = dia.Year;
            // festas de Nossa Senhora (solenidades fixas; em domingo do Advento a Imaculada passa para segunda)
            if ((dia.Month == 10 && dia.Day == 12) || (dia.Month == 8 && dia.Day == 15)) return "nossasenhora";
            if (dia.Month == 12 && (dia.Day == 8 && dia.DayOfWeek != DayOfWeek.Sunday || dia.Day == 9 && dia.DayOfWeek == DayOfWeek.Monday)) return "nossasenhora";
            if (dia <= Batismo(a)) return "natal";
            var adv = Advento1(a);
            if (dia >= new DateTime(a, 12, 25)) return "natal";
            if (dia >= adv) { int sem = Math.Min(4, (int)((dia - adv).TotalDays / 7) + 1); return "advento" + sem; }
            var pas = Pascoa(a);
            if (dia >= pas.AddDays(-46) && dia < pas.AddDays(-7)) return "quaresma";
            if (dia >= pas.AddDays(-7) && dia < pas) return "semanasanta";
            if (dia >= pas && dia < pas.AddDays(49)) return "pascoa";
            if (dia == pas.AddDays(49)) return "pentecostes";
            return "comum";
        }

        // o cenário (ou o cenário naquele tempo litúrgico) tem vídeo para ficar vivo?
        public static bool TemVivo(Pacote cen, string tempo)
        {
            var j = cen.J;
            if (tempo != null) { if (!j.TryGetProperty("tempos", out var ts) || !ts.TryGetProperty(tempo, out j)) return false; }
            return Txt(j, "vivo") != null || Txt(j, "vivo169") != null;
        }

        // o tempo que vale para este cenário: o escolhido, o do dia (se o cenário tiver), ou nenhum
        public static string TempoEscolhido(Pacote cen, string pedido)
        {
            var ts = Tempos(cen);
            if (ts.Count == 0 || pedido == "nenhum") return null;
            if (!string.IsNullOrEmpty(pedido) && ts.Any(t => t.Id == pedido)) return pedido;
            var hoje = TempoDoDia(DateTime.Today);
            return ts.Any(t => t.Id == hoje) ? hoje : null;
        }

        // um personagem na cena: onde fica e em que tamanho (escala S sobre a imagem do pacote)
        sealed class Ator
        {
            public Pacote P; public double S, X0, Y0;
            public Bitmap Corpo;
            public Dictionary<string, Bitmap> Poses = new Dictionary<string, Bitmap>();
            public List<(double cx, double cy, double rx, double ry)> Olhos;
            public (double x, double y) Rosto;
            // de quem fala em algum momento: bocas, gestos e movimentos
            public List<Bitmap> Bocas = new List<Bitmap>();
            public float Bx, By;
            public HashSet<string> SemBoca = new HashSet<string>();
            public Dictionary<string, (string pasta, int n, double qps, double esc)> Movs = new Dictionary<string, (string, int, double, double)>();
            public Dictionary<int, Bitmap> Cabecas;   // (0.0.7) a cabeça virada: -4..4 = quartos da virada máxima (+ = para a direita)
            public double PX, PY, Ed;   // pescoço e distância dos olhos, na imagem do corpo
            public List<string> GestoFrase;   // a pose em cada frase ("" = parado; quando outro fala, também parado)
        }

        public static void Iniciar(Pedido p, string cod, Action<string, string> fim)
        {
            if (Rodando) return;
            Rodando = true; Estado = "Preparando…";
            cancelar = new CancellationTokenSource();
            var ct = cancelar.Token;
            Task.Run(() =>
            {
                string erro = null;
                var t0 = DateTime.Now;
                try { Gerar(p, cod, ct); }
                catch (OperationCanceledException) { erro = "parado"; }
                catch (Exception e) { erro = e.Message; Registro.Erro("bonequinhos", e); }
                Estado = erro == null ? $"✅ Pronto em {(DateTime.Now - t0).TotalSeconds:0} s: {Path.GetFileName(p.Saida)}" : "⚠ " + erro;
                Rodando = false;
                fim?.Invoke(erro == null ? p.Saida : null, erro);
            });
        }

        public static void Parar() { try { cancelar?.Cancel(); } catch { } }

        // frases da legenda: quebra nos pontos; frase comprida (> 120 letras) quebra na vírgula mais perto do meio
        public static List<string> Frases(string texto)
        {
            var l = new List<string>();
            var limpo = Regex.Replace(texto ?? "", @"\s+", " ").Trim();
            foreach (Match m in Regex.Matches(limpo, @"[^.!?…]+(?:[.!?…]+[""”’')\]]*)?"))
            {
                var f = m.Value.Trim();
                if (f.Length > 0 && Regex.IsMatch(f, @"\w")) Partir(f, l);
                else if (f.Length > 0 && l.Count > 0) l[^1] += f;
            }
            return l;
        }

        static void Partir(string f, List<string> l)
        {
            if (f.Length <= 120) { l.Add(f); return; }
            int meio = f.Length / 2, melhor = -1;
            for (int i = 25; i < f.Length - 25; i++)
                if ((f[i] == ',' || f[i] == ';' || f[i] == ':') && (melhor < 0 || Math.Abs(i - meio) < Math.Abs(melhor - meio))) melhor = i;
            if (melhor < 0) { melhor = f.LastIndexOf(' ', meio); if (melhor <= 0) melhor = f.IndexOf(' ', meio); }
            if (melhor <= 0) { l.Add(f); return; }
            Partir(f[..(melhor + 1)].Trim(), l);
            Partir(f[(melhor + 1)..].Trim(), l);
        }

        // ------------------------------------------------------------------ som
        static float[] LerAudio(string arq, CancellationToken ct)
        {
            var psi = new ProcessStartInfo(Transmissor.Ffmpeg, $"-hide_banner -loglevel error -i \"{arq}\" -vn -ac 1 -ar {Sr} -f f32le pipe:1")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using var p = Process.Start(psi);
            var erro = p.StandardError.ReadToEndAsync();
            using var ms = new MemoryStream();
            p.StandardOutput.BaseStream.CopyTo(ms);
            p.WaitForExit();
            ct.ThrowIfCancellationRequested();
            var b = ms.ToArray();
            if (b.Length < 4) throw new Exception("não deu para ler o áudio" + (erro.Result.Trim() != "" ? ": " + erro.Result.Trim() : ""));
            var a = new float[b.Length / 4];
            Buffer.BlockCopy(b, 0, a, 0, a.Length * 4);
            return a;
        }

        static (int ini, int fim) SemSilencio(float[] a)
        {
            int i = 0, f = a.Length - 1;
            while (i < a.Length && Math.Abs(a[i]) <= 0.02f) i++;
            while (f > i && Math.Abs(a[f]) <= 0.02f) f--;
            if (i >= f) throw new Exception("o áudio está mudo");
            return (Math.Max(0, i - 600), Math.Min(a.Length, f + 1200));
        }

        static void GravarWav(string arq, float[] a)
        {
            using var fs = new FileStream(arq, FileMode.Create);
            using var w = new BinaryWriter(fs);
            int bytes = a.Length * 2;
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Sr); w.Write(Sr * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
            foreach (var x in a) w.Write((short)Math.Clamp(Math.Round(x * 32767), -32768, 32767));
        }

        // ------------------------------------------------------------------ o vídeo
        static void Gerar(Pedido p, string cod, CancellationToken ct)
        {
            bool conversa = p.Falas != null;
            Depois = conversa ? 1.4 : 0.8;
            List<string> frases; string[] quemFrase; List<string> gestosFrase; int[] falaDe = null;
            if (conversa)
            {
                // as frases de todas as falas, em ordem, cada uma sabendo de quem é e de qual fala veio
                p.Falas = p.Falas.Where(f => Frases(f.Texto).Count > 0).ToList();
                if (p.Falas.Count == 0) throw new Exception("escreva as falas da conversa");
                var ids = Pacotes().Select(x => x.Id).ToHashSet();
                var semPersonagem = p.Falas.FirstOrDefault(f => !ids.Contains(f.Quem ?? ""));
                if (semPersonagem != null) throw new Exception("personagem não encontrado: " + semPersonagem.Quem);
                var juntoSem = p.Falas.SelectMany(f => f.Juntos ?? new List<Fala>()).FirstOrDefault(f => !ids.Contains(f.Quem ?? ""));
                if (juntoSem != null) throw new Exception("personagem não encontrado: " + juntoSem.Quem);
                if (p.Falas.SelectMany(f => new[] { f.Quem }.Concat((f.Juntos ?? new List<Fala>()).Select(x => x.Quem))).Distinct().Count() > 3) throw new Exception("no máximo 3 personagens na conversa");
                frases = new List<string>(); var q = new List<string>(); gestosFrase = new List<string>(); var fd = new List<int>();
                for (int j = 0; j < p.Falas.Count; j++)
                    foreach (var f in Frases(p.Falas[j].Texto)) { frases.Add(f); q.Add(p.Falas[j].Quem); gestosFrase.Add(p.Falas[j].Gesto ?? ""); fd.Add(j); }
                quemFrase = q.ToArray(); falaDe = fd.ToArray();
            }
            else
            {
                if (!Pacotes().Any(x => x.Id == p.Falante)) throw new Exception("personagem não encontrado");
                frases = Frases(p.Texto);
                if (frases.Count == 0) throw new Exception("escreva a fala");
                quemFrase = frases.Select(_ => p.Falante).ToArray();
                gestosFrase = p.Gestos;
            }
            var temp = Path.Combine(Path.GetTempPath(), "ClaraStudio-bq-" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(temp);
            try
            {
                // 1) a voz e onde cada frase começa
                float[] voz; double[] inicioFrase;   // em segundos, dentro da voz
                if (conversa) voz = VozConversa(p, frases, falaDe, temp, ct, out inicioFrase);
                else if (p.Voz == "windows" || p.Voz == "personagem")
                {
                    if (p.Voz == "personagem")
                    {
                        // 🎙 voz criada da amostra do personagem (motor de voz no computador; frase por frase, demora pela CPU)
                        var quem = Pacotes().FirstOrDefault(x => x.Id == p.Falante)?.Nome ?? p.Falante;
                        Estado = $"Voz do {quem}: carregando o motor de voz…";
                        VozPersonagem.Falar(p.Falante, frases, temp, p.Expressao,
                            (i, n) => Estado = i == -1 ? $"Voz do {quem}: melhorando com o RVC…" : i == 0 ? $"Voz do {quem}: motor carregado, começando…" : $"Voz do {quem}: frase {i} de {n}…", ct);
                    }
                    else
                    {
                        Estado = "Falando com a voz do Windows…";
                        FalarWindows(frases, temp, p.VozWindows, p.Velocidade);
                    }
                    ct.ThrowIfCancellationRequested();
                    var partes = new List<float[]>();
                    for (int i = 0; i < frases.Count; i++)
                    {
                        var a = LerAudio(Path.Combine(temp, $"f{i}.wav"), ct);
                        try { var (ini, fim) = SemSilencio(a); a = a[ini..fim]; } catch { }
                        partes.Add(a);
                    }
                    int pausa = (int)(PausaEntreFrases * Sr);
                    voz = new float[partes.Sum(x => x.Length) + pausa * (partes.Count - 1)];
                    inicioFrase = new double[frases.Count];
                    int pos = 0;
                    for (int i = 0; i < partes.Count; i++)
                    {
                        inicioFrase[i] = (double)pos / Sr;
                        Array.Copy(partes[i], 0, voz, pos, partes[i].Length);
                        pos += partes[i].Length + pausa;
                    }
                }
                else
                {
                    if (string.IsNullOrEmpty(p.Arquivo) || !File.Exists(p.Arquivo)) throw new Exception("escolha o áudio gravado");
                    Estado = "Lendo o áudio…";
                    var a = LerAudio(p.Arquivo, ct);
                    var (ini, fim) = SemSilencio(a);
                    voz = a[ini..fim];
                    inicioFrase = null;   // calculado pelas pausas, abaixo
                }
                // 1b) (14/12/2026, pedido do Marcio) 🧊 fala curta com gesto: a próxima frase só começa quando o movimento acaba
                if (p.Em3D && inicioFrase != null) voz = EsperarGestos(p, conversa, frases, quemFrase, gestosFrase, voz, inicioFrase);

                // 2) trilha com folga antes e depois, normalizada
                double total = Antes + (double)voz.Length / Sr + Depois;
                int nq = (int)(total * Qps);
                var trilha = new float[(int)(total * Sr)];
                Array.Copy(voz, 0, trilha, (int)(Antes * Sr), Math.Min(voz.Length, trilha.Length - (int)(Antes * Sr)));
                float pico = Math.Max(1e-6f, trilha.Max(Math.Abs));
                for (int i = 0; i < trilha.Length; i++) trilha[i] *= 0.89f / pico;
                var wav = Path.Combine(temp, "voz.wav");
                GravarWav(wav, trilha);

                // 3) volume por quadro → abertura da boca
                int jan = Sr / Qps;
                var vol = new double[nq];
                for (int k = 0; k < nq; k++)
                {
                    int a0 = Math.Max(0, k * jan - jan / 2), a1 = Math.Min(trilha.Length, k * jan + jan / 2 + 1);
                    double s = 0; for (int i = a0; i < a1; i++) s += trilha[i] * trilha[i];
                    vol[k] = a1 > a0 ? Math.Sqrt(s / (a1 - a0)) : 0;
                }
                var ativos = vol.Where(v => v > 0.005).OrderBy(v => v).ToArray();
                double p90 = ativos.Length > 0 ? ativos[Math.Min(ativos.Length - 1, (int)(ativos.Length * 0.9))] : 1;
                for (int k = 0; k < nq; k++) vol[k] = Math.Clamp(vol[k] / Math.Max(1e-6, p90), 0, 1.2);

                // pausas (quadros sem fala) dentro da fala
                int iniF = (int)(Antes * Qps), fimF = (int)((total - Depois) * Qps);
                var pausas = new List<(int ini, int fim)>();
                for (int k = iniF; k < fimF; k++)
                {
                    if (vol[k] > 0.06) continue;
                    int j = k; while (j < fimF && vol[j] <= 0.06) j++;
                    if (j - k >= 3 && k > iniF + 2) pausas.Add((k, j));
                    k = j;
                }

                // 4) quando começa cada frase (no vídeo)
                var ini2 = new double[frases.Count];
                if (inicioFrase != null) for (int i = 0; i < frases.Count; i++) ini2[i] = Antes + inicioFrase[i] - (i == 0 ? 0 : PausaEntreFrases / 2);
                else
                {
                    // áudio gravado: divide o tempo pelo tamanho das frases e encosta cada troca na pausa mais perto
                    double durVoz = (double)voz.Length / Sr; int letras = frases.Sum(f => f.Length);
                    double acum = 0;
                    for (int i = 0; i < frases.Count; i++)
                    {
                        double est = Antes + durVoz * acum / letras;
                        if (i > 0 && pausas.Count > 0)
                        {
                            // entre o fim de uma frase e a outra a pausa costuma ser maior que a da vírgula: vale mais a pausa longa e perto
                            var cand = pausas.Select(q => (meio: (q.ini + q.fim) / 2.0 / Qps, dur: (q.fim - q.ini) / (double)Qps))
                                             .Where(q => Math.Abs(q.meio - est) < 1.8 && q.meio > ini2[i - 1] + 0.6).ToList();
                            if (cand.Count > 0) est = cand.OrderByDescending(q => q.dur * 2.0 - Math.Abs(q.meio - est)).First().meio;
                        }
                        ini2[i] = i == 0 ? 0 : Math.Max(est, ini2[i - 1] + 0.6);
                        acum += frases[i].Length;
                    }
                }
                ini2[0] = 0;

                // 5) planos da câmera: grupo e close se alternam a cada frase; uma frase só: corta na pausa mais longa
                var planos = new List<(double ini, bool close, string alvo)>();
                if (conversa)
                {
                    // conversa: começa com todos; a câmera vai para quem fala a cada troca; no fim, todos de novo
                    planos.Add((0, false, quemFrase[0]));
                    double fimPrimeira = Enumerable.Range(1, frases.Count - 1).Where(i => quemFrase[i] != quemFrase[0]).Select(i => ini2[i]).DefaultIfEmpty(total - Depois).First();
                    if (fimPrimeira > 3.0) planos.Add((1.6, true, quemFrase[0]));
                    for (int i = 1; i < frases.Count; i++)
                        if (quemFrase[i] != quemFrase[i - 1]) planos.Add((ini2[i], true, quemFrase[i]));
                    planos.Add((total - Depois + 0.15, false, quemFrase[^1]));
                }
                else if (frases.Count == 1)
                {
                    planos.Add((0, false, p.Falante));
                    var longa = pausas.Where(q => q.ini > iniF + Qps && q.fim < fimF - Qps).OrderByDescending(q => q.fim - q.ini).FirstOrDefault();
                    double corte = longa.fim > 0 ? (longa.ini + longa.fim) / 2.0 / Qps : (total > 4 ? Antes + (total - Antes - Depois) / 3 : -1);
                    if (corte > 0) planos.Add((corte, true, p.Falante));
                }
                else for (int i = 0; i < frases.Count; i++) planos.Add((ini2[i], i % 2 == 1, p.Falante));

                if (p.Em3D) Desenhar3D(p, frases, quemFrase, falaDe, gestosFrase, ini2, nq, total, wav, cod, p.Saida, ct);
                else Desenhar(p, frases, quemFrase, gestosFrase, ini2, planos, vol, nq, total, wav, cod, p.Saida, ct);
            }
            finally { try { Directory.Delete(temp, true); } catch { } }
        }

        // voz do Windows: uma frase por arquivo (f0.wav, f1.wav…) na pasta
        static void FalarWindows(IList<string> frases, string pasta, string voz, int velocidade)
        {
            var nomeVoz = VozesWindows().Select(v => v.nome).FirstOrDefault(v => v == voz) ?? VozesWindows().Select(v => v.nome).FirstOrDefault()
                          ?? throw new Exception("nenhuma voz do Windows instalada");
            var txt = Path.Combine(pasta, "frases.txt");
            File.WriteAllLines(txt, frases, new UTF8Encoding(false));
            PowerShell("Add-Type -AssemblyName System.Speech; $s = New-Object System.Speech.Synthesis.SpeechSynthesizer; " +
                       $"$s.SelectVoice({Aspas(nomeVoz)}); $s.Rate = {Math.Clamp(velocidade, -10, 10)}; " +
                       $"$l = [IO.File]::ReadAllLines({Aspas(txt)}, [Text.Encoding]::UTF8); " +
                       $"for ($i = 0; $i -lt $l.Length; $i++) {{ $s.SetOutputToWaveFile((Join-Path {Aspas(pasta)} ('f' + $i + '.wav'))); $s.Speak($l[$i]) }}; $s.SetOutputToNull(); $s.Dispose()", 180000);
        }

        // 💬 a voz da conversa: cada fala com a voz do seu personagem, uma depois da outra
        static float[] VozConversa(Pedido p, List<string> frases, int[] falaDe, string temp, CancellationToken ct, out double[] inicio)
        {
            var nomes = Pacotes().ToDictionary(x => x.Id, x => x.Nome);
            var partes = new float[frases.Count][];
            // vozes feitas no computador: uma chamada por personagem (o motor carrega uma vez só para todas as falas dele);
            // no Chatterbox, uma chamada por expressão (calma, natural…) de cada personagem
            int nGrupo = 0;
            string Chave(Fala f) => f.Quem + "|" + f.Voz + "|" + f.VozWindows + "|" +
                                    (f.Voz == "personagem" && VozPersonagem.Motor(f.Quem) == "chatterbox" ? f.Expressao.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "");
            foreach (var grupo in Enumerable.Range(0, frases.Count).Where(i => p.Falas[falaDe[i]].Voz != "arquivo").GroupBy(i => Chave(p.Falas[falaDe[i]])))
            {
                var idx = grupo.ToList(); var f0 = p.Falas[falaDe[idx[0]]];
                var dir = Path.Combine(temp, "voz" + nGrupo++); Directory.CreateDirectory(dir);
                var lista = idx.Select(i => frases[i]).ToList();
                var quem = nomes.TryGetValue(f0.Quem, out var nm) ? nm : f0.Quem;
                if (f0.Voz == "personagem")
                {
                    Estado = $"Voz do {quem}: carregando o motor de voz…";
                    VozPersonagem.Falar(f0.Quem, lista, dir, f0.Expressao,
                        (i, n) => Estado = i == -1 ? $"Voz do {quem}: melhorando com o RVC…" : i == 0 ? $"Voz do {quem}: motor carregado, começando…" : $"Voz do {quem}: frase {i} de {n}…", ct);
                }
                else
                {
                    Estado = $"Voz do {quem} (Windows)…";
                    FalarWindows(lista, dir, f0.VozWindows, p.Velocidade);
                }
                ct.ThrowIfCancellationRequested();
                for (int k = 0; k < idx.Count; k++)
                {
                    var a = LerAudio(Path.Combine(dir, $"f{k}.wav"), ct);
                    try { var (i0, i1) = SemSilencio(a); a = a[i0..i1]; } catch { }
                    partes[idx[k]] = a;
                }
            }
            // 👥 falas em dupla: a mesma frase na voz de cada um, uma por cima da outra
            for (int j = 0; j < p.Falas.Count; j++)
            {
                if (p.Falas[j].Juntos == null || p.Falas[j].Juntos.Count == 0 || p.Falas[j].Voz == "arquivo") continue;
                var idx = Enumerable.Range(0, frases.Count).Where(i => falaDe[i] == j).ToList();
                int ja = 0;   // quantas vozes já estão na mistura além da principal (1 = dupla; 2 = os três)
                foreach (var jf in p.Falas[j].Juntos)
                {
                    ja++;
                    var dir = Path.Combine(temp, "junto" + nGrupo++); Directory.CreateDirectory(dir);
                    var quem = nomes.TryGetValue(jf.Quem, out var nm) ? nm : jf.Quem;
                    var lista = idx.Select(i => frases[i]).ToList();
                    if (jf.Voz == "arquivo")
                    {
                        if (string.IsNullOrEmpty(jf.Arquivo) || !File.Exists(jf.Arquivo)) continue;
                        var a = LerAudio(jf.Arquivo, ct); try { var (i0, i1) = SemSilencio(a); a = a[i0..i1]; } catch { }
                        Misturar(ref partes[idx[0]], a, ja);
                        continue;
                    }
                    if (jf.Voz == "personagem")
                    {
                        Estado = $"Voz do {quem} (junto)…";
                        VozPersonagem.Falar(jf.Quem, lista, dir, jf.Expressao,
                            (i, n) => Estado = i == -1 ? $"Voz do {quem} (junto): melhorando com o RVC…" : $"Voz do {quem} (junto): frase {Math.Max(1, i)} de {n}…", ct);
                    }
                    else { Estado = $"Voz do {quem} (Windows, junto)…"; FalarWindows(lista, dir, jf.VozWindows, p.Velocidade); }
                    ct.ThrowIfCancellationRequested();
                    for (int k = 0; k < idx.Count; k++)
                    {
                        var a = LerAudio(Path.Combine(dir, $"f{k}.wav"), ct);
                        try { var (i0, i1) = SemSilencio(a); a = a[i0..i1]; } catch { }
                        Misturar(ref partes[idx[k]], a, ja);
                    }
                }
            }
            // cada fala num pedaço só (as frases dela com a pausa curta), todas no mesmo volume
            int pausaF = (int)(PausaEntreFrases * Sr), pausaT = (int)(PausaTroca * Sr);
            var trilha = new List<float>(); inicio = new double[frases.Count];
            foreach (var j in falaDe.Distinct())
            {
                var idx = Enumerable.Range(0, frases.Count).Where(i => falaDe[i] == j).ToList();
                float[] a; double[] ofs;
                if (p.Falas[j].Voz == "arquivo")
                {
                    // áudio gravado: um arquivo por fala; onde começa cada frase dele, pelas pausas
                    var arq = p.Falas[j].Arquivo;
                    if (string.IsNullOrEmpty(arq) || !File.Exists(arq)) throw new Exception($"falta o áudio gravado da fala {j + 1} ({(nomes.TryGetValue(p.Falas[j].Quem, out var nq) ? nq : p.Falas[j].Quem)})");
                    Estado = $"Lendo o áudio da fala {j + 1}…";
                    a = LerAudio(arq, ct);
                    var (i0, i1) = SemSilencio(a); a = a[i0..i1];
                    ofs = InicioPorPausas(a, idx.Select(i => frases[i]).ToList());
                }
                else
                {
                    a = new float[idx.Sum(i => partes[i].Length) + pausaF * (idx.Count - 1)];
                    ofs = new double[idx.Count];
                    int pos = 0;
                    for (int k = 0; k < idx.Count; k++)
                    {
                        ofs[k] = (double)pos / Sr;
                        Array.Copy(partes[idx[k]], 0, a, pos, partes[idx[k]].Length);
                        pos += partes[idx[k]].Length + pausaF;
                    }
                }
                Nivelar(a);
                if (trilha.Count > 0) trilha.AddRange(new float[pausaT]);
                double base0 = (double)trilha.Count / Sr;
                for (int k = 0; k < idx.Count; k++) inicio[idx[k]] = base0 + ofs[k];
                trilha.AddRange(a);
            }
            return trilha.ToArray();
        }

        // 🧊 a frase com gesto precisa durar o movimento inteiro (ida, um tempinho parado e a volta); se a fala é mais curta,
        // entra silêncio antes da frase seguinte (ou no fim, se for a última) e o resto anda junto. As regras do gesto são as do Desenhar3D.
        static float[] EsperarGestos(Pedido p, bool conversa, List<string> frases, string[] quemFrase, List<string> gestos, float[] voz, double[] inicio)
        {
            var lista = new List<float>(voz); bool mudou = false;
            for (int i = 0; i < frases.Count; i++)
            {
                var ge = gestos != null && i < gestos.Count ? gestos[i] ?? "" : "";
                if (i == 0 && !conversa && p.Acenar && ge == "") ge = "acenando";
                if (ge != "" && i > 0 && quemFrase[i - 1] == quemFrase[i] && gestos != null && i - 1 < gestos.Count && gestos[i - 1] == ge) ge = "";
                if (ge == "") continue;
                double precisa = Anima3D.DuracaoGesto(quemFrase[i], ge) + 0.1;
                if (precisa <= 0.1) continue;
                bool ultima = i + 1 >= frases.Count;
                double tem = ultima ? (double)lista.Count / Sr - inicio[i] + PausaEntreFrases / 2 : inicio[i + 1] - inicio[i];
                if (tem >= precisa) continue;
                int n = (int)((precisa - tem) * Sr);
                if (ultima) lista.AddRange(new float[n]);
                else
                {
                    int pos = Math.Clamp((int)((inicio[i + 1] - PausaEntreFrases / 2) * Sr), 0, lista.Count);
                    lista.InsertRange(pos, new float[n]);
                    for (int k = i + 1; k < inicio.Length; k++) inicio[k] += (double)n / Sr;
                }
                mudou = true;
            }
            return mudou ? lista.ToArray() : voz;
        }

        // 👥 duas vozes ao mesmo tempo: cada uma no mesmo volume, somadas
        // ja = vozes que já estão em a além da 1ª: cada voz entra com o mesmo peso (os três juntos não deixam a última mais alta)
        static void Misturar(ref float[] a, float[] b, int ja = 1)
        {
            if (b == null || b.Length == 0) return;
            if (a == null) { a = b; return; }
            Nivelar(a); Nivelar(b);
            var r = new float[Math.Max(a.Length, b.Length)];
            for (int i = 0; i < r.Length; i++) r[i] = (ja >= 2 ? 1.6f : 1.44f) * ((i < a.Length ? a[i] : 0) * ja + (i < b.Length ? b[i] : 0)) / (ja + 1);
            a = r;
        }

        // falas de vozes diferentes (gravações, motores) no mesmo volume: pela média da parte com som, sem estourar
        static void Nivelar(float[] a)
        {
            double s = 0; int n = 0;
            foreach (var x in a) if (Math.Abs(x) > 0.01f) { s += x * x; n++; }
            if (n == 0) return;
            double rms = Math.Sqrt(s / n), pico = a.Max(Math.Abs);
            float k = (float)Math.Min(0.12 / Math.Max(1e-6, rms), 0.95 / Math.Max(1e-6, pico));
            for (int i = 0; i < a.Length; i++) a[i] *= k;
        }

        // onde começa cada frase dentro de um áudio gravado (segundos): divide pelo tamanho das frases e encosta na pausa mais perto
        static double[] InicioPorPausas(float[] a, List<string> fr)
        {
            var ofs = new double[fr.Count];
            if (fr.Count <= 1) return ofs;
            int jan = Sr / Qps, nq = a.Length / jan;
            var vol = new double[nq];
            for (int k = 0; k < nq; k++) { double s = 0; for (int i = k * jan; i < (k + 1) * jan; i++) s += a[i] * a[i]; vol[k] = Math.Sqrt(s / jan); }
            var ativos = vol.Where(v => v > 0.005).OrderBy(v => v).ToArray();
            double p90 = ativos.Length > 0 ? ativos[Math.Min(ativos.Length - 1, (int)(ativos.Length * 0.9))] : 1;
            var pausas = new List<(int ini, int fim)>();
            for (int k = 2; k < nq; k++)
            {
                if (vol[k] / p90 > 0.06) continue;
                int j = k; while (j < nq && vol[j] / p90 <= 0.06) j++;
                if (j - k >= 3) pausas.Add((k, j));
                k = j;
            }
            double dur = (double)a.Length / Sr; int letras = Math.Max(1, fr.Sum(f => f.Length)); double acum = 0;
            for (int i = 0; i < fr.Count; i++)
            {
                double est = dur * acum / letras;
                if (i > 0)
                {
                    var cand = pausas.Select(q => (meio: (q.ini + q.fim) / 2.0 / Qps, dur: (q.fim - q.ini) / (double)Qps))
                                     .Where(q => Math.Abs(q.meio - est) < 1.8 && q.meio > ofs[i - 1] + 0.6).ToList();
                    if (cand.Count > 0) est = cand.OrderByDescending(q => q.dur * 2.0 - Math.Abs(q.meio - est)).First().meio;
                    ofs[i] = Math.Max(est, ofs[i - 1] + 0.6);
                }
                acum += fr[i].Length;
            }
            return ofs;
        }

        static int Nivel(double x) => x < 0.12 ? 0 : x < 0.35 ? 1 : x < 0.7 ? 2 : 3;
        static double Suave(double x) { x = Math.Clamp(x, 0, 1); return x * x * (3 - 2 * x); }

        static Bitmap Carregar(string arq)
        {
            using var img = Image.FromFile(arq);
            var b = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b)) g.DrawImage(img, 0, 0, img.Width, img.Height);
            return b;
        }

        static Bitmap PArgb(Bitmap o)
        {
            var b = new Bitmap(o.Width, o.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(b)) { g.CompositingMode = CompositingMode.SourceCopy; g.DrawImageUnscaled(o, 0, 0); }
            return b;
        }

        // amplia o pedaço (x0, y0, W/z × H/z) da cena para o quadro inteiro — bicúbico (Catmull-Rom), em paralelo
        static void Ampliar(byte[] src, int sw, int sh, Bitmap destino, double x0, double y0, double z)
        {
            static void Pesos(double p, out int i0, out float w0, out float w1, out float w2, out float w3)
            {
                i0 = (int)Math.Floor(p) - 1; float t = (float)(p - Math.Floor(p));
                float t2 = t * t, t3 = t2 * t;
                w0 = (-t3 + 2 * t2 - t) / 2; w1 = (3 * t3 - 5 * t2 + 2) / 2; w2 = (-3 * t3 + 4 * t2 + t) / 2; w3 = (t3 - t2) / 2;
            }
            var xi = new int[W * 4]; var xw = new float[W * 4];
            for (int x = 0; x < W; x++)
            {
                Pesos(x0 + (x + 0.5) / z - 0.5, out int i0, out xw[x * 4], out xw[x * 4 + 1], out xw[x * 4 + 2], out xw[x * 4 + 3]);
                for (int k = 0; k < 4; k++) xi[x * 4 + k] = Math.Clamp(i0 + k, 0, sw - 1) * 4;
            }
            var d = destino.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            int ds = d.Stride; IntPtr dp = d.Scan0; int ss = sw * 4;
            System.Threading.Tasks.Parallel.For(0, H, y =>
            {
                Pesos(y0 + (y + 0.5) / z - 0.5, out int j0, out float v0, out float v1, out float v2, out float v3);
                Span<float> vw = stackalloc float[] { v0, v1, v2, v3 };
                Span<int> lin = stackalloc int[4];
                for (int k = 0; k < 4; k++) lin[k] = Math.Clamp(j0 + k, 0, sh - 1) * ss;
                var linha = new byte[W * 4];
                for (int x = 0; x < W; x++)
                {
                    float b = 0, g = 0, r = 0;
                    for (int ky = 0; ky < 4; ky++)
                    {
                        int L = lin[ky]; float hb = 0, hg = 0, hr = 0;
                        for (int kx = 0; kx < 4; kx++)
                        {
                            int i = L + xi[x * 4 + kx]; float w = xw[x * 4 + kx];
                            hb += src[i] * w; hg += src[i + 1] * w; hr += src[i + 2] * w;
                        }
                        b += hb * vw[ky]; g += hg * vw[ky]; r += hr * vw[ky];
                    }
                    int o = x * 4;
                    linha[o] = (byte)Math.Clamp((int)(b + 0.5f), 0, 255); linha[o + 1] = (byte)Math.Clamp((int)(g + 0.5f), 0, 255);
                    linha[o + 2] = (byte)Math.Clamp((int)(r + 0.5f), 0, 255); linha[o + 3] = 255;
                }
                Marshal.Copy(linha, 0, dp + y * ds, W * 4);
            });
            destino.UnlockBits(d);
        }

        // pixels já pré-multiplicados (camadas transparentes)
        static byte[] PixelsP(Bitmap b)
        {
            var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            var px = new byte[d.Stride * b.Height];
            Marshal.Copy(d.Scan0, px, 0, px.Length);
            b.UnlockBits(d);
            return px;
        }

        // camada (pré-multiplicada) por cima do fundo (opaco) → destino
        static void Compor(byte[] fundo, byte[] camada, byte[] dest)
        {
            int n = fundo.Length / 4, faixa = 8192;
            Parallel.For(0, (n + faixa - 1) / faixa, f =>
            {
                int fim = Math.Min(n, (f + 1) * faixa) * 4;
                for (int i = f * faixa * 4; i < fim; i += 4)
                {
                    int a = camada[i + 3];
                    if (a == 255) { dest[i] = camada[i]; dest[i + 1] = camada[i + 1]; dest[i + 2] = camada[i + 2]; }
                    else if (a == 0) { dest[i] = fundo[i]; dest[i + 1] = fundo[i + 1]; dest[i + 2] = fundo[i + 2]; }
                    else
                    {
                        int r = 255 - a;
                        dest[i] = (byte)(camada[i] + (fundo[i] * r + 127) / 255);
                        dest[i + 1] = (byte)(camada[i + 1] + (fundo[i + 1] * r + 127) / 255);
                        dest[i + 2] = (byte)(camada[i + 2] + (fundo[i + 2] * r + 127) / 255);
                    }
                    dest[i + 3] = 255;
                }
            });
        }

        // quadro do movimento: cor (JPG) + transparência (PNG cinza)
        static Bitmap CarregarComAlfa(string cor, string alfa)
        {
            var b = Carregar(cor);
            using var am = Carregar(alfa);
            var db = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            var da = am.LockBits(new Rectangle(0, 0, am.Width, am.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var pb = new byte[db.Stride * b.Height]; var pa = new byte[da.Stride * am.Height];
            Marshal.Copy(db.Scan0, pb, 0, pb.Length); Marshal.Copy(da.Scan0, pa, 0, pa.Length);
            for (int i = 0; i < pb.Length && i < pa.Length; i += 4) pb[i + 3] = pa[i + 2];
            Marshal.Copy(pb, 0, db.Scan0, pb.Length);
            b.UnlockBits(db); am.UnlockBits(da);
            return b;
        }

        // o cenário vivo: o FFmpeg lê o vídeo em laço, já no tamanho do quadro, e entrega um quadro BGRA de cada vez
        sealed class Vivo : IDisposable
        {
            readonly Process p; readonly Stream s; readonly byte[] buf; bool fim;
            public Vivo(string arq, int w, int h, int qps)
            {
                var vf = $"scale={w}:{h}:force_original_aspect_ratio=increase:flags=bicubic,crop={w}:{h}:(iw-{w})/2:'min(ih-{h},max(0,ih*0.58-{h}/2))',fps={qps},format=bgra";
                var psi = new ProcessStartInfo(Transmissor.Ffmpeg, $"-hide_banner -loglevel error -stream_loop -1 -i \"{arq}\" -an -vf \"{vf}\" -f rawvideo pipe:1")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                p = Process.Start(psi);
                p.ErrorDataReceived += (o, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) Registro.Info("cenário vivo: " + e.Data); };
                p.BeginErrorReadLine();
                s = p.StandardOutput.BaseStream; buf = new byte[w * h * 4];
            }
            // o próximo quadro (se o vídeo falhar, devolve null e a cena usa a imagem parada)
            public byte[] Proximo()
            {
                if (fim) return null;
                int lidos = 0;
                while (lidos < buf.Length) { int k = s.Read(buf, lidos, buf.Length - lidos); if (k <= 0) { fim = true; return null; } lidos += k; }
                return buf;
            }
            public void Dispose() { try { if (!p.HasExited) p.Kill(true); } catch { } p.Dispose(); }
        }

        static byte[] Pixels(Bitmap b)
        {
            var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var px = new byte[d.Stride * b.Height];
            Marshal.Copy(d.Scan0, px, 0, px.Length);
            b.UnlockBits(d);
            return px;
        }

        static void PorAlfa(Bitmap b, byte[] alfa)
        {
            var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            var px = new byte[d.Stride * b.Height];
            Marshal.Copy(d.Scan0, px, 0, px.Length);
            for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++) px[y * d.Stride + x * 4 + 3] = (byte)(px[y * d.Stride + x * 4 + 3] * alfa[y * b.Width + x] / 255);
            Marshal.Copy(px, 0, d.Scan0, px.Length);
            b.UnlockBits(d);
        }

        // desfoque (3 passadas de caixa ≈ gaussiano) numa máscara
        static byte[] Desfocar(byte[] m, int w, int h, int r)
        {
            var a = m.Select(x => (float)x).ToArray(); var t = new float[a.Length];
            for (int passada = 0; passada < 3; passada++)
            {
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float s = 0; int n = 0;
                        for (int k = -r; k <= r; k++) { int xx = x + k; if (xx >= 0 && xx < w) { s += a[y * w + xx]; n++; } else n++; }
                        t[y * w + x] = s / n;
                    }
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float s = 0; int n = 0;
                        for (int k = -r; k <= r; k++) { int yy = y + k; if (yy >= 0 && yy < h) { s += t[yy * w + x]; n++; } else n++; }
                        a[y * w + x] = s / n;
                    }
            }
            return a.Select(x => (byte)Math.Clamp(Math.Round(x), 0, 255)).ToArray();
        }

        static byte[] Elipse(int w, int h, double x0, double y0, double x1, double y1, double corteY = double.MaxValue)
        {
            var m = new byte[w * h];
            double cx = (x0 + x1) / 2, cy = (y0 + y1) / 2, rx = (x1 - x0) / 2, ry = (y1 - y0) / 2;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    double dx = (x + 0.5 - cx) / rx, dy = (y + 0.5 - cy) / ry;
                    if (dx * dx + dy * dy <= 1 && y < corteY) m[y * w + x] = 255;
                }
            return m;
        }

        // cor da pele em volta do olho: mediana de pontos num anel fora do olho (sem sobrancelha, cílios nem óculos)
        static Color Pele(byte[] px, int bw, int bh, double cx, double cy, double rx, double ry)
        {
            var am = new List<(int r, int g, int b)>();
            for (int ang = 0; ang < 360; ang += 10)
            {
                double a = ang * Math.PI / 180;
                int x = (int)(cx + 1.35 * rx * Math.Cos(a)), y = (int)(cy + 1.3 * ry * Math.Sin(a));
                double r = 0, g = 0, b = 0; int n = 0;
                for (int yy = y - 2; yy <= y + 2; yy++)
                    for (int xx = x - 2; xx <= x + 2; xx++)
                    {
                        if (xx < 0 || yy < 0 || xx >= bw || yy >= bh) continue;
                        int i = (yy * bw + xx) * 4; b += px[i]; g += px[i + 1]; r += px[i + 2]; n++;
                    }
                if (n == 0) continue;
                r /= n; g /= n; b /= n;
                double lum = 0.3 * r + 0.59 * g + 0.11 * b;
                if (lum > 120 && lum < 235 && r > b + 25) am.Add(((int)r, (int)g, (int)b));
            }
            if (am.Count == 0) return Color.FromArgb(238, 180, 150);
            int Med(IEnumerable<int> v) { var o = v.OrderBy(x => x).ToArray(); return o[o.Length / 2]; }
            return Color.FromArgb(Med(am.Select(c => c.r)), Med(am.Select(c => c.g)), Med(am.Select(c => c.b)));
        }

        // pálpebra descendo até a fração p do olho (1 = fechado), com a linha dos cílios
        static (Bitmap img, float x, float y) Palpebra(byte[] px, int bw, int bh, double cx, double cy, double rx, double ry, double p)
        {
            var cor = Pele(px, bw, bh, cx, cy, rx, ry);
            double rx2 = rx + 7, ry2 = ry + 7; const int o = 4;
            int w = (int)(2 * rx2) + 8, h = (int)(2 * ry2) + 8;
            double corte = o + 2 * ry2 * p;
            var b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            Color Mult(double f) => Color.FromArgb(255, Math.Min(255, (int)(cor.R * f)), Math.Min(255, (int)(cor.G * f)), Math.Min(255, (int)(cor.B * f)));
            Color clara = Mult(1.04), sombra = Mult(0.9);
            using (var g = Graphics.FromImage(b))
            {
                for (int y = 0; y < h; y++)
                {
                    double t = Math.Pow(Math.Clamp((y - o) / Math.Max(1, corte - o), 0, 1), 2.2);
                    using var pen = new Pen(Color.FromArgb(255, (int)(clara.R + (sombra.R - clara.R) * t), (int)(clara.G + (sombra.G - clara.G) * t), (int)(clara.B + (sombra.B - clara.B) * t)));
                    g.DrawLine(pen, 0, y, w, y);
                }
            }
            PorAlfa(b, Desfocar(Elipse(w, h, o, o, o + 2 * rx2, o + 2 * ry2, corte), w, h, 2));
            using (var g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                double mx = o + rx2, my = o + ry2;
                var pts = new PointF[21];
                if (p >= 1)
                    for (int s = 0; s <= 20; s++) pts[s] = new PointF((float)(mx - rx * Math.Cos(Math.PI * s / 20)), (float)(my + 2 + ry * 0.32 * Math.Sin(Math.PI * s / 20)));
                else
                {
                    double yb = corte - o - ry2, meia = rx2 * Math.Sqrt(Math.Max(0, 1 - (yb / ry2) * (yb / ry2))) - 3;
                    for (int s = 0; s <= 20; s++) pts[s] = new PointF((float)(mx - meia * Math.Cos(Math.PI * s / 20)), (float)(corte - 1 + 3 * Math.Sin(Math.PI * s / 20)));
                }
                using var pen = new Pen(Color.FromArgb(255, 58, 34, 24), 5) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLines(pen, pts);
            }
            return (b, (float)(cx - rx2 - o), (float)(cy - ry2 - o));
        }

        // (0.0.7) olhar de lado: o mesmo olho com a íris deslocada (frac −1 = toda para a esquerda, +1 = toda para a direita).
        // A íris é achada pela cor (a parte escura do olho; a linha mais larga = diâmetro, a pupila dá a altura); o branco
        // de cada linha preenche onde ela estava; a linha dos cílios (em cima) fica do original. null = não achou a íris.
        static (Bitmap img, float x, float y)? Olhar(byte[] px, int bw, int bh, double cx, double cy, double rx, double ry, double frac)
        {
            int x0 = (int)(cx - rx - 3), y0 = (int)(cy - ry - 3), x1 = (int)(cx + rx + 4), y1 = (int)(cy + ry + 4);
            if (x0 < 0 || y0 < 0 || x1 > bw || y1 > bh) return null;
            int w = x1 - x0, h = y1 - y0;
            var R = new double[w * h]; var G = new double[w * h]; var B = new double[w * h];
            var lum = new double[w * h]; var sat = new double[w * h]; var rr = new double[w * h]; var ny = new double[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x, j = ((y + y0) * bw + x + x0) * 4;
                    B[i] = px[j]; G[i] = px[j + 1]; R[i] = px[j + 2];
                    lum[i] = 0.3 * R[i] + 0.59 * G[i] + 0.11 * B[i];
                    sat[i] = Math.Max(R[i], Math.Max(G[i], B[i])) - Math.Min(R[i], Math.Min(G[i], B[i]));
                    double nx = (x + x0 + 0.5 - cx) / rx; ny[i] = (y + y0 + 0.5 - cy) / ry; rr[i] = Math.Sqrt(nx * nx + ny[i] * ny[i]);
                }
            bool Escuro(int i) => rr[i] < 0.86 && (lum[i] < 160 || sat[i] > 110);
            double sy = 0; int ne = 0;
            for (int i = 0; i < w * h; i++) if (Escuro(i)) { sy += i / w; ne++; }
            if (ne < 20) return null;
            double icy = sy / ne, larg = 0, icx = cx - x0;
            for (int y = Math.Max(0, (int)(icy - ry * 0.35)); y < Math.Min(h, (int)(icy + ry * 0.35)); y++)
            {
                var xs = Enumerable.Range(0, w).Where(x => Escuro(y * w + x)).ToArray();
                if (xs.Length < 3) continue;
                double lo = xs[(int)(xs.Length * 0.02)], hi = xs[(int)(xs.Length * 0.98)];
                if (hi - lo > larg) { larg = hi - lo; icx = (hi + lo) / 2; }
            }
            if (larg < rx * 0.4) return null;
            double sp = 0; int np = 0;
            for (int i = 0; i < w * h; i++) if (rr[i] < 0.8 && lum[i] < 60) { sp += i / w; np++; }
            if (np > 10) icy = sp / np;
            double ir = (larg / 2 + 1.5) * 1.1;
            double Di(int x, int y) => Math.Sqrt((x - icx) * (x - icx) + (y - icy) * (y - icy));
            // o branco de cada linha (com a sombra da pálpebra), e o geral para as linhas sem branco
            var cor = new (double r, double g, double b)[h]; double gr = 0, gg = 0, gb = 0; int gn = 0;
            for (int y = 0; y < h; y++)
            {
                double r = 0, g = 0, b = 0; int n = 0;
                for (int x = 0; x < w; x++) { int i = y * w + x; if (rr[i] < 0.95 && lum[i] > 165 && sat[i] < 80 && Di(x, y) > ir) { r += R[i]; g += G[i]; b += B[i]; n++; } }
                gr += r; gg += g; gb += b; gn += n;
                cor[y] = n >= 3 ? (r / n, g / n, b / n) : (-1, 0, 0);
            }
            if (gn == 0) { gr = 235; gg = 230; gb = 225; gn = 1; }
            for (int y = 0; y < h; y++) if (cor[y].r < 0) cor[y] = (gr / gn, gg / gn, gb / gn);
            var olho = new bool[w * h]; var cilio = new bool[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x; double d = Di(x, y);
                    cilio[i] = rr[i] > 0.7 && lum[i] < 95 && d > ir + 1 && ny[i] < -0.3;
                    olho[i] = rr[i] < 1 && ((lum[i] > 165 && sat[i] < 80) || d < ir * 1.25) && !cilio[i];
                }
            double dx = frac * rx * 0.28;
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            var o = new byte[bd.Stride * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    double r = R[i], g = G[i], b = B[i];
                    if (olho[i]) { (r, g, b) = cor[y]; }
                    double dis = Math.Sqrt((x - dx - icx) * (x - dx - icx) + (y - icy) * (y - icy));
                    double al = olho[i] ? Math.Clamp(ir + 0.5 - dis, 0, 1) : 0;
                    if (al > 0)
                    {
                        int sx = Math.Clamp((int)Math.Round(x - dx), 0, w - 1), k = y * w + sx;
                        r = r * (1 - al) + R[k] * al; g = g * (1 - al) + G[k] * al; b = b * (1 - al) + B[k] * al;
                    }
                    double a = Math.Clamp((1.0 - rr[i]) / 0.07, 0, 1);
                    int q = y * bd.Stride + x * 4;
                    o[q] = (byte)Math.Clamp(b, 0, 255); o[q + 1] = (byte)Math.Clamp(g, 0, 255); o[q + 2] = (byte)Math.Clamp(r, 0, 255); o[q + 3] = (byte)(255 * a);
                }
            Marshal.Copy(o, 0, bd.Scan0, o.Length);
            bmp.UnlockBits(bd);
            return (bmp, x0, y0);
        }

        // (0.0.7) quem escuta vira a cabeça de leve para quem fala: inclina (gira pelo pescoço, em pX,pY) e o rosto
        // anda um pouco para o lado (o meio do rosto anda, a borda da cabeça fica: parece que virou).
        // Coordenadas da imagem do corpo; ed = distância entre os olhos (dá o tamanho da cabeça). O corpo não mexe.
        static double PesoInclina(double x, double y, double pX, double pY, double rX, double ed)
            => Suave((pY - y) / (0.6 * ed)) * (1 - Suave((Math.Abs(x - rX) - 1.6 * ed) / (0.6 * ed)));
        static double PesoRosto(double x, double y, double rX, double rY, double ed)
        {
            double dd = Math.Sqrt((x - rX) * (x - rX) + (y - rY) * (y - rY) / 1.3) / ed;
            return 1 - Suave((dd - 0.9) / 0.8);
        }
        static Bitmap Virar(Bitmap corpo, double pX, double pY, double rX, double rY, double ed, double ang, double dx)
        {
            int w = corpo.Width, h = corpo.Height;
            var r = new Rectangle(0, 0, w, h);
            var ds = corpo.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            int st = ds.Stride; var a = new byte[st * h]; Marshal.Copy(ds.Scan0, a, 0, a.Length); corpo.UnlockBits(ds);
            var o = (byte[])a.Clone();
            double R = 2.3 * ed;
            int x0 = Math.Max(0, (int)(rX - R)), x1 = Math.Min(w - 1, (int)(rX + R));
            int y0 = Math.Max(0, (int)(rY - 3.2 * ed)), y1 = Math.Min(h - 1, (int)Math.Ceiling(pY));
            Parallel.For(y0, y1 + 1, y =>
            {
                for (int x = x0; x <= x1; x++)
                {
                    double wr = PesoInclina(x, y, pX, pY, rX, ed);
                    if (wr <= 0) continue;
                    // de onde vem este pixel: desfaz o giro do rosto e depois a inclinação
                    double qx = x - dx * PesoRosto(x, y, rX, rY, ed) * wr, qy = y;
                    double t = ang * wr, c = Math.Cos(t), s = Math.Sin(t), ux = qx - pX, uy = qy - pY;
                    double sx = pX + c * ux + s * uy, sy = pY - s * ux + c * uy;
                    int ix = (int)Math.Floor(sx), iy = (int)Math.Floor(sy); double fx = sx - ix, fy = sy - iy;
                    int q = y * st + x * 4;
                    for (int k = 0; k < 4; k++)
                    {
                        double v = 0;
                        for (int j = 0; j < 4; j++)
                        {
                            int xx = ix + (j & 1), yy = iy + (j >> 1);
                            if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                            v += a[yy * st + xx * 4 + k] * ((j & 1) == 1 ? fx : 1 - fx) * ((j >> 1) == 1 ? fy : 1 - fy);
                        }
                        o[q + k] = (byte)Math.Clamp(Math.Round(v), 0, 255);
                    }
                }
            });
            var b = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            var bd = b.LockBits(r, ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            Marshal.Copy(o, 0, bd.Scan0, o.Length); b.UnlockBits(bd);
            return b;
        }

        // caixa da legenda: "Nome: fala", quebrando as linhas
        static Bitmap Legenda(string nome, string fala, int topoCena, int altMin, Color? corNome = null)
        {
            using var f = new Font("Segoe UI", 46, FontStyle.Regular, GraphicsUnit.Pixel);
            using var fb = new Font("Segoe UI", 46, FontStyle.Bold, GraphicsUnit.Pixel);
            var sf = (StringFormat)StringFormat.GenericTypographic.Clone(); sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
            var linhas = new List<string>();
            using (var tmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(tmp))
            {
                float larg = g.MeasureString(nome + " ", fb, 5000, sf).Width;
                var atual = "";
                foreach (var pal in fala.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    var t2 = (atual + " " + pal).Trim();
                    float l = g.MeasureString(t2, f, 5000, sf).Width + (linhas.Count == 0 ? larg : 0);
                    if (l > LargCaixa - 110 && atual != "") { linhas.Add(atual); atual = pal; }
                    else atual = t2;
                }
                linhas.Add(atual);
            }
            int alt = Math.Max(altMin, 40 + 62 * linhas.Count);
            var b = new Bitmap(W, alt + 8, PixelFormat.Format32bppPArgb);   // só a faixa da caixa (desenhada em y = topo)
            float cx0 = (W - LargCaixa) / 2f;
            using (var g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                const int topo = 2;
                using var caminho = Arredondado(new RectangleF(cx0, topo, LargCaixa, alt), 30);
                using (var fundo = new SolidBrush(Color.FromArgb(255, 252, 244))) g.FillPath(fundo, caminho);
                using (var borda = new Pen(Color.FromArgb(214, 169, 58), 4)) g.DrawPath(borda, caminho);
                float y = topo + (alt - 62 * linhas.Count) / 2f - 2;
                using var cNome = new SolidBrush(corNome ?? Color.FromArgb(50, 50, 64));
                using var cTexto = new SolidBrush(Color.FromArgb(59, 42, 32));
                for (int k = 0; k < linhas.Count; k++)
                {
                    float x = cx0 + 50;
                    if (k == 0)
                    {
                        g.DrawString(nome + " ", fb, cNome, x, y, sf);
                        x += g.MeasureString(nome + " ", fb, 5000, sf).Width;
                    }
                    g.DrawString(linhas[k], f, cTexto, x, y, sf);
                    y += 62;
                }
            }
            return b;
        }

        // largura da caixa da legenda: quase a tela toda em pé; no deitado, centralizada e mais estreita (fica mais fácil de ler)
        static int LargCaixa => Deitado ? 1440 : W - 40;

        static GraphicsPath Arredondado(RectangleF r, float raio)
        {
            var c = new GraphicsPath(); float d = raio * 2;
            c.AddArc(r.X, r.Y, d, d, 180, 90); c.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            c.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); c.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            c.CloseFigure(); return c;
        }

        static Bitmap Marca()
        {
            var b = new Bitmap(300, 80, PixelFormat.Format32bppPArgb);   // desenhada em (W - 333, 33)
            using var g = Graphics.FromImage(b);
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TranslateTransform(-(W - 333), -33);
            using (var c = Arredondado(new RectangleF(W - 330, 36, 294, 72), 22))
            using (var br = new SolidBrush(Color.FromArgb(200, 27, 21, 41))) g.FillPath(br, c);
            var ic = Path.Combine(Program.Pasta, "web", "img", "icone-192.png");
            if (File.Exists(ic)) using (var i = Image.FromFile(ic)) g.DrawImage(i, W - 320, 44, 56, 56);
            using var f = new Font("Segoe UI", 30, FontStyle.Bold, GraphicsUnit.Pixel);
            using var sf = (StringFormat)StringFormat.GenericTypographic.Clone();
            using (var ouro = new SolidBrush(Color.FromArgb(255, 217, 90))) g.DrawString("Clara ", f, ouro, W - 254, 54, sf);
            float lx = g.MeasureString("Clara ", f, 500, sf).Width;
            using (var lil = new SolidBrush(Color.FromArgb(212, 184, 255))) g.DrawString("Studio", f, lil, W - 254 + lx + 6, 54, sf);
            return b;
        }

        static Bitmap Redimensionar(Bitmap o, double s)
        {
            var b = new Bitmap(Math.Max(1, (int)Math.Round(o.Width * s)), Math.Max(1, (int)Math.Round(o.Height * s)), PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(b);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using var atr = new ImageAttributes(); atr.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(o, new Rectangle(0, 0, b.Width, b.Height), 0, 0, o.Width, o.Height, GraphicsUnit.Pixel, atr);
            return b;
        }

        static void Desenhar(Pedido ped, List<string> frases, string[] quemFrase, List<string> gestosPedidos, double[] iniFrase, List<(double ini, bool close, string alvo)> planos,
                             double[] vol, int nq, double total, string wav, string cod, string saida, CancellationToken ct)
        {
            Estado = "Montando a cena…";
            if (ped.Deitado) { W = 1920; H = 1080; } else { W = 1080; H = 1920; }
            bool conversa = ped.Falas != null;
            double kc = Deitado ? 0.6 : 1.0;   // no deitado os personagens ficam menores (a tela é mais baixa)
            // quem aparece: quem fala (na conversa, os 2 ou 3 do roteiro) + os escolhidos, da esquerda para a direita
            var todos = Pacotes();
            var falantes = quemFrase.ToHashSet();
            var presentes = todos.Where(x => falantes.Contains(x.Id) || (!conversa && ped.Presentes.Contains(x.Id))).ToList();
            var cen = Cenarios().FirstOrDefault(x => x.Id == ped.Cenario) ?? Cenarios().FirstOrDefault() ?? throw new Exception("nenhum cenário ligado (veja Animação › Cenários)");
            double chao = Deitado ? Num(cen.J, "chao169", H - 48) : Num(cen.J, "chao", 1830);
            int n = presentes.Count;
            double[] xs = Deitado
                        ? (n == 1 ? new[] { 960.0 } : n == 2 ? new[] { 760.0, 1160 } : n == 3 ? new[] { 600.0, 960, 1320 } : Enumerable.Range(0, n).Select(i => 420 + 1080.0 * i / (n - 1)).ToArray())
                        : (n == 1 ? new[] { 540.0 } : n == 2 ? new[] { 330.0, 730 } : n == 3 ? new[] { 235.0, 535, 790 } : Enumerable.Range(0, n).Select(i => 150 + 780.0 * i / (n - 1)).ToArray());
            // gesto de cada frase (só os que quem fala tem); o antigo "acenar" vira acenando na 1ª frase
            var gestos = frases.Select((_, i) =>
            {
                var ge = gestosPedidos != null && i < gestosPedidos.Count ? gestosPedidos[i] ?? "" : "";
                return Poses(presentes.First(x => x.Id == quemFrase[i])).Contains(ge) ? ge : "";
            }).ToList();
            if (!conversa && ped.Acenar && gestos.Count > 0 && gestos.All(x => x == "") && Poses(presentes.First(x => x.Id == ped.Falante)).Contains("acenando")) gestos[0] = "acenando";
            if (gestos.Any(x => x != "")) Registro.Info("bonequinhos: gestos " + string.Join(",", gestos.Select(x => x == "" ? "-" : x)));
            var atores = new List<Ator>();
            for (int i = 0; i < n; i++)
            {
                var pc = presentes[i]; var j = pc.J; var ro = Obj(j, "rosto");
                double pes = Num(j, "pes", 1650), s = Num(j, "altura", 1100) / pes * (n == 1 ? 1.12 : 1.0) * kc;
                var a = new Ator { P = pc, S = s };
                a.X0 = xs[i] - ro[0].GetDouble() * s; a.Y0 = chao - pes * s;
                a.Corpo = Carregar(Path.Combine(pc.Pasta, Txt(j, "corpo")));
                // a pose dele em cada frase: o gesto nas frases dele; parado quando outro fala
                a.GestoFrase = frases.Select((_, k) => quemFrase[k] == pc.Id ? gestos[k] : "").ToList();
                foreach (var ge in a.GestoFrase.Where(x => x != "").Distinct())
                    a.Poses[ge] = Carregar(Path.Combine(pc.Pasta, Obj(j, "poses").GetProperty(ge).GetString()));
                if (j.TryGetProperty("posesSemBoca", out var sbj) && sbj.ValueKind == JsonValueKind.Array) a.SemBoca = sbj.EnumerateArray().Select(x => x.GetString()).ToHashSet();
                // movimentos dos gestos (vídeo do Grok: parado → gesto), cada quadro carregado só quando aparece
                if (j.TryGetProperty("movimentos", out var mvj) && mvj.ValueKind == JsonValueKind.Object)
                    foreach (var mp in mvj.EnumerateObject())
                        if (a.GestoFrase.Contains(mp.Name) && Num(mp.Value, "quadros", 0) > 1)
                            a.Movs[mp.Name] = (Path.Combine(pc.Pasta, Txt(mp.Value, "pasta")), (int)Num(mp.Value, "quadros", 0), Num(mp.Value, "qps", 12), Num(mp.Value, "escala", 1));
                a.Olhos = Obj(j, "olhos").EnumerateArray().Select(e => (a.X0 + e[0].GetDouble() * s, a.Y0 + e[1].GetDouble() * s, e[2].GetDouble() * s, e[3].GetDouble() * s)).ToList();
                a.Rosto = (a.X0 + ro[0].GetDouble() * s, a.Y0 + ro[1].GetDouble() * s);
                atores.Add(a);
            }
            // quem fala em cada frase (posição na lista de atores)
            var iQuem = quemFrase.Select(id => atores.FindIndex(a => a.P.Id == id)).ToArray();
            // deitado: usa o cenário deitado se houver; senão o em pé, recortado na faixa do meio (até chegar a versão 16:9)
            var cj = cen.J;
            var tempo = TempoEscolhido(cen, ped.Tempo);
            if (tempo != null) { cj = cen.J.GetProperty("tempos").GetProperty(tempo); Registro.Info("bonequinhos: cenário " + cen.Id + " no tempo " + tempo); }
            // (o cenário da paróquia pode ter só uma das imagens: a outra é recortada dela)
            var arqFundo = Deitado ? Txt(cj, "fundo169") ?? Txt(cj, "fundo") ?? Txt(cen.J, "fundo169") ?? Txt(cen.J, "fundo")
                                   : Txt(cj, "fundo") ?? Txt(cen.J, "fundo") ?? Txt(cj, "fundo169") ?? Txt(cen.J, "fundo169");
            // o fundo parado: cobre o quadro; se sobrar altura, a faixa mostrada fica um pouco abaixo do meio (onde está o chão)
            byte[] fundoPx;
            using (var fundo = Carregar(Path.Combine(cen.Pasta, arqFundo)))
            using (var fb = new Bitmap(W, H, PixelFormat.Format32bppPArgb))
            {
                double fs = Math.Max((double)W / fundo.Width, (double)H / fundo.Height);
                float fw = (float)(fundo.Width * fs), fh = (float)(fundo.Height * fs);
                float oy = fh > H ? (float)Math.Clamp(H / 2.0 - fh * 0.58, H - fh, 0) : (H - fh) / 2;
                using (var g0 = Graphics.FromImage(fb))
                {
                    g0.InterpolationMode = InterpolationMode.HighQualityBicubic; g0.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g0.DrawImage(fundo, (W - fw) / 2, oy, fw, fh);
                }
                fundoPx = PixelsP(fb);
            }
            // cenário vivo: vídeo em laço (já montado "vai e volta" no pacote) no lugar da imagem parada
            string arqVivo = null;
            if (ped.Vivo)
            {
                // o vídeo do outro formato só entra se este formato não tiver imagem própria (senão fica a imagem, mais nítida)
                var v = Deitado ? Txt(cj, "vivo169") ?? (Txt(cj, "fundo169") == null ? Txt(cj, "vivo") : null)
                                : Txt(cj, "vivo") ?? (Txt(cj, "fundo") == null ? Txt(cj, "vivo169") : null);
                if (v != null && File.Exists(Path.Combine(cen.Pasta, v))) arqVivo = Path.Combine(cen.Pasta, v);
            }
            var quadrosMov = new Dictionary<string, Bitmap>();
            Bitmap QuadroMov(Ator a, string ge, int i)
            {
                var chave = a.P.Id + "/" + ge + "#" + i;
                if (!quadrosMov.TryGetValue(chave, out var b))
                    quadrosMov[chave] = b = CarregarComAlfa(Path.Combine(a.Movs[ge].pasta, $"{i:00}.jpg"), Path.Combine(a.Movs[ge].pasta, $"{i:00}_a.png"));
                return b;
            }
            // os personagens numa camada transparente (sombra + corpo); os mais altos atrás e quem faz gesto na frente
            // (a mão não some atrás de quem está do lado). st = a pose de cada ator (gesto, quadro do movimento)
            byte[] Camada((string ge, int iq, int cab)[] st)
            {
                using var b = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
                using (var g1 = Graphics.FromImage(b))
                {
                    g1.InterpolationMode = InterpolationMode.HighQualityBicubic; g1.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g1.SmoothingMode = SmoothingMode.AntiAlias; g1.CompositingQuality = CompositingQuality.HighQuality;
                    using var atr = new ImageAttributes(); atr.SetWrapMode(WrapMode.TileFlipXY);
                    foreach (var ia in Enumerable.Range(0, n).OrderBy(x => st[x].ge != "" ? 1 : 0).ThenByDescending(x => Num(atores[x].P.J, "altura", 1100)))
                    {
                        var a = atores[ia]; var (ge, iq, cab) = st[ia];
                        float sl = (float)(a.Corpo.Width * a.S * 0.62);
                        using (var cam = new GraphicsPath())
                        {
                            cam.AddEllipse((float)a.Rosto.x - sl / 2, (float)(chao - 26 * kc), sl, (float)(52 * kc));
                            using var pb = new PathGradientBrush(cam) { CenterColor = Color.FromArgb(120, 20, 12, 8), SurroundColors = new[] { Color.FromArgb(0, 20, 12, 8) } };
                            g1.FillPath(pb, cam);
                        }
                        Bitmap img = cab != 0 && a.Cabecas != null && a.Cabecas.TryGetValue(cab, out var cv) ? cv : a.Corpo; double esc = 1;
                        if (ge != "")
                        {
                            if (iq >= 0 && a.Movs.ContainsKey(ge)) { img = QuadroMov(a, ge, iq); esc = a.Movs[ge].esc; }
                            else if (a.Poses.TryGetValue(ge, out var pi)) img = pi;
                        }
                        g1.DrawImage(img, new Rectangle((int)Math.Round(a.X0), (int)Math.Round(a.Y0), (int)Math.Round(img.Width / esc * a.S), (int)Math.Round(img.Height / esc * a.S)),
                                     0, 0, img.Width, img.Height, GraphicsUnit.Pixel, atr);
                    }
                }
                return PixelsP(b);
            }
            // guardados: as camadas (fundo vivo) ou as cenas prontas (fundo parado) — no máximo 24 de cada vez
            var guardadas = new Dictionary<string, byte[]>(); var filaG = new Queue<string>();
            var cenaBuf = new byte[W * H * 4];
            byte[] Cena((string ge, int iq, int cab)[] st, byte[] fundoQuadro)
            {
                var chave = (fundoQuadro == null ? "p" : "v") + string.Join("|", st.Select(x => x.ge + "#" + x.iq + "@" + x.cab));
                if (!guardadas.TryGetValue(chave, out var c))
                {
                    if (guardadas.Count >= 24) guardadas.Remove(filaG.Dequeue());
                    c = Camada(st);
                    if (fundoQuadro == null) { var pronta = new byte[c.Length]; Compor(fundoPx, c, pronta); c = pronta; }
                    guardadas[chave] = c; filaG.Enqueue(chave);
                }
                if (fundoQuadro == null) return c;
                Compor(fundoQuadro, c, cenaBuf);
                return cenaBuf;
            }
            // a cena parada completa (para tirar a cor da pele das pálpebras)
            var px = new byte[W * H * 4];
            Compor(fundoPx, Camada(atores.Select(_ => ("", -1, 0)).ToArray()), px);
            // a pose de cada um em cada instante: na virada da frase, desfaz o gesto anterior (vídeo de trás para a frente)
            // e faz o novo (vídeo para a frente); depois fica parado no último quadro do gesto
            const double VelMov = 1.3;
            (string ge, int iq) Corpo(Ator a, double t)
            {
                int i = 0; while (i + 1 < frases.Count && iniFrase[i + 1] <= t) i++;
                string gA = a.GestoFrase[i], gP = i > 0 ? a.GestoFrase[i - 1] : "";
                bool temA = a.Movs.TryGetValue(gA, out var mA);
                if (i > 0 && gA == gP) return (gA, gA != "" && temA ? mA.n - 1 : -1);
                double ini = i == 0 ? 0 : iniFrase[i], u = t - ini;
                double durFrase = (i + 1 < frases.Count ? iniFrase[i + 1] : total) - ini;
                if (gP != "" && a.Movs.TryGetValue(gP, out var mP))
                {
                    // desfazer é rápido: no máximo 0,4 s, pulando quadros se o gesto for comprido (um aceno de 3 s)
                    double d = Math.Min(0.4, mP.n / (mP.qps * VelMov));
                    if (u < d) return (gP, Math.Clamp((int)Math.Round((mP.n - 1) * (1 - u / d)), 0, mP.n - 1));
                    u -= d; durFrase -= d;
                }
                if (gA != "" && temA)
                {
                    // o gesto cabe na frase: no máximo 70% dela (e 1,5 s), acelerando o vídeo se precisar
                    double dF = Math.Min(mA.n / (mA.qps * VelMov), Math.Max(0.5, Math.Min(1.5, durFrase * 0.7)));
                    return (gA, Math.Min((int)(u / dF * (mA.n - 1)), mA.n - 1));
                }
                return (gA, -1);
            }

            // bocas de quem fala (de cada um que fala, na conversa), no tamanho da cena e com a borda esfumada
            foreach (var fal in atores.Where(a => falantes.Contains(a.P.Id)))
            {
                var fj = fal.P.J; var bocaPos = Obj(fj, "boca");
                fal.Bx = (float)(fal.X0 + bocaPos[0].GetDouble() * fal.S); fal.By = (float)(fal.Y0 + bocaPos[1].GetDouble() * fal.S);
                fal.Bocas = Obj(fj, "bocas").EnumerateArray().Select(e =>
                {
                    using var o = Carregar(Path.Combine(fal.P.Pasta, e.GetString()));
                    var b = Redimensionar(o, fal.S);
                    int mx = (int)Math.Round(10 * fal.S), my = (int)Math.Round(8 * fal.S);
                    PorAlfa(b, Desfocar(Elipse(b.Width, b.Height, mx, my, b.Width - mx, b.Height - my), b.Width, b.Height, Math.Max(2, (int)Math.Round(7 * fal.S))));
                    var c = PArgb(b); b.Dispose(); return c;
                }).ToList();
            }
            // olhos de todos; cada personagem pisca no seu tempo (3 quadros: meio, fechado, meio)
            var olhos = atores.SelectMany((a, ia) => a.Olhos.Select(o => (ia, o))).ToList();
            var tampas = olhos.Select(x => new[] { 0.55, 1.0 }.Select(p => { var t = Palpebra(px, W, H, x.o.cx, x.o.cy, x.o.rx, x.o.ry, p); var c = PArgb(t.img); t.img.Dispose(); return (img: c, t.x, t.y); }).ToArray()).ToList();
            // (0.0.7) quem escuta olha para quem fala: o olho com a íris de lado (meio e todo, para cada lado)
            var lados = new[] { -1.0, -0.5, 0.5, 1.0 };
            var olhares = n > 1 ? olhos.Select(x => lados.Select(f =>
            {
                var r = Olhar(px, W, H, x.o.cx, x.o.cy, x.o.rx, x.o.ry, f);
                if (r == null) return ((Bitmap)null, 0f, 0f);
                var c = PArgb(r.Value.img); r.Value.img.Dispose(); return (c, r.Value.x, r.Value.y);
            }).ToArray()).ToList() : null;
            if (olhares != null) Registro.Info($"bonequinhos: olhar de lado em {olhares.Count(v => v[0].Item1 != null)} de {olhos.Count} olho(s)");
            double Mirar(int ia, int f) { int q = iQuem[f]; return ia == q ? 0 : Math.Sign(atores[q].Rosto.x - atores[ia].Rosto.x); }
            // (0.0.7) e a cabeça de quem escuta vira de leve para quem fala (inclina 3,5° e o rosto anda 9% da distância
            // dos olhos); 8 imagens prontas por personagem (quartos da virada, para cada lado)
            const double CabAng = 3.5 * Math.PI / 180, CabDx = 0.09;
            if (n > 1)
                foreach (var a in atores.Where(a => a.Olhos.Count >= 2))
                {
                    a.Ed = Math.Abs(a.Olhos[1].cx - a.Olhos[0].cx) / a.S;
                    double rX = (a.Rosto.x - a.X0) / a.S, rY = (a.Rosto.y - a.Y0) / a.S;
                    a.PX = rX; a.PY = rY + 1.25 * a.Ed;
                    a.Cabecas = new Dictionary<int, Bitmap>();
                    foreach (int c in new[] { -4, -3, -2, -1, 1, 2, 3, 4 })
                        a.Cabecas[c] = Virar(a.Corpo, a.PX, a.PY, rX, rY, a.Ed, CabAng * c / 4, CabDx * a.Ed * c / 4);
                }
            // a cabeça vira depois dos olhos (0,1 s; ou depois de desfazer o gesto de quem acabou de falar) e leva 0,45 s
            int Cab(int ia, int fi, double t, string ge)
            {
                var a = atores[ia];
                if (a.Cabecas == null || ge != "") return 0;
                double alvo = Mirar(ia, fi), antes = fi > 0 ? Mirar(ia, fi - 1) : alvo;
                double d = fi > 0 && a.GestoFrase[fi - 1] != "" ? 0.5 : 0.1;
                double u = Suave((t - iniFrase[fi] - d) / 0.45);
                return (int)Math.Round((antes + (alvo - antes) * u) * 4);
            }
            var rnd = new Random(3);
            var piscas = atores.Select(_ =>
            {
                var d = new Dictionary<int, int>(); double t = 0.6 + rnd.NextDouble() * 1.6;
                while (t < total) { int k = (int)(t * Qps); d[k] = 0; d[k + 1] = 1; d[k + 2] = 0; t += 2.5 + rnd.NextDouble() * 2.5; }
                return d;
            }).ToList();
            const int legTopo = 1500; int legMin = Deitado ? 150 : 200;
            // na conversa, o nome de cada um tem a sua cor na legenda
            var cores = new[] { Color.FromArgb(91, 60, 160), Color.FromArgb(14, 110, 86), Color.FromArgb(170, 70, 30) };
            var legendas = frases.Select((f, i) => Legenda(atores[iQuem[i]].P.Nome + ":", f, legTopo, legMin,
                                                           conversa ? cores[Math.Min(2, atores.Where(a => falantes.Contains(a.P.Id)).ToList().IndexOf(atores[iQuem[i]]))] : (Color?)null)).ToList();
            using var marca = Marca();

            // câmera: grupo (todos; sozinho = de corpo inteiro mais perto) ou close no rosto de quem fala.
            // Na conversa o close é um pouco mais aberto: quem escuta continua aparecendo nas bordas
            double topo = atores.Min(a => a.Y0);
            var alvoPlano = planos.Select(pl => atores.FirstOrDefault(a => a.P.Id == pl.alvo) ?? atores[iQuem[0]]).ToArray();
            (double z, double cx, double cy, bool fecha) Camera(double t)
            {
                int i = planos.Count - 1; while (i > 0 && planos[i].ini > t) i--;
                double ini = planos[i].ini, fim = i + 1 < planos.Count ? planos[i + 1].ini : total;
                double p = Suave((t - ini) / Math.Max(0.1, fim - ini));
                var al = alvoPlano[i];
                if (!planos[i].close)
                    return n == 1 ? (1.16 + 0.06 * p, al.Rosto.x, (topo + chao) / 2 + 170 * kc, false)
                                  : (1.0 + 0.06 * p, W / 2 + (al.Rosto.x - W / 2) * 0.12 * p, H / 2, false);
                if (conversa)
                    return Deitado ? (1.45 + 0.08 * p, al.Rosto.x, al.Rosto.y + 80 - 10 * p, true)
                                   : (1.55 + 0.1 * p, al.Rosto.x, al.Rosto.y + 120 - 15 * p, true);
                return Deitado ? (1.7 + 0.1 * p, al.Rosto.x, al.Rosto.y + 40 - 10 * p, true)
                               : (1.85 + 0.12 * p, al.Rosto.x, al.Rosto.y + 60 - 15 * p, true);
            }

            var parcial = Path.Combine(Path.GetDirectoryName(saida), Path.GetFileNameWithoutExtension(saida) + ".parcial.mp4");
            var args = $"-hide_banner -loglevel error -y -f rawvideo -pix_fmt bgra -s {W}x{H} -r {Qps} -i pipe:0 -i \"{wav}\" -map 0:v -map 1:a " +
                       $"-vf format=yuv420p {Transmissor.ArgsVideo(cod, 8000)} -c:a aac -b:a 160k -ar 48000 -shortest -movflags +faststart \"{parcial}\"";
            var psi = new ProcessStartInfo(Transmissor.Ffmpeg, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardError = true };
            using var ff = Process.Start(psi);
            var erroFf = new StringBuilder();
            ff.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (erroFf) erroFf.AppendLine(e.Data); };
            ff.BeginErrorReadLine();
            var entrada = ff.StandardInput.BaseStream;
            var buf = new byte[W * H * 4];
            using var quadro = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
            using var g = Graphics.FromImage(quadro);
            using var atr = new ImageAttributes(); atr.SetWrapMode(WrapMode.TileFlipXY);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            bool ok = false;
            Vivo vivo = null;
            if (arqVivo != null) { vivo = new Vivo(arqVivo, W, H, Qps); Registro.Info("bonequinhos: cenário vivo " + Path.GetFileName(arqVivo)); }
            var swDesenho = new Stopwatch(); var swEnvio = new Stopwatch(); var swCena = new Stopwatch();
            // (0.0.7) boca, olhos e pálpebras desenhados por cima andam junto com a cabeça virada (a mesma conta do Virar,
            // que no meio do rosto é inteira: gira pelo pescoço e anda para o lado)
            void Girar(int ia, int cab)
            {
                var a = atores[ia]; if (cab == 0 || a.Cabecas == null) return;
                double f = cab / 4.0; float pxe = (float)(a.X0 + a.PX * a.S), pye = (float)(a.Y0 + a.PY * a.S);
                g.TranslateTransform(pxe + (float)(CabDx * a.Ed * f * a.S), pye);
                g.RotateTransform((float)(CabAng * f * 180 / Math.PI));
                g.TranslateTransform(-pxe, -pye);
            }
            try
            {
                for (int k = 0; k < nq; k++)
                {
                    swDesenho.Start(); swCena.Start();
                    ct.ThrowIfCancellationRequested();
                    if (k % Qps == 0) Estado = $"Desenhando o vídeo… {100 * k / nq}%";
                    double t = (double)k / Qps;
                    var (z, cx, cy, fecha) = Camera(t);
                    double cw = W / z, ch = H / z;
                    double x0 = Math.Clamp(cx - cw / 2, 0, W - cw), y0 = Math.Clamp(cy - ch * 0.45, 0, H - ch);
                    y0 = Math.Max(0, y0);
                    // a cena: só o pedaço que aparece, ampliado (rápido); bocas e pálpebras por cima com a mesma conta
                    g.ResetTransform();
                    int fi = 0; while (fi + 1 < frases.Count && iniFrase[fi + 1] <= t) fi++;
                    var st = atores.Select((a, ia) => { var (ge, iq) = Corpo(a, t); return (ge, iq, cab: Cab(ia, fi, t, ge)); }).ToArray();
                    Ampliar(Cena(st, vivo?.Proximo()), W, H, quadro, x0, y0, z);
                    var fal = atores[iQuem[fi]];
                    bool calado = fal.SemBoca.Contains(st[iQuem[fi]].ge);
                    swCena.Stop();
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.ScaleTransform((float)z, (float)z);
                    g.TranslateTransform((float)-x0, (float)-y0);
                    int nv = t >= Antes - 0.1 && t <= total - Depois + 0.1 ? Nivel(vol[k]) : 0;
                    if (!calado && fal.Bocas.Count > 0)
                    {
                        var gs = g.Save(); Girar(iQuem[fi], st[iQuem[fi]].cab);
                        g.DrawImage(fal.Bocas[Math.Min(nv, fal.Bocas.Count - 1)], fal.Bx, fal.By, fal.Bocas[0].Width, fal.Bocas[0].Height);
                        g.Restore(gs);
                    }
                    if (olhares != null)
                        for (int o = 0; o < olhos.Count; o++)
                        {
                            int ia = olhos[o].ia;
                            if (atores[ia].SemBoca.Contains(st[ia].ge)) continue;
                            // na troca de quem fala, os olhos passam pelo meio em 0,2 s
                            double alvoOlhar = Mirar(ia, fi), antes = fi > 0 ? Mirar(ia, fi - 1) : alvoOlhar, u = t - iniFrase[fi];
                            double fo = Math.Round((u < 0.2 ? antes + (alvoOlhar - antes) * u / 0.2 : alvoOlhar) * 2) / 2;
                            int li = Array.IndexOf(lados, fo);
                            if (li < 0 || olhares[o][li].Item1 == null) continue;
                            var (oimg, ox, oy) = olhares[o][li];
                            var gs = g.Save(); Girar(ia, st[ia].cab);
                            g.DrawImage(oimg, ox, oy, oimg.Width, oimg.Height);
                            g.Restore(gs);
                        }
                    for (int o = 0; o < olhos.Count; o++)
                        if (!atores[olhos[o].ia].SemBoca.Contains(st[olhos[o].ia].ge) && piscas[olhos[o].ia].TryGetValue(k, out var qual))
                        {
                            var (img, lx, ly) = tampas[o][qual];
                            var gs = g.Save(); Girar(olhos[o].ia, st[olhos[o].ia].cab);
                            g.DrawImage(img, lx, ly, img.Width, img.Height);
                            g.Restore(gs);
                        }
                    g.ResetTransform();
                    if (!ped.SemLegenda) g.DrawImageUnscaled(legendas[fi], 0, Deitado ? H - 36 - legendas[fi].Height : legTopo - 2);
                    if (!ped.SemSelo) g.DrawImageUnscaled(marca, W - 333, 33);
                    if (t > total - 0.4)
                        using (var preto = new SolidBrush(Color.FromArgb((int)(255 * Suave((t - total + 0.4) / 0.4)), 0, 0, 0))) g.FillRectangle(preto, 0, 0, W, H);
                    var d = quadro.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);   // opaco: igual a bgra
                    Marshal.Copy(d.Scan0, buf, 0, buf.Length);
                    quadro.UnlockBits(d);
                    swDesenho.Stop(); swEnvio.Start();
                    entrada.Write(buf, 0, buf.Length);
                    swEnvio.Stop();
                }
                Registro.Info($"bonequinhos: desenho {swDesenho.ElapsedMilliseconds / Math.Max(1, nq)} ms/quadro (cena {swCena.ElapsedMilliseconds / Math.Max(1, nq)}), envio ao FFmpeg {swEnvio.ElapsedMilliseconds / Math.Max(1, nq)} ms/quadro");
                entrada.Close();
                Estado = "Terminando o arquivo…";
                ff.WaitForExit();
                if (ff.ExitCode != 0) throw new Exception("o FFmpeg não conseguiu gravar o vídeo: " + erroFf.ToString().Trim());
                if (File.Exists(saida)) File.Delete(saida);
                File.Move(parcial, saida);
                ok = true;
                Registro.Info($"bonequinhos: {Path.GetFileName(saida)} ({total:0.0} s, {frases.Count} frase(s), {cod})");
            }
            finally
            {
                if (!ok)
                {
                    try { entrada.Close(); } catch { }
                    try { if (!ff.WaitForExit(3000)) ff.Kill(true); } catch { }
                    try { if (File.Exists(parcial)) File.Delete(parcial); } catch { }
                }
                vivo?.Dispose();
                foreach (var a in atores) foreach (var b in a.Bocas) b.Dispose();
                foreach (var l in legendas) l.Dispose();
                foreach (var a in atores) { a.Corpo.Dispose(); foreach (var pb in a.Poses.Values) pb.Dispose(); }
                foreach (var b in quadrosMov.Values) b.Dispose();
                foreach (var par in tampas) foreach (var x in par) x.img.Dispose();
                if (olhares != null) foreach (var par in olhares) foreach (var x in par) x.Item1?.Dispose(); foreach (var a in atores) if (a.Cabecas != null) foreach (var c in a.Cabecas.Values) c.Dispose();
            }
        }
    }
}
