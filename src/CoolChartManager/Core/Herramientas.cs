using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Threading;

namespace CoolChartManager.Core
{
    // Donde estan los programas externos y como conseguirlos.
    //
    // El programa es portable: todo lo suyo vive junto al .exe.
    //   tools\   ffmpeg.exe, ffprobe.exe, yt-dlp.exe y (opcional) deno.exe
    //   data\    ajustes, cache de vistas de YouTube y registros
    //
    // Si algo no esta en tools\, se busca en el PATH y en las instalaciones
    // habituales (C:\Program Files\ffmpeg), asi que en una maquina que ya
    // tenga ffmpeg no hace falta duplicarlo.
    public static class Herramientas
    {
        public const string UrlYtDlp =
            "https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe";
        public const string UrlFfmpeg =
            "https://github.com/yt-dlp/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip";
        public const string UrlDeno =
            "https://github.com/denoland/deno/releases/latest/download/deno-x86_64-pc-windows-msvc.zip";

        public static string CarpetaApp
        {
            get { return AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'); }
        }

        public static string CarpetaTools
        {
            get { return Path.Combine(CarpetaApp, "tools"); }
        }

        public static string CarpetaDatos
        {
            get
            {
                string d = Path.Combine(CarpetaApp, "data");
                try { Directory.CreateDirectory(d); } catch (Exception) { }
                return d;
            }
        }

        public static string Ffmpeg { get { return Buscar("ffmpeg.exe"); } }
        public static string Ffprobe { get { return Buscar("ffprobe.exe"); } }
        public static string YtDlp { get { return Buscar("yt-dlp.exe"); } }
        public static string Deno { get { return Buscar("deno.exe"); } }

        public static string Buscar(string exe)
        {
            List<string> sitios = new List<string>();
            sitios.Add(CarpetaTools);
            sitios.Add(CarpetaApp);
            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string p in path.Split(';'))
            {
                if (p.Trim().Length > 0) sitios.Add(p.Trim().Trim('"'));
            }
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            sitios.Add(Path.Combine(pf, "ffmpeg"));
            sitios.Add(Path.Combine(pf, "ffmpeg", "bin"));
            sitios.Add(@"C:\ffmpeg\bin");
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            sitios.Add(Path.Combine(local, "Microsoft", "WinGet", "Links"));
            foreach (string s in sitios)
            {
                try
                {
                    string r = Path.Combine(s, exe);
                    if (File.Exists(r)) return r;
                }
                catch (Exception)
                {
                }
            }
            return null;
        }

        // Para las herramientas que no pueden trabajar sin ellos.
        public static void Exigir(params string[] exes)
        {
            List<string> faltan = new List<string>();
            foreach (string e in exes)
            {
                if (Buscar(e) == null) faltan.Add(e);
            }
            if (faltan.Count > 0)
            {
                throw new InvalidOperationException("Falta " + string.Join(", ", faltan)
                    + ". Ve a \"Ajustes\" y pulsa \"Descargar herramientas\".");
            }
        }

        public static string Version(string exe)
        {
            string ruta = Buscar(exe);
            if (ruta == null) return null;
            try
            {
                string arg = exe.StartsWith("yt-dlp", StringComparison.OrdinalIgnoreCase)
                    ? "--version" : exe.StartsWith("deno", StringComparison.OrdinalIgnoreCase)
                    ? "--version" : "-version";
                ResultadoProceso r = Proceso.Ejecutar(ruta, new[] { arg }, CancellationToken.None);
                string linea = (r.Salida + r.Errores).Trim().Split('\n')[0].Trim();
                return linea.Length > 90 ? linea.Substring(0, 90) + "..." : linea;
            }
            catch (Exception ex)
            {
                return "error: " + ex.Message;
            }
        }

        // ------------------------------------------------------- descargas --
        public static void DescargarYtDlp(IReporte rep)
        {
            Directory.CreateDirectory(CarpetaTools);
            string destino = Path.Combine(CarpetaTools, "yt-dlp.exe");
            DescargarArchivo(UrlYtDlp, destino + ".part", "yt-dlp", rep);
            Reemplazar(destino + ".part", destino);
            rep.Log("yt-dlp listo: " + destino, Nivel.Exito);
        }

