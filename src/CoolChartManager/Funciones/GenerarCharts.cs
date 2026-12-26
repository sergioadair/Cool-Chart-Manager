using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Media;
using CoolChartManager.Core;
using CoolChartManager.Generador;
using Microsoft.VisualBasic.FileIO;

namespace CoolChartManager.Funciones
{
    // Lo comun a las dos tablas: los datos del album (opcionales) y, cuando
    // el chart ya esta generado, el video que quedo en la carpeta y si el
    // usuario lo marco para descartarlo.
    public abstract class FilaConVideo : INotifyPropertyChanged
    {
        private string video;
        private bool descartar, hecho;
        private string album = "", anio = "", portada = "";
        private ImageSource miniatura;

        // Vacio = lo que ponga el generador.
        public string Album { get { return album; } set { album = (value ?? "").Trim(); Cambio("Album"); } }
        public string Anio { get { return anio; } set { anio = (value ?? "").Trim(); Cambio("Anio"); } }
        public string Portada
        {
            get { return portada; }
            set
            {
                portada = value ?? "";
                miniatura = null;
                if (portada.Length > 0)
                {
                    try { miniatura = Core.Portada.Miniatura(portada, 48); } catch (Exception) { }
                }
                Cambio("Portada"); Cambio("Miniatura"); Cambio("TextoPortada");
            }
        }
        public ImageSource Miniatura { get { return miniatura; } }
        public string TextoPortada
        {
            get { return portada.Length == 0 ? "None" : miniatura == null ? "Not found" : ""; }
        }

        public abstract string Etiqueta { get; }
        public bool Hecho { get { return hecho; } set { hecho = value; Cambio("Hecho"); Cambio("Pendiente"); } }
        public bool Pendiente { get { return !hecho; } }

