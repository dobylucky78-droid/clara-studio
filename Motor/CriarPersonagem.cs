// 🧑‍🎨 Criar personagem (aba Personagens): a pessoa sobe as folhas (imagem parada, vídeo falando e os gestos, de
// preferência no fundo verde, pelo modelo de folha), marca olhos e boca na imagem parada (o detector de rostos sugere)
// e o montador (montador\montar_personagem.py, Python com numpy/Pillow/SciPy) grava o pacote em <dados>\personagens\<id>,
// que o Bonequinhos lê junto com os que vêm no programa.
//
//   <dados>\criacao\<id>\  criacao.json + parado.png (já 1080x1920) + boca.<ext> + gesto_<g>.png + gesto_<g>.<ext>
//   <dados>\motor-voz\montador\  o Python do montador (instalado pelo uv, ~150 MB)
// Para testar com um Python que já tem numpy/Pillow/SciPy: STUDIO_MONTADOR = python.exe.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using MiguelAngelusCast;
using MiguelAngelusCast.Motor;

namespace MiguelAngelusStudio
{
    static class CriarPersonagem
    {
        public static volatile bool Ocupado;
        public static string Estado = "";
        public const int W = 1080, H = 1920;

        public static string PastaCriacao => Path.Combine(Program.PastaDados, "criacao");
        public static string PastaMeus => Path.Combine(Program.PastaDados, "personagens");
        static string PastaMotor => Path.Combine(Program.PastaDados, "motor-voz");
        static string Script => Path.Combine(Program.Pasta, "montador", "montar_personagem.py");
        static string Uv => Componentes.Uv;
        static string Teste => Environment.GetEnvironmentVariable("STUDIO_MONTADOR") is string p && p != "" ? p : null;
        static string Python => Teste ?? Path.Combine(PastaMotor, "montador", "Scripts", "python.exe");
        public static bool MontadorPronto => File.Exists(Python) && File.Exists(Script) && (Teste != null || File.Exists(Path.Combine(PastaMotor, "montador", "pronto.txt")));

        // gestos que o Studio conhece (o nome bonito fica na tela)
        public static readonly string[] Gestos = { "acenando", "abencoando", "rezando", "explicando", "alegre", "apontando", "rindo", "pensando", "surpreso", "dancando", "abracando" };
        // tamanho na cena (altura do corpo em pixels no quadro 1080x1920)
        public static int Altura(string t) => t == "pequeno" ? 860 : t == "grande" ? 1180 : 1090;

        public static string Pasta(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || id.Contains("..")) throw new Exception("personagem inválido");
            return Path.Combine(PastaCriacao, id);
        }
        static string ArqJson(string id) => Path.Combine(Pasta(id), "criacao.json");

        public static List<string> Ids() => Directory.Exists(PastaCriacao)
            ? Directory.GetDirectories(PastaCriacao).Where(d => File.Exists(Path.Combine(d, "criacao.json"))).Select(Path.GetFileName).OrderBy(x => x).ToList()
            : new List<string>();

