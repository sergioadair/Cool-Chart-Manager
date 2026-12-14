using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CoolChartManager.Core;

namespace CoolChartManager.Funciones
{
    public class FilaVideo : INotifyPropertyChanged
    {
        private string estado = "";

        public string Carpeta { get; set; }
        public string Archivo { get; set; }
        public string Resolucion { get; set; }
        public string Codec { get; set; }
        public string Tamano { get; set; }
        public string Accion { get; set; }
        public bool Procesar;
        public string Ruta;
        public InfoMedio Info;
        public long Bytes;

        public string Estado { get { return estado; } set { estado = value; Cambio("Estado"); } }

        public event PropertyChangedEventHandler PropertyChanged;
        private void Cambio(string p) { PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p)); }
    }

    // Comprimir los videos de fondo.
    //
    // El script bajaba a 720p todo lo de 1080p o mas, con aceleracion por
    // GPU si la habia, y sin audio. Aqui la altura maxima se elige, y para no
    // degradar los videos pasada tras pasada:
    //
    //   - cada video comprimido lleva una marca en sus metadatos y no se
    //     vuelve a tocar;
    //   - lo que ya esta dentro del limite en H.264/MP4 se deja como esta
    //     (salvo que se pida recomprimirlo, y solo una vez: queda marcado);
    //   - lo que el juego no reproduce (.mkv, .flv, .mov...) se convierte
    //     aunque este dentro del limite.
    //
    // El audio del video solo se quita si la cancion tiene su propio audio y
    // el video ya esta sincronizado: el sincronizador lo necesita.
    public static class Comprimir
    {
        public static List<FilaVideo> Buscar(string raiz, bool recursivo, int alturaMax, bool recomprimir, IReporte rep)
        {
            Herramientas.Exigir("ffprobe.exe");
            rep.Progreso(-1, "Buscando videos...");
            List<string> videos = new List<string>();
            foreach (string f in Biblioteca.Archivos(raiz, recursivo, rep.Cancelacion))
            {
                if (!Biblioteca.EsVideo(f)) continue;
                if (f.IndexOf(".ccm-tmp.", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                string c = Path.GetDirectoryName(f);
                if (!Biblioteca.EsCancion(c)) continue;
                videos.Add(f);
                if (videos.Count % 20 == 0) rep.Progreso(-1, "Buscando videos... " + videos.Count);
            }
            rep.Log("Videos en carpetas de canciones: " + videos.Count);

            FilaVideo[] filas = new FilaVideo[videos.Count];
            int hechos = 0;
            ParallelOptions op = new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = rep.Cancelacion };
            Parallel.For(0, videos.Count, op, i =>
            {
                string v = videos[i];
                FilaVideo f = new FilaVideo
                {
                    Ruta = v,
                    Carpeta = Biblioteca.Relativa(raiz, Path.GetDirectoryName(v)),
                    Archivo = Path.GetFileName(v)
                };
                try
                {
                    f.Bytes = new FileInfo(v).Length;
                    f.Tamano = Texto.Tamano(f.Bytes);
                    f.Info = Medios.Probar(v, rep.Cancelacion);
                    f.Resolucion = f.Info.TieneVideo ? f.Info.Ancho + "×" + f.Info.Alto : "(sin imagen)";
                    f.Codec = f.Info.CodecVideo;
                    Decidir(f, alturaMax, recomprimir);
                }
                catch (CanceladoException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    f.Accion = "No se pudo leer";
                    f.Estado = ex.Message;
                    f.Procesar = false;
                }
                filas[i] = f;
                int h = Interlocked.Increment(ref hechos);
                if (h % 5 == 0) rep.Progreso((double)h / videos.Count, "Leyendo videos " + h + " de " + videos.Count);
            });
            List<FilaVideo> salida = filas.Where(f => f != null)
                .OrderByDescending(f => f.Procesar).ThenBy(f => f.Carpeta, StringComparer.OrdinalIgnoreCase).ToList();
            rep.Log("Por procesar: " + salida.Count(f => f.Procesar) + " (" + Texto.Tamano(salida.Where(f => f.Procesar).Sum(f => f.Bytes)) + ")");
            return salida;
        }

        private static void Decidir(FilaVideo f, int alturaMax, bool recomprimir)
        {
            InfoMedio i = f.Info;
            string ext = Path.GetExtension(f.Ruta).ToLowerInvariant();
            f.Procesar = false;
            if (!i.TieneVideo)
            {
                f.Accion = "Omitir: no tiene imagen";
                return;
            }
            if (i.Comentario.IndexOf(Medios.MarcaComprimido, StringComparison.Ordinal) >= 0)
            {
                f.Accion = "Omitir: ya comprimido";
                return;
            }
            int alto = Math.Min(i.Alto, i.Ancho);      // los verticales cuentan por el lado corto
            if (alto > alturaMax)
            {
                f.Procesar = true;
                f.Accion = "Comprimir a " + alturaMax + "p";
                return;
            }
            if (Array.IndexOf(Biblioteca.VideoReproducible, ext) < 0)
            {
                f.Procesar = true;
                f.Accion = "Convertir a MP4 (" + ext + " no se reproduce)";
                return;
            }
            if (recomprimir)
            {
                f.Procesar = true;
                f.Accion = "Recomprimir";
                return;
            }
            f.Accion = "Omitir: ya cumple el límite";
        }

        public static string Aplicar(List<FilaVideo> filas, int alturaMax, int calidad, bool quitarAudio,
                                     int paralelos, IReporte rep)
        {
            Herramientas.Exigir("ffmpeg.exe", "ffprobe.exe");
            List<FilaVideo> tareas = filas.Where(f => f.Procesar).ToList();
            if (tareas.Count == 0) return "No hay videos que comprimir.";
            Medios.Codificador cod = Medios.Detectar(Ajustes.Texto("codificador", "auto"), rep.Cancelacion);
            rep.Log("Codificador: " + cod.Descripcion + " · calidad " + calidad + " · " + paralelos + " a la vez");

            double[] avance = new double[tareas.Count];
            long antes = 0, despues = 0;
            int hechos = 0, errores = 0, terminados = 0;
            object candado = new object();
            ParallelOptions op = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, paralelos), CancellationToken = rep.Cancelacion };
            Action informar = delegate
            {
                double s = 0;
                lock (candado) { foreach (double a in avance) s += a; }
                rep.Progreso(s / tareas.Count, "Comprimiendo: " + terminados + " de " + tareas.Count + " terminados");
            };
            Parallel.For(0, tareas.Count, op, k =>
            {
                FilaVideo f = tareas[k];
                f.Estado = "Comprimiendo...";
                try
                {
                    long nuevo = Uno(f, alturaMax, calidad, quitarAudio, cod, rep, p => { avance[k] = p; informar(); });
                    lock (candado)
                    {
                        hechos++;
                        antes += f.Bytes;
                        despues += nuevo;
                    }
                    double red = f.Bytes > 0 ? (1 - (double)nuevo / f.Bytes) * 100 : 0;
                    f.Estado = Texto.Tamano(f.Bytes) + " → " + Texto.Tamano(nuevo) + " (" + (red >= 0 ? "-" : "+")
                        + Math.Abs(red).ToString("0", CultureInfo.InvariantCulture) + "%)";
                    rep.Log("✓ " + f.Carpeta + "\\" + f.Archivo + ": " + f.Estado);
                }
                catch (CanceladoException)
                {
                    f.Estado = "Cancelado";
                    throw;
                }
                catch (Exception ex)
                {
                    lock (candado) errores++;
                    f.Estado = "Error: " + ex.Message;
                    rep.Log("Error en " + f.Carpeta + "\\" + f.Archivo + ": " + ex.Message, Nivel.Error);
                }
                avance[k] = 1;
                lock (candado) terminados++;
                informar();
            });
            string msg = hechos + " video(s) procesado(s): " + Texto.Tamano(antes) + " → " + Texto.Tamano(despues)
                + (antes > 0 ? " (ahorro de " + Texto.Tamano(Math.Max(0, antes - despues)) + ")" : "")
                + (errores > 0 ? ". " + errores + " con error (ver registro)." : ".");
            if (errores > 0 && hechos == 0) throw new IOException(msg);
            return msg;
        }

        // Comprime un video y reemplaza el original. Devuelve el tamano final.
        private static long Uno(FilaVideo f, int alturaMax, int calidad, bool quitarAudio,
                                Medios.Codificador cod, IReporte rep, Action<double> progreso)
        {
            string carpeta = Path.GetDirectoryName(f.Ruta);
            string baseNombre = Path.GetFileNameWithoutExtension(f.Ruta);
            string final = Path.Combine(carpeta, baseNombre + ".mp4");
            if (!final.Equals(f.Ruta, StringComparison.OrdinalIgnoreCase) && File.Exists(final))
            {
                throw new IOException("ya existe " + baseNombre + ".mp4 en la carpeta");
            }
            string tmp = Path.Combine(carpeta, baseNombre + ".ccm-tmp.mp4");
            bool sinAudio = quitarAudio && PuedeIrSinAudio(carpeta);
            InfoMedio i = f.Info;
            bool escalar = Math.Min(i.Alto, i.Ancho) > alturaMax;
            try
            {
                ResultadoProceso r = Codificar(f, tmp, escalar, alturaMax, calidad, sinAudio, cod, rep, progreso);
                if (!r.Bien && cod.Nombre != "libx264")
                {
                    // un codificador por hardware puede rechazar un video
                    // concreto (resolucion rara, perfil...): se reintenta en CPU
                    rep.Log("  " + cod.Nombre + " falló con " + f.Archivo + "; reintentando con el procesador.", Nivel.Detalle);
                    r = Codificar(f, tmp, escalar, alturaMax, calidad, sinAudio, Medios.Codificadores.Last(), rep, progreso);
                }
                if (!r.Bien || !File.Exists(tmp) || new FileInfo(tmp).Length == 0)
                {
                    throw new IOException("ffmpeg: " + r.Cola(2));
                }
                long nuevo = new FileInfo(tmp).Length;
                bool reproducible = Array.IndexOf(Biblioteca.VideoReproducible,
                    Path.GetExtension(f.Ruta).ToLowerInvariant()) >= 0;
                if (nuevo >= f.Bytes && !escalar && reproducible)
                {
                    // no gano nada: se queda el original, pero marcado para
                    // no volver a intentarlo
                    File.Delete(tmp);
                    if (Path.GetExtension(f.Ruta).Equals(".mp4", StringComparison.OrdinalIgnoreCase))
                    {
                        Marcar(f.Ruta, tmp, rep);
                    }
                    return new FileInfo(f.Ruta).Length;
                }
                File.SetAttributes(f.Ruta, FileAttributes.Normal);
                File.Delete(f.Ruta);
                File.Move(tmp, final);
                if (!final.Equals(f.Ruta, StringComparison.OrdinalIgnoreCase))
                {
                    rep.Log("  " + f.Archivo + " → " + Path.GetFileName(final), Nivel.Detalle);
                }
                f.Ruta = final;
                return nuevo;
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { }
            }
        }

        private static ResultadoProceso Codificar(FilaVideo f, string tmp, bool escalar, int alturaMax, int calidad,
            bool sinAudio, Medios.Codificador cod, IReporte rep, Action<double> progreso)
        {
            List<string> a = new List<string> { "-v", "error", "-nostdin", "-y", "-i", f.Ruta, "-map", "0:v:0" };
            if (escalar)
            {
                // el lado corto al limite, el otro proporcional y par
                a.Add("-vf");
                a.Add(f.Info.Ancho >= f.Info.Alto ? "scale=-2:" + alturaMax : "scale=" + alturaMax + ":-2");
            }
            a.AddRange(cod.Opciones(calidad));
            if (sinAudio)
            {
                a.Add("-an");
            }
            else
            {
                a.AddRange(new[] { "-map", "0:a:0?", "-c:a", "aac", "-b:a", "128k" });
            }
            a.AddRange(new[] { "-map_metadata", "-1", "-metadata", "comment=" + Medios.MarcaComprimido,
                               "-movflags", "+faststart", "-progress", "pipe:1", "-nostats", tmp });
            return Proceso.Ejecutar(Herramientas.Ffmpeg, a, rep.Cancelacion, l =>
            {
                double p = Medios.FraccionProgreso(l, f.Info.Duracion);
                if (p >= 0) progreso(p);
            });
        }

        // Copia sin recodificar con la marca puesta.
        private static void Marcar(string ruta, string tmp, IReporte rep)
        {
            try
            {
                ResultadoProceso r = Proceso.Ejecutar(Herramientas.Ffmpeg, new[]
                {
                    "-v", "error", "-nostdin", "-y", "-i", ruta, "-map", "0", "-c", "copy",
                    "-metadata", "comment=" + Medios.MarcaComprimido, "-movflags", "+faststart", tmp
                }, rep.Cancelacion);
                if (r.Bien && File.Exists(tmp) && new FileInfo(tmp).Length > 0)
                {
                    File.SetAttributes(ruta, FileAttributes.Normal);
                    File.Delete(ruta);
                    File.Move(tmp, ruta);
                }
            }
            catch (CanceladoException)
            {
                throw;
            }
            catch (Exception)
            {
            }
        }

        // El audio del video sobra si la cancion trae su audio y el video ya
        // no espera a ser sincronizado (video_start_time = -1).
        public static bool PuedeIrSinAudio(string carpeta)
        {
            if (Biblioteca.Pistas(carpeta).Count == 0) return false;
            try
            {
                string ini = Path.Combine(carpeta, "song.ini");
                if (File.Exists(ini) && SongIni.Cargar(ini).Entero("video_start_time") == -1) return false;
            }
            catch (Exception)
            {
                return false;
            }
            return true;
        }
    }
}
