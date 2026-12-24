// (23/12/2026) 📰 Tirinhas do santo do dia: um banco de histórias curtas (3 quadros cada, escritas pela Pascom e revisadas
// pelo padre aos poucos) e o desenho automático com os bonequinhos e cenários do Studio. Nada sai sozinho: cada tirinha
// só vai para a nuvem da paróquia (Studio/Tirinhas) com o clique em ✅ Aprovar — dá para deixar a semana pronta —, e o
// Clara Press põe a do dia na área Infantil do site.
// Banco: <programa>\tirinhas\santos.json (o que vem com o programa) + <dados>\tirinhas\banco.json (o que a Pascom editou;
// vale por cima, pelo dia). Desenhos em <Pasta do Studio>\Tirinhas\aaaa-mm-dd.png.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MiguelAngelusCast;

namespace MiguelAngelusStudio
{
    static class Tirinhas
    {
        public sealed class Quadro
        {
            public string Cenario { get; set; } = "";
            public string Narra { get; set; } = "";
            public string Quem { get; set; } = "";
            public string Pose { get; set; } = "";
            public string Fala { get; set; } = "";
            public string Junto { get; set; } = "";
            public string PoseJunto { get; set; } = "";
        }
        public sealed class Historia
        {
            public string Dia { get; set; } = "";          // mm-dd
            public string Santo { get; set; } = "";
            public string Titulo { get; set; } = "";
            public bool Revisado { get; set; }
            public List<Quadro> Quadros { get; set; } = new();
        }
        public sealed class Situacao
        {
            public string Desenho { get; set; } = "";      // assinatura do que foi desenhado (muda se a história mudar)
            public bool Aprovada { get; set; }
            public string Enviada { get; set; } = "";      // quando foi para a nuvem
        }

        static readonly JsonSerializerOptions js = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        static string ArqPrograma => Path.Combine(Program.Pasta, "tirinhas", "santos.json");
        static string PastaDados => Path.Combine(Program.PastaDados, "tirinhas");
        static string ArqMeu => Path.Combine(PastaDados, "banco.json");
        static string ArqSituacao => Path.Combine(PastaDados, "situacao.json");
        public static string Pasta => Path.Combine(Config.Atual.PastaTrabalho, "Tirinhas");
        public static string ArqDesenho(DateTime d) => Path.Combine(Pasta, d.ToString("yyyy-MM-dd") + ".png");
        static readonly CultureInfo br = new("pt-BR");
        static readonly object trava = new();

        static List<Historia> LerLista(string arq)
        {
            try { return File.Exists(arq) ? JsonSerializer.Deserialize<List<Historia>>(File.ReadAllText(arq, Encoding.UTF8), js) ?? new() : new(); }
            catch (Exception e) { Registro.Erro("tirinhas: ler " + arq, e); return new(); }
        }
        public static List<Historia> DoPrograma() => LerLista(ArqPrograma);
        static List<Historia> Meus() => LerLista(ArqMeu);
        public static List<Historia> Banco()
        {
            var l = DoPrograma().ToDictionary(h => h.Dia);
            foreach (var m in Meus()) l[m.Dia] = m;
            return l.Values.OrderBy(h => h.Dia).ToList();
        }
        public static JsonElement ParaTela(Historia h) => JsonSerializer.SerializeToElement(h, js);
        public static Historia Do(DateTime d) => Banco().FirstOrDefault(h => h.Dia == d.ToString("MM-dd"));
        public static bool Editada(string dia) => Meus().Any(h => h.Dia == dia);

        public static Historia Limpar(Historia h)
        {
            string C(string s, int max) { s = (s ?? "").Replace("\r", "").Replace("\n", " ").Trim(); return s.Length > max ? s[..max] : s; }
            var r = new Historia { Dia = C(h.Dia, 5), Santo = C(h.Santo, 60), Titulo = C(h.Titulo, 60), Revisado = h.Revisado };
            if (!System.Text.RegularExpressions.Regex.IsMatch(r.Dia, @"^(0[1-9]|1[0-2])-(0[1-9]|[12]\d|3[01])$")) throw new Exception("dia inválido");
            if (r.Santo == "") throw new Exception("falta o nome do santo");
            foreach (var q in (h.Quadros ?? new()).Take(4))
            {
                var n = new Quadro { Cenario = C(q.Cenario, 60), Narra = C(q.Narra, 120), Quem = C(q.Quem, 60), Pose = C(q.Pose, 40), Fala = C(q.Fala, 160), Junto = C(q.Junto, 60), PoseJunto = C(q.PoseJunto, 40) };
                if (n.Fala != "" || n.Narra != "") r.Quadros.Add(n);
            }
            if (r.Quadros.Count == 0) throw new Exception("escreva pelo menos um quadro");
            return r;
        }
        public static void Salvar(Historia h)
        {
            h = Limpar(h);
            lock (trava)
            {
                var l = Meus(); l.RemoveAll(x => x.Dia == h.Dia); l.Add(h);
                Directory.CreateDirectory(PastaDados);
                File.WriteAllText(ArqMeu, JsonSerializer.Serialize(l.OrderBy(x => x.Dia), js), new UTF8Encoding(false));
            }
        }
        public static void VoltarAoOriginal(string dia)
        {
            lock (trava)
            {
                var l = Meus(); if (l.RemoveAll(x => x.Dia == dia) == 0) return;
                File.WriteAllText(ArqMeu, JsonSerializer.Serialize(l, js), new UTF8Encoding(false));
            }
        }