        public static JsonObject Ler(string id) => JsonNode.Parse(File.ReadAllText(ArqJson(id)))!.AsObject();
        static void Gravar(string id, JsonObject j) => File.WriteAllText(ArqJson(id), j.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));

        // ------------------------------------------------------------------ novo personagem
        public static string Novo(string nome, string descricao)
        {
            nome = (nome ?? "").Trim();
            if (nome == "") throw new Exception("dê um nome ao personagem");
            if (nome.Length > 40) nome = nome[..40];
            var b = new StringBuilder();
            foreach (var c in nome.Normalize(NormalizationForm.FormD))
                if (char.IsLetterOrDigit(c) && c < 128) b.Append(char.ToLowerInvariant(c));
                else if ((c == ' ' || c == '-' || c == '.') && b.Length > 0 && b[^1] != '_') b.Append('_');
            var baseId = b.ToString().Trim('_');
            if (baseId == "") baseId = "personagem";
            var usados = new HashSet<string>(Bonequinhos.Pacotes().Select(p => p.Id).Concat(Ids()));
            var id = baseId;
            for (int i = 2; usados.Contains(id); i++) id = $"{baseId}_{i}";
            Directory.CreateDirectory(Pasta(id));
            Gravar(id, new JsonObject { ["nome"] = nome, ["descricao"] = (descricao ?? "").Trim(), ["tamanho"] = "medio", ["gestos"] = new JsonArray() });
            return id;
        }

        // 🧊 3-D de um personagem que já existe (os do programa, ou um criado antes do 3-D): uma criação só para o desenho
        // 3-D, com as mesmas folhas (parado, falando, gestos). Fica em criacao\<id>__3d; o pacote vai para personagens3d\<id>.
        public static string Novo3D(string idPacote)
        {
            var p = Bonequinhos.Pacotes().FirstOrDefault(x => x.Id == idPacote) ?? throw new Exception("personagem não encontrado");
            var id = idPacote + "__3d";
            if (!File.Exists(ArqJson(id)))
            {
                Directory.CreateDirectory(Pasta(id));
                Gravar(id, new JsonObject { ["nome"] = p.Nome, ["descricao"] = "", ["tamanho"] = "medio", ["gestos"] = new JsonArray(), ["so3d"] = true, ["para"] = idPacote });
            }
            return id;
        }
        public static bool So3D(JsonObject j) => j["so3d"]?.GetValue<bool>() == true;
        public static string Para(string id) { var j = Ler(id); return So3D(j) ? j["para"]?.GetValue<string>() ?? id : id; }

        // 📦 pacote do Grok (.zip ou pasta): <nome>.png (ou *_parado.png), boca_*.mp4, pose_*_<gesto>.png/.mp4 (ou *_<gesto>.png),
        // e, se tiver, a imagem de olhos fechados. Cada arquivo entra como se a pessoa tivesse escolhido um por um.
        public static string Pacote(string id, string caminho)
        {
            var tmp = Path.Combine(Path.GetTempPath(), "ClaraStudio-pacote-" + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                string pasta = caminho;
                if (File.Exists(caminho)) { Directory.CreateDirectory(tmp); System.IO.Compression.ZipFile.ExtractToDirectory(caminho, tmp); pasta = tmp; }
                var arqs = Directory.GetFiles(pasta, "*", SearchOption.AllDirectories);
                string Nome(string a) => Path.GetFileNameWithoutExtension(a).ToLowerInvariant();
                bool Img(string a) => new[] { ".png", ".jpg", ".jpeg", ".webp" }.Contains(Path.GetExtension(a).ToLowerInvariant());
                bool Vid(string a) => new[] { ".mp4", ".mov", ".webm", ".mkv" }.Contains(Path.GetExtension(a).ToLowerInvariant());
                string GestoDe(string a) => Gestos.FirstOrDefault(g => Nome(a).Contains(g) || Nome(a).Contains(g.Replace("c", "ç")));
                bool Fechados(string a) => Nome(a).Contains("fechad");
                var boca = arqs.Where(a => Vid(a) && Nome(a).Contains("boca")).FirstOrDefault() ?? arqs.Where(a => Vid(a) && GestoDe(a) == null).FirstOrDefault();
                var parado = arqs.Where(a => Img(a) && Nome(a).Contains("parad")).FirstOrDefault()
                             ?? arqs.Where(a => Img(a) && GestoDe(a) == null && !Fechados(a) && !Nome(a).StartsWith("pose") && !Nome(a).Contains("boca")).OrderByDescending(a => new FileInfo(a).Length).FirstOrDefault();
                // (14/12/2026) zip só com gestos novos: se o personagem já tem a folha parada, acrescenta só os gestos
                // (não mexe no parado, na boca nem nos olhos/boca marcados)
                bool soGestos = parado == null && Ler(id)["parado"] != null && arqs.Any(a => GestoDe(a) != null);
                if (parado == null && !soGestos) throw new Exception("não achei a imagem parada no pacote");
                var lido = new List<string>();
                if (!soGestos) { Folha(id, "parado", parado); lido.Add("parado"); }
                if (!soGestos && boca != null) { Folha(id, "boca", boca); lido.Add("falando"); }
                var fe = arqs.FirstOrDefault(a => Img(a) && Fechados(a));
                if (fe != null) { Normalizar(fe, Path.Combine(Pasta(id), "fechados.png")); var j = Ler(id); j["fechados"] = "fechados.png"; Gravar(id, j); lido.Add("olhos fechados"); }
                foreach (var g in Gestos)
                {
                    var im = arqs.FirstOrDefault(a => Img(a) && GestoDe(a) == g);
                    var vd = arqs.FirstOrDefault(a => Vid(a) && GestoDe(a) == g);
                    if (im == null && vd == null) continue;
                    if (im != null) Folha(id, "gesto:" + g, im);
                    if (vd != null) Folha(id, "gestoVideo:" + g, vd);
                    lido.Add(g);
                }
                return string.Join(", ", lido);
            }
            finally { try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { } }
        }

        public static void Dados(string id, string nome, string descricao, string tamanho)
        {
            var j = Ler(id);
            if (!string.IsNullOrWhiteSpace(nome)) j["nome"] = nome.Trim().Length > 40 ? nome.Trim()[..40] : nome.Trim();
            if (descricao != null) j["descricao"] = descricao.Trim();
            if (tamanho is "pequeno" or "medio" or "grande") j["tamanho"] = tamanho;
            Gravar(id, j);
        }

        // ------------------------------------------------------------------ folhas
        // qual: "parado" | "boca" | "gesto:<id>" | "gestoVideo:<id>"
        public static void Folha(string id, string qual, string arquivo)
        {
            var j = Ler(id);
            var d = Pasta(id);
            var ext = Path.GetExtension(arquivo).ToLowerInvariant();
            if (qual == "parado")
            {
                Normalizar(arquivo, Path.Combine(d, "parado.png"));
                j["parado"] = "parado.png";
                var (olhos, boca) = Sugerir(Path.Combine(d, "parado.png"));
                j["olhos"] = Arr(olhos.SelectMany(o => o).ToArray());
                j["boca"] = Arr(boca);
                j["marcado"] = false;
            }
            else if (qual == "boca")
            {
                foreach (var v in Directory.GetFiles(d, "boca.*")) File.Delete(v);
                File.Copy(arquivo, Path.Combine(d, "boca" + ext));
                j["bocaVideo"] = "boca" + ext;
            }
            else if (qual.StartsWith("gesto:") || qual.StartsWith("gestoVideo:"))
            {
                var g = qual[(qual.IndexOf(':') + 1)..];
                if (!Gestos.Contains(g)) throw new Exception("gesto desconhecido");
                var lista = j["gestos"]?.AsArray() ?? new JsonArray();
                var item = lista.FirstOrDefault(x => x?["id"]?.GetValue<string>() == g)?.AsObject();
                if (item == null) { item = new JsonObject { ["id"] = g, ["semBoca"] = g == "rindo" }; lista.Add(item); }
                if (qual.StartsWith("gesto:"))
                {
                    Normalizar(arquivo, Path.Combine(d, $"gesto_{g}.png"));
                    item["imagem"] = $"gesto_{g}.png";
                }
                else
                {
                    foreach (var v in Directory.GetFiles(d, $"gestov_{g}.*")) File.Delete(v);
                    File.Copy(arquivo, Path.Combine(d, $"gestov_{g}{ext}"));
                    item["video"] = $"gestov_{g}{ext}";
                }
                j["gestos"] = lista;
            }
            else throw new Exception("folha desconhecida");
            Gravar(id, j);
        }

        public static void TirarGesto(string id, string g)
        {
            var j = Ler(id);
            var lista = j["gestos"]?.AsArray();
            var item = lista?.FirstOrDefault(x => x?["id"]?.GetValue<string>() == g);
            if (item != null) lista.Remove(item);
            foreach (var f in Directory.GetFiles(Pasta(id), $"gesto*_{g}.*")) File.Delete(f);
            Gravar(id, j);
        }

        public static void SemBoca(string id, string g, bool sem)
        {
            var j = Ler(id);
            var item = j["gestos"]?.AsArray().FirstOrDefault(x => x?["id"]?.GetValue<string>() == g);
            if (item != null) item["semBoca"] = sem;
            Gravar(id, j);
        }

        // olhos [[cx,cy,rx,ry],[…]] e boca [x0,y0,x1,y1], em pixels da imagem parada (1080x1920)
        public static void Marcar(string id, double[] olhos, double[] boca)
        {
            if (olhos.Length != 8 || boca.Length != 4) throw new Exception("marcação incompleta");
            var j = Ler(id);
            j["olhos"] = Arr(olhos.Select(v => (int)Math.Round(v)).ToArray());
            j["boca"] = Arr(boca.Select(v => (int)Math.Round(v)).ToArray());
            j["marcado"] = true;
            Gravar(id, j);
        }

        static JsonArray Arr(int[] v) => new JsonArray(v.Select(x => (JsonNode)x).ToArray());

        // qualquer imagem → PNG 1080x1920, centralizada, sobre fundo verde (as transparentes também viram verde)
        static void Normalizar(string de, string para)
        {
            var tmp = para + ".tmp.png";
            Rodar(Transmissor.Ffmpeg, $"-hide_banner -loglevel error -y -i \"{de}\" -filter_complex " +
                  $"\"color=0x00B140:s={W}x{H}[f];[0:v]scale={W}:{H}:force_original_aspect_ratio=decrease:flags=lanczos[p];[f][p]overlay=(W-w)/2:(H-h)/2:shortest=1,format=rgb24\" " +
                  $"-frames:v 1 \"{tmp}\"", 60000);
            if (!File.Exists(tmp)) throw new Exception("não deu para ler a imagem");
            File.Move(tmp, para, true);
        }

        // sugestão de olhos e boca pelo detector de rostos (YuNet, do Cast); sem rosto achado, um palpite no alto do corpo
        static (int[][] olhos, int[] boca) Sugerir(string png)
        {
            try
            {
                using var bmp = new Bitmap(png);
                var r = new Rectangle(0, 0, bmp.Width, bmp.Height);
                var bd = bmp.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                var px = new byte[bd.Stride * bd.Height];
                Marshal.Copy(bd.Scan0, px, 0, px.Length);
                bmp.UnlockBits(bd);
                using var det = new MiguelAngelusCast.Rastreio.Rostos(Componentes.Modelos, 2);
                // corta a metade de cima (o rosto fica maior para o detector)
                int h2 = bmp.Height / 2;
                var cima = new byte[bmp.Width * 4 * h2];
                Array.Copy(px, cima, cima.Length);
                var f = det.Detectar(cima, bmp.Width, h2, 0.3f).OrderByDescending(x => x.W * x.H).FirstOrDefault();
                if (f != null)
                {
                    // o detector foi treinado com gente de verdade: em desenho, os olhos (grandes) saem altos. Acerta pela pupila:
                    // o ponto mais escuro (média 9x9) perto de cada olho sugerido, um pouco mais para baixo
                    var p = f.Pontos;
                    float d = Math.Max(30, Math.Abs(p[2] - p[0]));
                    var lum = new float[bmp.Width * bmp.Height];
                    for (int i = 0, k = 0; i < lum.Length; i++, k += 4) lum[i] = 0.11f * px[k] + 0.59f * px[k + 1] + 0.3f * px[k + 2];
                    (int x, int y) Pupila(float ox, float oy)
                    {
                        int x0 = (int)Math.Max(5, ox - d * 0.45f), x1 = (int)Math.Min(bmp.Width - 6, ox + d * 0.45f);
                        int y0 = (int)Math.Max(5, oy - d * 0.3f), y1 = (int)Math.Min(bmp.Height - 6, oy + d * 1.0f);
                        float melhor = float.MaxValue; int bx = (int)ox, by = (int)oy;
                        for (int y = y0; y <= y1; y += 2)
                            for (int x = x0; x <= x1; x += 2)
                            {
                                float s = 0;
                                for (int yy = -4; yy <= 4; yy += 2) for (int xx = -4; xx <= 4; xx += 2) s += lum[(y + yy) * bmp.Width + x + xx];
                                if (s < melhor) { melhor = s; bx = x; by = y; }
                            }
                        return (bx, by);
                    }
                    var (ex0, ey0) = Pupila(p[0], p[1]);
                    var (ex1, ey1) = Pupila(p[2], p[3]);
                    float de = Math.Max(30, Math.Abs(ex1 - ex0)), raio = Math.Max(12, de * 0.25f), eyM = (ey0 + ey1) / 2f, exM = (ex0 + ex1) / 2f;
                    var olhos = new[] { new[] { ex0, ey0, (int)raio, (int)raio }, new[] { ex1, ey1, (int)raio, (int)raio } };
                    // boca: nos bonecos (cabeça grande) fica a um "olho a olho" abaixo dos olhos; largura de um "olho a olho"
                    float bocaY = eyM + de;
                    var boca = new[] { (int)(exM - de * 0.5f), (int)(bocaY - de * 0.23f), (int)(exM + de * 0.5f), (int)(bocaY + de * 0.23f) };
                    return (olhos, boca);
                }
            }
            catch (Exception e) { Registro.Erro("sugerir olhos e boca", e); }
            return (new[] { new[] { 470, 420, 40, 38 }, new[] { 610, 420, 40, 38 } }, new[] { 470, 520, 610, 590 });
        }

        // ------------------------------------------------------------------ montar
        public static string Falta(string id)
        {
            var j = Ler(id);
            if (j["parado"] == null) return "suba a imagem parada";
            if (j["bocaVideo"] == null) return "suba o vídeo do personagem falando";
            if (j["marcado"]?.GetValue<bool>() != true) return "confira os olhos e a boca na imagem parada e clique em ✔ Marcação certa";
            if (So3D(j)) { if (j["gestos"]?.AsArray().Any(g => g?["imagem"] == null && g?["video"] == null) == true) return "cada gesto precisa da imagem ou do vídeo"; }
            else if (j["gestos"]?.AsArray().Any(g => g?["imagem"] == null) == true) return "cada gesto precisa da imagem (o vídeo é opcional)";
            return null;
        }

        public static void Montar(string id, Action fim)
        {
            if (Ocupado) throw new Exception("espere terminar: " + Estado);
            if (!MontadorPronto) throw new Exception("instale antes o montador");
            var falta = Falta(id);
            if (falta != null) throw new Exception(falta);
            Ocupado = true; Estado = So3D(Ler(id)) ? "Montando o 3-D…" : "Montando o personagem…";
            Task.Run(() =>
            {
                var t0 = DateTime.Now;
                try
                {
                    var j = Ler(id); var d = Pasta(id);
                    var o = j["olhos"]!.AsArray().Select(x => x!.GetValue<int>()).ToArray();
                    var ped = new
                    {
                        ffmpeg = Transmissor.Ffmpeg, saida = Path.Combine(PastaMeus, id),
                        nome = j["nome"]?.GetValue<string>() ?? id, descricao = j["descricao"]?.GetValue<string>() ?? "",
                        altura = Altura(j["tamanho"]?.GetValue<string>()), ordem = 5,
                        parado = Path.Combine(d, "parado.png"), boca_video = Path.Combine(d, j["bocaVideo"]!.GetValue<string>()),
                        olhos = new[] { o[..4], o[4..] }, boca = j["boca"]!.AsArray().Select(x => x!.GetValue<int>()).ToArray(),
                        gestos = (j["gestos"]?.AsArray() ?? new JsonArray()).Select(g => new
                        {
                            id = g!["id"]!.GetValue<string>(), imagem = g["imagem"] == null ? null : Path.Combine(d, g["imagem"]!.GetValue<string>()),
                            video = g["video"] == null ? null : Path.Combine(d, g["video"]!.GetValue<string>()),
                            semBoca = g["semBoca"]?.GetValue<bool>() == true
                        }).ToArray()
                    };
                    var arq = Path.Combine(d, "pedido.json");
                    var avisos = new List<string>();
                    bool so3d = So3D(j);
                    if (!so3d)
                    {
                        File.WriteAllText(arq, JsonSerializer.Serialize(ped), new UTF8Encoding(false));
                        Rodar(Python, $"-I \"{Script}\" \"{arq}\"", 30 * 60000, l =>
                        {
                            if (l.StartsWith("PASSO ")) Estado = l[6..];
                            else if (l.StartsWith("AVISO ")) avisos.Add(l[6..]);
                        });
                    }
                    // 🧊 o 3-D (1ª geração), com as mesmas folhas e marcações
                    var para = so3d ? j["para"]!.GetValue<string>() : id;
                    var ped3 = new
                    {
                        ffmpeg = Transmissor.Ffmpeg, saida = Anima3D.Pasta(para), parado = ped.parado, boca_video = ped.boca_video,
                        olhos = ped.olhos, boca = ped.boca, piscar = true,
                        fechados = j["fechados"] == null ? null : Path.Combine(d, j["fechados"]!.GetValue<string>()),
                        gestos = ped.gestos.Select(g => new { g.id, g.imagem, g.video }).ToArray()
                    };
                    var arq3 = Path.Combine(d, "pedido3d.json");
                    File.WriteAllText(arq3, JsonSerializer.Serialize(ped3), new UTF8Encoding(false));
                    Directory.CreateDirectory(Anima3D.PastaPacotes);
                    Rodar(Python, $"-I \"{Anima3D.Script}\" preparar \"{arq3}\"", 40 * 60000, l =>
                    {
                        if (l.StartsWith("PASSO ")) Estado = l[6..];
                        else if (l.StartsWith("AVISO ")) avisos.Add(l[6..]);
                    });
                    j = Ler(id); j["montado"] = DateTime.Now.ToString("s"); Gravar(id, j);
                    Estado = (so3d ? $"✅ 3-D montado em {(DateTime.Now - t0).TotalSeconds:0} s: já dá para usar no 🧊 3-D." : $"✅ Personagem montado em {(DateTime.Now - t0).TotalSeconds:0} s: já aparece no Bonequinhos (2-D e 3-D).")
                             + (avisos.Count > 0 ? " ⚠ " + string.Join(" · ", avisos) : "");
                }
                catch (Exception e) { Registro.Erro("montar personagem", e); Estado = "⚠ " + e.Message; }
                Ocupado = false;
                fim?.Invoke();
            });
        }

        // ------------------------------------------------------------------ instalar o montador (uma vez, ~150 MB)
        public static void Instalar(Action fim)
        {
            if (Ocupado) return;
            Ocupado = true; Estado = "Instalando o montador…";
            Task.Run(() =>
            {
                try
                {
                    var amb = new Dictionary<string, string>
                    {
                        ["UV_PYTHON_INSTALL_DIR"] = Path.Combine(PastaMotor, "python"),
                        ["UV_CACHE_DIR"] = Path.Combine(PastaMotor, "cache"),
                        ["UV_NO_CONFIG"] = "1"
                    };
                    var env = Path.Combine(PastaMotor, "montador");
                    Estado = "Montador 1/3: baixando o Python…";
                    Rodar(Uv, "python install 3.12 --no-bin", 20 * 60000, null, amb);
                    Estado = "Montador 2/3: criando o ambiente…";
                    Rodar(Uv, $"venv \"{env}\" --python 3.12 --allow-existing", 5 * 60000, null, amb);
                    Estado = "Montador 3/3: baixando numpy, Pillow e SciPy…";
                    Rodar(Uv, $"pip install --python \"{Path.Combine(env, "Scripts", "python.exe")}\" numpy pillow scipy", 30 * 60000, null, amb);
                    File.WriteAllText(Path.Combine(env, "pronto.txt"), DateTime.Now.ToString("s"));
                    try { Directory.Delete(Path.Combine(PastaMotor, "cache"), true); } catch (Exception e) { Registro.Erro("limpar o cache do montador", e); }
                    Estado = "✅ Montador instalado.";
                }
                catch (Exception e) { Registro.Erro("instalar montador", e); Estado = "⚠ Montador: " + e.Message; }
                Ocupado = false;
                fim?.Invoke();
            });
        }

        // apaga a criação e o pacote montado (para a Lixeira)
        public static void Apagar(string id, Action<string> lixeira)
        {
            var d = Pasta(id);
            string para = id; bool so3d = false;
            try { var j = Ler(id); so3d = So3D(j); para = Para(id); } catch { }
            if (Directory.Exists(d)) lixeira(d);
            var m = Path.Combine(PastaMeus, id);
            if (!so3d && Directory.Exists(m)) lixeira(m);
            var m3 = Anima3D.Pasta(para);
            if (Directory.Exists(m3)) lixeira(m3);
        }

        static void Rodar(string exe, string args, int msMax, Action<string> linha = null, Dictionary<string, string> amb = null)
        {
            // o montador também é um ambiente do uv: chama o Python real (sem a junção; ver VozPersonagem.PythonReal)
            var (exeReal, ambiente) = VozPersonagem.PythonReal(exe);
            var psi = new ProcessStartInfo(exeReal, args)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            psi.Environment["PYTHONIOENCODING"] = "utf-8";
            psi.Environment["PYTHONNOUSERSITE"] = "1";
            if (ambiente != null) psi.Environment["__PYVENV_LAUNCHER__"] = ambiente;
            if (amb != null) foreach (var kv in amb) psi.Environment[kv.Key] = kv.Value;
            using var p = Process.Start(psi);
            var erro = new StringBuilder();
            p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (erro) { erro.AppendLine(e.Data); if (erro.Length > 20000) erro.Remove(0, 10000); } };
            p.OutputDataReceived += (_, e) => { if (e.Data != null) try { linha?.Invoke(e.Data.Trim()); } catch { } };
            p.BeginErrorReadLine(); p.BeginOutputReadLine();
            if (!p.WaitForExit(msMax)) { try { p.Kill(true); } catch { } throw new Exception("demorou demais"); }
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
