// (1.0.0) 📦 Componentes: o instalador traz só o programa; o resto vem quando a pessoa quiser (ou na primeira vez que precisar),
// da versão "componentes" do repositório clara-studio no GitHub. Cada pacote é conferido pelo tamanho e pelo SHA-256 daqui
// antes de ser aberto — se o arquivo baixado não for exatamente o esperado, nada é instalado.
//   motores (FFmpeg, rostos, uv) → <dados>\componentes\<pasta>
//   Miguel e cenários           → as pastas de personagens e de cenários deste computador (viram "seus": dá para mexer)
// Quem já tinha o Studio com tudo dentro (versões até a 0.0.12) continua usando o que está na pasta do programa.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading.Tasks;
using MiguelAngelusCast;

namespace MiguelAngelusStudio
{
    static class Componentes
    {
        public sealed record Item(string Id, string Nome, string Serve, string Arquivo, long Tamanho, string Sha256);

        // gerados por instalador\montar_componentes.py (os números saem de lá)
        public static readonly Item[] Lista =
        {
            new("ffmpeg", "🎬 FFmpeg (vídeo e som)", "Edição, Cortes, Cenários e os vídeos da Animação — quase tudo que grava vídeo",
                "clara-studio-ffmpeg.zip", 67245344, "2d4062713c289555344ddb3544df3546b9794ab67b2c4f0ee2950c521064f474"),
            new("rostos", "🙂 Detector de rostos", "✂ Cortes (a versão em pé seguindo o rosto) e 🧑‍🎨 criar personagem",
                "clara-studio-rostos.zip", 41951975, "2bb36e804b950ff38d841817a35c2e9f02c7650a88f14a30fc151ddeb0a74101"),
            new("uv", "🐍 Instalador do Python (uv)", "🎙 vozes dos personagens, 🧑‍🎨 criar personagem e o tradutor (cada motor baixa o resto quando for usado)",
                "clara-studio-uv.zip", 15267816, "6cc5c9140cf6b319fb7f2d8421cb47782e67a1d561201040e1027797729fc495"),
            new("miguel", "🧸 Miguel, o Coroinha", "o personagem da série MiguelAngelus (desenho e gestos), para a Animação",
                "clara-studio-miguel.zip", 13015790, "3b2236178dd796a17f46600eb7df77fab7a8df24006d07999b7e47e56e999d93"),
            new("miguel3d", "🧊 Miguel em 3-D", "o Miguel pronto para o vídeo 🧊 3-D (cabeça virando, boca e piscadas)",
                "clara-studio-miguel-3d.zip", 175687017, "65aea48efbd6c888beb9c12fc1e90b0d1d0e36bb584f877bae681c0c31814748"),
            new("cenarios", "🏞 Cenários", "12 lugares para a Animação (igreja, Belém, Natal, campo, sala…)",
                "clara-studio-cenarios.zip", 54793825, "465fe22bf90c3112693f95bd1a8970a58de449b6232983bb66c49e3e5f1c936f"),
        };

        public static string Pasta => Path.Combine(Program.PastaDados, "componentes");
        static string UrlBase => Environment.GetEnvironmentVariable("STUDIO_COMPONENTES_URL") is string u && u != "" ? u.TrimEnd('/') + "/"   // só para testes
            : "https://github.com/dobylucky78-droid/clara-studio/releases/download/componentes/";

        // ------------------------------------------------------------------ onde fica cada motor
        // a pasta do programa (instalação antiga, com tudo dentro) ou a de componentes
        static string Onde(string relativo) { var p = Path.Combine(Program.Pasta, relativo); return File.Exists(p) ? p : Path.Combine(Pasta, relativo); }
        static string ArqFfmpeg => Onde(Path.Combine("ffmpeg", "ffmpeg.exe"));
        static string ArqRosto => Onde(Path.Combine("modelos", "face_detection_yunet_2023mar.onnx"));
        static string ArqUv => Onde(Path.Combine("voz", "uv.exe"));
        static string MarcaCenarios => Path.Combine(Pasta, "cenarios.ok");

        public static bool Tem(string id) => id switch
        {
            "ffmpeg" => File.Exists(ArqFfmpeg),
            "rostos" => File.Exists(ArqRosto),
            "uv" => File.Exists(ArqUv),
            "miguel" => File.Exists(Path.Combine(CriarPersonagem.PastaMeus, "miguel_o_coroinha", "personagem.json"))
                     || File.Exists(Path.Combine(Bonequinhos.PastaPacotes, "miguel_o_coroinha", "personagem.json")),
            "miguel3d" => File.Exists(Path.Combine(Anima3D.PastaPacotes, "miguel_o_coroinha", "personagem3d.json")),
            "cenarios" => File.Exists(MarcaCenarios) || (Directory.Exists(Bonequinhos.PastaCenarios) && Directory.EnumerateDirectories(Bonequinhos.PastaCenarios).Any()),
            _ => false
        };

        // a tela abre o 📦 Componentes com o que faltou
        public static event Action<string> Faltou;
        static string Exigir(string id, string arquivo)
        {
            if (File.Exists(arquivo)) return arquivo;
            var it = Lista.First(i => i.Id == id);
            try { Faltou?.Invoke(id); } catch { }
            throw new Exception($"falta o componente {it.Nome} — baixe uma vez em 📦 Componentes, no topo ({Mb(it.Tamanho)})");
        }
        public static string Ffmpeg => Exigir("ffmpeg", ArqFfmpeg);
        public static string Uv => Exigir("uv", ArqUv);
        public static string Modelos => Path.GetDirectoryName(Exigir("rostos", ArqRosto));
        // a pasta que tem "modelos" dentro (o motor do Cast monta o caminho assim)
        public static string BaseModelos => Path.GetDirectoryName(Modelos);

