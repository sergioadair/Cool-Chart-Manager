using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CoolChartManager.Core;

namespace CoolChartManager.Funciones
{
    // ------------------------------------------------------- desktop.ini ---
    public class FilaArchivo
    {
        public string Carpeta { get; set; }
        public string Archivo { get; set; }
        public string Nuevo { get; set; }
        public string Nota { get; set; }
        public string Tamano { get; set; }
        public string Ruta;
        public string Destino;
    }

    // Windows deja desktop.ini en carpetas descargadas o copiadas desde otro
    // equipo (iconos, nombres localizados). Al juego no le sirven y pueden
    // venir ocultos, de sistema y de solo lectura: hay que quitar los
    // atributos antes de borrarlos, como hacia el script.
    public static class DesktopIni
    {
        public static List<FilaArchivo> Buscar(string raiz, bool recursivo, IReporte rep)
        {
            List<FilaArchivo> salida = new List<FilaArchivo>();
            int vistos = 0;
            foreach (string f in Biblioteca.Archivos(raiz, recursivo, rep.Cancelacion))
            {
                if (++vistos % 500 == 0) rep.Progreso(-1, "Revisando archivos... " + vistos);
                if (!Path.GetFileName(f).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                long t = 0;
                try { t = new FileInfo(f).Length; } catch (Exception) { }
                salida.Add(new FilaArchivo
                {
                    Ruta = f,
                    Carpeta = Biblioteca.Relativa(raiz, Path.GetDirectoryName(f)),
                    Archivo = Path.GetFileName(f),
                    Tamano = Texto.Tamano(t)
                });
            }
            rep.Log("Archivos revisados: " + vistos + "; desktop.ini encontrados: " + salida.Count);
            return salida;
        }

        public static string Borrar(List<FilaArchivo> filas, IReporte rep)
        {
            int borrados = 0, errores = 0;
            for (int i = 0; i < filas.Count; i++)
            {
                if (rep.Cancelacion.IsCancellationRequested) throw new CanceladoException();
                rep.Progreso((double)i / filas.Count, "Borrando " + (i + 1) + " de " + filas.Count);
                try
                {
                    if (File.Exists(filas[i].Ruta))
                    {
                        File.SetAttributes(filas[i].Ruta, FileAttributes.Normal);
                        File.Delete(filas[i].Ruta);
                    }
                    borrados++;
                    filas[i].Nota = "Borrado";
                    rep.Log("Borrado: " + filas[i].Ruta, Nivel.Detalle);
                }
                catch (Exception ex)
                {
                    errores++;
                    filas[i].Nota = "Error: " + ex.Message;
                    rep.Log("Error al borrar " + filas[i].Ruta + ": " + ex.Message, Nivel.Error);
                }
            }
            string msg = borrados + " archivo(s) desktop.ini borrado(s)" + (errores > 0 ? "; " + errores + " con error." : ".");
            if (errores > 0 && borrados == 0) throw new IOException(msg);
            return msg;
        }
    }

    // ------------------------------------------------- renombrar videos ---
    // El juego solo pone de fondo el video de la carpeta si se llama "video".
    //
    // El script renombraba TODOS los videos de cada carpeta a video.<ext>, y
    // si habia dos con la misma extension el segundo pisaba al primero. Aqui:
    //   - solo en carpetas de cancion (con song.ini o chart), salvo que se pida;
    //   - si ya hay un "video", no se toca nada;
    //   - si hay varios, se renombra el mas grande y los demas se dejan;
    //   - se avisa si el formato no lo reproduce el juego (.mkv, .flv...).
    public static class RenombrarVideos
    {
        public static List<FilaArchivo> Buscar(string raiz, bool recursivo, bool todas, IReporte rep)
        {
            List<FilaArchivo> salida = new List<FilaArchivo>();
            List<string> carpetas = new List<string> { raiz };
            if (recursivo)
            {
                Stack<string> pila = new Stack<string>();
                pila.Push(raiz);
                carpetas.Clear();
                while (pila.Count > 0)
                {
                    if (rep.Cancelacion.IsCancellationRequested) throw new CanceladoException();
                    string d = pila.Pop();
                    carpetas.Add(d);
                    List<string> subs = Biblioteca.Subcarpetas(d);
                    for (int i = subs.Count - 1; i >= 0; i--) pila.Push(subs[i]);
                }
            }
            else
            {
                carpetas.AddRange(Biblioteca.Subcarpetas(raiz));
            }
            int n = 0;
            foreach (string c in carpetas)
            {
                if (rep.Cancelacion.IsCancellationRequested) throw new CanceladoException();
                if (++n % 50 == 0) rep.Progreso((double)n / carpetas.Count, "Revisando carpetas... " + n + " de " + carpetas.Count);
                if (!todas && !Biblioteca.EsCancion(c)) continue;
                if (Biblioteca.VideoDeFondo(c) != null) continue;      // ya esta
                List<string> videos;
                try
                {
                    videos = Directory.GetFiles(c).Where(Biblioteca.EsVideo)
                        .OrderByDescending(f => new FileInfo(f).Length).ToList();
                }
                catch (Exception)
                {
                    continue;
                }
                if (videos.Count == 0) continue;
                string elegido = videos[0];
                string ext = Path.GetExtension(elegido).ToLowerInvariant();
                List<string> notas = new List<string>();
                if (Array.IndexOf(Biblioteca.VideoReproducible, ext) < 0)
                {
                    notas.Add("el juego no reproduce " + ext + ": conviértelo con \"Comprimir videos\"");
                }
                if (videos.Count > 1) notas.Add("hay " + (videos.Count - 1) + " video(s) más; se dejan como están");
                salida.Add(new FilaArchivo
                {
                    Ruta = elegido,
                    Destino = Path.Combine(c, "video" + ext),
                    Carpeta = Biblioteca.Relativa(raiz, c),
                    Archivo = Path.GetFileName(elegido),
                    Nuevo = "video" + ext,
                    Tamano = Texto.Tamano(new FileInfo(elegido).Length),
                    Nota = string.Join("; ", notas)
                });
            }
            rep.Log("Carpetas revisadas: " + carpetas.Count + "; videos por renombrar: " + salida.Count);
            return salida;
        }

        public static string Renombrar(List<FilaArchivo> filas, IReporte rep)
        {
            int hechos = 0, errores = 0;
            for (int i = 0; i < filas.Count; i++)
            {
                if (rep.Cancelacion.IsCancellationRequested) throw new CanceladoException();
                FilaArchivo f = filas[i];
                rep.Progreso((double)i / filas.Count, "Renombrando " + (i + 1) + " de " + filas.Count);
                try
                {
                    if (File.Exists(f.Destino)) throw new IOException("ya existe " + Path.GetFileName(f.Destino));
                    File.Move(f.Ruta, f.Destino);
                    hechos++;
                    f.Nota = "Renombrado";
                    rep.Log(f.Carpeta + ": " + f.Archivo + " → " + f.Nuevo, Nivel.Detalle);
                }
                catch (Exception ex)
                {
                    errores++;
                    f.Nota = "Error: " + ex.Message;
                    rep.Log("Error en " + f.Carpeta + ": " + ex.Message, Nivel.Error);
                }
            }
            string msg = hechos + " video(s) renombrado(s)" + (errores > 0 ? "; " + errores + " con error." : ".");
            if (errores > 0 && hechos == 0) throw new IOException(msg);
            return msg;
        }
    }
}
