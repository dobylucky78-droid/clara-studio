// (1.0.1) ☁ Paróquia: a Pascom compartilha personagens, cenários, artes, cortes e imagens prontas pela nuvem da paróquia
// (Google Drive da conta da paróquia, pasta "MiguelAngelus/Studio", escopo drive.file: só enxerga o que os programas da
// série criaram). Não é espelho automático — o 3-D de um personagem passa de 300 MB: cada item é MANDADO e BAIXADO quando
// a pessoa pede, com a situação de cada um (igual, mais novo na nuvem, mudou aqui).
//
// Acesso ao Google: o próprio do Studio (Cofre "google", cifrado para o usuário do Windows) ou, se não houver, o da
// Secretaria, do MiguelAngelus ou do Cast deste computador (mesma conta e mesmo ID do cliente da série).
//
// Na nuvem (cada item é um arquivo; appProperties: tipo, id, parte, nome, pc):
//   Studio/Personagens/<id>.2d.zip | <id>.3d.zip | <id>.voz.zip   (partes separadas: dá para baixar só o 2-D)
//   Studio/Cenarios/<id>.zip       Studio/Artes/<nome>.zip (projeto + fotos usadas)
//   Studio/Cortes/<arquivo>.mp4    Studio/Imagens/<arquivo>.png|jpg (artes prontas)
// Ao baixar, o que já existia aqui vai para a Lixeira (nada é apagado de vez). "Tirar da nuvem" manda para a lixeira do Drive.
//
// (1.0.7, pedido de 30/12/2026) ☁ um Drive para cada conta: numa conta que não é a principal (MiguelAngelus, Studio Martins…)
// a mesma aba vira "☁ Nuvem" e usa o Google Drive DA CONTA (pasta "Clara Studio"), com acesso próprio guardado à parte
// (Cofre "google-<conta>") e o ID do cliente da mesma conta no Clara Mídias, ou o arquivo do Google Cloud. Ela NUNCA usa
// a nuvem da paróquia nem o acesso da Secretaria/MiguelAngelus/Cast. 📰 Tirinhas e 🧸 Infantil continuam só na principal.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using MiguelAngelusCast;

namespace MiguelAngelusStudio
{
    static class Paroquia
    {
        const string Escopo = "https://www.googleapis.com/auth/drive.file";
        // teste: só numa cópia dos dados (STUDIO_DADOS) dá para apontar para um Google Drive de mentira (STUDIO_DRIVE_TESTE=http://127.0.0.1:porta/)
        static readonly string Teste = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STUDIO_DADOS")) ? Environment.GetEnvironmentVariable("STUDIO_DRIVE_TESTE") : null;
        static readonly string Api = (Teste ?? "https://www.googleapis.com/") + "drive/v3/";
        static readonly string ApiUpload = (Teste ?? "https://www.googleapis.com/") + "upload/drive/v3/";
        static readonly string UrlToken = Teste != null ? Teste + "token" : "https://oauth2.googleapis.com/token";
        const string TipoPasta = "application/vnd.google-apps.folder";
        const int Pedaco = 8 * 1024 * 1024;                                  // envio em pedaços de 8 MB (múltiplo de 256 KB)
        static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        static readonly HttpClient grande = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromMinutes(30) };   // envio (o 308 do Drive não é redirecionamento)
        static readonly HttpClient baixa = new HttpClient { Timeout = TimeSpan.FromHours(6) };

        public static readonly string[] Tipos = { "personagens", "cenarios", "artes", "cortes", "imagens" };
        static readonly Dictionary<string, string> NomePasta = new()
        { ["personagens"] = "Personagens", ["cenarios"] = "Cenarios", ["artes"] = "Artes", ["cortes"] = "Cortes", ["imagens"] = "Imagens", ["infantil"] = "Infantil", ["tirinhas"] = "Tirinhas" };
        static readonly string[] ExtImagem = { ".png", ".jpg", ".jpeg" };

        static string PastaTmp => Path.Combine(Program.PastaDados, "paroquia-tmp");
        static string ArqEstado => Path.Combine(Program.PastaConta, "paroquia.json");   // (1.0.7) por conta (na principal, o mesmo de sempre)
        static bool Principal => Program.ContaPrincipal;
        static string ChaveCofre => Principal ? "google" : "google-" + Program.ContaId;
        public static string NomeNuvem => Principal ? "nuvem da paróquia" : "Google Drive da conta " + Program.ContaNome;
        public static string ANuvem => (Principal ? "a " : "o ") + NomeNuvem;      // "ligado à/ao", "para a/o"
        static string DaNuvem => (Principal ? "da " : "do ") + NomeNuvem;
        static string PastaCortes => Path.Combine(Config.Atual.PastaTrabalho, "Cortes");
        static string PastaProntas => Path.Combine(Config.Atual.PastaTrabalho, "Imagens");

        // ------------------------------------------------------------------ andamento (uma tarefa por vez)
        public static volatile bool Ocupado;
        public static volatile string Estado = "";
        public static volatile int Porcento = -1;
        public static string UltimoErro = "", UltimoOk = "";

        // ------------------------------------------------------------------ credenciais
        sealed record Cred(string Fonte, string Cliente, string Segredo, string Refresh);
        static (string id, string seg)? clienteEscolhido;
        static string accessToken; static DateTime expira; static string tokenDe;
        static readonly Dictionary<string, string> pastas = new();

        static Dictionary<string, string> LerDat(string arq)
        {
            try
            {
                if (!File.Exists(arq)) return null;
                return JsonSerializer.Deserialize<Dictionary<string, string>>(Encoding.UTF8.GetString(Cofre.Proteger(File.ReadAllBytes(arq), false)));
            }
            catch { return null; }
        }
        static Cred DeDic(string fonte, Dictionary<string, string> d) =>
            d != null && !string.IsNullOrEmpty(d.GetValueOrDefault("refresh")) && (d.GetValueOrDefault("cliente") ?? "").EndsWith(".apps.googleusercontent.com")
                ? new Cred(fonte, d["cliente"], d.GetValueOrDefault("segredo") ?? "", d["refresh"]) : null;

