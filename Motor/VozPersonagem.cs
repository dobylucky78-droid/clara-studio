// 🎙 Voz do personagem: uma amostra gravada (ex.: o Gugu na voz do Vovô) vira a voz do personagem, e o Studio fala
// qualquer texto com ela. Tudo neste computador, por motores livres chamados por fora em Python:
//   qwen       — Qwen3-TTS 0.6B Base (Apache-2.0): o mais natural (padrão)
//   chatterbox — Chatterbox Multilingual (MIT): põe marca d'água inaudível de voz feita por IA; tem "expressão"
//   leve       — Kokoro-82M (Apache-2.0) + conversor de timbre do OpenVoice V2 (MIT): pequeno (~1,3 GB) e rápido
// Nada sai do computador; só o download do motor na instalação (PyPI, PyTorch e Hugging Face).
//
// Pastas (dentro da pasta de dados do Studio):
//   motor-voz\  python\ (os Pythons), <motor>\ (o ambiente de cada motor + pronto.txt), hf\ (os modelos), cache\
//   vozes\<personagem>\  <nome>.wav (amostra limpa, 24 kHz), <nome>.<motor>.pt (a voz criada), <nome>.original.<ext>,
//                        voz.json { ativa, motor }
// Para testar com motores já instalados: STUDIO_MOTOR_QWEN / STUDIO_MOTOR_CHATTERBOX = python.exe; STUDIO_MOTOR_HF = pasta dos modelos.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MiguelAngelusCast;
using MiguelAngelusCast.Motor;

namespace MiguelAngelusStudio
{
    static class VozPersonagem
    {
        public static volatile bool Ocupado;
        public static string Estado = "";

        public const string Padrao = "qwen";
        public static readonly string[] Motores = { "qwen", "chatterbox", "leve" };
        public static string NomeMotor(string m) => m switch { "chatterbox" => "Chatterbox", "leve" => "Leve (Kokoro + OpenVoice)", _ => "Qwen3-TTS" };
        // voz-base do Kokoro que o motor leve usa antes de trocar o timbre (pm_santa: escolha do Marcio na prova de 05/12)
        public const string VozBaseLeve = "pm_santa";

        internal static string PastaMotor =>Path.Combine(Program.PastaDados, "motor-voz");
        public static string PastaVozes => Path.Combine(Program.PastaDados, "vozes");
        static string Script(string motor) => Path.Combine(Program.Pasta, "voz", motor + ".py");
        internal static string Uv => Componentes.Uv;
        static string Teste(string motor) => Environment.GetEnvironmentVariable("STUDIO_MOTOR_" + motor.ToUpperInvariant()) is string p && p != "" ? p : null;
        static string Python(string motor) => Teste(motor) ?? Path.Combine(PastaMotor, motor, "Scripts", "python.exe");
        internal static string PythonDoMotor(string motor) => Python(motor);   // 🧊 o 3-D desenha no Python do Chatterbox (tem o torch da placa)
        internal static string PastaHf =>Environment.GetEnvironmentVariable("STUDIO_MOTOR_HF") is string p && p != "" ? p : Path.Combine(PastaMotor, "hf");

        static string Valido(string motor) => Motores.Contains(motor) ? motor : Padrao;
        public static bool Pronto(string motor) => File.Exists(Python(motor)) && File.Exists(Script(motor)) &&
                                                   (Teste(motor) != null || File.Exists(Path.Combine(PastaMotor, motor, "pronto.txt")));

        // ------------------------------------------------------------------ amostras de cada personagem
        public sealed class Amostra { public string Nome, Quando; public double Segundos; public List<string> Prontas; public bool Rvc; }

        internal static string PastaDe(string personagem)
        {
            if (string.IsNullOrWhiteSpace(personagem) || personagem.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || personagem.Contains(".."))
                throw new Exception("personagem inválido");
            return Path.Combine(PastaVozes, personagem);
        }
        static string ArqVoz(string personagem, string nome, string motor) => Path.Combine(PastaDe(personagem), $"{nome}.{motor}.pt");

