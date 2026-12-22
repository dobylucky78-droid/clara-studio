// 🏞 Cenários (Animação › Cenários): os que vêm com o programa + os da paróquia, cada um com a chave de ligar/desligar
// (desligado não aparece na lista do 2-D). Os da paróquia ficam em <dados>\cenarios\<id>:
//   cenario.json + fundo169.jpg (deitado, 1920x1080) e/ou fundo.jpg (em pé, 1080x1920)
//                + vivo169.mp4 / vivo.mp4 (opcionais: o vídeo da IA vira laço "vai e volta", sem pulo)
// O Bonequinhos lê os dois lugares; com o mesmo id, vale o do programa.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using MiguelAngelusCast;
using MiguelAngelusCast.Motor;

namespace MiguelAngelusStudio
{
    static class Cenarios
    {
        public static volatile bool Ocupado;
        public static string Estado = "";
        public static string PastaMeus => Path.Combine(Program.PastaDados, "cenarios");
        public static readonly string[] Quais = { "fundo169", "fundo", "vivo169", "vivo" };

        public static bool DaParoquia(Bonequinhos.Pacote c) => c.Pasta.StartsWith(PastaMeus, StringComparison.OrdinalIgnoreCase);
        public static bool Ligado(string id) => !(Config.Atual.CenariosDesligados ?? new List<string>()).Contains(id);

        public static void Ligar(string id, bool ligado)
        {
            var l = Config.Atual.CenariosDesligados ??= new List<string>();
            l.Remove(id);
            if (!ligado) l.Add(id);
            Config.Salvar();
        }

