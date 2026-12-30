// 🖼 Imagens (14/12/2026, pedido do Marcio): editor de artes "estilo Canva" — posts, stories, cartazes, capas.
// A tela desenha tudo (canvas, com a placa de vídeo); aqui ficam as fotos (cópia na pasta de dados, servidas em
// https://imagens.local/fotos/…), os projetos (.json) e a gravação do PNG/JPG pronto na pasta do Studio (Imagens).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace MiguelAngelusStudio
{
    static class Imagens
    {
        public static string Pasta => Path.Combine(Program.PastaConta, "imagens")   /* (1.0.6) 👤 de cada conta */;
        public static string PastaFotos => Path.Combine(Pasta, "fotos");
        public static string PastaProjetos => Path.Combine(Pasta, "projetos");
        public static readonly string[] Ext = { ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif" };

        public sealed class Foto { public string Id, Nome, Url; }

        // copia a foto para a pasta de dados (o nome é o "resumo" do conteúdo: a mesma foto não entra duas vezes)
        public static Foto Importar(string caminho)
        {
            var ext = Path.GetExtension(caminho).ToLowerInvariant();
            if (!Ext.Contains(ext) || !File.Exists(caminho)) return null;
            Directory.CreateDirectory(PastaFotos);
            string hash; using (var s = File.OpenRead(caminho)) hash = Convert.ToHexString(SHA1.HashData(s))[..16].ToLowerInvariant();
            var id = hash + (ext == ".jpeg" ? ".jpg" : ext);
            var dest = Path.Combine(PastaFotos, id);
            if (!File.Exists(dest)) File.Copy(caminho, dest);
            var nomes = LerNomes(); nomes[id] = Path.GetFileName(caminho); GravarNomes(nomes);
            return Info(id, nomes);
        }
        static Foto Info(string id, Dictionary<string, string> nomes) =>
            new Foto { Id = id, Nome = nomes.TryGetValue(id, out var n) ? n : id, Url = "https://imagens.local/fotos/" + Uri.EscapeDataString(id) };
        public static List<Foto> Fotos()
        {
            if (!Directory.Exists(PastaFotos)) return new List<Foto>();
            var nomes = LerNomes();
            return Directory.GetFiles(PastaFotos).Where(f => Ext.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .OrderByDescending(File.GetCreationTime).Select(f => Info(Path.GetFileName(f), nomes)).ToList();
        }
        public static void Esquecer(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Contains('/') || id.Contains('\\') || id.Contains("..")) return;
            var f = Path.Combine(PastaFotos, id);
            try { if (File.Exists(f)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); } catch { }
        }
        static string ArqNomes => Path.Combine(Pasta, "nomes.json");
        static Dictionary<string, string> LerNomes()
        {
            try { if (File.Exists(ArqNomes)) return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(ArqNomes)) ?? new(); } catch { }
            return new Dictionary<string, string>();
        }
        static void GravarNomes(Dictionary<string, string> d) { Directory.CreateDirectory(Pasta); File.WriteAllText(ArqNomes, System.Text.Json.JsonSerializer.Serialize(d), new UTF8Encoding(false)); }

        // ---------------------------------------------------------------- projetos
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
            nome = Edicao.NomeSeguro(nome); if (nome == "") return;
            Directory.CreateDirectory(PastaProjetos);
            File.WriteAllText(Path.Combine(PastaProjetos, nome + ".json"), json, new UTF8Encoding(false));
        }
        public static string Abrir(string nome)
        {
            nome = Edicao.NomeSeguro(nome); var f = Path.Combine(PastaProjetos, nome + ".json");
            return File.Exists(f) ? File.ReadAllText(f) : null;
        }

        // ---------------------------------------------------------------- a arte pronta (dataURL da tela → arquivo)
        public static string Exportar(string pastaSaida, string nome, string dataUrl)
        {
            var i = dataUrl?.IndexOf(',') ?? -1; if (i < 0) throw new Exception("imagem vazia");
            var png = dataUrl.StartsWith("data:image/png");
            var bytes = Convert.FromBase64String(dataUrl[(i + 1)..]);
            nome = Edicao.NomeSeguro(nome); if (nome == "") nome = "Arte " + DateTime.Now.ToString("dd-MM HH'h'mm");
            Directory.CreateDirectory(pastaSaida);
            var ext = png ? ".png" : ".jpg";
            var saida = Path.Combine(pastaSaida, nome + ext);
            for (int k = 2; File.Exists(saida); k++) saida = Path.Combine(pastaSaida, $"{nome} ({k}){ext}");
            File.WriteAllBytes(saida, bytes);
            return saida;
        }
    }
}