        public static List<Amostra> Amostras(string personagem)
        {
            var l = new List<Amostra>();
            var d = PastaDe(personagem);
            if (!Directory.Exists(d)) return l;
            foreach (var f in Directory.GetFiles(d, "*.wav").OrderByDescending(File.GetLastWriteTime))
            {
                var n = Path.GetFileNameWithoutExtension(f);
                if (n.Contains(".original", StringComparison.OrdinalIgnoreCase)) continue;   // a cópia do arquivo enviado (pode ser .wav) não é amostra
                l.Add(new Amostra
                {
                    Nome = n, Quando = File.GetLastWriteTime(f).ToString("dd/MM HH:mm"),
                    Segundos = Math.Round(Math.Max(0, new FileInfo(f).Length - 44) / (24000.0 * 2), 1),
                    Prontas = Motores.Where(m => File.Exists(ArqVoz(personagem, n, m))).ToList(),
                    Rvc = VozRvc.Treinada(personagem, n)
                });
            }
            return l;
        }

        // voz.json { ativa, motor, rvc } — rvc: passar as falas pelo RVC (se a amostra ativa tiver o RVC treinado)
        static (string ativa, string motor, bool rvc) LerEscolha(string personagem)
        {
            try
            {
                var j = Path.Combine(PastaDe(personagem), "voz.json");
                if (!File.Exists(j)) return (null, Padrao, false);
                var r = JsonDocument.Parse(File.ReadAllText(j)).RootElement;
                return (r.TryGetProperty("ativa", out var a) ? a.GetString() : null, Valido(r.TryGetProperty("motor", out var m) ? m.GetString() : null),
                        r.TryGetProperty("rvc", out var v) && v.ValueKind == JsonValueKind.True);
            }
            catch { return (null, Padrao, false); }
        }
        static void GravarEscolha(string personagem, string ativa, string motor, bool? rvc = null)
        {
            Directory.CreateDirectory(PastaDe(personagem));
            var usar = rvc ?? LerEscolha(personagem).rvc;
            File.WriteAllText(Path.Combine(PastaDe(personagem), "voz.json"), JsonSerializer.Serialize(new { ativa, motor = Valido(motor), rvc = usar }), new UTF8Encoding(false));
        }

        public static string Motor(string personagem) => LerEscolha(personagem).motor;
        public static bool UsaRvc(string personagem) => LerEscolha(personagem).rvc;
        public static void UsarRvc(string personagem, bool sim) { var e = LerEscolha(personagem); GravarEscolha(personagem, e.ativa, e.motor, sim); }
        // vai mesmo passar pelo RVC? (ligado, motor instalado e a amostra ativa com o RVC treinado)
        public static bool ComRvc(string personagem) { var a = Ativa(personagem); return a != null && UsaRvc(personagem) && VozRvc.Pronto() && VozRvc.Treinada(personagem, a); }

        // a amostra escolhida (se ainda existe) ou a mais recente
        public static string Ativa(string personagem)
        {
            var l = Amostras(personagem);
            var a = LerEscolha(personagem).ativa;
            return l.Any(x => x.Nome == a) ? a : l.FirstOrDefault()?.Nome;
        }

        public static void Escolher(string personagem, string nome, string motor)
        {
            var e = LerEscolha(personagem);
            if (nome != null && !Amostras(personagem).Any(a => a.Nome == nome)) throw new Exception("amostra não encontrada");
            GravarEscolha(personagem, nome ?? e.ativa, motor ?? e.motor);
        }

        public static void Apagar(string personagem, string nome, Action<string> lixeira)
        {
            foreach (var f in Directory.GetFiles(PastaDe(personagem), "*"))
            {
                var n = Path.GetFileName(f);
                if (n == nome + ".wav" || (n.StartsWith(nome + ".", StringComparison.OrdinalIgnoreCase) &&
                    (n.EndsWith(".pt") || n.Contains(".original.") || n.EndsWith(".rvc.pth") || n.EndsWith(".rvc.index")))) lixeira(f);
            }
        }

        // a voz pronta para falar (amostra ativa, no motor escolhido)
        public static string Voz(string personagem)
        {
            var n = Ativa(personagem);
            if (n == null) return null;
            var f = ArqVoz(personagem, n, Motor(personagem));
            return File.Exists(f) ? f : null;
        }

