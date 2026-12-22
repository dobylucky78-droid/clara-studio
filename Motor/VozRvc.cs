// ✨ (0.0.8) RVC: depois que o Qwen/Chatterbox/Leve fala o texto, o RVC troca o timbre pelo da pessoa da amostra
// (fica mais fiel ao jeito de falar). Pedido do Marcio em 12/12/2026, depois do teste com a voz do Padre Berthier.
// Motor: Applio 3.7.2 (MIT, github.com/IAHispano/Applio), chamado por fora em Python, como os outros motores.
// Só com placa NVIDIA (o treino leva uns 20 min na RTX 3050; pela CPU levaria horas).
//
// Pasta do RVC (escolhida na instalação; uns 12 GB — pode ser um HD grande): <pasta>\Applio (código + modelos-base),
// <pasta>\env (Python), <pasta>\treino (temporário). Guardada em motor-voz\rvc.json. Teste: STUDIO_MOTOR_RVC = pasta.
// O modelo treinado de cada amostra fica junto da voz: vozes\<personagem>\<nome>.rvc.pth e <nome>.rvc.index.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MiguelAngelusCast;
using MiguelAngelusCast.Motor;

namespace MiguelAngelusStudio
{
    static class VozRvc
    {
        const string VersaoApplio = "3.7.2";
        const string Zip = "https://github.com/IAHispano/Applio/archive/refs/tags/" + VersaoApplio + ".zip";
        const int Sr = 40000;

        static string Cfg => Path.Combine(VozPersonagem.PastaMotor, "rvc.json");
        public static string Pasta
        {
            get
            {
                var t = Environment.GetEnvironmentVariable("STUDIO_MOTOR_RVC");
                if (!string.IsNullOrEmpty(t)) return t;
                try { if (File.Exists(Cfg)) { var p = JsonDocument.Parse(File.ReadAllText(Cfg)).RootElement.GetProperty("pasta").GetString(); if (!string.IsNullOrEmpty(p)) return p; } } catch { }
                return Path.Combine(VozPersonagem.PastaMotor, "rvc");
            }
        }
        static void GravarPasta(string p)
        {
            Directory.CreateDirectory(VozPersonagem.PastaMotor);
            File.WriteAllText(Cfg, JsonSerializer.Serialize(new { pasta = p }), new UTF8Encoding(false));
        }

        // o código do Applio: <pasta>\Applio (instalado pelo Studio) ou uma pasta Applio-x.y.z já existente
        static string Applio(string pasta = null)
        {
            pasta ??= Pasta;
            var a = Path.Combine(pasta, "Applio");
            if (File.Exists(Path.Combine(a, "core.py"))) return a;
            try { return Directory.GetDirectories(pasta, "Applio*").FirstOrDefault(d => File.Exists(Path.Combine(d, "core.py"))) ?? a; } catch { return a; }
        }
        static string Python(string pasta = null) => Path.Combine(pasta ?? Pasta, "env", "Scripts", "python.exe");

        public static bool TemPlaca => VozPersonagem.TemNvidia();
        public static bool Pronto(string pasta = null)
        {
            var a = Applio(pasta);
            return File.Exists(Python(pasta)) && File.Exists(Path.Combine(a, "core.py")) &&
                   File.Exists(Path.Combine(a, "rvc", "models", "predictors", "rmvpe.pt")) &&
                   File.Exists(Path.Combine(a, "rvc", "models", "pretraineds", "hifi-gan", "f0G40k.pth"));
        }

        static string Pth(string personagem, string nome) => Path.Combine(VozPersonagem.PastaDe(personagem), nome + ".rvc.pth");
        static string Idx(string personagem, string nome) => Path.Combine(VozPersonagem.PastaDe(personagem), nome + ".rvc.index");
        public static bool Treinada(string personagem, string nome) { try { return File.Exists(Pth(personagem, nome)) && File.Exists(Idx(personagem, nome)); } catch { return false; } }

