// 🧊 3-D (1ª geração, "2,5D"; pedido do Marcio em 12/12/2026, depois da cena da PAI do 3º Domingo do Advento):
// o personagem é a imagem parada do Grok entortada na placa de vídeo (cabeça vira, corpo respira, câmera com paralaxe),
// a boca vem do próprio vídeo dele falando. O roteiro, as vozes (com RVC), os cenários e as legendas são os mesmos do
// 2-D (Bonequinhos.Gerar); só o desenho dos quadros muda: quem desenha é montador\anima3d.py, no Python do motor de
// voz Chatterbox (que já tem o torch com a placa NVIDIA).
//
//   <dados>\personagens3d\<id>\  personagem3d.json + boca0..4.png + fechado0..4.png + mov_<gesto>\NNN.png
//       (feito pelo "Montar" da criação do personagem: os criados e também os do programa, pelo 🧊 Fazer o 3-D)
// Teste: STUDIO_PYTHON_3D = python.exe com numpy/Pillow/SciPy/torch.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using MiguelAngelusCast;
using MiguelAngelusCast.Motor;

namespace MiguelAngelusStudio
{
    static class Anima3D
    {
        public static string PastaPacotes => Path.Combine(Program.PastaDados, "personagens3d");
        public static string Pasta(string id) => Path.Combine(PastaPacotes, id);
        public static bool Tem(string id) => !string.IsNullOrEmpty(id) && File.Exists(Path.Combine(Pasta(id), "personagem3d.json"));
        public static List<string> Gestos(string id)
        {
            try
            {
                using var d = JsonDocument.Parse(File.ReadAllText(Path.Combine(Pasta(id), "personagem3d.json")));
                return d.RootElement.TryGetProperty("movimentos", out var m) && m.ValueKind == JsonValueKind.Object ? m.EnumerateObject().Select(x => x.Name).ToList() : new List<string>();
            }
            catch { return new List<string>(); }
        }
        // (14/12/2026) quanto tempo o gesto precisa para ir, ficar um pouco e voltar (o mesmo cálculo do pose() do anima3d.py); 0 = não tem
        public static double DuracaoGesto(string id, string gesto)
        {
            try
            {
                using var d = JsonDocument.Parse(File.ReadAllText(Path.Combine(Pasta(id), "personagem3d.json")));
                if (!d.RootElement.TryGetProperty("movimentos", out var m) || !m.TryGetProperty(gesto, out var g)) return 0;
                double n = g.TryGetProperty("quadros", out var q) ? q.GetDouble() : 0, qps = g.TryGetProperty("qps", out var s) ? s.GetDouble() : 24;
                return n <= 0 || qps <= 0 ? 0 : n / qps * 1.5 + 0.3;
            }
            catch { return 0; }
        }
        public static string Script => Path.Combine(Program.Pasta, "montador", "anima3d.py");
        static string Teste => Environment.GetEnvironmentVariable("STUDIO_PYTHON_3D") is string p && p != "" ? p : null;
        // o desenho precisa do torch: usa o Python do motor de voz Chatterbox
        public static string PythonCena => Teste ?? VozPersonagem.PythonDoMotor("chatterbox");
        public static bool Pronto => Teste != null || VozPersonagem.Pronto("chatterbox");

        public static void Rodar(string exe, string args, int msMax, Action<string> linha, CancellationToken ct)
        {
            var (exeReal, ambiente) = VozPersonagem.PythonReal(exe);
            var psi = new ProcessStartInfo(exeReal, args)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            psi.Environment["PYTHONIOENCODING"] = "utf-8";
            psi.Environment["PYTHONNOUSERSITE"] = "1";
            if (ambiente != null) psi.Environment["__PYVENV_LAUNCHER__"] = ambiente;
            using var p = Process.Start(psi);
            var erro = new StringBuilder();
            p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (erro) { erro.AppendLine(e.Data); if (erro.Length > 20000) erro.Remove(0, 10000); } };
            p.OutputDataReceived += (_, e) => { if (e.Data != null) try { linha?.Invoke(e.Data.Trim()); } catch { } };
            p.BeginErrorReadLine(); p.BeginOutputReadLine();
            var t0 = DateTime.Now;
            while (!p.WaitForExit(500))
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