        static Cred Propria()
        {
            try { var t = Cofre.Ler(ChaveCofre); return string.IsNullOrEmpty(t) ? null : DeDic("Clara Studio", JsonSerializer.Deserialize<Dictionary<string, string>>(t)); }
            catch { return null; }
        }
        // (1.0.7) o ID do cliente que a conta de mesmo nome já usa no Clara Mídias deste computador (o projeto do Google Cloud da conta)
        public static string ClienteDoMidias;
        static (string id, string seg)? DoMidias()
        {
            ClienteDoMidias = null;
            try
            {
                var bas = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClaraMidias");
                var arqContas = Path.Combine(bas, "contas.json");
                if (!File.Exists(arqContas)) return null;
                static string N(string s) => string.Concat((s ?? "").Normalize(NormalizationForm.FormD).Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark && !char.IsWhiteSpace(c))).ToLowerInvariant();
                foreach (var c in JsonNode.Parse(File.ReadAllText(arqContas))?.AsArray() ?? new JsonArray())
                {
                    var id = (string)c?["id"] ?? ""; var nome = (string)c?["nome"] ?? "";
                    if (id == "principal" || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || id.Contains("..")) continue;
                    if (id != Program.ContaId && N(nome) != N(Program.ContaNome)) continue;
                    var dat = Path.Combine(bas, "contas", id, "youtube.dat");
                    if (!File.Exists(dat)) continue;
                    var d = JsonSerializer.Deserialize<Dictionary<string, string>>(ProtectedData.Unprotect(File.ReadAllBytes(dat), Encoding.UTF8.GetBytes("ClaraMidias-YouTube"), DataProtectionScope.CurrentUser));
                    var cli = d?.GetValueOrDefault("cliente") ?? "";
                    if (!cli.EndsWith(".apps.googleusercontent.com")) continue;
                    ClienteDoMidias = nome;
                    return (cli, d.GetValueOrDefault("segredo") ?? "");
                }
            }
            catch { }
            return null;
        }
        // os outros programas da série neste computador (mesmo usuário do Windows)
        static IEnumerable<Cred> DosOutros()
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            foreach (var (pasta, nome) in new[] { ("SecretariaMiguelAngelus", "Secretaria"), ("MiguelAngelus", "MiguelAngelus") })
            {
                var c = DeDic(nome, LerDat(Path.Combine(local, pasta, "google.dat")));
                if (c != null) yield return c;
            }
            Cred cast = null;
            try
            {
                var cofre = LerDat(Path.Combine(local, "MiguelAngelusCast", "chaves.dat"));
                if (cofre != null && cofre.TryGetValue("google", out var g) && !string.IsNullOrEmpty(g))
                    cast = DeDic("Cast", JsonSerializer.Deserialize<Dictionary<string, string>>(g));
            }
            catch { }
            if (cast != null) yield return cast;
        }
        // (1.0.7) só a principal pode usar o acesso dos outros programas (é a nuvem da paróquia)
        static Cred Credencial() => Teste != null ? new Cred("Drive de teste", "teste.apps.googleusercontent.com", "", "teste") : Propria() ?? (Principal ? DosOutros().FirstOrDefault() : null);

        public static bool Conectado => Credencial() != null;
        public static string Fonte => Credencial()?.Fonte;
        public static string Conta
        {
            get { try { var t = Cofre.Ler(ChaveCofre); return t == null ? "" : JsonSerializer.Deserialize<Dictionary<string, string>>(t).GetValueOrDefault("conta") ?? ""; } catch { return ""; } }
        }
        static (string id, string seg)? ClienteDisponivel()
        {
            if (clienteEscolhido != null) return clienteEscolhido;
            var c = Propria() ?? (Principal ? DosOutros().FirstOrDefault() : null);
            if (c != null) return (c.Cliente, c.Segredo);
            return Principal ? null : DoMidias();
        }
        public static bool TemCliente => ClienteDisponivel() != null;

        public static void DefinirCliente(string textoJson)
        {
            JsonNode raiz; try { raiz = JsonNode.Parse(textoJson); } catch { throw new Exception("este arquivo não é um JSON do Google Cloud"); }
            var inst = raiz?["installed"] ?? raiz?["web"] ?? raiz;
            var id = (string)inst?["client_id"] ?? "";
            if (!id.EndsWith(".apps.googleusercontent.com")) throw new Exception("este arquivo não é um ID do cliente OAuth do Google (\"App para computador\")");
            clienteEscolhido = (id, (string)inst?["client_secret"] ?? "");
        }

        static CancellationTokenSource loginPendente;
        static string B64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        // login próprio do Studio (computadores da Pascom sem a Secretaria, o MiguelAngelus ou o Cast)
        public static async Task Conectar()
        {
            var cl = ClienteDisponivel() ?? throw new Exception(Principal ? "escolha primeiro o arquivo JSON do Google Cloud (o mesmo ID do cliente do MiguelAngelus)" : "escolha primeiro o arquivo JSON do Google Cloud desta conta (o mesmo ID do cliente que ela usa no Clara Mídias)");
            var cancelar = new CancellationTokenSource();
            Interlocked.Exchange(ref loginPendente, cancelar)?.Cancel();
            var ouvinte = new TcpListener(IPAddress.Loopback, 0); ouvinte.Start();
            try
            {
                var retorno = $"http://127.0.0.1:{((IPEndPoint)ouvinte.LocalEndpoint).Port}/";
                var verificador = B64Url(RandomNumberGenerator.GetBytes(32));
                var desafio = B64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verificador)));
                var estado = Guid.NewGuid().ToString("N");
                var url = "https://accounts.google.com/o/oauth2/v2/auth?response_type=code&access_type=offline&prompt=consent%20select_account" +
                          "&client_id=" + Uri.EscapeDataString(cl.id) + "&redirect_uri=" + Uri.EscapeDataString(retorno) +
                          "&scope=" + Uri.EscapeDataString(Escopo + " email") + "&code_challenge=" + desafio + "&code_challenge_method=S256&state=" + estado;
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                var volta = await RetornoGoogle.Esperar(ouvinte, estado, RetornoGoogle.Pagina(Principal ? "&#10004; Clara Studio ligado &agrave; nuvem da par&oacute;quia." : "&#10004; Clara Studio ligado ao Google Drive desta conta.", "Pode fechar esta aba e voltar ao programa."), cancelar.Token);
                if (volta == null) throw new Exception(RetornoGoogle.AvisoTempo);
                if (volta.Codigo == null) throw new Exception("o Google recusou: " + volta.Erro);
                var r = await http.PostAsync(UrlToken, new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["code"] = volta.Codigo, ["client_id"] = cl.id, ["client_secret"] = cl.seg ?? "",
                    ["redirect_uri"] = retorno, ["grant_type"] = "authorization_code", ["code_verifier"] = verificador,
                }));
                var txt = await r.Content.ReadAsStringAsync();
                if (!r.IsSuccessStatusCode) throw new Exception("Google: " + txt);
                var tok = JsonNode.Parse(txt);
                var refresh = (string)tok["refresh_token"] ?? "";
                if (refresh == "") throw new Exception("o Google não devolveu o acesso permanente (tente de novo)");
                if (!((string)tok["scope"] ?? "").Contains("drive.file")) throw new Exception("na tela do Google, deixe marcada a permissão do Google Drive e conecte de novo");
                var conta = "";
                try
                {
                    using var req = new HttpRequestMessage(HttpMethod.Get, "https://www.googleapis.com/oauth2/v3/userinfo");
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", (string)tok["access_token"]);
                    conta = (string)JsonNode.Parse(await (await http.SendAsync(req)).Content.ReadAsStringAsync())?["email"] ?? "";
                }
                catch { }
                Cofre.Gravar(ChaveCofre, JsonSerializer.Serialize(new Dictionary<string, string> { ["cliente"] = cl.id, ["segredo"] = cl.seg ?? "", ["refresh"] = refresh, ["conta"] = conta }));
                accessToken = null; pastas.Clear();
                Registro.Info("☁ " + (Principal ? "paróquia: Studio ligado à nuvem" : "conta " + Program.ContaNome + ": Studio ligado ao Drive") + (conta != "" ? " (" + conta + ")" : ""));
            }
            finally { ouvinte.Stop(); Interlocked.CompareExchange(ref loginPendente, null, cancelar); }
        }

        public static void Desconectar()
        {
            Cofre.Gravar(ChaveCofre, null);
            accessToken = null; pastas.Clear();
            Registro.Info("☁ " + (Principal ? "paróquia" : "conta " + Program.ContaNome) + ": acesso próprio do Studio desligado");
        }

        static async Task<string> Acesso()
        {
            var c = Credencial() ?? throw new Exception(Principal ? "este computador não está ligado à nuvem da paróquia (☁ Paróquia › Conectar)" : "esta conta ainda não está ligada ao Google Drive dela (☁ Nuvem › Entrar)");
            if (accessToken != null && tokenDe == c.Refresh && DateTime.UtcNow < expira) return accessToken;
            var r = await http.PostAsync(UrlToken, new FormUrlEncodedContent(new Dictionary<string, string>
            { ["client_id"] = c.Cliente, ["client_secret"] = c.Segredo, ["refresh_token"] = c.Refresh, ["grant_type"] = "refresh_token" }));
            var t = await r.Content.ReadAsStringAsync();
            if (!r.IsSuccessStatusCode)
                throw new Exception(t.Contains("invalid_grant") ? (c.Fonte == "Clara Studio" ? "o acesso ao Google expirou: conecte de novo" : $"o acesso da {c.Fonte} ao Google expirou: conecte de novo na {c.Fonte} ou aqui") : "Google: " + t);
            var d = JsonNode.Parse(t);
            accessToken = (string)d["access_token"]; tokenDe = c.Refresh;
            expira = DateTime.UtcNow.AddSeconds((double)d["expires_in"] - 60);
            return accessToken;
        }

        static async Task<HttpResponseMessage> Pedir(Func<HttpRequestMessage> criar, HttpClient cli = null, bool aceitar308 = false)
        {
            for (int tentativa = 0; ; tentativa++)
            {
                var req = criar();
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await Acesso());
                HttpResponseMessage r;
                try { r = await (cli ?? http).SendAsync(req, HttpCompletionOption.ResponseHeadersRead); }
                catch (Exception) when (tentativa < 3) { await Task.Delay(1500 * (tentativa + 1)); continue; }
                if (r.IsSuccessStatusCode || (aceitar308 && (int)r.StatusCode == 308)) return r;
                if (((int)r.StatusCode == 429 || (int)r.StatusCode >= 500 || r.StatusCode == HttpStatusCode.Unauthorized) && tentativa < 3)
                {
                    if (r.StatusCode == HttpStatusCode.Unauthorized) accessToken = null;
                    await Task.Delay(1000 * (tentativa + 1));
                    continue;
                }
                var corpo = await r.Content.ReadAsStringAsync();
                throw new Exception($"Google Drive ({(int)r.StatusCode}): " + (corpo.Length > 300 ? corpo[..300] : corpo));
            }
        }
        static async Task<JsonNode> Json(Func<HttpRequestMessage> criar) => JsonNode.Parse(await (await Pedir(criar)).Content.ReadAsStringAsync());
        static string Q(string s) => s.Replace("\\", "\\\\").Replace("'", "\\'");

        static async Task<string> AcharOuCriar(string nome, string pai)
        {
            var q = $"name='{Q(nome)}' and mimeType='{TipoPasta}' and trashed=false and '{pai}' in parents";
            var d = await Json(() => new HttpRequestMessage(HttpMethod.Get, Api + "files?fields=files(id)&q=" + Uri.EscapeDataString(q)));
            var l = d["files"]?.AsArray();
            if (l != null && l.Count > 0) return (string)l[0]["id"];
            var c = await Json(() => new HttpRequestMessage(HttpMethod.Post, Api + "files?fields=id")
            { Content = new StringContent(JsonSerializer.Serialize(new { name = nome, mimeType = TipoPasta, parents = new[] { pai } }), Encoding.UTF8, "application/json") });
            return (string)c["id"];
        }
        static async Task<string> PastaDo(string tipo)
        {
            lock (pastas) if (pastas.TryGetValue(tipo, out var p)) return p;
            if (!pastas.TryGetValue("", out var studio))
            {
                // a principal: a mesma pasta dos outros programas da paróquia; as outras contas: "Clara Studio" no Drive delas
                studio = Principal ? await AcharOuCriar("Studio", await AcharOuCriar("MiguelAngelus", "root")) : await AcharOuCriar("Clara Studio", "root");
                lock (pastas) pastas[""] = studio;
            }
            var id = await AcharOuCriar(NomePasta[tipo], studio);
            lock (pastas) pastas[tipo] = id;
            return id;
        }

        // ------------------------------------------------------------------ o que está na nuvem
        public sealed class Remoto { public string FileId, Tipo, Id, Parte, Nome, Pc, Arquivo; public long Tamanho, Mtime; }
        static readonly Dictionary<string, List<Remoto>> listaNuvem = new();
        public static DateTime? Lida;

        static long Ms(string rfc) => DateTimeOffset.Parse(rfc, System.Globalization.CultureInfo.InvariantCulture).ToUnixTimeMilliseconds();

        static async Task<List<Remoto>> ListarTipo(string tipo)
        {
            var pid = await PastaDo(tipo);
            var r = new List<Remoto>(); string pagina = null;
            do
            {
                var url = Api + "files?pageSize=1000&fields=nextPageToken,files(id,name,size,modifiedTime,appProperties)&q=" +
                          Uri.EscapeDataString($"'{pid}' in parents and trashed=false") + (pagina != null ? "&pageToken=" + pagina : "");
                var d = await Json(() => new HttpRequestMessage(HttpMethod.Get, url));
                foreach (var f in d["files"]?.AsArray() ?? new JsonArray())
                {
                    var ap = f["appProperties"];
                    var nomeArq = (string)f["name"] ?? "";
                    var id = (string)ap?["id"];
                    if (string.IsNullOrEmpty(id)) continue;                         // só o que o Studio mandou
                    r.Add(new Remoto
                    {
                        FileId = (string)f["id"], Tipo = tipo, Id = id, Parte = (string)ap?["parte"] ?? "", Nome = (string)ap?["nome"] ?? id,
                        Pc = (string)ap?["pc"] ?? "", Arquivo = nomeArq,
                        Tamanho = long.TryParse((string)f["size"], out var t) ? t : 0, Mtime = Ms((string)f["modifiedTime"]),
                    });
                }
                pagina = (string)d["nextPageToken"];
            } while (pagina != null);
            return r;
        }

        public static async Task AtualizarLista()
        {
            var novo = new Dictionary<string, List<Remoto>>();
            foreach (var t in Tipos) novo[t] = await ListarTipo(t);
            lock (listaNuvem) { listaNuvem.Clear(); foreach (var kv in novo) listaNuvem[kv.Key] = kv.Value; }
            Lida = DateTime.Now;
        }
        static Remoto AchaRemoto(string tipo, string id, string parte)
        {
            lock (listaNuvem) return listaNuvem.TryGetValue(tipo, out var l) ? l.FirstOrDefault(x => x.Id == id && x.Parte == parte) : null;
        }

        // ------------------------------------------------------------------ o que está aqui
        public sealed class Local { public string Tipo, Id, Parte, Nome, Caminho; public long Tamanho; public string Assinatura; public bool Pasta; }

        static bool IdSeguro(string id) => !string.IsNullOrWhiteSpace(id) && id.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !id.Contains("..") && id.Length <= 120;

        static (long tam, string ass) Medir(string caminho, bool pasta)
        {
            try
            {
                if (!pasta) { var fi = new FileInfo(caminho); return (fi.Length, fi.Length + ":" + fi.LastWriteTimeUtc.Ticks); }
                long tam = 0, maior = 0; int n = 0;
                foreach (var f in new DirectoryInfo(caminho).EnumerateFiles("*", SearchOption.AllDirectories))
                { tam += f.Length; n++; maior = Math.Max(maior, f.LastWriteTimeUtc.Ticks); }
                return (tam, $"{n}:{tam}:{maior}");
            }
            catch { return (0, ""); }
        }
        static string NomeJson(string arq)
        {
            try { return File.Exists(arq) ? (string)JsonNode.Parse(File.ReadAllText(arq))?["nome"] : null; } catch { return null; }
        }

        public static List<Local> Locais()
        {
            var l = new List<Local>();
            void Pasta(string tipo, string id, string parte, string nome, string caminho)
            { var (t, a) = Medir(caminho, true); l.Add(new Local { Tipo = tipo, Id = id, Parte = parte, Nome = nome, Caminho = caminho, Tamanho = t, Assinatura = a, Pasta = true }); }
            void Arq(string tipo, string caminho)
            { var (t, a) = Medir(caminho, false); var n = Path.GetFileName(caminho); l.Add(new Local { Tipo = tipo, Id = n, Parte = "", Nome = n, Caminho = caminho, Tamanho = t, Assinatura = a }); }

            // 🧸 personagens: o 2-D (criados aqui), o 3-D e a voz, cada parte à parte
            var nomes = new Dictionary<string, string>();
            var conhecidos = new Dictionary<string, string>();                      // o nome bonito dos que vêm com o programa (o 3-D não guarda nome)
            try { foreach (var p in Bonequinhos.Pacotes()) conhecidos[p.Id] = p.Nome; } catch { }
            if (Directory.Exists(CriarPersonagem.PastaMeus))
                foreach (var d in Directory.GetDirectories(CriarPersonagem.PastaMeus))
                {
                    var id = Path.GetFileName(d); if (!IdSeguro(id) || !File.Exists(Path.Combine(d, "personagem.json"))) continue;
                    nomes[id] = NomeJson(Path.Combine(d, "personagem.json")) ?? id;
                    Pasta("personagens", id, "2d", nomes[id], d);
                }
            if (Directory.Exists(Anima3D.PastaPacotes))
                foreach (var d in Directory.GetDirectories(Anima3D.PastaPacotes))
                {
                    var id = Path.GetFileName(d); if (!IdSeguro(id) || !File.Exists(Path.Combine(d, "personagem3d.json"))) continue;
                    if (!nomes.ContainsKey(id)) nomes[id] = NomeJson(Path.Combine(d, "personagem3d.json")) ?? conhecidos.GetValueOrDefault(id) ?? id;
                    Pasta("personagens", id, "3d", nomes[id], d);
                }
            if (Directory.Exists(VozPersonagem.PastaVozes))
                foreach (var d in Directory.GetDirectories(VozPersonagem.PastaVozes))
                {
                    var id = Path.GetFileName(d); if (!IdSeguro(id) || !Directory.EnumerateFiles(d).Any()) continue;
                    Pasta("personagens", id, "voz", nomes.GetValueOrDefault(id) ?? conhecidos.GetValueOrDefault(id) ?? id, d);
                }
            // 🏞 cenários da paróquia
            if (Directory.Exists(Cenarios.PastaMeus))
                foreach (var d in Directory.GetDirectories(Cenarios.PastaMeus))
                {
                    var id = Path.GetFileName(d); if (!IdSeguro(id) || !File.Exists(Path.Combine(d, "cenario.json"))) continue;
                    Pasta("cenarios", id, "", NomeJson(Path.Combine(d, "cenario.json")) ?? id, d);
                }
            // 🖼 artes (projetos editáveis)
            if (Directory.Exists(Imagens.PastaProjetos))
                foreach (var f in Directory.GetFiles(Imagens.PastaProjetos, "*.json"))
                {
                    var id = Path.GetFileNameWithoutExtension(f); if (!IdSeguro(id)) continue;
                    var (t, a) = Medir(f, false);
                    l.Add(new Local { Tipo = "artes", Id = id, Parte = "", Nome = id, Caminho = f, Tamanho = t, Assinatura = a });
                }
            // ✂ cortes prontos e 🖼 imagens prontas (na pasta do Studio)
            try { if (Directory.Exists(PastaCortes)) foreach (var f in Directory.GetFiles(PastaCortes, "*.mp4").Where(x => !x.EndsWith(".parcial.mp4", StringComparison.OrdinalIgnoreCase))) Arq("cortes", f); } catch { }
            try { if (Directory.Exists(PastaProntas)) foreach (var f in Directory.GetFiles(PastaProntas).Where(x => ExtImagem.Contains(Path.GetExtension(x).ToLowerInvariant()))) Arq("imagens", f); } catch { }
            return l;
        }

        // ------------------------------------------------------------------ o que foi sincronizado (por item e parte)
        sealed class Marca { public string Local { get; set; } = ""; public long Remoto { get; set; } }
        static Dictionary<string, Marca> marcas = LerMarcas();
        static Dictionary<string, Marca> LerMarcas()
        {
            try { if (File.Exists(ArqEstado)) return JsonSerializer.Deserialize<Dictionary<string, Marca>>(File.ReadAllText(ArqEstado)) ?? new(); } catch { }
            return new();
        }
        static void GravarMarcas() { try { lock (marcas) File.WriteAllText(ArqEstado, JsonSerializer.Serialize(marcas, new JsonSerializerOptions { WriteIndented = true })); } catch (Exception e) { Registro.Erro("gravar paroquia.json", e); } }
        static string Chave(string tipo, string id, string parte) => tipo + "/" + id + "/" + parte;

        // situação de cada parte, para a tela
        public static object Lista()
        {
            var locais = Locais();
            List<Remoto> remotos; lock (listaNuvem) remotos = listaNuvem.Values.SelectMany(x => x).ToList();
            var chaves = locais.Select(x => (x.Tipo, x.Id, x.Parte)).Union(remotos.Select(x => (x.Tipo, x.Id, x.Parte))).Distinct().ToList();
            var itens = new List<object>();
            foreach (var (tipo, id, parte) in chaves)
            {
                var lo = locais.FirstOrDefault(x => x.Tipo == tipo && x.Id == id && x.Parte == parte);
                var re = remotos.FirstOrDefault(x => x.Tipo == tipo && x.Id == id && x.Parte == parte);
                Marca mk; lock (marcas) marcas.TryGetValue(Chave(tipo, id, parte), out mk);
                string sit;
                if (lo != null && re == null) sit = "so-aqui";
                else if (lo == null) sit = "so-nuvem";
                else if (mk == null) sit = "os-dois";                                  // nunca sincronizado daqui: a pessoa decide
                else
                {
                    bool mudouAqui = mk.Local != lo.Assinatura, mudouLa = mk.Remoto != re.Mtime;
                    sit = mudouAqui && mudouLa ? "os-dois" : mudouAqui ? "mudou-aqui" : mudouLa ? "nuvem-nova" : "igual";
                }
                itens.Add(new
                {
                    tipo, id, parte, nome = lo?.Nome ?? re?.Nome ?? id, sit,
                    aqui = lo?.Tamanho ?? -1, nuvem = re?.Tamanho ?? -1,
                    quando = re == null ? "" : DateTimeOffset.FromUnixTimeMilliseconds(re.Mtime).LocalDateTime.ToString("dd/MM HH:mm"), pc = re?.Pc ?? "",
                });
            }
            return new
            {
                tipo = "parLista", itens, lida = Lida?.ToString("dd/MM HH:mm") ?? "",
                conectado = Conectado, fonte = Fonte, conta = Conta, propria = Propria() != null, temCliente = TemCliente,
                principal = Principal, contaNome = Program.ContaNome, clienteDoMidias = !Principal && Propria() == null && clienteEscolhido == null && DoMidias() != null ? ClienteDoMidias : "",
                ocupado = Ocupado, estado = Estado, porcento = Porcento,
            };
        }
        public static object Andamento() => new { tipo = "parAndamento", ocupado = Ocupado, estado = Estado, porcento = Porcento, erro = UltimoErro, ok = UltimoOk };

        // ------------------------------------------------------------------ mandar
        public static Task Mandar(string tipo, string id, string[] partes, Action fim) => Trabalhar(async () =>
        {
            var locais = Locais();
            int feitos = 0;
            foreach (var parte in partes)
            {
                var lo = locais.FirstOrDefault(x => x.Tipo == tipo && x.Id == id && x.Parte == parte) ?? throw new Exception("não achei aqui: " + id + (parte != "" ? " (" + parte + ")" : ""));
                var rotulo = lo.Nome + (parte != "" ? " (" + Parte(parte) + ")" : "");
                string arq; bool temporario;
                if (tipo == "personagens" || tipo == "cenarios" || tipo == "artes")
                {
                    Estado = "Preparando " + rotulo + "…"; Porcento = -1;
                    arq = Empacotar(tipo, lo); temporario = true;
                }
                else { arq = lo.Caminho; temporario = false; }
                try
                {
                    var nomeNuvem = tipo switch
                    {
                        "personagens" => $"{id}.{parte}.zip",
                        "cenarios" => id + ".zip",
                        "artes" => id + ".zip",
                        _ => id,
                    };
                    var ap = new Dictionary<string, string> { ["tipo"] = tipo, ["id"] = Curto(id), ["parte"] = parte, ["nome"] = Curto(lo.Nome), ["pc"] = Curto(Environment.MachineName) };
                    var re = AchaRemoto(tipo, id, parte);
                    var mtime = await Subir(await PastaDo(tipo), re?.FileId, nomeNuvem, ap, arq, "Mandando " + rotulo);
                    lock (marcas) marcas[Chave(tipo, id, parte)] = new Marca { Local = Medir(lo.Caminho, lo.Pasta).ass, Remoto = mtime };
                    GravarMarcas();
                    feitos++;
                    Registro.Info($"☁ paróquia: mandado {tipo}/{id}{(parte != "" ? "/" + parte : "")} ({new FileInfo(arq).Length / 1048576.0:0.0} MB)");
                }
                finally { if (temporario) try { File.Delete(arq); } catch { } }
            }
            await AtualizarLista();
            return $"{feitos} {(feitos == 1 ? "item mandado" : "itens mandados")} para {ANuvem}.";
        }, fim);

        static string Curto(string s) { s ??= ""; while (Encoding.UTF8.GetByteCount(s) > 100) s = s[..^1]; return s; }
        static string Parte(string p) => p switch { "2d" => "2-D", "3d" => "3-D", "voz" => "voz", _ => p };

        static string Empacotar(string tipo, Local lo)
        {
            Directory.CreateDirectory(PastaTmp);
            var zip = Path.Combine(PastaTmp, Guid.NewGuid().ToString("N") + ".zip");
            if (tipo == "artes")
            {
                // o projeto + as fotos que ele usa (+ os nomes delas)
                var json = File.ReadAllText(lo.Caminho);
                var fotos = new HashSet<string>();
                try { foreach (var c in JsonNode.Parse(json)?["camadas"]?.AsArray() ?? new JsonArray()) { var f = (string)c?["foto"]; if (!string.IsNullOrEmpty(f) && IdSeguro(f)) fotos.Add(f); } } catch { }
                using var z = ZipFile.Open(zip, ZipArchiveMode.Create);
                z.CreateEntryFromFile(lo.Caminho, "projeto.json", CompressionLevel.Optimal);
                var nomes = new Dictionary<string, string>();
                Dictionary<string, string> todos = null;
                try { var an = Path.Combine(Imagens.Pasta, "nomes.json"); if (File.Exists(an)) todos = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(an)); } catch { }
                foreach (var f in fotos)
                {
                    var arq = Path.Combine(Imagens.PastaFotos, f);
                    if (!File.Exists(arq)) continue;
                    z.CreateEntryFromFile(arq, "fotos/" + f, CompressionLevel.NoCompression);
                    if (todos != null && todos.TryGetValue(f, out var n)) nomes[f] = n;
                }
                using (var w = new StreamWriter(z.CreateEntry("nomes.json").Open(), new UTF8Encoding(false))) w.Write(JsonSerializer.Serialize(nomes));
                return zip;
            }
            ZipFile.CreateFromDirectory(lo.Caminho, zip, CompressionLevel.Fastest, false);
            return zip;
        }

        // envio retomável em pedaços (arquivos de centenas de MB), com o andamento
        static async Task<long> Subir(string pasta, string fileId, string nome, Dictionary<string, string> ap, string arq, string rotulo)
        {
            var tam = new FileInfo(arq).Length;
            if (tam == 0) throw new Exception("arquivo vazio: " + nome);
            var tipoMime = nome.EndsWith(".zip") ? "application/zip" : nome.EndsWith(".mp4") ? "video/mp4" : nome.EndsWith(".png") ? "image/png" : nome.EndsWith(".jpg") || nome.EndsWith(".jpeg") ? "image/jpeg" : "application/octet-stream";
            object meta = fileId == null ? new { name = nome, parents = new[] { pasta }, appProperties = ap } : new { name = nome, appProperties = ap };
            var ini = await Pedir(() =>
            {
                var req = new HttpRequestMessage(fileId == null ? HttpMethod.Post : HttpMethod.Patch,
                    ApiUpload + "files" + (fileId == null ? "" : "/" + fileId) + "?uploadType=resumable&fields=id,modifiedTime")
                { Content = new StringContent(JsonSerializer.Serialize(meta), Encoding.UTF8, "application/json") };
                req.Headers.Add("X-Upload-Content-Type", tipoMime);
                req.Headers.Add("X-Upload-Content-Length", tam.ToString());
                return req;
            });
            var sessao = ini.Headers.Location ?? throw new Exception("o Google Drive não abriu o envio");
            using var fs = new FileStream(arq, FileMode.Open, FileAccess.Read, FileShare.Read);
            long enviado = 0; var buf = new byte[Pedaco];
            while (true)
            {
                Porcento = tam == 0 ? 100 : (int)(enviado * 100 / tam);
                Estado = $"{rotulo}… {enviado / 1048576.0:0} de {tam / 1048576.0:0} MB";
                int n = 0;
                fs.Position = enviado;
                while (n < buf.Length) { var k = await fs.ReadAsync(buf.AsMemory(n, buf.Length - n)); if (k == 0) break; n += k; }
                HttpResponseMessage r = null; bool retomar = false;
                for (int t = 0; t < 6; t++)
                {
                    r = null;
                    try
                    {
                        var req = new HttpRequestMessage(HttpMethod.Put, sessao) { Content = new ByteArrayContent(buf, 0, n) };
                        req.Content.Headers.ContentRange = new ContentRangeHeaderValue(enviado, enviado + n - 1, tam);
                        r = await grande.SendAsync(req);
                        if ((int)r.StatusCode == 308 || r.IsSuccessStatusCode) break;
                        if ((int)r.StatusCode < 500 && (int)r.StatusCode != 429) throw new Exception($"Google Drive ({(int)r.StatusCode}): " + await r.Content.ReadAsStringAsync());
                    }
                    catch (HttpRequestException) { }
                    catch (TaskCanceledException) { }
                    r = null;
                    // caiu no meio: pergunta ao Drive até onde chegou e segue dali
                    await Task.Delay(2000 * (t + 1));
                    try
                    {
                        var st = new HttpRequestMessage(HttpMethod.Put, sessao) { Content = new ByteArrayContent(Array.Empty<byte>()) };
                        st.Content.Headers.TryAddWithoutValidation("Content-Range", "bytes */" + tam);
                        var rs = await grande.SendAsync(st);
                        if (rs.IsSuccessStatusCode) { r = rs; break; }
                        if ((int)rs.StatusCode == 308) { enviado = Recebido(rs); retomar = true; break; }
                    }
                    catch (HttpRequestException) { }
                    catch (TaskCanceledException) { }
                }
                if (retomar) continue;
                if (r == null) throw new Exception("a internet caiu e o envio não voltou (tente de novo)");
                if (r.IsSuccessStatusCode)
                {
                    var d = JsonNode.Parse(await r.Content.ReadAsStringAsync());
                    Porcento = 100;
                    return Ms((string)d["modifiedTime"]);
                }
                enviado = Recebido(r);
            }
        }
        static long Recebido(HttpResponseMessage r)
        {
            // "Range: bytes=0-12345" → o próximo byte é 12346
            if (r.Headers.TryGetValues("Range", out var v))
            {
                var s = v.FirstOrDefault() ?? ""; var i = s.LastIndexOf('-');
                if (i > 0 && long.TryParse(s[(i + 1)..], out var fim)) return fim + 1;
            }
            return 0;
        }

        // ------------------------------------------------------------------ baixar
        public static Task Baixar(string tipo, string id, string[] partes, Action fim) => Trabalhar(async () =>
        {
            int feitos = 0;
            foreach (var parte in partes)
            {
                var re = AchaRemoto(tipo, id, parte) ?? throw new Exception("não está mais na nuvem: " + id);
                var rotulo = re.Nome + (parte != "" ? " (" + Parte(parte) + ")" : "");
                Directory.CreateDirectory(PastaTmp);
                var tmp = Path.Combine(PastaTmp, Guid.NewGuid().ToString("N") + ".baixando");
                try
                {
                    await Descer(re, tmp, "Baixando " + rotulo);
                    Estado = "Guardando " + rotulo + "…"; Porcento = -1;
                    var destino = Instalar(tipo, id, parte, tmp);
                    var lo = Locais().FirstOrDefault(x => x.Tipo == tipo && x.Id == id && x.Parte == parte);
                    lock (marcas) marcas[Chave(tipo, id, parte)] = new Marca { Local = lo?.Assinatura ?? "", Remoto = re.Mtime };
                    GravarMarcas();
                    feitos++;
                    Registro.Info($"☁ paróquia: baixado {tipo}/{id}{(parte != "" ? "/" + parte : "")} → {destino}");
                }
                finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
            }
            return $"{feitos} {(feitos == 1 ? "item baixado" : "itens baixados")} {DaNuvem}.";
        }, fim);

        static async Task Descer(Remoto re, string destino, string rotulo)
        {
            using var r = await Pedir(() => new HttpRequestMessage(HttpMethod.Get, Api + "files/" + re.FileId + "?alt=media"), baixa);
            var total = r.Content.Headers.ContentLength ?? re.Tamanho;
            await using var s = await r.Content.ReadAsStreamAsync();
            await using var o = new FileStream(destino, FileMode.Create, FileAccess.Write, FileShare.None);
            var buf = new byte[1 << 20]; long feito = 0; int n;
            while ((n = await s.ReadAsync(buf)) > 0)
            {
                await o.WriteAsync(buf.AsMemory(0, n)); feito += n;
                Porcento = total > 0 ? (int)(feito * 100 / total) : -1;
                Estado = $"{rotulo}… {feito / 1048576.0:0} de {total / 1048576.0:0} MB";
            }
        }

        static void ParaLixeira(string caminho)
        {
            if (Directory.Exists(caminho)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(caminho, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            else if (File.Exists(caminho)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(caminho, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        }

        // abre o .zip numa pasta de passagem, conferindo cada caminho (nada sai da pasta), e só então troca
        static string Extrair(string zip)
        {
            var dir = Path.Combine(PastaTmp, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var raiz = Path.GetFullPath(dir) + Path.DirectorySeparatorChar;
            using var z = ZipFile.OpenRead(zip);
            foreach (var e in z.Entries)
            {
                var alvo = Path.GetFullPath(Path.Combine(dir, e.FullName));
                if (!alvo.StartsWith(raiz, StringComparison.OrdinalIgnoreCase)) throw new Exception("pacote com caminho estranho: recusado");
                if (e.FullName.EndsWith("/") || e.FullName.EndsWith("\\")) { Directory.CreateDirectory(alvo); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(alvo));
                e.ExtractToFile(alvo, true);
            }
            return dir;
        }

        static string Instalar(string tipo, string id, string parte, string baixado)
        {
            if (!IdSeguro(id)) throw new Exception("nome inválido vindo da nuvem: " + id);
            if (tipo == "cortes" || tipo == "imagens")
            {
                var pasta = tipo == "cortes" ? PastaCortes : PastaProntas;
                if (tipo == "imagens" && !ExtImagem.Contains(Path.GetExtension(id).ToLowerInvariant())) throw new Exception("não é imagem: " + id);
                if (tipo == "cortes" && !id.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)) throw new Exception("não é vídeo: " + id);
                Directory.CreateDirectory(pasta);
                var dest = Path.Combine(pasta, id);
                ParaLixeira(dest);
                File.Move(baixado, dest);
                return dest;
            }
            var dir = Extrair(baixado);
            try
            {
                if (tipo == "artes")
                {
                    var proj = Path.Combine(dir, "projeto.json");
                    if (!File.Exists(proj)) throw new Exception("pacote de arte sem o projeto");
                    JsonNode.Parse(File.ReadAllText(proj));                           // tem de ser JSON
                    Directory.CreateDirectory(Imagens.PastaProjetos); Directory.CreateDirectory(Imagens.PastaFotos);
                    var fotos = Path.Combine(dir, "fotos");
                    if (Directory.Exists(fotos))
                        foreach (var f in Directory.GetFiles(fotos))
                        {
                            var n = Path.GetFileName(f);
                            if (!Imagens.Ext.Contains(Path.GetExtension(n).ToLowerInvariant())) continue;
                            var alvo = Path.Combine(Imagens.PastaFotos, n);
                            if (!File.Exists(alvo)) File.Copy(f, alvo);                // a mesma foto tem o mesmo nome (resumo do conteúdo)
                        }
                    try
                    {
                        var an = Path.Combine(dir, "nomes.json"); var meus = Path.Combine(Imagens.Pasta, "nomes.json");
                        if (File.Exists(an))
                        {
                            var vindos = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(an)) ?? new();
                            var atuais = File.Exists(meus) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(meus)) ?? new() : new();
                            foreach (var kv in vindos) if (!atuais.ContainsKey(kv.Key) && IdSeguro(kv.Key)) atuais[kv.Key] = kv.Value;
                            File.WriteAllText(meus, JsonSerializer.Serialize(atuais), new UTF8Encoding(false));
                        }
                    }
                    catch { }
                    var dest = Path.Combine(Imagens.PastaProjetos, id + ".json");
                    ParaLixeira(dest);
                    File.Copy(proj, dest);
                    return dest;
                }
                string pastaFinal = tipo == "cenarios" ? Path.Combine(Cenarios.PastaMeus, id)
                    : parte == "2d" ? Path.Combine(CriarPersonagem.PastaMeus, id)
                    : parte == "3d" ? Path.Combine(Anima3D.PastaPacotes, id)
                    : parte == "voz" ? Path.Combine(VozPersonagem.PastaVozes, id)
                    : throw new Exception("parte desconhecida: " + parte);
                var marca = tipo == "cenarios" ? "cenario.json" : parte == "2d" ? "personagem.json" : parte == "3d" ? "personagem3d.json" : null;
                if (marca != null && !File.Exists(Path.Combine(dir, marca))) throw new Exception("pacote incompleto (falta " + marca + ")");
                Directory.CreateDirectory(Path.GetDirectoryName(pastaFinal));
                ParaLixeira(pastaFinal);
                Directory.Move(dir, pastaFinal);
                dir = null;
                return pastaFinal;
            }
            finally { if (dir != null) try { Directory.Delete(dir, true); } catch { } }
        }

        // ------------------------------------------------------------------ tirar da nuvem (vai para a lixeira do Drive)
        public static Task Tirar(string tipo, string id, string[] partes, Action fim) => Trabalhar(async () =>
        {
            int n = 0;
            foreach (var parte in partes)
            {
                var re = AchaRemoto(tipo, id, parte); if (re == null) continue;
                Estado = "Tirando da nuvem: " + re.Nome + "…";
                await Pedir(() => new HttpRequestMessage(HttpMethod.Patch, Api + "files/" + re.FileId + "?fields=id")
                { Content = new StringContent("{\"trashed\":true}", Encoding.UTF8, "application/json") });
                lock (marcas) marcas.Remove(Chave(tipo, id, parte));
                n++;
                Registro.Info($"☁ paróquia: tirado da nuvem {tipo}/{id}{(parte != "" ? "/" + parte : "")}");
            }
            GravarMarcas();
            await AtualizarLista();
            return n == 0 ? "Nada a tirar." : "Tirado da nuvem (fica na lixeira do Google Drive por 30 dias).";
        }, fim);

        public static Task Ler(Action fim) => Trabalhar(async () => { Estado = "Lendo " + ANuvem + "…"; await AtualizarLista(); return ""; }, fim);

        // ------------------------------------------------------------------ (23/12/2026) 🧸 Publicar no site (área Infantil)
        // O vídeo vai para "Studio/Infantil/<pedido>.mp4" e um pedido "<pedido>.json" (título, descrição, estado "pedido").
        // O Clara Mídias (o computador ligado às redes) publica no YouTube marcado como "feito para crianças" e o Clara Press
        // põe na área Infantil do site. Não entra na lista do ☁ Paróquia (não é um tipo de lá).
        static string ArqInfantil => Path.Combine(Program.PastaDados, "infantil-enviados.json");
        public static Dictionary<string, string> InfantilEnviados()
        {
            try { return File.Exists(ArqInfantil) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(ArqInfantil)) ?? new() : new(); } catch { return new(); }
        }
        public static Task MandarInfantil(string video, string titulo, string descricao, Action fim) => Trabalhar(async () =>
        {
            if (!File.Exists(video)) throw new Exception("o vídeo não está mais na pasta");
            titulo = (titulo ?? "").Trim(); descricao = (descricao ?? "").Trim();
            if (titulo == "") throw new Exception("falta o título");
            if (titulo.Length > 90) titulo = titulo[..90];
            if (descricao.Length > 400) descricao = descricao[..400];
            var pid = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..6];
            var pasta = await PastaDo("infantil");
            var ap = new Dictionary<string, string> { ["tipo"] = "infantil", ["pedido"] = pid, ["pc"] = Curto(Environment.MachineName) };
            await Subir(pasta, null, pid + ".mp4", ap, video, "Mandando o vídeo");
            // o pedido vai por último: o Clara Mídias só pega quando o vídeo já está inteiro na nuvem
            var json = JsonSerializer.Serialize(new { id = pid, titulo, descricao, criado = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"), pc = Environment.MachineName, video = pid + ".mp4", arquivo = Path.GetFileName(video), estado = "pedido" },
                new JsonSerializerOptions { WriteIndented = true });
            var tmp = Path.Combine(Path.GetTempPath(), "clara-studio-" + pid + ".json");
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            try { await Subir(pasta, null, pid + ".json", ap, tmp, "Mandando o pedido"); } finally { try { File.Delete(tmp); } catch { } }
            var env = InfantilEnviados(); env[Path.GetFileName(video)] = pid;
            File.WriteAllText(ArqInfantil, JsonSerializer.Serialize(env, new JsonSerializerOptions { WriteIndented = true }));
            Registro.Info($"🧸 infantil: mandado para o site \"{titulo}\" ({new FileInfo(video).Length / 1048576.0:0.0} MB, pedido {pid})");
            return "🧸 Vídeo mandado. O Clara Mídias publica no YouTube (feito para crianças) e o Clara Press põe na área Infantil do site.";
        }, fim);

        // situação dos pedidos na nuvem (pedido → estado), para a lista da aba 🎭
        public static async Task<Dictionary<string, string>> InfantilEstados()
        {
            var r = new Dictionary<string, string>();
            if (!Conectado) return r;
            var pasta = await PastaDo("infantil");
            var d = await Json(() => new HttpRequestMessage(HttpMethod.Get, Api + "files?pageSize=1000&fields=files(id,name)&q=" + Uri.EscapeDataString($"'{pasta}' in parents and trashed=false and name contains '.json'")));
            foreach (var f in d["files"]?.AsArray() ?? new JsonArray())
                try
                {
                    var o = JsonNode.Parse(await (await Pedir(() => new HttpRequestMessage(HttpMethod.Get, Api + "files/" + (string)f["id"] + "?alt=media"))).Content.ReadAsStringAsync());
                    var id = (string)o?["id"]; if (!string.IsNullOrEmpty(id)) r[id] = (string)o["estado"] ?? "";
                }
                catch { }
            return r;
        }

        // ------------------------------------------------------------------ (23/12/2026) 📰 Tirinhas aprovadas → Studio/Tirinhas
        // A imagem <aaaa-mm-dd>.jpg e a lista "tirinhas.json" (data, santo, título, arquivo, texto alternativo), que o Clara Press lê.
        static async Task<string> AcharArquivo(string pasta, string nome)
        {
            var d = await Json(() => new HttpRequestMessage(HttpMethod.Get, Api + "files?fields=files(id)&q=" + Uri.EscapeDataString($"name='{Q(nome)}' and trashed=false and '{pasta}' in parents")));
            var l = d["files"]?.AsArray(); return l != null && l.Count > 0 ? (string)l[0]["id"] : null;
        }
        static async Task MudarIndiceTirinhas(string pasta, Action<List<JsonObject>> mudar)
        {
            var id = await AcharArquivo(pasta, "tirinhas.json");
            var lista = new List<JsonObject>();
            if (id != null)
                try
                {
                    var t = await (await Pedir(() => new HttpRequestMessage(HttpMethod.Get, Api + "files/" + id + "?alt=media"))).Content.ReadAsStringAsync();
                    foreach (var x in JsonNode.Parse(t)?["lista"]?.AsArray() ?? new JsonArray()) if (x is JsonObject o) lista.Add((JsonObject)JsonNode.Parse(o.ToJsonString()));
                }
                catch (Exception e) { Registro.Info("📰 lista das tirinhas ilegível, refeita: " + e.Message); }
            mudar(lista);
            var corte = DateTime.Today.AddDays(-400).ToString("yyyy-MM-dd");
            lista = lista.Where(x => string.CompareOrdinal((string)x["data"] ?? "", corte) >= 0).OrderBy(x => (string)x["data"]).ToList();
            var json = new JsonObject { ["gerado"] = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"), ["lista"] = new JsonArray(lista.Select(x => (JsonNode)x).ToArray()) }.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            var tmp = Path.Combine(Path.GetTempPath(), "clara-tirinhas-" + Guid.NewGuid().ToString("N")[..6] + ".json");
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            try { await Subir(pasta, id, "tirinhas.json", new Dictionary<string, string> { ["tipo"] = "tirinhas", ["pc"] = Curto(Environment.MachineName) }, tmp, "Atualizando a lista das tirinhas"); }
            finally { try { File.Delete(tmp); } catch { } }
        }
        public static Task MandarTirinha(DateTime dia, string jpg, string santo, string titulo, string alt, Action fim) => Trabalhar(async () =>
        {
            var data = dia.ToString("yyyy-MM-dd"); var nome = data + ".jpg";
            var pasta = await PastaDo("tirinhas");
            var ja = await AcharArquivo(pasta, nome);
            await Subir(pasta, ja, nome, new Dictionary<string, string> { ["tipo"] = "tirinha", ["data"] = data, ["pc"] = Curto(Environment.MachineName) }, jpg, "Mandando a tirinha");
            await MudarIndiceTirinhas(pasta, l =>
            {
                l.RemoveAll(x => (string)x["data"] == data);
                l.Add(new JsonObject { ["data"] = data, ["santo"] = santo, ["titulo"] = titulo, ["arquivo"] = nome, ["alt"] = alt, ["aprovada"] = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"), ["pc"] = Environment.MachineName });
            });
            Registro.Info($"📰 tirinha aprovada e mandada: {data} {santo}");
            return $"✅ Aprovada: a tirinha de {dia:dd/MM} ({santo}) já está na nuvem; o Clara Press põe no site no dia.";
        }, fim);
        public static Task TirarTirinha(DateTime dia, Action fim) => Trabalhar(async () =>
        {
            var data = dia.ToString("yyyy-MM-dd");
            var pasta = await PastaDo("tirinhas");
            await MudarIndiceTirinhas(pasta, l => l.RemoveAll(x => (string)x["data"] == data));
            var id = await AcharArquivo(pasta, data + ".jpg");
            if (id != null) await Pedir(() => new HttpRequestMessage(HttpMethod.Patch, Api + "files/" + id) { Content = new StringContent("{\"trashed\":true}", Encoding.UTF8, "application/json") });
            Registro.Info($"📰 tirinha tirada da nuvem: {data}");
            return $"↩ A tirinha de {dia:dd/MM} saiu da nuvem (o Clara Press tira do site na próxima leitura).";
        }, fim);

        static async Task Trabalhar(Func<Task<string>> tarefa, Action fim)
        {
            if (Ocupado) { UltimoErro = "espere terminar: " + Estado; fim?.Invoke(); return; }
            Ocupado = true; UltimoErro = ""; UltimoOk = ""; Porcento = -1;
            try { UltimoOk = await Task.Run(tarefa); }
            catch (Exception e) { UltimoErro = e.Message; Registro.Erro("☁ paróquia", e); }
            finally
            {
                Ocupado = false; Estado = ""; Porcento = -1;
                try { if (Directory.Exists(PastaTmp)) foreach (var d in Directory.GetDirectories(PastaTmp)) Directory.Delete(d, true); } catch { }
                fim?.Invoke();
            }
        }
    }
}
