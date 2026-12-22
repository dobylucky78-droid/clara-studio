// 🎨 Gerador de ilustrações no próprio computador (14/12/2026, pedido do Marcio): stable-diffusion.cpp (MIT, sd-cli.exe,
// versão Vulkan — roda em placas NVIDIA, AMD e Intel) + um modelo .safetensors/.gguf (no Marcio: Stable Diffusion 1.5,
// licença CreativeML OpenRAIL-M). Nada sai do computador. A imagem pronta entra na lista de fotos da aba 🖼 Imagens.
// Onde procura: STUDIO_GERADOR, <dados>\gerador e W:\ClaraStudio-IA — em cada uma, sd\sd-cli.exe e modelos\*.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using MiguelAngelusCast;

namespace MiguelAngelusStudio
{
    static class Gerador
    {
        static Process proc;
        public static bool Ocupado => proc != null && !proc.HasExited;

        public static string Pasta =>
            new[] { Environment.GetEnvironmentVariable("STUDIO_GERADOR"), Path.Combine(Program.PastaDados, "gerador"), @"W:\ClaraStudio-IA" }
                .FirstOrDefault(p => !string.IsNullOrEmpty(p) && File.Exists(Path.Combine(p, "sd", "sd-cli.exe")));
        public static string Exe => Pasta == null ? null : Path.Combine(Pasta, "sd", "sd-cli.exe");
        public static string Modelo
        {
            get
            {
                if (Pasta == null) return null;
                var d = Path.Combine(Pasta, "modelos"); if (!Directory.Exists(d)) return null;
                // um download pela metade não serve: o .safetensors do SD 1.5 tem uns 4 GB; aceita a partir de 1 GB e sem .part ao lado
                return Directory.GetFiles(d).Where(f => (f.EndsWith(".safetensors", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ckpt", StringComparison.OrdinalIgnoreCase))
                    && new FileInfo(f).Length > 1L << 30 && !File.Exists(f + ".part") && Livre(f)).OrderBy(f => f).FirstOrDefault();
            }
        }
        // ainda baixando = outro programa com o arquivo aberto para escrita
        static bool Livre(string f) { try { using var _ = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read); return true; } catch { return false; } }
        public static object Estado() => new { pronto = Exe != null && Modelo != null, programa = Exe != null, modelo = Modelo == null ? null : Path.GetFileNameWithoutExtension(Modelo), ocupado = Ocupado };

        public const string Negativo = "text, letters, words, caption, watermark, signature, logo, blurry, lowres, jpeg artifacts, deformed, disfigured, bad anatomy, extra fingers, extra limbs, mutated hands, ugly, duplicate, cropped";

        // tamanho que o modelo entende bem (lado menor 512, múltiplos de 64, lado maior até 832) na proporção da arte
        public static (int w, int h) Tamanho(int W, int H)
        {
            double a = W > 0 && H > 0 ? (double)W / H : 1;
            int w, h;
            if (a >= 1) { h = 512; w = (int)Math.Round(512 * a / 64) * 64; } else { w = 512; h = (int)Math.Round(512 / a / 64) * 64; }
            return (Math.Clamp(w, 512, 832), Math.Clamp(h, 512, 832));
        }

        /// <summary>Gera em segundo plano; progresso(passo, total); fim(arquivo png ou null, erro, semente).</summary>
        public static void Gerar(string prompt, string negativo, int W, int H, long semente, int passos, Action<int, int> progresso, Action<string, string, long> fim)
        {
            if (Ocupado) { fim(null, "já estou gerando uma imagem; espere terminar", semente); return; }
            if (Exe == null) { fim(null, "o gerador não está instalado (falta sd\\sd-cli.exe)", semente); return; }
            if (Modelo == null) { fim(null, "falta o modelo de imagem (pasta modelos) ou ele ainda está baixando", semente); return; }
            if (string.IsNullOrWhiteSpace(prompt)) { fim(null, "descreva a imagem", semente); return; }
            if (semente < 0) semente = Random.Shared.NextInt64(1, int.MaxValue);
            var (w, h) = Tamanho(W, H);
            var tmp = Path.Combine(Path.GetTempPath(), "clara-gerador"); Directory.CreateDirectory(tmp);
            var marca = DateTime.Now.Ticks.ToString();
            var fp = Path.Combine(tmp, marca + "-p.txt"); var fn = Path.Combine(tmp, marca + "-n.txt"); var saida = Path.Combine(tmp, $"ilustracao-{marca}.png");
            File.WriteAllText(fp, prompt.Trim(), new UTF8Encoding(false));
            File.WriteAllText(fn, string.IsNullOrWhiteSpace(negativo) ? Negativo : Negativo + ", " + negativo.Trim(), new UTF8Encoding(false));
            var psi = new ProcessStartInfo(Exe)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(Exe)
            };
            foreach (var a in new[] { "-m", Modelo, "--prompt-file", fp, "--negative-prompt-file", fn, "-W", w.ToString(), "-H", h.ToString(),
                "--steps", Math.Clamp(passos, 8, 50).ToString(), "--cfg-scale", "7", "--sampling-method", "dpm++2m", "-s", semente.ToString(), "--vae-tiling", "-o", saida })
                psi.ArgumentList.Add(a);
            var log = new StringBuilder(); var rx = new Regex(@"\|\s*(\d+)/(\d+)\s*-");
            try
            {
                proc = Process.Start(psi);
                void Ler(string l) { if (l == null) return; lock (log) { log.AppendLine(l); if (log.Length > 20000) log.Remove(0, 10000); } var mm = rx.Match(l); if (mm.Success) progresso(int.Parse(mm.Groups[1].Value), int.Parse(mm.Groups[2].Value)); }
                proc.OutputDataReceived += (_, e) => Ler(e.Data); proc.ErrorDataReceived += (_, e) => Ler(e.Data);
                proc.BeginOutputReadLine(); proc.BeginErrorReadLine();
                var p = proc;
                Task.Run(() =>
                {
                    if (!p.WaitForExit(15 * 60 * 1000)) { try { p.Kill(true); } catch { } }
                    p.WaitForExit();
                    try { File.Delete(fp); File.Delete(fn); } catch { }
                    if (File.Exists(saida) && new FileInfo(saida).Length > 1000) fim(saida, null, semente);
                    else
                    {
                        string ult; lock (log) ult = string.Join(" · ", log.ToString().Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0 && !x.StartsWith("|")).TakeLast(3));
                        Registro.Info("gerador falhou: " + ult);
                        fim(null, p.ExitCode == -1 || p.ExitCode == 137 ? "cancelado" : "o gerador parou sem imagem: " + ult, semente);
                    }
                });
            }
            catch (Exception ex) { proc = null; fim(null, ex.Message, semente); }
        }

        public static void Cancelar() { try { if (Ocupado) proc.Kill(true); } catch { } }
    }
}