        // Ruta del video de fondo de un chart YA generado; null si no hay.
        public string Video
        {
            get { return video; }
            set { video = value; if (value == null) Descartar = false; Cambio("Video"); Cambio("TieneVideo"); }
        }
        public bool TieneVideo { get { return video != null; } }
        public bool Descartar { get { return descartar; } set { descartar = value; Cambio("Descartar"); } }
        public abstract string Estado { get; set; }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void Cambio(string p) { PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p)); }
    }

    // Una fila de la lista de YouTube: un link y el nombre que tendra.
    public class FilaYouTube : FilaConVideo
    {
        private string url = "", nombre = "", destino = "", estado = "Pending";
        private int resolucion = 720;

        public string Url { get { return url; } set { url = (value ?? "").Trim(); Cambio("Url"); } }
        public string Nombre { get { return nombre; } set { nombre = value ?? ""; Cambio("Nombre"); } }
        public string Destino { get { return destino; } set { destino = value ?? ""; Cambio("Destino"); } }
        public int Resolucion { get { return resolucion; } set { resolucion = value; Cambio("Resolucion"); } }
        public override string Estado { get { return estado; } set { estado = value; Cambio("Estado"); } }
        public override string Etiqueta { get { return nombre.Length > 0 ? nombre : url; } }
    }

    public class FilaGenerar : FilaConVideo
    {
        private string estado = "Pending";

        public string Carpeta { get; set; }
        public string Fuente { get; set; }
        public string Artista { get; set; }
        public string Titulo { get; set; }
        public string Accion { get; set; }
        public GeneradorAudio.Plan Plan;

        public override string Etiqueta { get { return Artista + " - " + Titulo; } }
        public override string Estado { get { return estado; } set { estado = value; Cambio("Estado"); } }
    }

    // La herramienta "Generate Charts From Audio/Video" del mod, sin entrar
    // al juego.
    //
    // Desde YouTube: por cada link se crea la carpeta "Artista - Cancion" en
    // el destino, se baja ahi el video con ese nombre y se genera el chart,
    // que es lo que antes se hacia a mano (bajar, renombrar, abrir el juego,
    // darle a la opcion).
    //
    // Desde archivos: lo mismo que la opcion del mod sobre una carpeta
    // cualquiera (audios y videos sueltos o en su carpeta).
    public static class GenerarCharts
    {
        public static readonly int[] Resoluciones = { 360, 480, 720, 1080, 1440, 2160 };

        // ------------------------------------------------ datos del album --
        public static bool AnioValido(string anio)
        {
            return anio.Length == 0 || Regex.IsMatch(anio, "^[0-9]{4}$");
        }

        // Antes de bajar o mover nada: que lo escrito sirva. Devuelve la
        // portada ya lista, o null si no se eligio.
        private static Portada.Imagen Comprobar(FilaConVideo f, IReporte rep)
        {
            if (!AnioValido(f.Anio)) throw new ArgumentException("the year must have four digits");
            return f.Portada.Length == 0 ? null : Portada.Preparar(f.Portada, rep.Cancelacion);
        }

        // Con el chart ya generado: solo lo que se relleno; lo demas se queda
        // como lo dejo el generador. Un fallo aqui no invalida el chart.
        private static void PonerAlbum(FilaConVideo f, string carpeta, Portada.Imagen portada, IReporte rep)
        {
            try
            {
                if (f.Album.Length > 0 || f.Anio.Length > 0)
                {
                    SongIni ini = SongIni.Cargar(Path.Combine(carpeta, "song.ini"));
                    if (f.Album.Length > 0) ini.Poner("album", f.Album);
                    if (f.Anio.Length > 0) ini.Poner("year", f.Anio);
                    ini.Guardar();
                }
                if (portada != null) Portada.Poner(carpeta, portada);
            }
            catch (Exception ex)
            {
                f.Estado = "Done, but the album details failed: " + ex.Message;
                rep.Log("  the chart was generated, but its album details could not be saved: " + ex.Message, Nivel.Aviso);
            }
        }

        // Una linea de "Paste list": el link y, antes o despues, el nombre;
        // detras del nombre, separados por | o tabulador, el album y el año.
        public static bool LeerLinea(string linea, out string url, out string nombre, out string album, out string anio)
        {
            url = nombre = album = anio = "";
            Match m = ReUrl.Match(linea);
            if (!m.Success) return false;
            url = m.Value.TrimEnd('|', ';', ',');
            if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) url = "https://" + url;
            char[] sep = { '\t', '|', ';', ',', ' ', '\r' };
            string antes = linea.Substring(0, m.Index).Trim(sep);
            string despues = linea.Substring(m.Index + m.Length).Trim('\r', ' ');
            // el separador que pega el link con lo que sigue
            despues = Regex.Replace(m.Value.Substring(m.Value.TrimEnd('|', ';', ',').Length) + despues, @"^[|;,\t]", "");
            string[] p = (antes.Length == 0 ? despues : despues.Length == 0 ? antes : antes + "|" + despues).Split('|', '\t');
            nombre = p[0].Trim(sep);
            if (p.Length > 1) album = p[1].Trim(sep);
            if (p.Length > 2) anio = p[2].Trim(sep);
            return true;
        }

        public static readonly Regex ReUrl = new Regex(@"(https?://|www\.|youtu\.be/|youtube\.com/|music\.youtube\.com/)[^\s|]+",
            RegexOptions.IgnoreCase);

        // ------------------------------------------------------- YouTube ---
        public static string DesdeYouTube(List<FilaYouTube> filas, IReporte rep)
        {
            Herramientas.Exigir("yt-dlp.exe", "ffmpeg.exe", "ffprobe.exe");
            List<FilaYouTube> pendientes = filas.Where(f => !f.Hecho).ToList();
            int hechas = 0, errores = 0;
            for (int i = 0; i < pendientes.Count; i++)
            {
                if (rep.Cancelacion.IsCancellationRequested) throw new CanceladoException();
                FilaYouTube f = pendientes[i];
                string nombre = Texto.NombreArchivo(f.Nombre);
                string etiqueta = "(" + (i + 1) + "/" + pendientes.Count + ") " + nombre;
                rep.Progreso((double)i / pendientes.Count, etiqueta);
                string carpeta = null;
                bool creada = false;
                try
                {
                    if (!YouTube.EsUrl(f.Url)) throw new ArgumentException("the link doesn't look like YouTube");
                    if (nombre.Length == 0) throw new ArgumentException("missing the \"Artist - Song\" name");
                    if (!Directory.Exists(f.Destino)) throw new DirectoryNotFoundException("the destination folder does not exist: " + f.Destino);
                    Portada.Imagen portada = Comprobar(f, rep);
                    string a, c;
                    if (!Texto.PartirArtistaCancion(nombre, out a, out c))
                    {
                        rep.Log("  \"" + nombre + "\" is not in the form \"Artist - Song\"; the artist will be \""
                            + GeneradorAudio.ArtistaSinNombre + "\".", Nivel.Aviso);
                    }
                    carpeta = Path.Combine(f.Destino, nombre);
                    if (Directory.Exists(carpeta) && Biblioteca.TieneChart(carpeta))
                    {
                        throw new IOException("a song with a chart already exists in " + carpeta);
                    }
                    creada = !Directory.Exists(carpeta);
                    Directory.CreateDirectory(carpeta);

                    // si ya se bajo en un intento anterior, no se vuelve a bajar
                    string video = Directory.GetFiles(carpeta).FirstOrDefault(x =>
                        Biblioteca.EsVideo(x) && (Path.GetFileNameWithoutExtension(x).Equals(nombre, StringComparison.OrdinalIgnoreCase)
                        || Path.GetFileNameWithoutExtension(x).Equals("video", StringComparison.OrdinalIgnoreCase)));
                    if (video == null)
                    {
                        f.Estado = "Downloading...";
                        video = YouTube.Descargar(f.Url, carpeta, nombre, f.Resolucion, rep, etiqueta);
                        video = YouTube.AsegurarH264(video, rep, etiqueta);
                        DescargarVideos.LimpiarRestos(carpeta, nombre);
                        rep.Log("  downloaded: " + Path.GetFileName(video) + " (" + Texto.Tamano(new FileInfo(video).Length) + ")", Nivel.Detalle);
                    }
                    f.Estado = "Generating chart...";
                    string detalle;
                    if (!GeneradorAudio.Una(carpeta, out detalle))
                    {
                        throw new IOException("could not generate: " + detalle);
                    }
                    f.Hecho = true;
                    f.Estado = "Done";
                    PonerAlbum(f, carpeta, portada, rep);
                    f.Video = Biblioteca.VideoDeFondo(carpeta);
                    hechas++;
                    rep.Log("✓ " + nombre + ": " + detalle);
                }
                catch (CanceladoException)
                {
                    f.Estado = "Canceled";
                    if (carpeta != null) Deshacer(carpeta, nombre, creada);
                    throw;
                }
                catch (Exception ex)
                {
                    errores++;
                    f.Estado = "Error: " + ex.Message;
                    rep.Log("✗ " + nombre + ": " + ex.Message, Nivel.Error);
                    if (carpeta != null) Deshacer(carpeta, nombre, creada);
                }
            }
            string msg = hechas + " chart(s) generated" + (errores > 0 ? "; " + errores + " failed (see the log)" : "") + "."
                + (hechas > 0 ? "\n\nRescan your songs in Clone Hero to see them." : "");
            if (errores > 0 && hechas == 0) throw new IOException(msg);
            return msg;
        }

        // Si falla a medias: fuera los restos de la descarga, y la carpeta
        // si la creamos nosotros y quedo vacia.
        private static void Deshacer(string carpeta, string nombre, bool creada)
        {
            DescargarVideos.LimpiarRestos(carpeta, nombre);
            try
            {
                if (creada && Directory.Exists(carpeta) && Directory.GetFileSystemEntries(carpeta).Length == 0)
                {
                    Directory.Delete(carpeta);
                }
            }
            catch (Exception)
            {
            }
        }

        // ------------------------------------------------------- archivos --
        public static List<FilaGenerar> Buscar(string raiz, IReporte rep)
        {
            rep.Progreso(-1, "Looking for audio and video files without a chart...");
            List<GeneradorAudio.Plan> planes = GeneradorAudio.Planificar(raiz);
            List<FilaGenerar> salida = new List<FilaGenerar>();
            foreach (GeneradorAudio.Plan p in planes)
            {
                salida.Add(new FilaGenerar
                {
                    Plan = p,
                    Carpeta = Biblioteca.Relativa(raiz, p.Carpeta),
                    Fuente = p.Existe ? Path.GetFileName(p.Fuente)
                        : string.Join(" + ", p.Mover.Select(Path.GetFileName)),
                    Artista = p.Artista,
                    Titulo = p.Titulo,
                    Accion = p.Existe ? "Generate in its folder" : "Create folder and generate"
                });
            }
            rep.Log("Songs to generate: " + salida.Count);
            return salida;
        }

        public static string DesdeArchivos(List<FilaGenerar> filas, IReporte rep)
        {
            Herramientas.Exigir("ffmpeg.exe");
            List<FilaGenerar> pendientes = filas.Where(f => !f.Hecho).ToList();
            int hechas = 0, saltadas = 0, errores = 0;
            for (int i = 0; i < pendientes.Count; i++)
            {
                if (rep.Cancelacion.IsCancellationRequested) throw new CanceladoException();
                FilaGenerar f = pendientes[i];
                rep.Progreso((double)i / pendientes.Count, "(" + (i + 1) + "/" + pendientes.Count + ") " + f.Carpeta);
                try
                {
                    f.Estado = "Generating...";
                    Portada.Imagen portada = Comprobar(f, rep);
                    string carpeta = GeneradorAudio.Acomodar(f.Plan);
                    string detalle;
                    if (GeneradorAudio.Una(carpeta, out detalle))
                    {
                        f.Hecho = true;
                        f.Estado = "Done";
                        PonerAlbum(f, carpeta, portada, rep);
                        f.Video = Biblioteca.VideoDeFondo(carpeta);
                        hechas++;
                        rep.Log("✓ " + f.Carpeta + ": " + detalle);
                    }
                    else
                    {
                        saltadas++;
                        f.Hecho = true;
                        f.Estado = "Skipped: " + detalle;
                        rep.Log("· " + f.Carpeta + ": " + detalle, Nivel.Aviso);
                    }
                }
                catch (CanceladoException)
                {
                    f.Estado = "Canceled";
                    throw;
                }
                catch (Exception ex)
                {
                    errores++;
                    f.Estado = "Error: " + ex.Message;
                    rep.Log("✗ " + f.Carpeta + ": " + ex.Message, Nivel.Error);
                }
            }
            string msg = hechas + " chart(s) generated"
                + (saltadas > 0 ? "; " + saltadas + " skipped" : "")
                + (errores > 0 ? "; " + errores + " failed (see the log)" : "") + "."
                + (hechas > 0 ? "\n\nRescan your songs in Clone Hero to see them." : "");
            if (errores > 0 && hechas == 0) throw new IOException(msg);
            return msg;
        }

        // ----------------------------------------------- descartar videos --
        // El chart ya tiene su audio aparte, asi que el video sobra si no
        // gusta: va a la papelera y queda video.txt, la marca con la que
        // "Download videos" se salta la cancion.
        public static string DescartarVideos(List<FilaConVideo> filas, IReporte rep)
        {
            int hechos = 0, errores = 0;
            for (int i = 0; i < filas.Count; i++)
            {
                if (rep.Cancelacion.IsCancellationRequested) throw new CanceladoException();
                FilaConVideo f = filas[i];
                if (f.Video == null) continue;
                string carpeta = Path.GetDirectoryName(f.Video);
                string nombre = Path.GetFileName(carpeta);
                rep.Progreso((double)i / filas.Count, "(" + (i + 1) + "/" + filas.Count + ") " + nombre);
                try
                {
                    // sin otra pista, el video ES el audio de la cancion
                    if (Biblioteca.Pistas(carpeta).Count == 0)
                    {
                        throw new IOException("the song has no audio file apart from the video, so the video was kept");
                    }
                    for (string v; (v = Biblioteca.VideoDeFondo(carpeta)) != null; )
                    {
                        File.SetAttributes(v, FileAttributes.Normal);
                        FileSystem.DeleteFile(v, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                        if (File.Exists(v)) throw new IOException("could not delete " + Path.GetFileName(v));
                    }
                    FilaYouTube yt = f as FilaYouTube;
                    File.WriteAllText(Path.Combine(carpeta, "video.txt"),
                        "Do not download a video for this song (Cool Chart Manager).\r\n"
                        + (yt == null ? "" : "Discarded: " + yt.Url + "\r\n"), new UTF8Encoding(false));
                    string ruta = Path.Combine(carpeta, "song.ini");
                    if (File.Exists(ruta))
                    {
                        SongIni ini = SongIni.Cargar(ruta);
                        ini.Quitar("video_start_time");
                        ini.Guardar();
                    }
                    f.Video = null;
                    f.Estado = "Done, video discarded (video.txt)";
                    hechos++;
                    rep.Log("Video discarded: " + nombre);
                }
                catch (Exception ex)
                {
                    errores++;
                    rep.Log("✗ " + nombre + ": " + ex.Message, Nivel.Error);
                }
            }
            string msg = hechos + " video(s) discarded (sent to the Recycle Bin)"
                + (errores > 0 ? "; " + errores + " failed (see the log)" : "") + ".";
            if (errores > 0 && hechos == 0) throw new IOException(msg);
            return msg;
        }

        // ------------------------------------------------ cola persistente --
        // La lista de links se guarda entre sesiones (data\cola_youtube.json).
        public static void GuardarCola(IEnumerable<FilaYouTube> filas)
        {
            try
            {
                List<object> l = new List<object>();
                foreach (FilaYouTube f in filas)
                {
                    if (f.Hecho) continue;
                    Dictionary<string, object> d = new Dictionary<string, object>();
                    d["url"] = f.Url;
                    d["nombre"] = f.Nombre;
                    d["destino"] = f.Destino;
                    d["resolucion"] = f.Resolucion;
                    if (f.Album.Length > 0) d["album"] = f.Album;
                    if (f.Anio.Length > 0) d["anio"] = f.Anio;
                    if (f.Portada.Length > 0) d["portada"] = f.Portada;
                    l.Add(d);
                }
                Json.EscribirArchivo(Path.Combine(Herramientas.CarpetaDatos, "cola_youtube.json"), l);
            }
            catch (Exception ex)
            {
                Log.AlArchivo("could not save the queue: " + ex.Message, Nivel.Aviso);
            }
        }

        public static List<FilaYouTube> CargarCola()
        {
            List<FilaYouTube> salida = new List<FilaYouTube>();
            try
            {
                string ruta = Path.Combine(Herramientas.CarpetaDatos, "cola_youtube.json");
                if (!File.Exists(ruta)) return salida;
                foreach (object o in Json.Lista(Json.LeerArchivo(ruta)))
                {
                    Dictionary<string, object> d = Json.Objeto(o);
                    if (d == null) continue;
                    salida.Add(new FilaYouTube
                    {
                        Url = Json.Cadena(d, "url"),
                        Nombre = Json.Cadena(d, "nombre"),
                        Destino = Json.Cadena(d, "destino"),
                        Resolucion = (int)(Json.Numero(d, "resolucion") ?? 720),
                        Album = Json.Cadena(d, "album"),
                        Anio = Json.Cadena(d, "anio"),
                        Portada = Json.Cadena(d, "portada")
                    });
                }
            }
            catch (Exception ex)
            {
                Log.AlArchivo("unreadable queue: " + ex.Message, Nivel.Aviso);
            }
            return salida;
        }
    }
}
