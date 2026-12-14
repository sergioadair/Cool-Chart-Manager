using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using CoolChartManager.Core;
using CoolChartManager.Generador;

namespace CoolChartManager.Funciones
{
    // Una fila de la lista de YouTube: un link y el nombre que tendra.
    public class FilaYouTube : INotifyPropertyChanged
    {
        private string url = "", nombre = "", destino = "", estado = "Pendiente";
        private int resolucion = 720;

        public string Url { get { return url; } set { url = (value ?? "").Trim(); Cambio("Url"); } }
        public string Nombre { get { return nombre; } set { nombre = value ?? ""; Cambio("Nombre"); } }
        public string Destino { get { return destino; } set { destino = value ?? ""; Cambio("Destino"); } }
        public int Resolucion { get { return resolucion; } set { resolucion = value; Cambio("Resolucion"); } }
        public string Estado { get { return estado; } set { estado = value; Cambio("Estado"); } }
        public bool Hecho;

        public event PropertyChangedEventHandler PropertyChanged;
        private void Cambio(string p) { PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p)); }
    }

    public class FilaGenerar : INotifyPropertyChanged
    {
        private string estado = "Pendiente";

        public string Carpeta { get; set; }
        public string Fuente { get; set; }
        public string Artista { get; set; }
        public string Titulo { get; set; }
        public string Accion { get; set; }
        public GeneradorAudio.Plan Plan;
        public bool Hecho;

        public string Estado { get { return estado; } set { estado = value; Cambio("Estado"); } }

        public event PropertyChangedEventHandler PropertyChanged;
        private void Cambio(string p) { PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p)); }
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
                    if (!YouTube.EsUrl(f.Url)) throw new ArgumentException("el link no parece de YouTube");
                    if (nombre.Length == 0) throw new ArgumentException("falta el nombre \"Artista - Canción\"");
                    if (!Directory.Exists(f.Destino)) throw new DirectoryNotFoundException("no existe la carpeta destino " + f.Destino);
                    string a, c;
                    if (!Texto.PartirArtistaCancion(nombre, out a, out c))
                    {
                        rep.Log("  \"" + nombre + "\" no tiene la forma \"Artista - Canción\"; el artista será \""
                            + GeneradorAudio.ArtistaSinNombre + "\".", Nivel.Aviso);
                    }
                    carpeta = Path.Combine(f.Destino, nombre);
                    if (Directory.Exists(carpeta) && Biblioteca.TieneChart(carpeta))
                    {
                        throw new IOException("ya existe una canción con chart en " + carpeta);
                    }
                    creada = !Directory.Exists(carpeta);
                    Directory.CreateDirectory(carpeta);

                    // si ya se bajo en un intento anterior, no se vuelve a bajar
                    string video = Directory.GetFiles(carpeta).FirstOrDefault(x =>
                        Biblioteca.EsVideo(x) && (Path.GetFileNameWithoutExtension(x).Equals(nombre, StringComparison.OrdinalIgnoreCase)
                        || Path.GetFileNameWithoutExtension(x).Equals("video", StringComparison.OrdinalIgnoreCase)));
                    if (video == null)
                    {
                        f.Estado = "Descargando...";
                        video = YouTube.Descargar(f.Url, carpeta, nombre, f.Resolucion, rep, etiqueta);
                        video = YouTube.AsegurarH264(video, rep, etiqueta);
                        DescargarVideos.LimpiarRestos(carpeta, nombre);
                        rep.Log("  descargado: " + Path.GetFileName(video) + " (" + Texto.Tamano(new FileInfo(video).Length) + ")", Nivel.Detalle);
                    }
                    f.Estado = "Generando chart...";
                    string detalle;
                    if (!GeneradorAudio.Una(carpeta, out detalle))
                    {
                        throw new IOException("no se pudo generar: " + detalle);
                    }
                    f.Hecho = true;
                    f.Estado = "Listo";
                    hechas++;
                    rep.Log("✓ " + nombre + ": " + detalle);
                }
                catch (CanceladoException)
                {
                    f.Estado = "Cancelado";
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
            string msg = hechas + " chart(s) generado(s)" + (errores > 0 ? "; " + errores + " con error (ver registro)" : "") + "."
                + (hechas > 0 ? "\n\nEn Clone Hero, reescanea las canciones para verlos." : "");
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
            rep.Progreso(-1, "Buscando audios y videos sin chart...");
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
                    Accion = p.Existe ? "Generar en su carpeta" : "Crear carpeta y generar"
                });
            }
            rep.Log("Canciones por generar: " + salida.Count);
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
                    f.Estado = "Generando...";
                    string carpeta = GeneradorAudio.Acomodar(f.Plan);
                    string detalle;
                    if (GeneradorAudio.Una(carpeta, out detalle))
                    {
                        f.Hecho = true;
                        f.Estado = "Listo";
                        hechas++;
                        rep.Log("✓ " + f.Carpeta + ": " + detalle);
                    }
                    else
                    {
                        saltadas++;
                        f.Hecho = true;
                        f.Estado = "Saltada: " + detalle;
                        rep.Log("· " + f.Carpeta + ": " + detalle, Nivel.Aviso);
                    }
                }
                catch (CanceladoException)
                {
                    f.Estado = "Cancelado";
                    throw;
                }
                catch (Exception ex)
                {
                    errores++;
                    f.Estado = "Error: " + ex.Message;
                    rep.Log("✗ " + f.Carpeta + ": " + ex.Message, Nivel.Error);
                }
            }
            string msg = hechas + " chart(s) generado(s)"
                + (saltadas > 0 ? "; " + saltadas + " saltada(s)" : "")
                + (errores > 0 ? "; " + errores + " con error (ver registro)" : "") + "."
                + (hechas > 0 ? "\n\nEn Clone Hero, reescanea las canciones para verlos." : "");
            if (errores > 0 && hechas == 0) throw new IOException(msg);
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
                    l.Add(d);
                }
                Json.EscribirArchivo(Path.Combine(Herramientas.CarpetaDatos, "cola_youtube.json"), l);
            }
            catch (Exception ex)
            {
                Log.AlArchivo("no se pudo guardar la cola: " + ex.Message, Nivel.Aviso);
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
                        Resolucion = (int)(Json.Numero(d, "resolucion") ?? 720)
                    });
                }
            }
            catch (Exception ex)
            {
                Log.AlArchivo("cola ilegible: " + ex.Message, Nivel.Aviso);
            }
            return salida;
        }
    }
}
