// Teste do 🧊 3-D sem a tela (só com STUDIO_DADOS = uma cópia dos dados): ClaraStudio.exe --teste-3d <roteiro.json>
// Faz o que a pessoa faria na tela: lê os pacotes do Grok, marca olhos e boca, monta o 3-D de cada personagem,
// lê o roteiro do arquivo (PDF/Word) e gera o vídeo da conversa. Andamento e erros em <roteiro>.log.
//   { "personagens": [ { "id", "novo3d": bool, "pacote": zip ou pasta (opcional), "olhos": [8 números], "boca": [4] } ],
//     "roteiro": arquivo, "falas": [ { "quem", "juntos": [ids], "texto", "gesto", "voz", "vozWindows" } ] (se não usar o roteiro),
//     "gestos": [ por fala ], "vozes": { id: { "voz", "vozWindows" } }, "cenario", "tempo", "deitado", "saida" }
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace MiguelAngelusStudio
{
    static class Teste3D
    {
        public static int Rodar(string arq)
        {
            var log = Path.ChangeExtension(arq, ".log");
            void L(string s) { File.AppendAllText(log, DateTime.Now.ToString("HH:mm:ss ") + s + Environment.NewLine); }
            File.WriteAllText(log, "");
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(arq));
                var r = doc.RootElement;
                string S(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                foreach (var p in r.GetProperty("personagens").EnumerateArray())
                {
                    var id = S(p, "id");
                    if (p.TryGetProperty("novo3d", out var n3) && n3.ValueKind == JsonValueKind.True) id = CriarPersonagem.Novo3D(id);
                    L("personagem " + id);
                    if (S(p, "pacote") is string pac) L("  pacote: " + CriarPersonagem.Pacote(id, pac));
                    if (p.TryGetProperty("olhos", out var ol))
                    {
                        CriarPersonagem.Marcar(id, ol.EnumerateArray().Select(x => x.GetDouble()).ToArray(), p.GetProperty("boca").EnumerateArray().Select(x => x.GetDouble()).ToArray());
                        L("  marcado");
                    }
                    // folhas avulsas, como na tela (ex.: { "qual": "gesto:rezando", "arquivo": "…png" })
                    if (p.TryGetProperty("folhas", out var fs))
                        foreach (var fo in fs.EnumerateArray()) { CriarPersonagem.Folha(id, S(fo, "qual"), S(fo, "arquivo")); L("  folha " + S(fo, "qual")); }
                    if (p.TryGetProperty("montar", out var mo) && mo.ValueKind == JsonValueKind.False) { L("  (já montado)"); continue; }
                    var falta = CriarPersonagem.Falta(id); if (falta != null) throw new Exception(id + ": " + falta);
                    var fim = new ManualResetEventSlim();
                    CriarPersonagem.Montar(id, () => fim.Set());
                    while (!fim.Wait(5000)) L("  " + CriarPersonagem.Estado);
                    L("  " + CriarPersonagem.Estado);
                    if (CriarPersonagem.Estado.StartsWith("⚠")) throw new Exception("montar " + id);
                }
                // o roteiro: o texto do arquivo, separado em falas pela tela (aqui, as falas já vêm no json; o texto vai para o log)
                if (S(r, "roteiro") is string rot) File.WriteAllText(Path.ChangeExtension(arq, ".roteiro.txt"), TextoRoteiro.Ler(rot));
                var vozes = r.TryGetProperty("vozes", out var vz) ? vz : default;
                (string voz, string win) VozDe(string id) => vozes.ValueKind == JsonValueKind.Object && vozes.TryGetProperty(id, out var v) ? (S(v, "voz") ?? "personagem", S(v, "vozWindows")) : ("personagem", null);
                var falas = new List<Bonequinhos.Fala>();
                foreach (var f in r.GetProperty("falas").EnumerateArray())
                {
                    var q = S(f, "quem"); var (v, w) = VozDe(q);
                    var fala = new Bonequinhos.Fala { Quem = q, Texto = S(f, "texto"), Gesto = S(f, "gesto") ?? "", Voz = v, VozWindows = w, Expressao = 0.6 };
                    if (f.TryGetProperty("juntos", out var ju))
                        foreach (var j in ju.EnumerateArray()) { var (vj, wj) = VozDe(j.GetString()); fala.Juntos.Add(new Bonequinhos.Fala { Quem = j.GetString(), Texto = fala.Texto, Voz = vj, VozWindows = wj, Expressao = 0.6 }); }
                    falas.Add(fala);
                }
                var ped = new Bonequinhos.Pedido
                {
                    Falas = falas, Falante = falas[0].Quem, Texto = string.Join(" ", falas.Select(f => f.Texto)),
                    Cenario = S(r, "cenario"), Tempo = S(r, "tempo") ?? "", Deitado = r.TryGetProperty("deitado", out var dt) && dt.ValueKind == JsonValueKind.True,
                    Em3D = true, Saida = S(r, "saida")
                };
                var ok = new ManualResetEventSlim(); string erro = null;
                Bonequinhos.Iniciar(ped, Config.Cod(), (a, e) => { erro = e; ok.Set(); });
                string ult = "";
                while (!ok.Wait(5000)) { var e = Bonequinhos.Estado; if (e != ult) { L("vídeo: " + e); ult = e; } }
                L(erro == null ? "PRONTO " + ped.Saida : "ERRO " + erro);
                return erro == null ? 0 : 1;
            }
            catch (Exception e) { L("ERRO " + e); return 1; }
        }
    }
}