        static string Mb(long b) => $"{Math.Max(1, (int)Math.Round(b / 1048576.0))} MB";

        // ------------------------------------------------------------------ estado para a tela
        static readonly object trava = new();
        static readonly Dictionary<string, string> andamento = new();   // id → "baixando 40%" / "⚠ erro"
        public static object Estado()
        {
            lock (trava)
                return new
                {
                    tipo = "componentes",
                    itens = Lista.Select(i => new
                    {
                        id = i.Id, nome = i.Nome, serve = i.Serve, mb = Mb(i.Tamanho), tem = Tem(i.Id),
                        andamento = andamento.TryGetValue(i.Id, out var a) ? a : ""
                    }).ToList()
                };
        }
        static void Andamento(string id, string t) { lock (trava) { if (t == null) andamento.Remove(id); else andamento[id] = t; } }
        public static bool Baixando(string id) { lock (trava) return andamento.TryGetValue(id, out var a) && a.StartsWith("baixando"); }

        // ------------------------------------------------------------------ baixar, conferir e instalar
        static readonly HttpClient http = new() { Timeout = TimeSpan.FromMinutes(30) };
        public static async Task Baixar(string id, Action mudou)
        {
            var it = Lista.FirstOrDefault(i => i.Id == id) ?? throw new Exception("componente desconhecido");
            if (Tem(id) || Baixando(id)) return;
            Andamento(id, "baixando 0%"); mudou();
            var tmp = Path.Combine(Pasta, "baixando"); Directory.CreateDirectory(tmp);
            var arq = Path.Combine(tmp, it.Arquivo);
            var abrir = Path.Combine(tmp, id + "-aberto");
            try
            {
                Registro.Info("componentes: baixando " + it.Arquivo);
                using (var r = await http.GetAsync(UrlBase + it.Arquivo, HttpCompletionOption.ResponseHeadersRead))
                {
                    r.EnsureSuccessStatusCode();
                    using var de = await r.Content.ReadAsStreamAsync();
                    using var para = File.Create(arq);
                    var buf = new byte[1 << 16]; long feito = 0; int ult = -1, n;
                    while ((n = await de.ReadAsync(buf)) > 0)
                    {
                        if (feito + n > it.Tamanho) throw new Exception("o arquivo baixado é maior que o esperado");
                        await para.WriteAsync(buf.AsMemory(0, n)); feito += n;
                        var p = (int)(feito * 100 / it.Tamanho);
                        if (p != ult && p % 2 == 0) { ult = p; Andamento(id, $"baixando {p}%"); mudou(); }
                    }
                }
                Andamento(id, "conferindo…"); mudou();
                if (new FileInfo(arq).Length != it.Tamanho) throw new Exception("o arquivo veio incompleto; tente de novo");
                using (var f = File.OpenRead(arq))
                    if (!Convert.ToHexString(SHA256.HashData(f)).Equals(it.Sha256, StringComparison.OrdinalIgnoreCase))
                        throw new Exception("o arquivo baixado não é o do Clara Studio (a conferência não bateu); nada foi instalado");
                Andamento(id, "instalando…"); mudou();
                if (Directory.Exists(abrir)) Directory.Delete(abrir, true);
                Abrir(arq, abrir);
                Instalar(id, abrir);
                Registro.Info("componentes: instalado " + id);
                Andamento(id, null);
            }
            catch (Exception e)
            {
                Registro.Erro("componente " + id, e);
                Andamento(id, "⚠ " + (e is HttpRequestException ? "não consegui baixar (internet?): " + e.Message : e.Message));
            }
            finally
            {
                try { File.Delete(arq); } catch { }
                try { if (Directory.Exists(abrir)) Directory.Delete(abrir, true); } catch { }
                mudou();
            }
        }

        // abre o zip numa pasta, sem deixar nenhum arquivo sair dela
        static void Abrir(string zip, string destino)
        {
            var raiz = Path.GetFullPath(destino) + Path.DirectorySeparatorChar;
            using var z = ZipFile.OpenRead(zip);
            foreach (var e in z.Entries)
            {
                var alvo = Path.GetFullPath(Path.Combine(destino, e.FullName.Replace('/', Path.DirectorySeparatorChar)));
                if (!alvo.StartsWith(raiz, StringComparison.OrdinalIgnoreCase)) throw new Exception("pacote inválido");
                if (e.FullName.EndsWith("/")) { Directory.CreateDirectory(alvo); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(alvo));
                e.ExtractToFile(alvo, true);
            }
        }

        // cada pasta do topo do pacote vai para o seu lugar
        static void Instalar(string id, string aberto)
        {
            string lugar = id switch { "miguel" => CriarPersonagem.PastaMeus, "miguel3d" => Anima3D.PastaPacotes, "cenarios" => Cenarios.PastaMeus, _ => Pasta };
            bool troca = id is "ffmpeg" or "rostos" or "uv";   // motores: a versão nova substitui; personagens e cenários: não mexe nos que já existem
            Directory.CreateDirectory(lugar);
            foreach (var d in Directory.GetDirectories(aberto))
            {
                var alvo = Path.Combine(lugar, Path.GetFileName(d));
                if (Directory.Exists(alvo)) { if (!troca) continue; Directory.Delete(alvo, true); }
                Directory.Move(d, alvo);
            }
            if (id == "cenarios") File.WriteAllText(MarcaCenarios, DateTime.Now.ToString("s"));
        }
    }
}