    static partial class Bonequinhos
    {
        // mesma conversa, mesma voz e mesmas frases do 2-D; o desenho é do anima3d.py
        static void Desenhar3D(Pedido ped, List<string> frases, string[] quemFrase, int[] falaDe, List<string> gestosPedidos, double[] iniFrase,
                               int nq, double total, string wav, string cod, string saida, CancellationToken ct)
        {
            Estado = "3-D: montando a cena…";
            if (!Anima3D.Pronto) throw new Exception("o 3-D usa o motor de voz Chatterbox (com a placa NVIDIA): instale-o em Animação › 🧸 Bonequinhos");
            if (ped.Deitado) { W = 1920; H = 1080; } else { W = 1080; H = 1920; }
            bool conversa = ped.Falas != null;
            var todos = Pacotes();
            // 👥 quem fala junto em cada frase (falas em dupla)
            List<string> JuntosDe(int i) => conversa && falaDe != null ? (ped.Falas[falaDe[i]].Juntos ?? new List<Fala>()).Select(x => x.Quem).Where(x => x != quemFrase[i]).Distinct().ToList() : new List<string>();
            var falantes = quemFrase.Concat(Enumerable.Range(0, frases.Count).SelectMany(JuntosDe)).ToHashSet();
            var presentes = todos.Where(x => falantes.Contains(x.Id) || (!conversa && ped.Presentes.Contains(x.Id))).ToList();
            var semTres = presentes.Where(x => !Anima3D.Tem(x.Id)).Select(x => x.Nome).ToList();
            if (semTres.Count > 0) throw new Exception("ainda sem o desenho 3-D: " + string.Join(", ", semTres) + " (faça em Animação › 🧑‍🎨 Personagens › 🧊 Fazer o 3-D)");
            var cen = Cenarios().FirstOrDefault(x => x.Id == ped.Cenario) ?? Cenarios().FirstOrDefault() ?? throw new Exception("nenhum cenário ligado (veja Animação › Cenários)");
            var cj = cen.J;
            var tempo = TempoEscolhido(cen, ped.Tempo);
            if (tempo != null) cj = cen.J.GetProperty("tempos").GetProperty(tempo);
            var arqFundo = Deitado ? Txt(cj, "fundo169") ?? Txt(cj, "fundo") ?? Txt(cen.J, "fundo169") ?? Txt(cen.J, "fundo")
                                   : Txt(cj, "fundo") ?? Txt(cen.J, "fundo") ?? Txt(cj, "fundo169") ?? Txt(cen.J, "fundo169");
            // no 3-D os pés aparecem inteiros (o 2-D deixa o chão um pouco abaixo da tela)
            double chao = Math.Min(Deitado ? Num(cen.J, "chao169", H - 48) : Num(cen.J, "chao", 1830), H - 28);
            int n = presentes.Count;
            // com três, quem abre a conversa (o padre, o catequista…) fica no meio e as câmeras não o cortam no canto
            if (conversa && n == 3)
            {
                var primeiro = presentes.First(x => x.Id == quemFrase[0]);
                presentes.Remove(primeiro); presentes.Insert(1, primeiro);
            }
            double[] xs = Deitado
                        ? (n == 1 ? new[] { 960.0 } : n == 2 ? new[] { 640.0, 1280 } : n == 3 ? new[] { 470.0, 960, 1450 } : Enumerable.Range(0, n).Select(i => 330 + 1260.0 * i / (n - 1)).ToArray())
                        : (n == 1 ? new[] { 540.0 } : n == 2 ? new[] { 310.0, 770 } : n == 3 ? new[] { 215.0, 540, 865 } : Enumerable.Range(0, n).Select(i => 150 + 780.0 * i / (n - 1)).ToArray());
            var dir = Path.Combine(Path.GetDirectoryName(wav)!, "3d");
            Directory.CreateDirectory(dir);
            var pers = new Dictionary<string, object>();
            for (int i = 0; i < n; i++)
            {
                var pc = presentes[i];
                double alt = Num(pc.J, "altura", 1090) * (Deitado ? 0.62 : 0.95) * (n == 1 ? 1.08 : 1.0);
                pers[pc.Id] = new { pasta = Anima3D.Pasta(pc.Id), x = xs[i], alturaTela = alt, chao, camada = i == n / 2 && n == 3 ? 0 : 1 };
            }
            // as falas no tempo do vídeo (cada frase até a próxima), com o gesto que o personagem tem em 3-D
            var gestosDe = presentes.ToDictionary(x => x.Id, x => Anima3D.Gestos(x.Id));
            var falas = new List<object>();
            for (int i = 0; i < frases.Count; i++)
            {
                double ini = iniFrase[i], fim = i + 1 < frases.Count ? iniFrase[i + 1] - 0.05 : total - Depois;
                var ge = gestosPedidos != null && i < gestosPedidos.Count ? gestosPedidos[i] ?? "" : "";
                if (i == 0 && !conversa && ped.Acenar && ge == "") ge = "acenando";
                if (!gestosDe[quemFrase[i]].Contains(ge)) ge = "";
                // o mesmo gesto em frases seguidas da mesma pessoa: só na primeira (não repete o movimento)
                if (ge != "" && i > 0 && quemFrase[i - 1] == quemFrase[i] && gestosPedidos != null && i - 1 < gestosPedidos.Count && gestosPedidos[i - 1] == ge) ge = "";
                falas.Add(new { quem = quemFrase[i], ini, fim, gesto = ge });
                // quem fala junto: a boca dele também mexe; o gesto (se ele tiver) acompanha
                foreach (var outro in JuntosDe(i))
                    falas.Add(new { quem = outro, ini, fim, gesto = gestosDe[outro].Contains(ge) ? ge : "" });
            }
            // legendas e marca: desenhadas aqui (as mesmas do 2-D), em PNG do tamanho do quadro
            const int legTopo = 1500; int legMin = Deitado ? 150 : 200;
            var cores = new[] { Color.FromArgb(91, 60, 160), Color.FromArgb(14, 110, 86), Color.FromArgb(170, 70, 30) };
            var falOrdem = presentes.Where(x => falantes.Contains(x.Id)).ToList();
            var legendas = new List<object>();
            for (int i = 0; i < frases.Count && !ped.SemLegenda; i++)
            {
                var pc = presentes.First(x => x.Id == quemFrase[i]);
                // "A e B" / "A, B e C"
                var nomesLeg = new[] { pc.Nome }.Concat(JuntosDe(i).Select(x => presentes.FirstOrDefault(y => y.Id == x)?.Nome ?? x)).ToList();
                var nomeLeg = nomesLeg.Count == 1 ? nomesLeg[0] : string.Join(", ", nomesLeg.Take(nomesLeg.Count - 1)) + " e " + nomesLeg[^1];
                using var lg = Legenda(nomeLeg + ":", frases[i], legTopo, legMin, conversa ? cores[Math.Min(2, Math.Max(0, falOrdem.IndexOf(pc)))] : (Color?)null);
                using var tela = new Bitmap(W, H, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(tela)) g.DrawImageUnscaled(lg, 0, Deitado ? H - 36 - lg.Height : legTopo - 2);
                var arq = Path.Combine(dir, $"legenda{i}.png"); tela.Save(arq, ImageFormat.Png);
                double ini = iniFrase[i], fim = i + 1 < frases.Count ? iniFrase[i + 1] : total - 0.3;
                legendas.Add(new { ini, fim, png = arq });
            }
            var arqMarca = ped.SemSelo ? null : Path.Combine(dir, "marca.png");
            if (arqMarca != null)
            using (var mc = Marca())
            using (var tela = new Bitmap(W, H, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(tela)) g.DrawImageUnscaled(mc, W - 333, 33);
                tela.Save(arqMarca, ImageFormat.Png);
            }
            var parcial = Path.ChangeExtension(saida, ".parcial.mp4");
            var pedido = new
            {
                ffmpeg = Transmissor.Ffmpeg, saida = parcial, largura = W, altura = H, qps = 30,
                fundo = Path.Combine(cen.Pasta, arqFundo), trilha = wav, falas, personagens = pers, legendas, marca = arqMarca,
                codificador = cod == "h264_nvenc" ? new[] { "-c:v", "h264_nvenc", "-preset", "p5", "-cq", "21" } : new[] { "-c:v", cod, "-b:v", Deitado ? "8M" : "10M" }
            };
            var arqPed = Path.Combine(dir, "cena.json");
            File.WriteAllText(arqPed, JsonSerializer.Serialize(pedido), new UTF8Encoding(false));
            var t0 = DateTime.Now;
            try
            {
                Anima3D.Rodar(Anima3D.PythonCena, $"-I \"{Anima3D.Script}\" cena \"{arqPed}\"", 6 * 3600 * 1000, l =>
                {
                    if (l.StartsWith("PASSO ")) Estado = l[6..];
                    else if (l.StartsWith("QUADRO "))
                    {
                        var p = l.Split(' ');
                        if (p.Length >= 3 && int.TryParse(p[1], out var a) && int.TryParse(p[2], out var b) && b > 0)
                        {
                            var seg = (DateTime.Now - t0).TotalSeconds; var falta = a > 30 ? seg / a * (b - a) : -1;
                            Estado = $"3-D: quadro {a} de {b}" + (falta > 0 ? $" (faltam uns {Math.Ceiling(falta / 60):0} min)" : "");
                        }
                    }
                    else if (l.StartsWith("AVISO ")) Registro.Info("3-D: " + l[6..]);
                }, ct);
                if (File.Exists(saida)) File.Delete(saida);
                File.Move(parcial, saida);
                Registro.Info($"3-D: {Path.GetFileName(saida)} ({total:0.0} s, {frases.Count} frase(s), {cod})");
            }
            finally { try { if (File.Exists(parcial)) File.Delete(parcial); } catch { } }
        }
    }
}