        static Dictionary<string, string> Amb() => new()
        {
            ["APPLIO_LOGS_DIR"] = Path.Combine(Pasta, "treino", "logs"),
            ["PYTHONUTF8"] = "1"
        };
        static void Applio(string args, int msMax, CancellationToken ct, Action<string> linha = null)
        {
            string falhou = null;
            VozPersonagem.Rodar(Python(), "core.py " + args, l =>
            {
                if (Regex.IsMatch(l, @"\b(failed|Error)\b")) falhou = l;
                linha?.Invoke(l);
            }, msMax, ct, Amb(), Applio());
            if (falhou != null) throw new Exception("RVC: " + (falhou.Length > 200 ? falhou[..200] : falhou));
        }

        // ------------------------------------------------------------------ instalar (uma vez; uns 12 GB na pasta escolhida)
        public static void Instalar(string pasta, Action fim)
        {
            if (VozPersonagem.Ocupado) return;
            if (!TemPlaca) { VozPersonagem.Estado = "⚠ O RVC precisa de placa de vídeo NVIDIA."; fim?.Invoke(); return; }
            pasta = string.IsNullOrWhiteSpace(pasta) ? Path.Combine(VozPersonagem.PastaMotor, "rvc") : pasta;
            // a pasta já tem um RVC instalado (ex.: o do teste de 12/12 em E:\IA\rvc): só passa a usar
            if (Pronto(pasta)) { GravarPasta(pasta); VozPersonagem.Estado = "✅ RVC encontrado em " + pasta; fim?.Invoke(); return; }
            VozPersonagem.Ocupado = true; VozPersonagem.Estado = "Instalando o RVC…";
            Task.Run(() =>
            {
                try
                {
                    var uv = VozPersonagem.Uv;
                    if (!File.Exists(uv)) throw new Exception("falta o voz\\uv.exe no programa");
                    Directory.CreateDirectory(pasta);
                    var amb = new Dictionary<string, string>
                    {
                        ["UV_PYTHON_INSTALL_DIR"] = Path.Combine(VozPersonagem.PastaMotor, "python"),
                        ["UV_CACHE_DIR"] = Path.Combine(pasta, "cache"),
                        ["UV_NO_CONFIG"] = "1", ["UV_HTTP_TIMEOUT"] = "900", ["UV_HTTP_RETRIES"] = "5", ["UV_LINK_MODE"] = "copy"
                    };
                    // 1. o código do Applio (do GitHub oficial)
                    var a = Path.Combine(pasta, "Applio");
                    if (!File.Exists(Path.Combine(a, "core.py")))
                    {
                        VozPersonagem.Estado = "RVC 1/4: baixando o Applio (código do RVC)…";
                        var z = Path.Combine(pasta, "applio.zip"); var tmp = Path.Combine(pasta, "_zip");
                        using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) })
                        {
                            http.DefaultRequestHeaders.UserAgent.ParseAdd("ClaraStudio");
                            File.WriteAllBytes(z, http.GetByteArrayAsync(Zip).GetAwaiter().GetResult());
                        }
                        if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                        ZipFile.ExtractToDirectory(z, tmp);
                        var dentro = Directory.GetDirectories(tmp).Single();
                        if (Directory.Exists(a)) Directory.Delete(a, true);
                        Directory.Move(dentro, a);
                        Directory.Delete(tmp, true); File.Delete(z);
                    }
                    // 2. Python + ambiente
                    VozPersonagem.Estado = "RVC 2/4: preparando o Python…";
                    VozPersonagem.Rodar(uv, "python install 3.12 --no-bin", null, 20 * 60000, CancellationToken.None, amb);
                    var env = Path.Combine(pasta, "env");
                    VozPersonagem.Rodar(uv, $"venv \"{env}\" --python 3.12 --allow-existing", null, 5 * 60000, CancellationToken.None, amb);
                    // 3. pacotes (PyTorch para a placa: uns 7 GB baixados)
                    VozPersonagem.Estado = "RVC 3/4: baixando os pacotes com o PyTorch da placa (uns 7 GB, demora)…";
                    VozPersonagem.Rodar(uv, $"pip install --python \"{Python(pasta)}\" -r \"{Path.Combine(a, "requirements-engine.txt")}\" " +
                                            "--extra-index-url https://download.pytorch.org/whl/cu128 --index-strategy unsafe-best-match",
                                        null, 3 * 60 * 60000, CancellationToken.None, amb);
                    // 4. modelos-base (Hugging Face oficial do Applio, uns 2 GB)
                    VozPersonagem.Estado = "RVC 4/4: baixando os modelos-base (uns 2 GB)…";
                    VozPersonagem.Rodar(Python(pasta), "core.py prerequisites --pretraineds-hifigan --models --no-exe", null, 2 * 60 * 60000,
                                        CancellationToken.None, new Dictionary<string, string> { ["PYTHONUTF8"] = "1" }, a);
                    if (!Pronto(pasta)) throw new Exception("a instalação terminou, mas faltam arquivos do RVC");
                    GravarPasta(pasta);
                    try { Directory.Delete(Path.Combine(pasta, "cache"), true); } catch (Exception e) { Registro.Erro("limpar o cache do RVC", e); }
                    VozPersonagem.Estado = "✅ RVC instalado em " + pasta;
                }
                catch (Exception e) { Registro.Erro("instalar o RVC", e); VozPersonagem.Estado = "⚠ RVC: " + e.Message; }
                VozPersonagem.Ocupado = false;
                fim?.Invoke();
            });
        }

        // ------------------------------------------------------------------ treinar a voz de uma amostra
        // usa a gravação original inteira (a amostra do Qwen/Chatterbox é cortada em 40 s; o RVC melhora com 3 a 10 min)
        public static void Treinar(string personagem, string nome, Action fim)
        {
            if (VozPersonagem.Ocupado) throw new Exception("espere terminar: " + VozPersonagem.Estado);
            if (!Pronto()) throw new Exception("instale antes o RVC");
            var d = VozPersonagem.PastaDe(personagem);
            var fonte = Directory.GetFiles(d, nome + ".original.*").FirstOrDefault() ?? Path.Combine(d, nome + ".wav");
            if (!File.Exists(fonte)) throw new Exception("amostra não encontrada");
            VozPersonagem.Ocupado = true; VozPersonagem.Estado = "RVC: preparando a gravação…";
            Task.Run(() =>
            {
                var modelo = Regex.Replace($"{personagem}_{nome}", @"[^A-Za-z0-9_-]", "_");
                var treino = Path.Combine(Pasta, "treino");
                var dados = Path.Combine(treino, "dados", modelo);
                var logs = Path.Combine(treino, "logs", modelo);
                using var vigia = new CancellationTokenSource();
                try
                {
                    if (Directory.Exists(dados)) Directory.Delete(dados, true);
                    if (Directory.Exists(logs)) Directory.Delete(logs, true);
                    Directory.CreateDirectory(dados);
                    var wav = Path.Combine(dados, "amostra.wav");
                    VozPersonagem.Rodar(Transmissor.Ffmpeg, $"-hide_banner -loglevel error -y -i \"{fonte}\" -vn -ac 1 -ar {Sr} -af loudnorm=I=-20:TP=-2 -t 900 -c:a pcm_s16le \"{wav}\"",
                                        null, 10 * 60000, CancellationToken.None);
                    var seg = Math.Max(0, new FileInfo(wav).Length - 44) / (Sr * 2.0);
                    if (seg < 8) throw new Exception("a gravação é curta demais para o RVC (mande pelo menos uns 15 segundos; o ideal é 3 a 10 minutos)");
                    // pouca gravação: mais rodadas (16 s → 300 rodadas em ~22 min na RTX 3050); muita: cada rodada demora mais
                    var rodadas = seg < 60 ? 300 : seg < 240 ? 200 : 150;
                    var nucleos = Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
                    var t0 = DateTime.Now;
                    string Min() => $"{(int)(DateTime.Now - t0).TotalMinutes} min";
                    VozPersonagem.Estado = $"RVC 1/3: cortando a gravação ({seg:0} s)…";
                    Applio($"preprocess --model-name {modelo} --dataset-path \"{dados}\" --sample-rate {Sr} --cpu-cores {nucleos} --cut-preprocess Automatic", 60 * 60000, CancellationToken.None);
                    VozPersonagem.Estado = "RVC 2/3: lendo o tom e o timbre da voz…";
                    Applio($"extract --model-name {modelo} --f0-method rmvpe --cpu-cores {nucleos} --gpu 0 --sample-rate {Sr} --embedder-model contentvec", 60 * 60000, CancellationToken.None);
                    // o treino não mostra o andamento: conta os pesos que ele vai salvando a cada 25 rodadas
                    _ = Task.Run(async () =>
                    {
                        while (!vigia.IsCancellationRequested)
                        {
                            try
                            {
                                var n = Directory.Exists(logs) ? Directory.GetFiles(logs, modelo + "_*e_*.pth")
                                            .Select(f => Regex.Match(Path.GetFileName(f), @"_(\d+)e_")).Where(m => m.Success).Select(m => int.Parse(m.Groups[1].Value)).DefaultIfEmpty(0).Max() : 0;
                                VozPersonagem.Estado = $"RVC 3/3: treinando a voz na placa — rodada {n} de {rodadas} ({Min()}; uns 20 a 40 min no total)…";
                            }
                            catch { }
                            await Task.Delay(5000);
                        }
                    });
                    Applio($"train --model-name {modelo} --save-every-epoch 25 --save-only-latest --total-epoch {rodadas} --sample-rate {Sr} --batch-size 4 --gpu 0",
                           4 * 60 * 60000, CancellationToken.None);
                    vigia.Cancel();
                    var pth = Directory.GetFiles(logs, modelo + "_*e_*.pth").OrderByDescending(f => int.Parse(Regex.Match(Path.GetFileName(f), @"_(\d+)e_").Groups[1].Value)).FirstOrDefault()
                              ?? throw new Exception("o treino terminou sem salvar a voz");
                    var idx = Directory.GetFiles(logs, "*.index").FirstOrDefault() ?? throw new Exception("o treino terminou sem o índice da voz");
                    File.Copy(pth, Pth(personagem, nome), true);
                    File.Copy(idx, Idx(personagem, nome), true);
                    VozPersonagem.UsarRvc(personagem, true);
                    VozPersonagem.Estado = $"✅ RVC treinado ({Min()}). As próximas falas do personagem já saem com o RVC.";
                    Registro.Info($"RVC treinado: {personagem}/{nome}, {seg:0} s de gravação, {rodadas} rodadas, {Min()}");
                }
                catch (Exception e) { vigia.Cancel(); Registro.Erro("treinar o RVC", e); VozPersonagem.Estado = "⚠ RVC: " + e.Message; }
                // o treino deixa uns 2 GB de arquivos de trabalho: não precisam ficar
                try { if (Directory.Exists(logs)) Directory.Delete(logs, true); if (Directory.Exists(dados)) Directory.Delete(dados, true); } catch (Exception e) { Registro.Erro("limpar o treino do RVC", e); }
                VozPersonagem.Ocupado = false;
                fim?.Invoke();
            });
        }

        // ------------------------------------------------------------------ converter as falas (f0.wav, f1.wav… na pasta)
        public static void Converter(string personagem, string nome, string pasta, int n, CancellationToken ct)
        {
            var antes = Path.Combine(pasta, "rvc-antes"); var depois = Path.Combine(pasta, "rvc-depois");
            Directory.CreateDirectory(antes); Directory.CreateDirectory(depois);
            for (int i = 0; i < n; i++) File.Copy(Path.Combine(pasta, $"f{i}.wav"), Path.Combine(antes, $"f{i}.wav"), true);
            Applio($"batch-infer --input-folder \"{antes}\" --output-folder \"{depois}\" --pth-path \"{Pth(personagem, nome)}\" --index-path \"{Idx(personagem, nome)}\" " +
                   "--index-rate 0.5 --protect 0.33 --f0-method rmvpe", 30 * 60000, ct);
            int ok = 0;
            for (int i = 0; i < n; i++)
            {
                var o = Path.Combine(depois, $"f{i}_output.wav");
                if (File.Exists(o) && new FileInfo(o).Length > 1000) { File.Copy(o, Path.Combine(pasta, $"f{i}.wav"), true); ok++; }
            }
            if (ok < n) Registro.Info($"RVC: {ok} de {n} falas convertidas (as outras ficam sem o RVC)");
        }
    }
}
