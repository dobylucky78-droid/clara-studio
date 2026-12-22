// O motor de cortes do Cast (Motor\Vertical.cs, Motor\Cortes.cs, Rastreio\Rostos.cs) entra no Studio como está, sem cópia.
// Aqui ficam só os nomes que ele procura dentro do Cast (Program, Registro, Transmissor), apontando para o Studio.
// Se o Cast passar a usar outra coisa dele nesses arquivos, o Studio deixa de compilar e é aqui que se acrescenta.
using System;
using System.IO;

namespace MiguelAngelusCast
{
    static class Program
    {
        // (1.0.0) nos arquivos do Cast, o Program.Pasta só serve para achar a pasta "modelos" (o detector de rostos): aponta para onde ela estiver (📦 Componentes)
        public static string Pasta => MiguelAngelusStudio.Componentes.BaseModelos;
        public static string PastaDados => MiguelAngelusStudio.Program.PastaDados;
    }

    static class Registro
    {
        static readonly object trava = new object();
        static string arquivo;
        public static void Iniciar(string titulo)
        {
            var pasta = Path.Combine(Program.PastaDados, "registro");
            Directory.CreateDirectory(pasta);
            arquivo = Path.Combine(pasta, DateTime.Now.ToString("yyyy-MM-dd") + ".txt");
            Info(titulo + " abriu");
        }
        public static void Info(string t)
        {
            try { lock (trava) File.AppendAllText(arquivo, DateTime.Now.ToString("HH:mm:ss.fff ") + t + Environment.NewLine); } catch { }
        }
        public static void Erro(string onde, Exception e) => Info("ERRO (" + onde + "): " + e);
    }
}

namespace MiguelAngelusCast.Motor
{
    static class Transmissor
    {
        public static string Ffmpeg => MiguelAngelusStudio.Componentes.Ffmpeg;   // (1.0.0) baixado em 📦 Componentes
        // (13/12/2026) no Cast escolhe o FFmpeg compatível para NVIDIA de driver antigo; no Studio é sempre o próprio
        public static string FfmpegPara(string c) => Ffmpeg;
        // os mesmos parâmetros do Cast (Motor\Saida.cs)
        internal static string ArgsVideo(string c, int k) => c switch
        {
            "h264_mf" => $"-c:v h264_mf -rate_control cbr -scenario live_streaming -b:v {k}k",
            "libopenh264" => $"-c:v libopenh264 -rc_mode bitrate -b:v {k}k -allow_skip_frames 0",
            "h264_qsv" => $"-c:v h264_qsv -preset veryfast -look_ahead 0 -b:v {k}k -maxrate {k}k",
            "h264_nvenc" => $"-c:v h264_nvenc -preset p4 -tune ll -rc cbr -b:v {k}k",
            "h264_amf" => $"-c:v h264_amf -usage lowlatency -rc cbr -b:v {k}k",
            _ => $"-c:v {c} -b:v {k}k"
        };
    }
}