        static string Pasta(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || id.Contains("..")) throw new Exception("cenário inválido");
            var d = Path.Combine(PastaMeus, id);
            if (!File.Exists(Path.Combine(d, "cenario.json"))) throw new Exception("só dá para mudar os cenários da paróquia");
            return d;
        }
        static JsonObject Ler(string d) => JsonNode.Parse(File.ReadAllText(Path.Combine(d, "cenario.json"), Encoding.UTF8))!.AsObject();
        static void Gravar(string d, JsonObject j) => File.WriteAllText(Path.Combine(d, "cenario.json"), j.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));

        // ------------------------------------------------------------------ novo / nome / apagar
        public static string Novo(string nome)
        {
            nome = (nome ?? "").Trim();
            if (nome == "") throw new Exception("dê um nome ao cenário");
            if (nome.Length > 40) nome = nome[..40];
            var b = new StringBuilder();
            foreach (var c in nome.Normalize(NormalizationForm.FormD))
                if (char.IsLetterOrDigit(c) && c < 128) b.Append(char.ToLowerInvariant(c));
                else if ((c == ' ' || c == '-' || c == '.') && b.Length > 0 && b[^1] != '_') b.Append('_');
            var baseId = b.ToString().Trim('_');
            if (baseId == "") baseId = "cenario";
            var usados = new HashSet<string>(Bonequinhos.Cenarios(true).Select(p => p.Id));
            if (Directory.Exists(PastaMeus)) foreach (var d in Directory.GetDirectories(PastaMeus)) usados.Add(Path.GetFileName(d));
            var id = baseId;
            for (int i = 2; usados.Contains(id); i++) id = $"{baseId}_{i}";
            var pasta = Path.Combine(PastaMeus, id);
            Directory.CreateDirectory(pasta);
            Gravar(pasta, new JsonObject { ["nome"] = nome, ["ordem"] = 50, ["criado"] = DateTime.Now.ToString("yyyy-MM-dd") });
            return id;
        }

        public static void Renomear(string id, string nome)
        {
            nome = (nome ?? "").Trim();
            if (nome == "") return;
            var d = Pasta(id); var j = Ler(d);
            j["nome"] = nome.Length > 40 ? nome[..40] : nome;
            Gravar(d, j);
        }

        public static void Apagar(string id, Action<string> lixeira)
        {
            var d = Pasta(id);
            lixeira(d);
            Ligar(id, true);   // tira da lista de desligados
        }

        // ------------------------------------------------------------------ arquivos
        // qual: fundo169 (imagem deitada) | fundo (imagem em pé) | vivo169 | vivo (vídeos, opcionais)
        public static void Arquivo(string id, string qual, string arquivo, Action pronto)
        {
            if (!Quais.Contains(qual)) throw new Exception("arquivo desconhecido");
            if (Ocupado) throw new Exception("espere terminar: " + Estado);
            var d = Pasta(id);
            if (qual.StartsWith("fundo"))
            {
                Estado = Imagem(d, qual, arquivo);
                pronto?.Invoke();
                return;
            }
            Ocupado = true; Estado = "Preparando o vídeo do cenário (laço vai e volta)…";
            Task.Run(() =>
            {
                try { Estado = Video(d, qual, arquivo); }
                catch (Exception e) { Estado = "⚠ " + e.Message; Registro.Erro("vídeo do cenário", e); }
                finally { Ocupado = false; pronto?.Invoke(); }
            });
        }

        static string AvisoFormato(string arquivo, bool deitado)
        {
            var (iw, ih) = Medidas(arquivo);
            if (iw > 0 && ih > 0 && (iw > ih) != deitado && Math.Abs(iw - ih) > Math.Min(iw, ih) / 10)
                return deitado ? " ⚠ A imagem veio em pé: o Studio recortou a faixa do meio. Peça a versão deitada (16:9)."
                               : " ⚠ A imagem veio deitada: o Studio recortou a faixa do meio. Peça a versão em pé (9:16).";
            return "";
        }

        // imagem: no tamanho exato do formato (recorta o que sobra)
        static string Imagem(string d, string qual, string arquivo)
        {
            bool deitado = qual.EndsWith("169");
            int w = deitado ? 1920 : 1080, h = deitado ? 1080 : 1920;
            var aviso = AvisoFormato(arquivo, deitado);
            var saida = Path.Combine(d, qual + ".jpg");
            var tmp = saida + ".tmp.jpg";
            Rodar($"-hide_banner -loglevel error -y -i \"{arquivo}\" -vf \"scale={w}:{h}:force_original_aspect_ratio=increase:flags=lanczos,crop={w}:{h}\" -frames:v 1 -q:v 2 \"{tmp}\"", 60000);
            if (!File.Exists(tmp)) throw new Exception("não deu para ler a imagem");
            File.Move(tmp, saida, true);
            var j = Ler(d); j[qual] = qual + ".jpg"; Gravar(d, j);
            return "✔ Imagem " + (deitado ? "deitada" : "em pé") + " recebida." + aviso;
        }

        // vídeo: até 8 s, no tamanho do quadro (720p, já basta para o fundo), em laço vai-e-volta (o fim emenda no começo)
        static string Video(string d, string qual, string arquivo)
        {
            bool deitado = qual.EndsWith("169");
            var aviso = AvisoFormato(arquivo, deitado);
            int vw = deitado ? 1280 : 720, vh = deitado ? 720 : 1280;
            var saida = Path.Combine(d, qual + ".mp4");
            var tmp = Path.Combine(d, qual + ".tmp.mp4");
            Rodar($"-hide_banner -loglevel error -y -t 8 -i \"{arquivo}\" -an -filter_complex " +
                  $"\"[0:v]fps=24,scale={vw}:{vh}:force_original_aspect_ratio=increase:flags=bicubic,crop={vw}:{vh},setsar=1,format=yuv420p,split[a][b];[b]reverse[r];[a][r]concat=n=2:v=1:a=0[v]\" " +
                  $"-map \"[v]\" {Transmissor.ArgsVideo(Config.Cod(), 2500)} -movflags +faststart \"{tmp}\"", 600000);
            if (!File.Exists(tmp) || new FileInfo(tmp).Length < 10000) throw new Exception("não deu para ler o vídeo");
            File.Move(tmp, saida, true);
            var j = Ler(d); j[qual] = qual + ".mp4"; Gravar(d, j);
            return "✔ Vídeo " + (deitado ? "deitado" : "em pé") + " pronto: o cenário fica vivo." + aviso;
        }

        // ------------------------------------------------------------------ (0.0.12) 📦 pacote do Grok
        // Um .zip (ou pasta) com as imagens e, se tiver, os vídeos do cenário. Nomes pedidos no pedido ao Grok:
        //   deitado.png, em_pe.png, deitado.mp4, em_pe.mp4. Aceita também 16x9/169/horizontal/paisagem e 9x16/916/vertical/retrato;
        //   sem pista no nome, decide pelas medidas (mais larga que alta = deitada).
        static readonly string[] ExtImg = { ".png", ".jpg", ".jpeg", ".webp", ".bmp" };
        static readonly string[] ExtVid = { ".mp4", ".mov", ".webm", ".mkv", ".gif" };
        public static void Pacote(string id, string caminho, Action pronto)
        {
            if (Ocupado) throw new Exception("espere terminar: " + Estado);
            var d = Pasta(id);
            string tmp = null, raiz = caminho;
            if (File.Exists(caminho))
            {
                if (!caminho.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) throw new Exception("escolha o .zip do pacote");
                tmp = Path.Combine(Path.GetTempPath(), "ClaraStudio-cenario-" + Guid.NewGuid().ToString("N")[..8]);
                System.IO.Compression.ZipFile.ExtractToDirectory(caminho, tmp);
                raiz = tmp;
            }
            else if (!Directory.Exists(caminho)) throw new Exception("pacote não encontrado");

            var arqs = Directory.GetFiles(raiz, "*", SearchOption.AllDirectories)
                .Where(a => !Path.GetFileName(a).StartsWith(".") && !a.Contains("__MACOSX")).ToList();
            var escolha = new Dictionary<string, string>();
            foreach (var a in arqs.OrderBy(a => a))
            {
                var ext = Path.GetExtension(a).ToLowerInvariant();
                bool img = ExtImg.Contains(ext), vid = ExtVid.Contains(ext);
                if (!img && !vid) continue;
                var n = Path.GetFileNameWithoutExtension(a).ToLowerInvariant().Normalize(NormalizationForm.FormD);
                n = new string(n.Where(c => c < 128).ToArray());
                bool? deitado = Regex.IsMatch(n, @"deitad|16\s*[x:_-]?\s*9|horizontal|paisagem|landscape|wide") ? true
                              : Regex.IsMatch(n, @"em[\s_-]*pe|9\s*[x:_-]?\s*16|vertical|retrato|portrait|story|reels") ? false : null;
                if (deitado == null) { var (w, h) = Medidas(a); if (w > 0 && h > 0) deitado = w >= h; else continue; }
                var qual = (img ? "fundo" : "vivo") + (deitado.Value ? "169" : "");
                if (!escolha.ContainsKey(qual)) escolha[qual] = a;
            }
            if (escolha.Count == 0) { ApagarTmp(tmp); throw new Exception("o pacote não tem imagens nem vídeos do cenário"); }

            Ocupado = true; Estado = "Lendo o pacote do Grok…";
            Task.Run(() =>
            {
                var feitos = new List<string>(); var avisos = new List<string>();
                try
                {
                    foreach (var qual in new[] { "fundo169", "fundo", "vivo169", "vivo" })
                    {
                        if (!escolha.TryGetValue(qual, out var a)) continue;
                        Estado = qual.StartsWith("vivo") ? $"Preparando o vídeo {(qual.EndsWith("169") ? "deitado" : "em pé")} (laço vai e volta)…" : "Lendo as imagens…";
                        pronto?.Invoke();
                        try
                        {
                            var r = qual.StartsWith("fundo") ? Imagem(d, qual, a) : Video(d, qual, a);
                            feitos.Add(qual switch { "fundo169" => "imagem deitada", "fundo" => "imagem em pé", "vivo169" => "vídeo deitado", _ => "vídeo em pé" });
                            var i = r.IndexOf('⚠'); if (i >= 0) avisos.Add(r[i..].Trim());
                        }
                        catch (Exception e) { avisos.Add($"⚠ {Path.GetFileName(a)}: {e.Message}"); Registro.Erro("pacote do cenário: " + qual, e); }
                    }
                    var faltam = new List<string>();
                    if (!escolha.ContainsKey("fundo169")) faltam.Add("imagem deitada");
                    if (!escolha.ContainsKey("fundo")) faltam.Add("imagem em pé (o Studio recorta da outra)");
                    Estado = (feitos.Count > 0 ? "✔ Pacote lido: " + string.Join(", ", feitos) + "." : "⚠ Nada do pacote pôde ser usado.")
                           + (faltam.Count > 0 ? " Faltou: " + string.Join("; ", faltam) + "." : "")
                           + (avisos.Count > 0 ? " " + string.Join(" ", avisos) : "");
                    Registro.Info("cenário " + id + ": " + Estado);
                }
                finally { ApagarTmp(tmp); Ocupado = false; pronto?.Invoke(); }
            });
        }
        static void ApagarTmp(string tmp) { if (tmp != null) try { Directory.Delete(tmp, true); } catch { } }
        public static void Tirar(string id, string qual)
        {
            if (!Quais.Contains(qual)) return;
            var d = Pasta(id); var j = Ler(d);
            j.Remove(qual);
            Gravar(d, j);
            foreach (var f in Directory.GetFiles(d, qual + ".*")) File.Delete(f);
        }

        // largura x altura pelo FFmpeg (lê também WEBP e vídeos)
        static (int, int) Medidas(string arq)
        {
            try
            {
                var psi = new ProcessStartInfo(Transmissor.Ffmpeg, $"-hide_banner -i \"{arq}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, StandardErrorEncoding = Encoding.UTF8 };
                using var p = Process.Start(psi);
                var t = p.StandardError.ReadToEnd(); p.WaitForExit(15000);
                var m = Regex.Match(t, @"Video:.*?(\d{2,5})x(\d{2,5})");
                if (m.Success) return (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value));
            }
            catch { }
            return (0, 0);
        }

        static void Rodar(string args, int msMax)
        {
            var psi = new ProcessStartInfo(Transmissor.Ffmpeg, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, StandardErrorEncoding = Encoding.UTF8 };
            using var p = Process.Start(psi);
            var erro = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(msMax)) { try { p.Kill(true); } catch { } throw new Exception("demorou demais"); }
            if (p.ExitCode != 0) { Registro.Info("ffmpeg (cenário): " + erro.Result); throw new Exception("o FFmpeg não conseguiu ler o arquivo"); }
        }
    }
}
