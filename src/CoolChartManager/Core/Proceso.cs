using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace CoolChartManager.Core
{
    public sealed class ResultadoProceso
    {
        public int Codigo;
        public string Salida = "";
        public string Errores = "";

        public bool Bien { get { return Codigo == 0; } }

        // Las ultimas lineas de stderr: es donde ffmpeg y yt-dlp dicen por
        // que fallaron, y el principio suele ser solo la cabecera.
        public string Cola(int lineas = 6)
        {
            string[] l = (Errores ?? "").Replace("\r", "").Split(new[] { '\n' },
                StringSplitOptions.RemoveEmptyEntries);
            int desde = Math.Max(0, l.Length - lineas);
            return string.Join(" | ", l, desde, l.Length - desde);
        }
    }

    // Programas externos (ffmpeg, ffprobe, yt-dlp). Siempre sincronos: se
    // llaman desde el hilo de la tarea, nunca desde la interfaz.
    public static class Proceso
    {
        // Comillas al estilo de CommandLineToArgvW, que es como leen sus
        // argumentos ffmpeg y yt-dlp. Hace falta por las rutas con espacios,
        // comillas o barras al final ("C:\Songs\").
        public static string Citar(string arg)
        {
            if (arg == null)
            {
                return "\"\"";
            }
            if (arg.Length > 0 && arg.IndexOfAny(new[] { ' ', '\t', '"', '\n' }) < 0)
            {
                return arg;
            }
            StringBuilder sb = new StringBuilder("\"");
            int barras = 0;
            foreach (char c in arg)
            {
                if (c == '\\')
                {
                    barras++;
                    continue;
                }
                if (c == '"')
                {
                    sb.Append('\\', barras * 2 + 1);
                    sb.Append('"');
                }
                else
                {
                    sb.Append('\\', barras);
                    sb.Append(c);
                }
                barras = 0;
            }
            sb.Append('\\', barras * 2);
            sb.Append('"');
            return sb.ToString();
        }

        public static string Linea(IEnumerable<string> args)
        {
            List<string> partes = new List<string>();
            foreach (string a in args)
            {
                partes.Add(Citar(a));
            }
            return string.Join(" ", partes);
        }

        private static ProcessStartInfo Info(string exe, IEnumerable<string> args, Encoding enc,
                                             string carpeta)
        {
            ProcessStartInfo psi = new ProcessStartInfo(exe, Linea(args));
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.RedirectStandardInput = false;
            psi.StandardOutputEncoding = enc ?? new UTF8Encoding(false);
            psi.StandardErrorEncoding = enc ?? new UTF8Encoding(false);
            if (!string.IsNullOrEmpty(carpeta))
            {
                psi.WorkingDirectory = carpeta;
            }
            // yt-dlp es Python: sin esto escribe con la pagina de codigos de
            // la consola y los acentos llegan rotos.
            psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            psi.EnvironmentVariables["PYTHONUTF8"] = "1";
            return psi;
        }

        // Ejecuta y espera. Las lineas se pueden ir mirando segun llegan (para
        // el progreso); ademas quedan todas en el resultado.
        public static ResultadoProceso Ejecutar(string exe, IEnumerable<string> args,
            CancellationToken ct, Action<string> lineaSalida = null,
            Action<string> lineaError = null, Encoding enc = null, string carpeta = null)
        {
            ResultadoProceso r = new ResultadoProceso();
            StringBuilder salida = new StringBuilder();
            StringBuilder errores = new StringBuilder();
            using (Process p = new Process())
            {
                p.StartInfo = Info(exe, args, enc, carpeta);
                p.OutputDataReceived += delegate (object s, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    lock (salida) salida.AppendLine(e.Data);
                    if (lineaSalida != null)
                    {
                        try { lineaSalida(e.Data); } catch (Exception) { }
                    }
                };
                p.ErrorDataReceived += delegate (object s, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    lock (errores) errores.AppendLine(e.Data);
                    if (lineaError != null)
                    {
                        try { lineaError(e.Data); } catch (Exception) { }
                    }
                };
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                using (ct.Register(delegate { Matar(p); }))
                {
                    p.WaitForExit();
                }
                p.WaitForExit();      // vacia los eventos pendientes
                r.Codigo = p.ExitCode;
            }
            r.Salida = salida.ToString();
            r.Errores = errores.ToString();
            if (ct.IsCancellationRequested)
            {
                throw new CanceladoException();
            }
            return r;
        }

        // Para salidas binarias (audio decodificado): la salida estandar se
        // entrega como flujo y se lee mientras el programa escribe.
        public static ResultadoProceso EjecutarBinario(string exe, IEnumerable<string> args,
            Action<Stream> lector, CancellationToken ct)
        {
            ResultadoProceso r = new ResultadoProceso();
            StringBuilder errores = new StringBuilder();
            using (Process p = new Process())
            {
                p.StartInfo = Info(exe, args, null, null);
                p.ErrorDataReceived += delegate (object s, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    lock (errores)
                    {
                        // ffmpeg puede ser muy hablador; con el final basta
                        if (errores.Length > 64 * 1024) errores.Remove(0, 32 * 1024);
                        errores.AppendLine(e.Data);
                    }
                };
                p.Start();
                p.BeginErrorReadLine();
                using (ct.Register(delegate { Matar(p); }))
                {
                    try
                    {
                        lector(p.StandardOutput.BaseStream);
                    }
                    finally
                    {
                        // si el lector paro antes de tiempo, que no se quede
                        // el proceso esperando a que alguien lea
                        try
                        {
                            if (!p.HasExited)
                            {
                                p.StandardOutput.BaseStream.CopyTo(Stream.Null);
                            }
                        }
                        catch (Exception)
                        {
                        }
                        p.WaitForExit();
                    }
                }
                p.WaitForExit();
                r.Codigo = p.ExitCode;
            }
            r.Errores = errores.ToString();
            if (ct.IsCancellationRequested)
            {
                throw new CanceladoException();
            }
            return r;
        }

        // yt-dlp lanza ffmpeg como hijo: matar solo al padre dejaria el hijo
        // escribiendo en la carpeta de la cancion.
        private static void Matar(Process p)
        {
            try
            {
                if (p.HasExited)
                {
                    return;
                }
                ProcessStartInfo psi = new ProcessStartInfo("taskkill",
                    "/T /F /PID " + p.Id.ToString());
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                using (Process k = Process.Start(psi))
                {
                    k.WaitForExit(5000);
                }
            }
            catch (Exception)
            {
                try { p.Kill(); } catch (Exception) { }
            }
        }
    }
}
