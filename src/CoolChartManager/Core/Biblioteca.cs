using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace CoolChartManager.Core
{
    // Lo que se sabe de una cancion sin abrir su chart: lo de su song.ini y
    // lo que hay en la carpeta.
    public class Cancion
    {
        public string Carpeta;
        public string RutaIni;
        public string Nombre = "";
        public string Artista = "";
        public string Album = "";
        public string Charter = "";
        public string AnioTexto = "";
        public int? Anio;
        public DateTime Creado;
        public int? PlaylistTrack;
        public int? VideoStartTime;
        public int? Delay;
        public int? SongLength;      // ms

        public string NombreCarpeta { get { return Path.GetFileName(Carpeta); } }
        public string NombreLimpio { get { return Texto.SinEtiquetas(Nombre); } }
        public string ArtistaLimpio { get { return Texto.SinEtiquetas(Artista); } }

        public string Titulo
        {
            get
            {
                string a = ArtistaLimpio, n = NombreLimpio;
                if (a.Length == 0 && n.Length == 0) return NombreCarpeta;
                return a.Length > 0 ? a + " - " + n : n;
            }
        }

        private static readonly Regex CuatroCifras = new Regex(@"\d{4}", RegexOptions.Compiled);

        public static Cancion Leer(string carpeta)
        {
            Cancion c = new Cancion();
            c.Carpeta = carpeta;
            c.RutaIni = Path.Combine(carpeta, "song.ini");
            if (!File.Exists(c.RutaIni))
            {
                c.Nombre = Path.GetFileName(carpeta);
                return c;
            }
            c.Creado = File.GetCreationTime(c.RutaIni);
            SongIni ini = SongIni.Cargar(c.RutaIni);
            c.Nombre = ini.Obtener("name") ?? "";
            c.Artista = ini.Obtener("artist") ?? "";
            c.Album = ini.Obtener("album") ?? "";
            c.Charter = ini.Obtener("charter") ?? ini.Obtener("frets") ?? "";
            c.AnioTexto = ini.Obtener("year") ?? "";
            // los charts viejos escriben ", 2007"
            Match m = CuatroCifras.Match(c.AnioTexto);
            if (m.Success) c.Anio = int.Parse(m.Value);
            c.PlaylistTrack = ini.Entero("playlist_track");
            c.VideoStartTime = ini.Entero("video_start_time");
            c.Delay = ini.Entero("delay");
            c.SongLength = ini.Entero("song_length");
            if (c.Nombre.Length == 0 && c.Artista.Length == 0)
            {
                string a, n;
                if (Texto.PartirArtistaCancion(Path.GetFileName(carpeta), out a, out n))
                {
                    c.Artista = a;
                    c.Nombre = n;
                }
                else
                {
                    c.Nombre = Path.GetFileName(carpeta);
                }
            }
            return c;
        }
    }

    public static class Biblioteca
    {
        public static readonly string[] ExtensionesVideo =
        {
            ".mp4", ".webm", ".avi", ".mkv", ".mov", ".wmv", ".flv", ".m4v",
            ".mpeg", ".mpg", ".3gp", ".ogv", ".ts", ".mts", ".m2ts", ".vob"
        };

        public static readonly string[] ExtensionesAudio =
        {
            ".ogg", ".opus", ".mp3", ".wav", ".flac", ".m4a", ".aac"
        };

        // Los videos que el juego reproduce de fondo (Unity, en Windows).
        public static readonly string[] VideoReproducible = { ".mp4", ".webm", ".avi", ".mpeg", ".mpg", ".ogv" };

        public static bool EsVideo(string ruta)
        {
            return Array.IndexOf(ExtensionesVideo, Path.GetExtension(ruta).ToLowerInvariant()) >= 0;
        }

        public static bool EsAudio(string ruta)
        {
            return Array.IndexOf(ExtensionesAudio, Path.GetExtension(ruta).ToLowerInvariant()) >= 0;
        }

        public static bool TieneChart(string carpeta)
        {
            try
            {
                return File.Exists(Path.Combine(carpeta, "notes.chart"))
                    || File.Exists(Path.Combine(carpeta, "notes.mid"))
                    || File.Exists(Path.Combine(carpeta, "notes.midi"))
                    || Directory.GetFiles(carpeta, "*.sng").Length > 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static bool EsCancion(string carpeta)
        {
            return File.Exists(Path.Combine(carpeta, "song.ini")) || TieneChart(carpeta);
        }

        // Cualquier archivo llamado "video", sea lo que sea: video.mp4, pero
        // tambien video.txt, que es la marca para "no descargues video aqui".
        public static string ArchivoVideoCualquiera(string carpeta)
        {
            try
            {
                foreach (string f in Directory.GetFiles(carpeta))
                {
                    if (Path.GetFileNameWithoutExtension(f).Equals("video", StringComparison.OrdinalIgnoreCase))
                    {
                        return f;
                    }
                }
            }
            catch (Exception)
            {
            }
            return null;
        }

        // El video de fondo de verdad: un archivo de video llamado "video".
        public static string VideoDeFondo(string carpeta)
        {
            try
            {
                foreach (string f in Directory.GetFiles(carpeta))
                {
                    if (Path.GetFileNameWithoutExtension(f).Equals("video", StringComparison.OrdinalIgnoreCase)
                        && EsVideo(f))
                    {
                        return f;
                    }
                }
            }
            catch (Exception)
            {
            }
            return null;
        }

        // Las pistas de audio de la cancion que suenan en el juego. Se deja
        // fuera preview (un recorte) y crowd (publico, no musica).
        public static List<string> Pistas(string carpeta)
        {
            List<string> salida = new List<string>();
            try
            {
                foreach (string f in Directory.GetFiles(carpeta))
                {
                    if (!EsAudio(f)) continue;
                    string n = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                    if (n == "preview" || n == "crowd") continue;
                    salida.Add(f);
                }
            }
            catch (Exception)
            {
            }
            salida.Sort(StringComparer.OrdinalIgnoreCase);
            return salida;
        }

        // Carpetas con song.ini dentro de "raiz". Sin recursion, solo las
        // subcarpetas directas (y la raiz misma, si es una cancion).
        public static List<string> Canciones(string raiz, bool recursivo, CancellationToken ct,
                                             Action<string> avance = null)
        {
            List<string> salida = new List<string>();
            if (!Directory.Exists(raiz))
            {
                throw new DirectoryNotFoundException("The folder does not exist: " + raiz);
            }
            if (File.Exists(Path.Combine(raiz, "song.ini")))
            {
                salida.Add(raiz);
            }
            if (!recursivo)
            {
                foreach (string d in Subcarpetas(raiz))
                {
                    if (File.Exists(Path.Combine(d, "song.ini"))) salida.Add(d);
                }
                return salida;
            }
            Stack<string> pila = new Stack<string>();
            List<string> primeras = Subcarpetas(raiz);
            for (int i = primeras.Count - 1; i >= 0; i--) pila.Push(primeras[i]);
            int vistas = 0;
            while (pila.Count > 0)
            {
                if (ct.IsCancellationRequested) throw new CanceladoException();
                string d = pila.Pop();
                if (File.Exists(Path.Combine(d, "song.ini"))) salida.Add(d);
                if (avance != null && ++vistas % 50 == 0) avance(d);
                List<string> subs = Subcarpetas(d);
                for (int i = subs.Count - 1; i >= 0; i--) pila.Push(subs[i]);
            }
            return salida;
        }

        public static List<string> Subcarpetas(string carpeta)
        {
            List<string> l = new List<string>();
            try
            {
                foreach (string d in Directory.GetDirectories(carpeta))
                {
                    try
                    {
                        // los enlaces (puntos de union) pueden hacer ciclos
                        if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue;
                    }
                    catch (Exception)
                    {
                        continue;
                    }
                    l.Add(d);
                }
            }
            catch (Exception)
            {
            }
            l.Sort(StringComparer.OrdinalIgnoreCase);
            return l;
        }

        // Todos los archivos bajo una carpeta, con o sin recursion.
        public static IEnumerable<string> Archivos(string raiz, bool recursivo, CancellationToken ct)
        {
            Stack<string> pila = new Stack<string>();
            pila.Push(raiz);
            while (pila.Count > 0)
            {
                if (ct.IsCancellationRequested) throw new CanceladoException();
                string d = pila.Pop();
                string[] archivos;
                try { archivos = Directory.GetFiles(d); }
                catch (Exception) { archivos = new string[0]; }
                foreach (string f in archivos) yield return f;
                if (!recursivo) continue;
                List<string> subs = Subcarpetas(d);
                for (int i = subs.Count - 1; i >= 0; i--) pila.Push(subs[i]);
            }
        }

        public static long TamanoCarpeta(string carpeta)
        {
            long t = 0;
            try
            {
                foreach (string f in Directory.GetFiles(carpeta, "*", SearchOption.AllDirectories))
                {
                    try { t += new FileInfo(f).Length; } catch (Exception) { }
                }
            }
            catch (Exception)
            {
            }
            return t;
        }

        // Ruta relativa a la raiz, para mostrar sin repetir el comienzo.
        public static string Relativa(string raiz, string ruta)
        {
            if (string.IsNullOrEmpty(raiz)) return ruta;
            string r = raiz.TrimEnd('\\') + "\\";
            if (ruta.StartsWith(r, StringComparison.OrdinalIgnoreCase)) return ruta.Substring(r.Length);
            if (ruta.Equals(raiz.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return ".";
            return ruta;
        }
    }
}
