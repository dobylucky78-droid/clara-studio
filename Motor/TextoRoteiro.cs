// 📄 Roteiro de um arquivo (pedido do Marcio em 12/12/2026: "colocar um roteiro como esse PDF e o programa já montar o
// diálogo"): tira o texto de PDF, Word (.docx) ou texto (.txt), uma linha por parágrafo, para a tela da conversa
// separar as falas ("CHANTY LEE: …"). O PDF é lido aqui mesmo, sem biblioteca de fora: objetos (inclusive os de
// dentro de /ObjStm), conteúdo das páginas (FlateDecode) e o texto dos operadores Tj/TJ, com o /ToUnicode da fonte
// quando houver e WinAnsi (Windows-1252) quando não houver — cobre os PDFs do Word e da maioria dos editores.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MiguelAngelusStudio
{
    static class TextoRoteiro
    {
        public static string Ler(string arq)
        {
            var ext = Path.GetExtension(arq).ToLowerInvariant();
            if (ext == ".pdf") return Pdf(File.ReadAllBytes(arq));
            if (ext == ".docx") return Docx(arq);
            var b = File.ReadAllBytes(arq);
            try { return new UTF8Encoding(false, true).GetString(b).TrimStart('﻿'); }
            catch { return Encoding.GetEncoding(1252).GetString(b); }
        }

        // ------------------------------------------------------------------ Word
        static string Docx(string arq)
        {
            using var z = ZipFile.OpenRead(arq);
            var e = z.GetEntry("word/document.xml") ?? throw new Exception("não é um documento do Word");
            using var s = e.Open();
            var x = XDocument.Load(s);
            XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
            var sb = new StringBuilder();
            foreach (var p in x.Descendants(w + "p"))
            {
                foreach (var n in p.Descendants())
                    if (n.Name == w + "t") sb.Append(n.Value);
                    else if (n.Name == w + "tab") sb.Append(' ');
                    else if (n.Name == w + "br" || n.Name == w + "cr") sb.Append('\n');
                sb.Append('\n');
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------ PDF
        static readonly Encoding Latin1 = Encoding.Latin1;
        static Encoding W1252 { get { try { return CodePagesEncodingProvider.Instance.GetEncoding(1252) ?? Latin1; } catch { return Latin1; } } }

        sealed class Obj { public string Dic = ""; public byte[] Stream; }

        static string Pdf(byte[] b)
        {
            var txt = Latin1.GetString(b);
            var objs = new Dictionary<int, Obj>();
            // objetos soltos: "n g obj … endobj" (o último com o mesmo número vale: atualizações incrementais)
            foreach (Match m in Regex.Matches(txt, @"(\d+)\s+(\d+)\s+obj\b"))
            {
                int ini = m.Index + m.Length;
                int fim = txt.IndexOf("endobj", ini, StringComparison.Ordinal); if (fim < 0) continue;
                var o = new Obj();
                int st = txt.IndexOf("stream", ini, StringComparison.Ordinal);
                if (st >= 0 && st < fim && !txt.Substring(st - 3, 3).EndsWith("end"))
                {
                    o.Dic = txt[ini..st];
                    int d0 = st + 6; if (d0 < txt.Length && txt[d0] == '\r') d0++; if (d0 < txt.Length && txt[d0] == '\n') d0++;
                    int len = -1; var lm = Regex.Match(o.Dic, @"/Length\s+(\d+)(\s+\d+\s+R)?");
                    if (lm.Success && !lm.Groups[2].Success) len = int.Parse(lm.Groups[1].Value);
                    int es = txt.IndexOf("endstream", d0, StringComparison.Ordinal);
                    if (len < 0 || d0 + len > b.Length) len = Math.Max(0, es - d0);
                    o.Stream = b.AsSpan(d0, Math.Min(len, b.Length - d0)).ToArray();
                    fim = txt.IndexOf("endobj", Math.Max(ini, es), StringComparison.Ordinal); if (fim < 0) fim = txt.Length;
                }
                else o.Dic = txt[ini..fim];
                objs[int.Parse(m.Groups[1].Value)] = o;
            }
            // objetos de dentro dos /ObjStm
            foreach (var os in objs.Values.Where(o => o.Stream != null && Regex.IsMatch(o.Dic, @"/Type\s*/ObjStm")).ToList())
            {
                var dados = Decodificar(os); if (dados == null) continue;
                int n = Int(os.Dic, "N"), first = Int(os.Dic, "First");
                var s = Latin1.GetString(dados);
                var cab = s[..Math.Min(first, s.Length)].Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i + 1 < cab.Length && i / 2 < n; i += 2)
                {
                    int num = int.Parse(cab[i]), ofs = first + int.Parse(cab[i + 1]);
                    int prox = i + 3 < cab.Length ? first + int.Parse(cab[i + 3]) : s.Length;
                    if (ofs < s.Length && !objs.ContainsKey(num)) objs[num] = new Obj { Dic = s[ofs..Math.Min(prox, s.Length)] };
                }
            }
            Obj Ref(string dic, string chave)
            {
                var m = Regex.Match(dic, "/" + chave + @"\s+(\d+)\s+\d+\s+R");
                return m.Success && objs.TryGetValue(int.Parse(m.Groups[1].Value), out var o) ? o : null;
            }
            // páginas, na ordem da árvore
            var paginas = new List<Obj>();
            var raiz = objs.Values.FirstOrDefault(o => Regex.IsMatch(o.Dic, @"/Type\s*/Catalog"));
            void Andar(Obj no, int prof)
            {
                if (no == null || prof > 30) return;
                if (Regex.IsMatch(no.Dic, @"/Type\s*/Page\b(?!s)")) { paginas.Add(no); return; }
                var k = Regex.Match(no.Dic, @"/Kids\s*\[([^\]]*)\]");
                if (k.Success) foreach (Match r in Regex.Matches(k.Groups[1].Value, @"(\d+)\s+\d+\s+R"))
                        if (objs.TryGetValue(int.Parse(r.Groups[1].Value), out var f)) Andar(f, prof + 1);
            }
            if (raiz != null) Andar(Ref(raiz.Dic, "Pages"), 0);
            if (paginas.Count == 0) paginas = objs.OrderBy(kv => kv.Key).Select(kv => kv.Value).Where(o => Regex.IsMatch(o.Dic, @"/Type\s*/Page\b(?!s)")).ToList();

            var sb = new StringBuilder();
            foreach (var pg in paginas)
            {
                // fontes da página: nome → tradutor de códigos
                var res = Ref(pg.Dic, "Resources")?.Dic ?? Dentro(pg.Dic, "Resources") ?? "";
                var fdic = Ref(res, "Font")?.Dic ?? Dentro(res, "Font") ?? "";
                var fontes = new Dictionary<string, Fonte>();
                foreach (Match fm in Regex.Matches(fdic, @"/([^\s/<>\[\]()]+)\s+(\d+)\s+\d+\s+R"))
                    if (objs.TryGetValue(int.Parse(fm.Groups[2].Value), out var fo)) fontes[fm.Groups[1].Value] = new Fonte(fo.Dic, Ref(fo.Dic, "ToUnicode"), Decodificar);
                // conteúdo: um objeto ou uma lista
                var conteudos = new List<Obj>();
                var cm = Regex.Match(pg.Dic, @"/Contents\s*\[([^\]]*)\]");
                if (cm.Success) { foreach (Match r in Regex.Matches(cm.Groups[1].Value, @"(\d+)\s+\d+\s+R")) if (objs.TryGetValue(int.Parse(r.Groups[1].Value), out var c)) conteudos.Add(c); }
                else { var c = Ref(pg.Dic, "Contents"); if (c != null) conteudos.Add(c); }
                var cs = new StringBuilder();
                foreach (var c in conteudos) { var d = Decodificar(c); if (d != null) cs.Append(Latin1.GetString(d)).Append('\n'); }
                Texto(cs.ToString(), fontes, sb);
                sb.Append('\n');
            }
            return sb.ToString();
        }

        static string Dentro(string dic, string chave)
        {
            int i = dic.IndexOf("/" + chave, StringComparison.Ordinal); if (i < 0) return null;
            int a = dic.IndexOf("<<", i, StringComparison.Ordinal); if (a < 0) return null;
            // só se o << vier logo depois da chave
            if (dic[(i + chave.Length + 1)..a].Trim() != "") return null;
            int prof = 0;
            for (int k = a; k < dic.Length - 1; k++)
            {
                if (dic[k] == '<' && dic[k + 1] == '<') { prof++; k++; }
                else if (dic[k] == '>' && dic[k + 1] == '>') { prof--; k++; if (prof == 0) return dic[a..(k + 1)]; }
            }
            return null;
        }

        static int Int(string dic, string chave) { var m = Regex.Match(dic, "/" + chave + @"\s+(\d+)"); return m.Success ? int.Parse(m.Groups[1].Value) : 0; }

        static byte[] Decodificar(Obj o)
        {
            if (o?.Stream == null) return null;
            if (!o.Dic.Contains("FlateDecode")) return Regex.IsMatch(o.Dic, @"/Filter") ? null : o.Stream;
            try
            {
                using var ms = new MemoryStream(o.Stream);
                using var z = new ZLibStream(ms, CompressionMode.Decompress);
                using var r = new MemoryStream();
                z.CopyTo(r);
                return r.ToArray();
            }
            catch (InvalidDataException)
            {
                try
                {
                    // sem o cabeçalho zlib
                    using var ms = new MemoryStream(o.Stream, 2, o.Stream.Length - 2);
                    using var z = new DeflateStream(ms, CompressionMode.Decompress);
                    using var r = new MemoryStream();
                    z.CopyTo(r);
                    return r.ToArray();
                }
                catch { return null; }
            }
        }

        sealed class Fonte
        {
            readonly Dictionary<int, string> mapa = new Dictionary<int, string>();
            public readonly int Bytes = 1;
            public Fonte(string dic, Obj toUni, Func<Obj, byte[]> dec)
            {
                if (Regex.IsMatch(dic, @"/Subtype\s*/Type0")) Bytes = 2;
                var d = toUni == null ? null : dec(toUni);
                if (d == null) return;
                var s = Encoding.Latin1.GetString(d);
                var cs = Regex.Match(s, @"begincodespacerange\s*<([0-9A-Fa-f]+)>");
                if (cs.Success) Bytes = Math.Max(1, cs.Groups[1].Value.Length / 2);
                foreach (Match bl in Regex.Matches(s, @"beginbfchar(.*?)endbfchar", RegexOptions.Singleline))
                    foreach (Match m in Regex.Matches(bl.Groups[1].Value, @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>"))
                        mapa[Convert.ToInt32(m.Groups[1].Value, 16)] = Uni(m.Groups[2].Value);
                foreach (Match bl in Regex.Matches(s, @"beginbfrange(.*?)endbfrange", RegexOptions.Singleline))
                {
                    foreach (Match m in Regex.Matches(bl.Groups[1].Value, @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>\s*(<([0-9A-Fa-f]+)>|\[([^\]]*)\])"))
                    {
                        int a = Convert.ToInt32(m.Groups[1].Value, 16), z = Convert.ToInt32(m.Groups[2].Value, 16);
                        if (z - a > 65535) continue;
                        if (m.Groups[4].Success)
                        {
                            var h = m.Groups[4].Value; int baseU = Convert.ToInt32(h.Length > 4 ? h[^4..] : h, 16); var pre = h.Length > 4 ? Uni(h[..^4]) : "";
                            for (int c = a; c <= z; c++) mapa[c] = pre + char.ConvertFromUtf32(Math.Min(0x10FFFF, baseU + c - a));
                        }
                        else
                        {
                            var l = Regex.Matches(m.Groups[5].Value, @"<([0-9A-Fa-f]+)>").Select(x => Uni(x.Groups[1].Value)).ToList();
                            for (int c = a; c <= z && c - a < l.Count; c++) mapa[c] = l[c - a];
                        }
                    }
                }
            }
            static string Uni(string h)
            {
                var sb = new StringBuilder();
                for (int i = 0; i + 4 <= h.Length; i += 4) sb.Append((char)Convert.ToInt32(h.Substring(i, 4), 16));
                if (h.Length == 2) sb.Append((char)Convert.ToInt32(h, 16));
                return sb.ToString();
            }
            public string Traduzir(byte[] b)
            {
                var sb = new StringBuilder();
                if (mapa.Count == 0 && Bytes == 1) return W1252.GetString(b);
                for (int i = 0; i + Bytes <= b.Length; i += Bytes)
                {
                    int c = Bytes == 2 ? (b[i] << 8) | b[i + 1] : b[i];
                    if (mapa.TryGetValue(c, out var u)) sb.Append(u);
                    else if (Bytes == 1) sb.Append(W1252.GetString(new[] { b[i] }));
                }
                return sb.ToString();
            }
        }

        // os operadores de texto do conteúdo da página → linhas
        static void Texto(string c, Dictionary<string, Fonte> fontes, StringBuilder sb)
        {
            Fonte f = null; double yAnt = double.NaN, leading = 0;
            var pilha = new List<object>();
            int i = 0, n = c.Length;
            void Linha() { if (sb.Length > 0 && sb[^1] != '\n') sb.Append('\n'); }
            void Escrever(byte[] b) { if (f != null) sb.Append(f.Traduzir(b)); else sb.Append(W1252.GetString(b)); }
            while (i < n)
            {
                char ch = c[i];
                if (char.IsWhiteSpace(ch)) { i++; continue; }
                if (ch == '%') { while (i < n && c[i] != '\n' && c[i] != '\r') i++; continue; }
                if (ch == '(') { pilha.Add(Literal(c, ref i)); continue; }
                if (ch == '<' && i + 1 < n && c[i + 1] != '<') { int e = c.IndexOf('>', i); var h = Regex.Replace(c[(i + 1)..e], @"\s", ""); if (h.Length % 2 == 1) h += "0"; pilha.Add(Convert.FromHexString(h)); i = e + 1; continue; }
                if (ch == '[') { pilha.Add("["); i++; continue; }
                if (ch == ']') { int k = pilha.LastIndexOf("["); var arr = k >= 0 ? pilha.Skip(k + 1).ToList() : new List<object>(); if (k >= 0) pilha.RemoveRange(k, pilha.Count - k); pilha.Add(arr); i++; continue; }
                if (ch == '<' || ch == '>') { i += (i + 1 < n && c[i + 1] == ch) ? 2 : 1; continue; }
                if (ch == '/') { int s0 = ++i; while (i < n && !char.IsWhiteSpace(c[i]) && "/[]()<>".IndexOf(c[i]) < 0) i++; pilha.Add("/" + c[s0..i]); continue; }
                int t0 = i; while (i < n && !char.IsWhiteSpace(c[i]) && "/[]()<>%".IndexOf(c[i]) < 0) i++;
                var tok = c[t0..i];
                if (tok.Length == 0) { i++; continue; }
                if (double.TryParse(tok, NumberStyles.Float, CultureInfo.InvariantCulture, out var num)) { pilha.Add(num); continue; }
                double N(int k) => pilha.Count >= k && pilha[^k] is double d ? d : 0;
                switch (tok)
                {
                    case "BI": { int e = c.IndexOf("EI", i, StringComparison.Ordinal); i = e < 0 ? n : e + 2; break; }
                    case "Tf": if (pilha.Count >= 2 && pilha[^2] is string fn && fn.StartsWith("/")) fontes.TryGetValue(fn[1..], out f); break;
                    case "TL": leading = N(1); break;
                    case "Td": case "TD":
                        if (Math.Abs(N(1)) > 0.5) Linha(); else if (N(2) > 1 && sb.Length > 0 && sb[^1] != ' ' && sb[^1] != '\n') sb.Append(' ');
                        if (tok == "TD") leading = -N(1);
                        break;
                    case "T*": Linha(); break;
                    case "Tm": { var y = N(1); if (!double.IsNaN(yAnt) && Math.Abs(y - yAnt) > 0.5) Linha(); yAnt = y; break; }
                    case "Tj": if (pilha.Count > 0 && pilha[^1] is byte[] tb) Escrever(tb); break;
                    case "'": case "\"": Linha(); if (pilha.Count > 0 && pilha[^1] is byte[] tb2) Escrever(tb2); break;
                    case "TJ":
                        if (pilha.Count > 0 && pilha[^1] is List<object> arr)
                            foreach (var x in arr)
                                if (x is byte[] xb) Escrever(xb);
                                else if (x is double d && d < -180 && sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
                        break;
                    case "ET": break;
                }
                if (tok != "[") pilha.Clear();
            }
            Linha();
        }

        static byte[] Literal(string c, ref int i)
        {
            var r = new List<byte>(); int prof = 0; i++;
            while (i < c.Length)
            {
                char ch = c[i++];
                if (ch == '\\' && i < c.Length)
                {
                    char e = c[i++];
                    switch (e)
                    {
                        case 'n': r.Add(10); break; case 'r': r.Add(13); break; case 't': r.Add(9); break;
                        case 'b': r.Add(8); break; case 'f': r.Add(12); break;
                        case '\r': if (i < c.Length && c[i] == '\n') i++; break;
                        case '\n': break;
                        default:
                            if (e >= '0' && e <= '7')
                            {
                                int v = e - '0';
                                for (int k = 0; k < 2 && i < c.Length && c[i] >= '0' && c[i] <= '7'; k++) v = v * 8 + (c[i++] - '0');
                                r.Add((byte)v);
                            }
                            else r.Add((byte)e);
                            break;
                    }
                }
                else if (ch == '(') { prof++; r.Add((byte)ch); }
                else if (ch == ')') { if (prof == 0) break; prof--; r.Add((byte)ch); }
                else r.Add((byte)ch);
            }
            return r.ToArray();
        }
    }
}