        // 🎙 (12/12/2026) vários áudios de uma vez (ex.: os do WhatsApp): viram uma gravação só, na ordem escolhida.
        // A voz usa o começo (40 s) e o RVC treina com tudo — quanto mais gravação, melhor fica.
        public static void NovaAmostra(string personagem, string[] arquivos, Action fim)
        {
            if (arquivos.Length == 1) { NovaAmostra(personagem, arquivos[0], fim); return; }
            if (Ocupado) throw new Exception("espere terminar: " + Estado);
            var tmp = Path.Combine(Path.GetTempPath(), "ClaraStudio-juntar-" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(tmp);
            var baseNome = string.Concat(Path.GetFileNameWithoutExtension(arquivos[0]).Select(c => char.IsLetterOrDigit(c) ? c : '-')).Trim('-');
            if (baseNome.Length > 28) baseNome = baseNome[..28];
            var junto = Path.Combine(tmp, $"{baseNome}-e-mais-{arquivos.Length - 1}.wav");
            var ent = string.Concat(arquivos.Select(a => $" -i \"{a}\""));
            var filtro = string.Concat(arquivos.Select((_, i) => $"[{i}:a]aresample=48000,aformat=sample_fmts=s16:channel_layouts=mono[a{i}];")) +
                         string.Concat(arquivos.Select((_, i) => $"[a{i}]")) + $"concat=n={arquivos.Length}:v=0:a=1[s]";
            Rodar(Transmissor.Ffmpeg, $"-hide_banner -loglevel error -y{ent} -filter_complex \"{filtro}\" -map \"[s]\" -c:a pcm_s16le \"{junto}\"", null, 5 * 60000, CancellationToken.None);
            if (!File.Exists(junto)) throw new Exception("não deu para juntar os áudios");
            NovaAmostra(personagem, junto, () => { try { Directory.Delete(tmp, true); } catch { } fim?.Invoke(); });
        }

        // nova amostra: guarda o original, faz a cópia limpa (mono, 24 kHz, sem silêncio nas pontas, até 40 s) e cria a voz
        public static void NovaAmostra(string personagem, string arquivo, Action fim)
        {
            if (Ocupado) throw new Exception("espere terminar: " + Estado);
            var motor = Motor(personagem);
            if (!Pronto(motor)) throw new Exception($"instale antes o motor de voz {NomeMotor(motor)}");
            var d = PastaDe(personagem);
            Directory.CreateDirectory(d);
            var baseNome = string.Concat(Path.GetFileNameWithoutExtension(arquivo).Select(c => char.IsLetterOrDigit(c) ? c : '-')).Trim('-');
            if (baseNome.Length > 40) baseNome = baseNome[..40];
            if (baseNome == "") baseNome = "amostra";
            var nome = baseNome;
            for (int i = 2; File.Exists(Path.Combine(d, nome + ".wav")); i++) nome = $"{baseNome}-{i}";
            Ocupado = true; Estado = "Preparando a amostra…";
            Task.Run(() =>
            {
                var wav = Path.Combine(d, nome + ".wav");
                try
                {
                    File.Copy(arquivo, Path.Combine(d, nome + ".original" + Path.GetExtension(arquivo).ToLowerInvariant()), true);
                    Rodar(Transmissor.Ffmpeg, $"-hide_banner -loglevel error -y -i \"{arquivo}\" -vn -ac 1 -ar 24000 " +
                          "-af \"silenceremove=start_periods=1:start_threshold=-45dB:stop_periods=-1:stop_threshold=-45dB:stop_duration=0.6,loudnorm=I=-20:TP=-2\" " +
                          $"-t 40 -c:a pcm_s16le \"{wav}\"", null, 120000, CancellationToken.None);
                    if (!File.Exists(wav) || new FileInfo(wav).Length < 24000 * 2 * 3) throw new Exception("a amostra ficou curta demais (precisa de pelo menos uns 5 segundos de fala)");
                    CriarVoz(personagem, nome, motor);
                    GravarEscolha(personagem, nome, motor);
                    Estado = "✅ Voz criada: " + nome;
                }
                catch (Exception e)
                {
                    Registro.Erro("voz do personagem", e);
                    Estado = "⚠ " + e.Message;
                    // não deu: não deixa a amostra pela metade (nem a cópia do original) na lista
                    try
                    {
                        if (!Motores.Any(m => File.Exists(ArqVoz(personagem, nome, m))))
                        {
                            File.Delete(wav);
                            foreach (var o in Directory.GetFiles(d, nome + ".original.*")) File.Delete(o);
                        }
                    }
                    catch { }
                }
                Ocupado = false;
                fim?.Invoke();
            });
        }

        // a mesma amostra em outro motor (ao trocar de motor)
        public static void Recriar(string personagem, string nome, string motor, Action fim)
        {
            if (Ocupado) throw new Exception("espere terminar: " + Estado);
            motor = Valido(motor);
            if (!Pronto(motor)) throw new Exception($"instale antes o motor de voz {NomeMotor(motor)}");
            if (!Amostras(personagem).Any(a => a.Nome == nome)) throw new Exception("amostra não encontrada");
            Ocupado = true; Estado = "Criando a voz…";
            Task.Run(() =>
            {
                try { CriarVoz(personagem, nome, motor); GravarEscolha(personagem, nome, motor); Estado = $"✅ Voz criada no {NomeMotor(motor)}: {nome}"; }
                catch (Exception e) { Registro.Erro("voz do personagem", e); Estado = "⚠ " + e.Message; }
                Ocupado = false;
                fim?.Invoke();
            });
        }

        static void CriarVoz(string personagem, string nome, string motor)
        {
            Estado = $"Criando a voz no {NomeMotor(motor)} (carrega o motor: cerca de 1 minuto)…";
            var wav = Path.Combine(PastaDe(personagem), nome + ".wav");
            Rodar(Python(motor), $"\"{Script(motor)}\" preparar \"{wav}\" \"{ArqVoz(personagem, nome, motor)}\"", null, 15 * 60000, CancellationToken.None);
        }

        // ------------------------------------------------------------------ falar (chamado pelo Bonequinhos)
        // grava f0.wav, f1.wav… em "pasta", uma por frase; andamento(i, n) a cada frase (0 = motor carregado)
        public static void Falar(string personagem, IList<string> frases, string pasta, double expressao, Action<int, int> andamento, CancellationToken ct)
        {
            var motor = Motor(personagem);
            if (!Pronto(motor)) throw new Exception($"o motor de voz {NomeMotor(motor)} não está instalado (Personagens → Voz)");
            var voz = Voz(personagem) ?? throw new Exception("este personagem ainda não tem voz: envie uma amostra em Personagens → Voz");
            var txt = Path.Combine(pasta, "frases-voz.txt");
            File.WriteAllLines(txt, frases.Select(f => f.Replace('\n', ' ')), new UTF8Encoding(false));
            var extra = motor switch
            {
                "chatterbox" => " " + Math.Clamp(expressao, 0.25, 1.5).ToString(System.Globalization.CultureInfo.InvariantCulture),
                "leve" => " " + VozBaseLeve,
                _ => ""
            };
            Rodar(Python(motor), $"\"{Script(motor)}\" falar \"{voz}\" \"{txt}\" \"{pasta}\"{extra}",
                  l =>
                  {
                      var p = l.Split(' ');
                      if (p.Length == 3 && p[0] == "FRASE" && int.TryParse(p[1], out var i) && int.TryParse(p[2], out var n)) andamento?.Invoke(i, n);
                      else if (l == "MODELO") andamento?.Invoke(0, frases.Count);
                  }, 60 * 60000, ct);
            // ✨ (0.0.8) RVC: o timbre fica mais fiel ao da pessoa (andamento -1 = "melhorando com o RVC")
            if (ComRvc(personagem))
            {
                andamento?.Invoke(-1, frases.Count);
                try { VozRvc.Converter(personagem, Ativa(personagem), pasta, frases.Count, ct); }
                catch (OperationCanceledException) { throw; }
                catch (Exception e) { Registro.Erro("RVC: falas ficam sem o RVC", e); }
            }
        }

        // ------------------------------------------------------------------ instalar um motor (uma vez; uns 3 a 5 GB baixados)
        public static void Instalar(string motor, Action fim)
        {
            if (Ocupado) return;
            motor = Valido(motor);
            var nm = NomeMotor(motor);
            Ocupado = true; Estado = $"Instalando o motor {nm}…";
            Task.Run(() =>
            {
                try
                {
                    if (!File.Exists(Uv)) throw new Exception("falta o voz\\uv.exe no programa");
                    Directory.CreateDirectory(PastaMotor);
                    var amb = new Dictionary<string, string>
                    {
                        ["UV_PYTHON_INSTALL_DIR"] = Path.Combine(PastaMotor, "python"),
                        ["UV_CACHE_DIR"] = Path.Combine(PastaMotor, "cache"),
                        ["UV_NO_CONFIG"] = "1"
                    };
                    var env = Path.Combine(PastaMotor, motor);
                    var py = motor == "chatterbox" ? "3.11" : "3.12";
                    var pacotes = motor switch
                    {
                        "chatterbox" => "chatterbox-tts==0.1.7 \"setuptools<81\"",
                        // o espeak-ng (GPL) vem como biblioteca separada pelo espeakng-loader; não entra no nosso código
                        "leve" => "kokoro==0.9.4 \"misaki[en]==0.9.4\" phonemizer-fork==3.3.2 espeakng-loader==0.2.4 soundfile librosa torch",
                        _ => "qwen-tts==0.1.1 soundfile"
                    };
                    var leve = motor == "leve";
                    Estado = $"Motor {nm} 1/4: baixando o Python…";
                    Rodar(Uv, $"python install {py} --no-bin", null, 20 * 60000, CancellationToken.None, amb);
                    Estado = $"Motor {nm} 2/4: criando o ambiente…";
                    Rodar(Uv, $"venv \"{env}\" --python {py} --allow-existing", null, 5 * 60000, CancellationToken.None, amb);
                    Estado = $"Motor {nm} 3/4: baixando os pacotes ({(leve ? "uns 1 GB" : "uns 2 GB")}, demora)…";
                    Rodar(Uv, $"pip install --python \"{Path.Combine(env, "Scripts", "python.exe")}\" {pacotes} " +
                              "--index-strategy unsafe-best-match --extra-index-url https://download.pytorch.org/whl/cpu", null, 90 * 60000, CancellationToken.None, amb);
                    // (0.0.8) placa NVIDIA: troca o PyTorch pelo da placa (testado 12/12/2026 na RTX 3050: Chatterbox 7–9× mais
                    // rápido, Qwen ~40%). Se falhar, o motor continua no processador (funciona, só mais devagar).
                    if (!leve && TemNvidia())
                    {
                        Estado = $"Motor {nm} 3/4: baixando a versão para a placa de vídeo NVIDIA (mais uns 2,5 GB)…";
                        var pyEnv = Path.Combine(env, "Scripts", "python.exe");
                        try
                        {
                            string ver = null;
                            Rodar(pyEnv, "-c \"import torch;print('VER', torch.__version__.split('+')[0])\"", l => { if (l.StartsWith("VER ")) ver = l[4..].Trim(); }, 5 * 60000, CancellationToken.None);
                            var cuda = motor == "chatterbox" ? $"\"torch=={ver}+cu124\" \"torchaudio=={ver}+cu124\" --index-url https://download.pytorch.org/whl/cu124 --reinstall-package torch --reinstall-package torchaudio"
                                                             : $"\"torch=={ver}+cu132\" --index-url https://download.pytorch.org/whl/cu132 --reinstall-package torch";
                            if (ver == null) throw new Exception("não li a versão do PyTorch");
                            Rodar(Uv, $"pip install --python \"{pyEnv}\" {cuda}", null, 90 * 60000, CancellationToken.None, amb);
                            Registro.Info($"motor de voz {motor}: PyTorch {ver} para a placa NVIDIA");
                        }
                        catch (Exception e) { Registro.Erro($"motor de voz {motor}: versão para a placa NVIDIA (fica no processador)", e); }
                    }
                    Estado = $"Motor {nm} 4/4: baixando o modelo de voz ({(leve ? "uns 450 MB" : "uns 2 a 3 GB")}, demora)…";
                    Rodar(Path.Combine(env, "Scripts", "python.exe"), $"\"{Script(motor)}\" baixar", null, 90 * 60000, CancellationToken.None);
                    File.WriteAllText(Path.Combine(env, "pronto.txt"), DateTime.Now.ToString("s"));
                    // a cópia dos downloads (uns 3 GB) não precisa ficar
                    try { Directory.Delete(Path.Combine(PastaMotor, "cache"), true); } catch (Exception e) { Registro.Erro("limpar o cache do motor de voz", e); }
                    Estado = $"✅ Motor {nm} instalado.";
                }
                catch (Exception e) { Registro.Erro("instalar motor de voz " + motor, e); Estado = $"⚠ Motor {nm}: " + e.Message; }
                Ocupado = false;
                fim?.Invoke();
            });
        }

        // o driver da NVIDIA põe o nvidia-smi no System32
        internal static bool TemNvidia() => File.Exists(Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe"));

        // ------------------------------------------------------------------ processo
        // o Scripts\python.exe do ambiente do uv é um "trampolim" que abre o Python de verdade por uma junção
        // (python\cpython-3.11-… → python\cpython-3.11.18-…). Aberto por um instalador com a RedirectionGuard do Windows
        // ligada (o Inno liga), o programa não segue a junção e o motor não abre ("entity not found", os error 2/448).
        // Por isso chama direto o Python da pasta real e diz qual é o ambiente (__PYVENV_LAUNCHER__, como o próprio
        // lançador do Python faz). Testado 05/12/2026 dentro de um instalador Inno (proteção ligada): o trampolim dá
        // os error 448; o Python real com o pyvenv.cfg apontando para a pasta real abre e carrega os pacotes do motor.
        internal static (string exe, string ambiente) PythonReal(string exe)
        {
            try
            {
                if (!exe.EndsWith(Path.Combine("Scripts", "python.exe"), StringComparison.OrdinalIgnoreCase)) return (exe, null);
                var cfg = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(exe)), "pyvenv.cfg");
                if (!File.Exists(cfg)) return (exe, null);
                var home = File.ReadAllLines(cfg).Select(l => Regex.Match(l, @"^\s*home\s*=\s*(.+?)\s*$")).FirstOrDefault(m => m.Success)?.Groups[1].Value;
                if (string.IsNullOrEmpty(home)) return (exe, null);
                var dir = new DirectoryInfo(home);
                var real = dir.LinkTarget != null ? Path.GetFullPath(dir.LinkTarget, dir.Parent.FullName) : home;
                var py = Path.Combine(real, "python.exe");
                if (!File.Exists(py)) return (exe, null);
                // o Python também lê o "home" do pyvenv.cfg ao abrir: se for a junção, falha do mesmo jeito (Errno 22) →
                // grava a pasta real (o uv volta a pôr a junção se reinstalar o motor; aqui se corrige de novo)
                if (!string.Equals(real, home, StringComparison.OrdinalIgnoreCase))
                {
                    var linhas = File.ReadAllLines(cfg).Select(l => Regex.IsMatch(l, @"^\s*home\s*=") ? "home = " + real : l).ToArray();
                    File.WriteAllLines(cfg, linhas);
                    Registro.Info($"motor de voz: {cfg} aponta direto para {real} (sem a junção)");
                }
                return (py, exe);
            }
            catch (Exception e) { Registro.Erro("achar o Python do motor de voz", e); return (exe, null); }
        }
        internal static void Rodar(string exe, string args, Action<string> linha, int msMax, CancellationToken ct, Dictionary<string, string> amb = null, string pasta = null)
        {
            var (exeReal, ambiente) = PythonReal(exe);
            var psi = new ProcessStartInfo(exeReal, args)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            if (pasta != null) psi.WorkingDirectory = pasta;
            psi.Environment["HF_HOME"] = PastaHf;
            psi.Environment["PYTHONIOENCODING"] = "utf-8";
            psi.Environment["PYTHONNOUSERSITE"] = "1";
            if (ambiente != null) psi.Environment["__PYVENV_LAUNCHER__"] = ambiente;
            if (amb != null) foreach (var kv in amb) psi.Environment[kv.Key] = kv.Value;
            using var p = Process.Start(psi);
            var erro = new StringBuilder();
            p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (erro) { erro.AppendLine(e.Data); if (erro.Length > 20000) erro.Remove(0, 10000); } };
            p.OutputDataReceived += (_, e) => { if (e.Data != null) try { linha?.Invoke(e.Data.Trim()); } catch { } };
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
            if (p.ExitCode != 0)
            {
                string e; lock (erro) e = erro.ToString();
                var ult = e.Split('\n').Select(x => x.Trim()).Where(x => x != "").LastOrDefault() ?? $"código {p.ExitCode}";
                Registro.Info($"{Path.GetFileName(exe)} {args}\n{e}");
                throw new Exception(ult.Length > 300 ? ult[..300] : ult);
            }
        }
    }
}