        public static void DescargarFfmpeg(IReporte rep)
        {
            Directory.CreateDirectory(CarpetaTools);
            string zip = Path.Combine(CarpetaTools, "ffmpeg.zip.part");
            DescargarArchivo(UrlFfmpeg, zip, "ffmpeg", rep);
            rep.Progreso(-1, "Descomprimiendo ffmpeg...");
            Extraer(zip, new[] { "ffmpeg.exe", "ffprobe.exe" });
            File.Delete(zip);
            rep.Log("ffmpeg y ffprobe listos en " + CarpetaTools, Nivel.Exito);
        }

        public static void DescargarDeno(IReporte rep)
        {
            Directory.CreateDirectory(CarpetaTools);
            string zip = Path.Combine(CarpetaTools, "deno.zip.part");
            DescargarArchivo(UrlDeno, zip, "deno", rep);
            rep.Progreso(-1, "Descomprimiendo deno...");
            Extraer(zip, new[] { "deno.exe" });
            File.Delete(zip);
            rep.Log("deno listo en " + CarpetaTools, Nivel.Exito);
        }

        // yt-dlp se actualiza solo; YouTube cambia a menudo y una version de
        // hace unos meses puede dejar de descargar.
        public static void ActualizarYtDlp(IReporte rep)
        {
            string yt = YtDlp;
            if (yt == null)
            {
                DescargarYtDlp(rep);
                return;
            }
            rep.Progreso(-1, "Actualizando yt-dlp...");
            ResultadoProceso r = Proceso.Ejecutar(yt, new[] { "-U" }, rep.Cancelacion,
                l => rep.Log(l, Nivel.Detalle), l => rep.Log(l, Nivel.Detalle));
            rep.Log(r.Bien ? "yt-dlp actualizado." : "yt-dlp no se pudo actualizar: " + r.Cola(),
                r.Bien ? Nivel.Exito : Nivel.Aviso);
        }

        private static void Extraer(string zip, string[] nombres)
        {
            using (ZipArchive a = ZipFile.OpenRead(zip))
            {
                foreach (ZipArchiveEntry e in a.Entries)
                {
                    foreach (string n in nombres)
                    {
                        if (!e.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) continue;
                        string destino = Path.Combine(CarpetaTools, n);
                        e.ExtractToFile(destino + ".part", true);
                        Reemplazar(destino + ".part", destino);
                    }
                }
            }
        }

        private static void Reemplazar(string origen, string destino)
        {
            if (File.Exists(destino)) File.Delete(destino);
            File.Move(origen, destino);
        }

        public static void DescargarArchivo(string url, string destino, string nombre, IReporte rep)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12
                | (SecurityProtocolType)12288;      // Tls13 donde exista
            using (HttpClient cli = new HttpClient())
            {
                cli.Timeout = TimeSpan.FromMinutes(30);
                cli.DefaultRequestHeaders.UserAgent.ParseAdd("CoolChartManager/1.0");
                using (HttpResponseMessage resp = cli.GetAsync(url,
                    HttpCompletionOption.ResponseHeadersRead, rep.Cancelacion).Result)
                {
                    resp.EnsureSuccessStatusCode();
                    long total = resp.Content.Headers.ContentLength ?? -1;
                    using (Stream s = resp.Content.ReadAsStreamAsync().Result)
                    using (FileStream f = File.Create(destino))
                    {
                        byte[] buf = new byte[1 << 16];
                        long leidos = 0;
                        DateTime ultimo = DateTime.MinValue;
                        int n;
                        while ((n = s.Read(buf, 0, buf.Length)) > 0)
                        {
                            if (rep.Cancelacion.IsCancellationRequested)
                            {
                                throw new CanceladoException();
                            }
                            f.Write(buf, 0, n);
                            leidos += n;
                            if ((DateTime.Now - ultimo).TotalMilliseconds > 200)
                            {
                                ultimo = DateTime.Now;
                                rep.Progreso(total > 0 ? (double)leidos / total : -1,
                                    "Descargando " + nombre + "... " + Texto.Tamano(leidos)
                                    + (total > 0 ? " de " + Texto.Tamano(total) : ""));
                            }
                        }
                    }
                }
            }
        }
    }
}