        // ------------------------------------------------------------------ situação de cada data
        public static Dictionary<string, Situacao> Situacoes()
        {
            try { return File.Exists(ArqSituacao) ? JsonSerializer.Deserialize<Dictionary<string, Situacao>>(File.ReadAllText(ArqSituacao), js) ?? new() : new(); } catch { return new(); }
        }
        public static void Mudar(DateTime d, Action<Situacao> m)
        {
            lock (trava)
            {
                var s = Situacoes(); var k = d.ToString("yyyy-MM-dd");
                if (!s.TryGetValue(k, out var x)) s[k] = x = new Situacao();
                m(x);
                foreach (var velho in s.Keys.Where(c => string.CompareOrdinal(c, DateTime.Today.AddDays(-60).ToString("yyyy-MM-dd")) < 0).ToList()) s.Remove(velho);
                Directory.CreateDirectory(PastaDados);
                File.WriteAllText(ArqSituacao, JsonSerializer.Serialize(s, js), new UTF8Encoding(false));
            }
        }
        public static string Assinatura(Historia h, DateTime d) =>
            Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(d.ToString("yyyy-MM-dd") + JsonSerializer.Serialize(h, js))))[..12];

        public static string DataLonga(DateTime d) => d.ToString("d 'de' MMMM", br);
        public static string TextoAlt(Historia h)
        {
            var nomes = Bonequinhos.Pacotes().ToDictionary(p => p.Id, p => p.Nome);
            string N(string id) => nomes.TryGetValue(id ?? "", out var n) ? n : string.IsNullOrEmpty(id) ? "" : nomes.GetValueOrDefault("pedrinho", id);
            var sb = new StringBuilder($"Tirinha do santo do dia: {h.Santo}. ");
            int i = 1;
            foreach (var q in h.Quadros)
            {
                sb.Append($"Quadro {i++}: ");
                if (q.Narra != "") sb.Append(q.Narra + " ");
                if (q.Fala != "") sb.Append($"{N(q.Quem)}: \"{q.Fala}\" ");
            }
            return sb.ToString().Trim();
        }

        // ------------------------------------------------------------------ desenho
        const int W = 1080, Cab = 176, QH = 810, M = 18, Rod = 60;
        static string Fonte(params string[] nomes)
        {
            using var f = new InstalledFontCollection();
            foreach (var n in nomes) if (f.Families.Any(x => x.Name.Equals(n, StringComparison.OrdinalIgnoreCase))) return n;
            return "Segoe UI";
        }

        public static string Desenhar(DateTime dia)
        {
            var h = Do(dia) ?? throw new Exception("ainda não há história para " + dia.ToString("dd/MM") + " (escreva uma em 📝 Escrever)");
            var n = Math.Min(4, h.Quadros.Count);
            var alto = Cab + n * QH + (n + 1) * M + Rod;
            var gibi = Fonte("Comic Sans MS", "Segoe Print", "Segoe UI");
            var titulos = Fonte("Segoe UI Black", "Arial Black", "Segoe UI");
            var pacotes = Bonequinhos.Pacotes();
            var cenarios = Bonequinhos.Cenarios(true);
            var tempo = Bonequinhos.TempoDoDia(dia);
            using var bmp = new Bitmap(W, alto, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.FromArgb(255, 250, 240));
                // cabeçalho
                using (var br1 = new LinearGradientBrush(new Rectangle(0, 0, W, Cab), Color.FromArgb(84, 52, 140), Color.FromArgb(146, 92, 196), 0f)) g.FillRectangle(br1, 0, 0, W, Cab);
                using (var f1 = new Font(titulos, 22, FontStyle.Bold, GraphicsUnit.Pixel)) using (var b1 = new SolidBrush(Color.FromArgb(255, 214, 102)))
                    g.DrawString(("Santo do dia · " + DataLonga(dia)).ToUpper(br), f1, b1, 34, 20);
                using (var f2 = Caber(g, h.Santo, titulos, 58, 30, W - 68, FontStyle.Bold)) g.DrawString(h.Santo, f2, Brushes.White, 30, 50);
                if (h.Titulo != "") using (var f3 = new Font(gibi, 28, FontStyle.Italic, GraphicsUnit.Pixel)) using (var b3 = new SolidBrush(Color.FromArgb(235, 225, 250)))
                        g.DrawString(h.Titulo, f3, b3, new RectangleF(34, 124, W - 68, 40), new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
                for (int i = 0; i < n; i++)
                {
                    var r = new Rectangle(M, Cab + M + i * (QH + M), W - 2 * M, QH);
                    DesenharQuadro(g, r, h.Quadros[i], pacotes, cenarios, tempo, gibi, i + 1);
                }
                using (var f4 = new Font("Segoe UI", 20, GraphicsUnit.Pixel)) using (var b4 = new SolidBrush(Color.FromArgb(130, 110, 150)))
                    g.DrawString("Clara Studio · Pascom", f4, b4, new RectangleF(0, alto - Rod + 14, W, 30), new StringFormat { Alignment = StringAlignment.Center });
            }
            Directory.CreateDirectory(Pasta);
            var arq = ArqDesenho(dia);
            bmp.Save(arq, ImageFormat.Png);
            Mudar(dia, s => { s.Desenho = Assinatura(h, dia); s.Aprovada = false; });
            Registro.Info($"📰 tirinha desenhada: {dia:dd/MM} {h.Santo}");
            return arq;
        }

        static Font Caber(Graphics g, string t, string fam, int maior, int menor, int largura, FontStyle st)
        {
            for (int s = maior; s > menor; s -= 2)
            {
                var f = new Font(fam, s, st, GraphicsUnit.Pixel);
                if (g.MeasureString(t, f).Width <= largura) return f;
                f.Dispose();
            }
            return new Font(fam, menor, st, GraphicsUnit.Pixel);
        }

        static string Txt(JsonElement j, string k) => j.ValueKind == JsonValueKind.Object && j.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        static double Num(JsonElement j, string k, double p) => j.ValueKind == JsonValueKind.Object && j.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : p;

        static void DesenharQuadro(Graphics g, Rectangle r, Quadro q, List<Bonequinhos.Pacote> pacotes, List<Bonequinhos.Pacote> cenarios, string tempo, string gibi, int num)
        {
            var antes = g.Save();
            g.SetClip(r);
            // fundo: o cenário (no tempo litúrgico do dia, se ele tiver), cortado para caber no quadro
            var cen = cenarios.FirstOrDefault(c => c.Id == q.Cenario);
            string img = null;
            if (cen != null)
            {
                var j = cen.J;
                if (j.TryGetProperty("tempos", out var ts) && ts.ValueKind == JsonValueKind.Object && ts.TryGetProperty(tempo, out var tj)) img = Txt(tj, "fundo169") ?? Txt(tj, "fundo");
                img ??= Txt(j, "fundo169") ?? Txt(j, "fundo");
                img = img == null ? null : Path.Combine(cen.Pasta, img);
            }
            if (img != null && File.Exists(img))
                using (var f = Image.FromFile(img))
                {
                    var esc = Math.Max(r.Width / (double)f.Width, r.Height / (double)f.Height);
                    int w = (int)(f.Width * esc), hh = (int)(f.Height * esc);
                    g.DrawImage(f, r.X + (r.Width - w) / 2, r.Y + (r.Height - hh) / 2, w, hh);
                }
            else
            {
                using (var c = new LinearGradientBrush(r, Color.FromArgb(170, 215, 245), Color.FromArgb(240, 248, 255), 90f)) g.FillRectangle(c, r);
                using (var c2 = new SolidBrush(Color.FromArgb(150, 200, 120))) g.FillRectangle(c2, r.X, r.Y + r.Height * 3 / 4, r.Width, r.Height / 4);
            }
            // 1) onde ficam a narração e o balão (o tamanho deles decide até onde os bonequinhos podem subir)
            var atores = new List<(string id, string pose, bool fala)>();
            if (q.Quem != "") atores.Add((q.Quem, q.Pose, true));
            if (q.Junto != "" && q.Junto != q.Quem) atores.Add((q.Junto, q.PoseJunto, false));
            double PosX(int i) => r.X + r.Width * (atores.Count == 1 ? 0.5 : i == 0 ? 0.30 : 0.72);
            using var fN = new Font(gibi, 27, FontStyle.Italic, GraphicsUnit.Pixel);
            using var fB = new Font(gibi, 34, FontStyle.Bold, GraphicsUnit.Pixel);
            float topo = r.Y + 14;
            RectangleF? caixa = null, balao = null;
            if (q.Narra != "")
            {
                var larg = r.Width - 28; var t = g.MeasureString(q.Narra, fN, larg - 28);
                caixa = new RectangleF(r.X + 14, topo, larg, t.Height + 20); topo = caixa.Value.Bottom + 16;
            }
            float alvoX = atores.Count > 0 && atores[0].fala ? (float)PosX(0) : r.X + r.Width / 2f;
            if (q.Fala != "")
            {
                var maxL = (int)(r.Width * 0.66);
                var t = g.MeasureString(q.Fala, fB, maxL - 44, new StringFormat { Alignment = StringAlignment.Center });
                float bw = Math.Max(220, t.Width + 48), bh = t.Height + 36;
                float bx = Math.Clamp(alvoX - bw / 2, r.X + 14, r.Right - 14 - bw);
                balao = new RectangleF(bx, topo, bw, bh); topo = balao.Value.Bottom;
            }
            // 2) os bonequinhos, inteiros da cabeça até perto dos pés, abaixo do balão; cada um no tamanho dele
            //    (a "altura" do pacote: criança menor que adulto, como nos vídeos)
            var limite = topo + (balao != null ? 46 : 16);
            float peY = r.Bottom + r.Height * 0.03f;
            var figs = new List<(Bitmap img, double topoImg, double pes, double altura, double rx)>();
            foreach (var a in atores)
            {
                // (23/12) o Miguel (e outros bonequinhos da paróquia) não vem com o programa: chega pela ☁ Paróquia.
                // Num computador que ainda não tem, entra o Pedrinho no lugar (o quadro não fica vazio)
                var p = pacotes.FirstOrDefault(x => x.Id == a.id) ?? (string.IsNullOrEmpty(a.id) ? null : pacotes.FirstOrDefault(x => x.Id == "pedrinho"));
                var nome = p == null ? null : Txt(Prop(p.J, "poses"), a.pose ?? "") ?? Txt(p.J, "corpo");
                var arq = nome == null ? null : Path.Combine(p.Pasta, nome);
                if (arq == null || !File.Exists(arq)) { figs.Add((null, 0, 0, 0, 0)); continue; }
                var bmp = new Bitmap(arq);
                double pes = Num(p.J, "pes", bmp.Height * 0.98), alt = Num(p.J, "altura", 1000);
                double rx = p.J.TryGetProperty("rosto", out var ro) && ro.ValueKind == JsonValueKind.Array && ro.GetArrayLength() >= 2 ? ro[0].GetDouble() : bmp.Width / 2.0;
                figs.Add((bmp, TopoVisivel(bmp), pes, alt, rx));
            }
            var maior = figs.Where(f => f.img != null).Select(f => f.altura).DefaultIfEmpty(1).Max();
            var disponivel = Math.Max(r.Height * 0.35, peY - limite);
            PointF? cabeca = null;
            for (int i = 0; i < figs.Count; i++)
            {
                var f = figs[i]; if (f.img == null) continue;
                var alturaTela = disponivel * Math.Min(1, f.altura / maior);
                var s = alturaTela / Math.Max(1, f.pes - f.topoImg);
                var cx = PosX(i);
                float x = (float)(cx - f.rx * s), y = (float)(peY - f.pes * s);
                g.DrawImage(f.img, x, y, (float)(f.img.Width * s), (float)(f.img.Height * s));
                if (atores[i].fala) cabeca = new PointF((float)cx, (float)(peY - alturaTela));
                f.img.Dispose();
            }
            // 3) a narração (caixa amarela) e o balão por cima
            if (caixa is RectangleF cx1)
            {
                using (var by = new SolidBrush(Color.FromArgb(255, 236, 150))) g.FillRectangle(by, cx1);
                using (var pn = new Pen(Color.FromArgb(40, 30, 20), 3)) g.DrawRectangle(pn, cx1.X, cx1.Y, cx1.Width, cx1.Height);
                using (var bt = new SolidBrush(Color.FromArgb(50, 35, 20))) g.DrawString(q.Narra, fN, bt, new RectangleF(cx1.X + 14, cx1.Y + 10, cx1.Width - 28, cx1.Height - 12));
            }
            if (balao is RectangleF b)
            {
                using var caminho = Arredondado(b, 34);
                // rabinho até perto da cabeça de quem fala
                float baseX = Math.Clamp(alvoX, b.X + 50, b.Right - 50);
                float pontaY = cabeca == null ? b.Bottom + 40 : Math.Max(b.Bottom + 20, Math.Min(b.Bottom + 60, cabeca.Value.Y - 8));
                var bico = new[] { new PointF(baseX - 26, b.Bottom - 6), new PointF(baseX + 26, b.Bottom - 6), new PointF(alvoX + (alvoX < baseX ? -6 : 6), pontaY) };
                using (var pn = new Pen(Color.FromArgb(25, 20, 30), 8) { LineJoin = LineJoin.Round }) { g.DrawPath(pn, caminho); g.DrawPolygon(pn, bico); }
                g.FillPath(Brushes.White, caminho); g.FillPolygon(Brushes.White, bico);
                using (var bt = new SolidBrush(Color.FromArgb(25, 20, 30)))
                    g.DrawString(q.Fala, fB, bt, new RectangleF(b.X + 22, b.Y + 18, b.Width - 44, b.Height - 30), new StringFormat { Alignment = StringAlignment.Center });
            }            g.Restore(antes);
            using (var borda = new Pen(Color.FromArgb(30, 22, 40), 6)) g.DrawRectangle(borda, r);
            using (var fn = new Font("Segoe UI", 20, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                var rn = new RectangleF(r.Right - 44, r.Bottom - 40, 34, 30);
                using (var bn = new SolidBrush(Color.FromArgb(200, 30, 22, 40))) g.FillRectangle(bn, rn);
                g.DrawString(num.ToString(), fn, Brushes.White, rn, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
            }
        }
        // primeira linha (de cima) com desenho de verdade (o resto da imagem é transparente)
        static double TopoVisivel(Bitmap b)
        {
            var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var linha = new byte[d.Stride];
                for (int y = 0; y < b.Height; y += 2)
                {
                    System.Runtime.InteropServices.Marshal.Copy(d.Scan0 + y * d.Stride, linha, 0, d.Stride);
                    for (int x = 3; x < b.Width * 4; x += 16) if (linha[x] > 40) return y;
                }
                return 0;
            }
            finally { b.UnlockBits(d); }
        }
        static JsonElement Prop(JsonElement j, string k) => j.TryGetProperty(k, out var v) ? v : default;
        static GraphicsPath Arredondado(RectangleF r, float raio)
        {
            var p = new GraphicsPath(); float d = raio * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }

        // cópia em JPG (bem menor) para a nuvem e o site
        public static string Jpg(DateTime dia)
        {
            var png = ArqDesenho(dia);
            var jpg = Path.Combine(Path.GetTempPath(), "clara-tirinha-" + dia.ToString("yyyy-MM-dd") + ".jpg");
            using var img = Image.FromFile(png);
            var enc = ImageCodecInfo.GetImageEncoders().First(c => c.MimeType == "image/jpeg");
            using var ps = new EncoderParameters(1); ps.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 86L);
            img.Save(jpg, enc, ps);
            return jpg;
        }

        // ------------------------------------------------------------------ para a tela
        public static object Lista(int dias)
        {
            var banco = Banco().ToDictionary(h => h.Dia); var sit = Situacoes(); var meus = Meus().Select(m => m.Dia).ToHashSet();
            var l = new List<object>();
            for (int i = 0; i < dias; i++)
            {
                var d = DateTime.Today.AddDays(i); var k = d.ToString("yyyy-MM-dd");
                banco.TryGetValue(d.ToString("MM-dd"), out var h);
                sit.TryGetValue(k, out var s);
                var arq = ArqDesenho(d);
                var desenhada = File.Exists(arq) && s != null && s.Desenho != "";
                var atual = h != null && desenhada && s.Desenho == Assinatura(h, d);
                l.Add(new
                {
                    data = k, quando = i == 0 ? "hoje" : i == 1 ? "amanhã" : d.ToString("ddd dd/MM", br), santo = h?.Santo ?? "", titulo = h?.Titulo ?? "",
                    tem = h != null, revisado = h?.Revisado ?? false, editada = h != null && meus.Contains(h.Dia),
                    desenhada, atual, aprovada = s?.Aprovada ?? false, enviada = s?.Enviada ?? "",
                    imagem = desenhada ? "https://videos.local/Tirinhas/" + Path.GetFileName(arq) + "?v=" + File.GetLastWriteTimeUtc(arq).Ticks : "",
                });
            }
            return l;
        }
    }
}
