using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using CoolChartManager.Core;

namespace CoolChartManager.Funciones
{
    public class FilaDescarga : INotifyPropertyChanged
    {
        private string estado = "Pending", video = "", url = "";

        public string Artista { get; set; }
        public string Cancion { get; set; }
        public string Carpeta { get; set; }
        public string Ruta;
        public bool Descargado;

        public string Estado { get { return estado; } set { estado = value; Cambio("Estado"); } }
        public string Video { get { return video; } set { video = value; Cambio("Video"); } }
        public string Url { get { return url; } set { url = value; Cambio("Url"); } }

        public event PropertyChangedEventHandler PropertyChanged;
        private void Cambio(string p) { PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p)); }
    }

    // Descargar de YouTube el video de las canciones que no lo tienen.
    //
    // Se salta toda carpeta con un archivo llamado "video", sea video.mp4 o
    // video.txt: esa es la marca para "aqui no quiero video" (y se puede
    // poner desde la tabla con "Rechazar video").
    //
    // Lo que cambia respecto al descargador de antes:
    //   - busca por artista y cancion del song.ini, no por el nombre de la
    //     carpeta;
    //   - no coge el primer resultado: puntua los ocho primeros (ver
    //     YouTube.Puntuar) y descarta los que no duran lo que la cancion;
    //   - baja H.264 hasta la resolucion elegida, que es lo que el juego
    //     reproduce, y convierte si no hay otra cosa;
    //   - deja video_start_time = -1 y, si se pide, sincroniza al momento.
    public static class DescargarVideos
    {
        public static List<FilaDescarga> Buscar(string raiz, bool recursivo, IReporte rep)
        {
            rep.Progreso(-1, "Looking for songs without a video...");
            List<string> carpetas = Biblioteca.Canciones(raiz, recursivo, rep.Cancelacion,
                d => rep.Progreso(-1, "Looking for songs... " + Biblioteca.Relativa(raiz, d)));
            List<FilaDescarga> salida = new List<FilaDescarga>();
            int conVideo = 0;
            foreach (string c in carpetas)
            {
                if (rep.Cancelacion.IsCancellationRequested) throw new CanceladoException();
                if (Biblioteca.ArchivoVideoCualquiera(c) != null) { conVideo++; continue; }
                Cancion s;
                try { s = Cancion.Leer(c); }
                catch (Exception) { continue; }
                salida.Add(new FilaDescarga
                {
                    Ruta = c,
                    Artista = s.ArtistaLimpio,
                    Cancion = s.NombreLimpio,
                    Carpeta = Biblioteca.Relativa(raiz, c)
                });
            }
            rep.Log("Songs: " + carpetas.Count + "; already with a video (or video.txt): " + conVideo + "; without a video: " + salida.Count);
            return salida;
        }

        public static string Aplicar(List<FilaDescarga> filas, int altura, bool sincronizar, IReporte rep)
        {
            Herramientas.Exigir("yt-dlp.exe", "ffmpeg.exe", "ffprobe.exe");
            List<FilaDescarga> pendientes = filas.Where(f => !f.Descargado).ToList();
            int bajados = 0, sincronizados = 0, noEncontrados = 0, errores = 0;
            for (int i = 0; i < pendientes.Count; i++)
            {
                if (rep.Cancelacion.IsCancellationRequested) throw new CanceladoException();
                FilaDescarga f = pendientes[i];
                string etiqueta = "(" + (i + 1) + "/" + pendientes.Count + ") " + f.Artista + " - " + f.Cancion;
                rep.Progreso((double)i / pendientes.Count, etiqueta + " — searching YouTube...");
                try
                {
                    if (Biblioteca.ArchivoVideoCualquiera(f.Ruta) != null)
                    {
                        f.Estado = "Already has a video";
                        continue;
                    }
                    VideoYouTube v = Una(f, altura, rep, etiqueta);
                    if (v == null)
                    {
                        noEncontrados++;
                        continue;
                    }
                    bajados++;
                    if (sincronizar)
                    {
                        rep.Progreso((double)i / pendientes.Count, etiqueta + " — syncing...");
                        try
                        {
                            Sincronizar.Resultado r = Sincronizar.Una(f.Ruta, true, rep.Cancelacion);
                            if (r.Escrito)
                            {
                                sincronizados++;
                                f.Estado = "Downloaded and synced (" + r.VideoStartTime + " ms)";
                            }
                            else
                            {
                                f.Estado = "Downloaded; sync unclear (check the video)";
                            }
                        }
                        catch (CanceladoException) { throw; }
                        catch (Exception ex)
                        {
                            f.Estado = "Downloaded; could not sync: " + ex.Message;
                        }
                    }
                    rep.Log("✓ " + f.Carpeta + " ← " + v.Titulo + " [" + v.Canal + "] · " + f.Estado);
                }
                catch (CanceladoException)
                {
                    f.Estado = "Canceled";
                    LimpiarRestos(f.Ruta, "video");
                    throw;
                }
                catch (Exception ex)
                {
                    errores++;
                    f.Estado = "Error: " + ex.Message;
                    rep.Log("Error in " + f.Carpeta + ": " + ex.Message, Nivel.Error);
                    LimpiarRestos(f.Ruta, "video");
                }
            }
            string msg = bajados + " video(s) downloaded"
                + (sincronizar ? ", " + sincronizados + " synced" : "")
                + (noEncontrados > 0 ? "; " + noEncontrados + " without a suitable video" : "")
                + (errores > 0 ? "; " + errores + " failed (see the log)" : "") + "."
                + (bajados > 0 ? "\n\nIf you don't like a video, select it in the table and click \"Reject video\": it is deleted and a video.txt is created so it won't be downloaded again." : "");
            if (errores > 0 && bajados == 0 && noEncontrados == 0) throw new IOException(msg);
            return msg;
        }

        // Busca, elige y descarga el video de una cancion. null si no hay uno
        // adecuado (queda dicho en la fila).
        private static VideoYouTube Una(FilaDescarga f, int altura, IReporte rep, string etiqueta)
        {
            double durAudio = DuracionAudio(f.Ruta, rep);
            string artista = Texto.SinParentesis(f.Artista);
            string cancion = Texto.SinParentesis(f.Cancion);
            List<VideoYouTube> lista = YouTube.Buscar(artista + " - " + cancion + " official video", 8, rep.Cancelacion);
            List<VideoYouTube> candidatos = YouTube.Puntuar(lista, artista, cancion, durAudio);
            if (candidatos.Count == 0)
            {
                f.Estado = "No suitable video found";
                rep.Log("✗ " + f.Carpeta + ": no result names the song with a similar length ("
                    + lista.Count + " results checked)", Nivel.Aviso);
                return null;
            }
            foreach (VideoYouTube v in candidatos.Take(2))
            {
                f.Video = v.Titulo;
                f.Url = v.Url;
                f.Estado = "Downloading...";
                rep.Log("  " + f.Carpeta + ": choosing \"" + v.Titulo + "\" (" + v.Motivo + ")", Nivel.Detalle);
                try
                {
                    string ruta = YouTube.Descargar(v.Url, f.Ruta, "video", altura, rep, etiqueta);
                    ruta = YouTube.AsegurarH264(ruta, rep, etiqueta);
                    LimpiarRestos(f.Ruta, "video");
                    // la duracion de la busqueda puede faltar: se comprueba con el archivo
                    double dur = Medios.DuracionDe(ruta, rep.Cancelacion);
                    if (durAudio > 0 && dur > 0 && (dur < durAudio - 45 || dur > durAudio + 300))
                    {
                        File.Delete(ruta);
                        rep.Log("  length doesn't match (" + Texto.Duracion(dur) + " vs "
                            + Texto.Duracion(durAudio) + "); discarded", Nivel.Aviso);
                        continue;
                    }
                    SongIni ini = SongIni.Cargar(Path.Combine(f.Ruta, "song.ini"));
                    ini.Poner("video_start_time", -1);
                    ini.Guardar();
                    f.Descargado = true;
                    f.Estado = "Downloaded";
                    return v;
                }
                catch (CanceladoException) { throw; }
                catch (Exception ex)
                {
                    rep.Log("  download failed for \"" + v.Titulo + "\": " + ex.Message, Nivel.Aviso);
                    LimpiarRestos(f.Ruta, "video");
                }
            }
            f.Estado = "Could not download any candidate";
            return null;
        }

        private static double DuracionAudio(string carpeta, IReporte rep)
        {
            double max = 0;
            foreach (string p in Biblioteca.Pistas(carpeta))
            {
                max = Math.Max(max, Medios.DuracionDe(p, rep.Cancelacion));
            }
            if (max > 0) return max;
            try
            {
                int? ms = SongIni.Cargar(Path.Combine(carpeta, "song.ini")).Entero("song_length");
                return ms.HasValue && ms.Value > 0 ? ms.Value / 1000.0 : 0;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        // Lo que yt-dlp deja a medias si se corta: video.f137.mp4,
        // video.f140.m4a, *.part, *.ytdl, *.temp.*
        public static void LimpiarRestos(string carpeta, string nombre)
        {
            try
            {
                Regex resto = new Regex("^" + Regex.Escape(nombre) + @"(\.f\d+[^.]*\.[^.]+|\..*\.(part|ytdl)|\.temp\..+|\.ccm-tmp\..+|\.part)$",
                    RegexOptions.IgnoreCase);
                foreach (string f in Directory.GetFiles(carpeta))
                {
                    if (resto.IsMatch(Path.GetFileName(f)))
                    {
                        try { File.Delete(f); } catch (Exception) { }
                    }
                }
            }
            catch (Exception)
            {
            }
        }

        // El video no gusta: se borra y se deja video.txt para que ninguna
        // pasada lo vuelva a descargar.
        public static void Rechazar(FilaDescarga f)
        {
            foreach (string a in Directory.GetFiles(f.Ruta))
            {
                if (Path.GetFileNameWithoutExtension(a).Equals("video", StringComparison.OrdinalIgnoreCase)
                    && Biblioteca.EsVideo(a))
                {
                    File.SetAttributes(a, FileAttributes.Normal);
                    File.Delete(a);
                }
            }
            string txt = Path.Combine(f.Ruta, "video.txt");
            File.WriteAllText(txt, "Do not download a video for this song (Cool Chart Manager).\r\n"
                + (string.IsNullOrEmpty(f.Url) ? "" : "Rejected: " + f.Video + " - " + f.Url + "\r\n"),
                new UTF8Encoding(false));
            try
            {
                SongIni ini = SongIni.Cargar(Path.Combine(f.Ruta, "song.ini"));
                ini.Quitar("video_start_time");
                ini.Guardar();
            }
            catch (Exception)
            {
            }
            f.Estado = "Rejected (video.txt created)";
            f.Descargado = true;
        }
    }
}
