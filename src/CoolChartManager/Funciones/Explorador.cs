using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CoolChartManager.Core;
using CoolChartManager.Generador;
using Microsoft.VisualBasic.FileIO;

namespace CoolChartManager.Funciones
{
    // Un instrumento tal como lo ve el explorador: la clave de intensidad del
    // song.ini (diff_guitar...) y la pista del chart (Single...). Banda y voz
    // solo tienen intensidad.
    public class InstrumentoExplorador
    {
        public string Nombre { get; set; }
        public string ClaveIni;
        public string Pista;
        public override string ToString() { return Nombre; }

        public static readonly InstrumentoExplorador[] Todos =
        {
            new InstrumentoExplorador { Nombre = "Any instrument" },
            new InstrumentoExplorador { Nombre = "Guitar", ClaveIni = "diff_guitar", Pista = "Single" },
            new InstrumentoExplorador { Nombre = "Bass", ClaveIni = "diff_bass", Pista = "DoubleBass" },
            new InstrumentoExplorador { Nombre = "Rhythm", ClaveIni = "diff_rhythm", Pista = "DoubleRhythm" },
            new InstrumentoExplorador { Nombre = "Co-op", ClaveIni = "diff_guitar_coop", Pista = "DoubleGuitar" },
            new InstrumentoExplorador { Nombre = "Keys", ClaveIni = "diff_keys", Pista = "Keyboard" },
            new InstrumentoExplorador { Nombre = "Drums", ClaveIni = "diff_drums", Pista = "Drums" },
            new InstrumentoExplorador { Nombre = "GHL Guitar", ClaveIni = "diff_guitarghl", Pista = "GHLGuitar" },
            new InstrumentoExplorador { Nombre = "GHL Bass", ClaveIni = "diff_bassghl", Pista = "GHLBass" },
            new InstrumentoExplorador { Nombre = "Vocals", ClaveIni = "diff_vocals" },
            new InstrumentoExplorador { Nombre = "Band", ClaveIni = "diff_band" },
        };

        public bool EsCualquiera { get { return ClaveIni == null; } }
    }

    // Una cancion en la tabla del explorador.
    public class FichaChart : INotifyPropertyChanged
    {
        public Cancion C;
        // intensidad por clave del song.ini (diff_guitar = 4...); -1 = sin parte
        public Dictionary<string, int> Intensidades = new Dictionary<string, int>();
        // niveles por pista del chart: bit 0 Easy ... bit 3 Expert
        public Dictionary<string, int> Niveles = new Dictionary<string, int>();
        public int Global = -1;
        public bool GlobalCalculada;     // no venia en el song.ini
        public string Video;             // ruta del video de fondo, o null
        public bool VideoTxt;            // video.txt: "no quiero video"

        // para la busqueda
        internal string nArtista, nNombre, nAlbum, nCharter, nCarpeta, nTodo;
        internal string[][] palabras;
        public double Puntos;
        public int Coinciden;

        // lo que se ve en cada columna (depende del instrumento elegido)
        public InstrumentoExplorador Instrumento = InstrumentoExplorador.Todos[0];

        public string Artista { get { return C.ArtistaLimpio; } }
        public string Cancion { get { return C.NombreLimpio; } }
        public string Album { get { return Texto.SinEtiquetas(C.Album); } }
        public string Anio { get { return C.Anio.HasValue ? C.Anio.Value.ToString(CultureInfo.InvariantCulture) : C.AnioTexto; } }
        public int AnioOrden { get { return C.Anio ?? -1; } }
        public string Charter { get { return Texto.SinEtiquetas(C.Charter); } }
        public string Carpeta { get { return C.NombreCarpeta; } }
        public string Ruta { get { return C.Carpeta; } }
        public string TextoGlobal { get { return Global < 0 ? "" : Global.ToString(CultureInfo.InvariantCulture); } }
        public int GlobalOrden { get { return Global; } }
        public string TextoVideo { get { return Video != null ? "Yes" : VideoTxt ? "Blocked" : ""; } }
        public int IntensidadOrden { get { return Intensidad(Instrumento); } }
        public string TextoIntensidad
        {
            get { int i = Intensidad(Instrumento); return i < 0 ? "" : i.ToString(CultureInfo.InvariantCulture); }
        }
        public string TextoNiveles
        {
            get
            {
                int m = MascaraNiveles(Instrumento);
                if (m == 0) return "";
                string[] l = { "E", "M", "H", "X" };
                List<string> s = new List<string>();
                for (int i = 0; i < 4; i++) if ((m & (1 << i)) != 0) s.Add(l[i]);
                return string.Join(" ", s);
            }
        }
        public string Estado { get { return estado; } set { estado = value; Avisar("Estado"); } }
        private string estado = "";

        public int Intensidad(InstrumentoExplorador ins)
        {
            int v;
            if (!ins.EsCualquiera) return Intensidades.TryGetValue(ins.ClaveIni, out v) ? v : -1;
            int max = -1;
            foreach (KeyValuePair<string, int> kv in Intensidades)
            {
                if (kv.Key != "diff_band" && kv.Value > max) max = kv.Value;
            }
            return max;
        }

        public int MascaraNiveles(InstrumentoExplorador ins)
        {
            int v;
            if (ins.Pista != null) return Niveles.TryGetValue(ins.Pista, out v) ? v : 0;
            if (!ins.EsCualquiera && ins.ClaveIni != "diff_band") return 0;
            int m = 0;
            foreach (int x in Niveles.Values) m |= x;
            return m;
        }

        // Lo escrito en el song.ini cambio (o la carpeta se movio): rehacer
        // los textos de busqueda y avisar a la tabla.
        public void Refrescar()
        {
            Explorador.Indexar(this);
            foreach (string p in new[] { "Artista", "Cancion", "Album", "Anio", "Charter", "Carpeta", "Ruta",
                                         "TextoVideo", "TextoIntensidad", "TextoNiveles", "TextoGlobal" })
            {
                Avisar(p);
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        private void Avisar(string p) { PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p)); }
    }

    // Lo que pide la busqueda avanzada. null o vacio = no filtra.
    public class FiltroExplorador
    {
        public string General;
        public string Artista, Cancion, Album, Charter;
        public int? AnioDesde, AnioHasta;
        public int? GlobalDesde, GlobalHasta;
        public InstrumentoExplorador Instrumento = InstrumentoExplorador.Todos[0];
        public int? IntensidadDesde, IntensidadHasta;
        public int Niveles;              // los que tiene que traer (mascara)
        public int Video;                // 0 da igual, 1 con video, 2 sin video
    }

    public class EdicionChart
    {
        // null = no cambiar
        public string Artista, Cancion, Album, Anio;
        // la imagen elegida como portada
        public string Portada;
        // solo con una cancion: el nombre nuevo de la carpeta
        public string Carpeta;
        // con varias: carpeta = "Artista - Cancion"
        public bool CarpetaDesdeNombre;
    }

    public static class Explorador
    {
        private static string RutaCache
        {
            get { return Path.Combine(Herramientas.CarpetaDatos, "explorer_cache.json"); }
        }

        private static readonly string[] ClavesIntensidad =
            InstrumentoExplorador.Todos.Where(i => !i.EsCualquiera).Select(i => i.ClaveIni).ToArray();

        // ------------------------------------------------------------- leer --
        // El song.ini se lee siempre (es rapido y es lo que el usuario edita).
        // Del chart solo hace falta saber que niveles trae y, si el song.ini no
        // tiene diff_global, calcularla: eso es lo caro, y se guarda en
        // data\explorer_cache.json por archivo, tamano y fecha.
        public static List<FichaChart> Cargar(string raiz, bool recursivo, IReporte rep)
        {
            rep.Progreso(-1, "Looking for songs...");
            List<string> carpetas = Biblioteca.Canciones(raiz, recursivo, rep.Cancelacion,
                d => rep.Progreso(-1, "Looking for songs... " + Biblioteca.Relativa(raiz, d)));
            rep.Log("Songs found: " + carpetas.Count);

            Dictionary<string, object> cache = LeerCache();
            object candado = new object();
            double referencia = Dificultad.ReferenceNps;
            FichaChart[] fichas = new FichaChart[carpetas.Count];
            int hechas = 0, leidos = 0, errores = 0;
            ParallelOptions po = new ParallelOptions
            {
                CancellationToken = rep.Cancelacion,
                MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount)
            };
            try
            {
                Parallel.For(0, carpetas.Count, po, i =>
                {
                    FichaChart f = new FichaChart();
                    try
                    {
                        f.C = Core.Cancion.Leer(carpetas[i]);
                        LeerIni(f);
                    }
                    catch (Exception ex)
                    {
                        if (f.C == null) f.C = new Cancion { Carpeta = carpetas[i], Nombre = Path.GetFileName(carpetas[i]) };
                        Interlocked.Increment(ref errores);
                        rep.Log("Could not read " + carpetas[i] + ": " + ex.Message, Nivel.Aviso);
                    }
                    f.Video = Biblioteca.VideoDeFondo(carpetas[i]);
                    f.VideoTxt = f.Video == null && Biblioteca.ArchivoVideoCualquiera(carpetas[i]) != null;
                    if (LeerChart(f, cache, candado, referencia)) Interlocked.Increment(ref leidos);
                    Indexar(f);
                    fichas[i] = f;
                    int n = Interlocked.Increment(ref hechas);
                    if (n % 25 == 0)
                    {
                        rep.Progreso((double)n / carpetas.Count, "Reading songs... " + n + " of " + carpetas.Count);
                    }
                });
            }
            finally
            {
                // aunque se cancele, lo ya leido sirve para la proxima vez
                if (leidos > 0) GuardarCache(cache, candado);
            }
            rep.Log("Charts analyzed: " + leidos + " (the rest came from the cache)", Nivel.Detalle);
            if (errores > 0) rep.Log(errores + " song.ini could not be read.", Nivel.Aviso);
            return fichas.Where(f => f != null).ToList();
        }

        private static void LeerIni(FichaChart f)
        {
            f.Intensidades.Clear();
            f.Global = -1;
            f.GlobalCalculada = false;
            if (!File.Exists(f.C.RutaIni)) return;
            SongIni ini = SongIni.Cargar(f.C.RutaIni);
            foreach (string k in ClavesIntensidad)
            {
                int? v = ini.Entero(k);
                if (v.HasValue && v.Value >= 0) f.Intensidades[k] = v.Value;
            }
            int? g = ini.Entero(Dificultad.IniKey);
            if (g.HasValue && g.Value >= 0) f.Global = Math.Min(100, g.Value);
        }

        // El chart que lee el juego: notes.mid manda sobre notes.chart.
        public static string ArchivoChart(string carpeta, out bool midi)
        {
            midi = true;
            foreach (string n in new[] { "notes.mid", "notes.midi" })
            {
                string p = Path.Combine(carpeta, n);
                if (File.Exists(p)) return p;
            }
            midi = false;
            string c = Path.Combine(carpeta, "notes.chart");
            return File.Exists(c) ? c : null;
        }

        // true si hubo que abrir el chart (no estaba en la cache).
        private static bool LeerChart(FichaChart f, Dictionary<string, object> cache, object candado, double referencia)
        {
            bool midi;
            string chart = ArchivoChart(f.C.Carpeta, out midi);
            if (chart == null) return false;
            FileInfo fi = new FileInfo(chart);
            string clave = chart.ToLowerInvariant();
            string sello = fi.Length + "|" + fi.LastWriteTimeUtc.Ticks;
            Dictionary<string, object> e;
            lock (candado) e = Json.Objeto(cache.TryGetValue(clave, out object o) ? o : null);
            if (e != null && Json.Cadena(e, "s") == sello
                && Math.Abs((Json.Numero(e, "r") ?? 0) - referencia) < 1e-6)
            {
                Dictionary<string, object> nv = Json.Objeto(e.TryGetValue("n", out object on) ? on : null);
                if (nv != null)
                {
                    foreach (KeyValuePair<string, object> kv in nv)
                    {
                        f.Niveles[kv.Key] = Convert.ToInt32(kv.Value, CultureInfo.InvariantCulture);
                    }
                }
                if (f.Global < 0)
                {
                    int g = (int)(Json.Numero(e, "g") ?? -1);
                    if (g >= 0) { f.Global = g; f.GlobalCalculada = true; }
                }
                return false;
            }
            Dificultad.Perfil perfil;
            Dictionary<string, int> niveles = Dificultad.Niveles(chart, midi, true, out perfil);
            if (niveles != null) f.Niveles = niveles;
            int calc = perfil != null ? perfil.global : -1;
            if (f.Global < 0 && calc >= 0) { f.Global = calc; f.GlobalCalculada = true; }
            Dictionary<string, object> nuevo = new Dictionary<string, object>();
            nuevo["s"] = sello;
            nuevo["r"] = referencia;
            nuevo["g"] = calc;
            Dictionary<string, object> n2 = new Dictionary<string, object>();
            foreach (KeyValuePair<string, int> kv in f.Niveles) n2[kv.Key] = kv.Value;
            nuevo["n"] = n2;
            lock (candado) cache[clave] = nuevo;
            return true;
        }

        private static Dictionary<string, object> LeerCache()
        {
            try
            {
                if (File.Exists(RutaCache))
                {
                    Dictionary<string, object> d = Json.Objeto(Json.LeerArchivo(RutaCache));
                    if (d != null) return d;
                }
            }
            catch (Exception ex)
            {
                Log.AlArchivo("unreadable explorer cache: " + ex.Message, Nivel.Aviso);
            }
            return new Dictionary<string, object>();
        }

        private static void GuardarCache(Dictionary<string, object> cache, object candado)
        {
            try
            {
                lock (candado) Json.EscribirArchivo(RutaCache, cache);
            }
            catch (Exception ex)
            {
                Log.AlArchivo("could not save the explorer cache: " + ex.Message, Nivel.Aviso);
            }
        }

        // ---------------------------------------------------------- buscar --
        internal static void Indexar(FichaChart f)
        {
            f.nArtista = Texto.Clave(f.C.Artista, false);
            f.nNombre = Texto.Clave(f.C.Nombre, false);
            f.nAlbum = Texto.Clave(f.C.Album, false);
            f.nCharter = Texto.Clave(f.C.Charter, false);
            f.nCarpeta = Texto.Clave(f.C.NombreCarpeta, false);
            f.nTodo = f.nArtista + " " + f.nNombre;
            f.palabras = new[] { f.nNombre, f.nArtista, f.nAlbum, f.nCharter, f.nCarpeta }
                .Select(t => t.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)).ToArray();
        }

        // Peso de cada campo en la busqueda general, en el orden de palabras.
        private static readonly double[] Pesos = { 1.0, 1.0, 0.6, 0.5, 0.4 };

        public static List<FichaChart> Filtrar(IEnumerable<FichaChart> todas, FiltroExplorador fl)
        {
            string[] tokens = Texto.Clave(fl.General, false)
                .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string frase = string.Join(" ", tokens);
            int minimo = (tokens.Length + 1) / 2;
            string[] tArtista = Tokens(fl.Artista), tCancion = Tokens(fl.Cancion),
                     tAlbum = Tokens(fl.Album), tCharter = Tokens(fl.Charter);
            List<FichaChart> salida = new List<FichaChart>();
            foreach (FichaChart f in todas)
            {
                f.Instrumento = fl.Instrumento;
                if (!Contiene(f.nArtista, tArtista) || !Contiene(f.nNombre, tCancion)
                    || !Contiene(f.nAlbum, tAlbum) || !Contiene(f.nCharter, tCharter)) continue;
                if (fl.AnioDesde.HasValue || fl.AnioHasta.HasValue)
                {
                    if (!f.C.Anio.HasValue) continue;
                    if (fl.AnioDesde.HasValue && f.C.Anio.Value < fl.AnioDesde.Value) continue;
                    if (fl.AnioHasta.HasValue && f.C.Anio.Value > fl.AnioHasta.Value) continue;
                }
                if (fl.GlobalDesde.HasValue || fl.GlobalHasta.HasValue)
                {
                    if (f.Global < 0) continue;
                    if (fl.GlobalDesde.HasValue && f.Global < fl.GlobalDesde.Value) continue;
                    if (fl.GlobalHasta.HasValue && f.Global > fl.GlobalHasta.Value) continue;
                }
                if ((fl.IntensidadDesde.HasValue || fl.IntensidadHasta.HasValue) && !IntensidadEnRango(f, fl)) continue;
                if (fl.Niveles != 0 && !TieneNiveles(f, fl)) continue;
                if (fl.Video == 1 && f.Video == null) continue;
                if (fl.Video == 2 && f.Video != null) continue;
                if (tokens.Length > 0)
                {
                    Puntuar(f, tokens, frase);
                    if (f.Coinciden < Math.Max(1, minimo)) continue;
                }
                else
                {
                    f.Puntos = 0;
                    f.Coinciden = 0;
                }
                salida.Add(f);
            }
            if (tokens.Length > 1 && salida.Any(f => f.Coinciden == tokens.Length))
            {
                // si hay canciones con TODAS las palabras, solo esas: las que
                // tienen la mitad solo sirven cuando no hay nada mejor
                salida = salida.Where(f => f.Coinciden == tokens.Length).ToList();
            }
            if (tokens.Length > 0)
            {
                salida.Sort((a, b) =>
                {
                    int c = b.Coinciden.CompareTo(a.Coinciden);
                    if (c == 0) c = b.Puntos.CompareTo(a.Puntos);
                    if (c == 0) c = Texto.Comparar(a.C.Titulo, b.C.Titulo);
                    return c;
                });
            }
            else
            {
                salida.Sort((a, b) =>
                {
                    int c = Texto.Comparar(a.Artista, b.Artista);
                    return c != 0 ? c : Texto.Comparar(a.Cancion, b.Cancion);
                });
            }
            return salida;
        }

        private static bool IntensidadEnRango(FichaChart f, FiltroExplorador fl)
        {
            int desde = fl.IntensidadDesde ?? 0, hasta = fl.IntensidadHasta ?? int.MaxValue;
            if (!fl.Instrumento.EsCualquiera)
            {
                int v = f.Intensidad(fl.Instrumento);
                return v >= 0 && v >= desde && v <= hasta;
            }
            foreach (int v in f.Intensidades.Values)
            {
                if (v >= desde && v <= hasta) return true;
            }
            return false;
        }

        private static bool TieneNiveles(FichaChart f, FiltroExplorador fl)
        {
            if (fl.Instrumento.EsCualquiera || fl.Instrumento.ClaveIni == "diff_band")
            {
                // algun instrumento con todos los niveles pedidos
                return f.Niveles.Values.Any(m => (m & fl.Niveles) == fl.Niveles);
            }
            return (f.MascaraNiveles(fl.Instrumento) & fl.Niveles) == fl.Niveles;
        }

        private static string[] Tokens(string t)
        {
            return Texto.Clave(t, false).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        }

        private static bool Contiene(string campo, string[] tokens)
        {
            foreach (string t in tokens)
            {
                if (campo.IndexOf(t, StringComparison.Ordinal) < 0) return false;
            }
            return true;
        }

        // La busqueda general: cada palabra se busca en todos los campos
        // (nombre, artista, album, charter, carpeta) y cuenta lo mejor que
        // encuentre: palabra entera, comienzo, dentro, o con una letra mal.
        // Despues, premios si la frase entera coincide con el nombre o el
        // artista. Manda cuantas palabras se encontraron; luego los puntos.
        private static void Puntuar(FichaChart f, string[] tokens, string frase)
        {
            double total = 0;
            int coinciden = 0;
            foreach (string t in tokens)
            {
                double mejor = 0;
                for (int c = 0; c < f.palabras.Length; c++)
                {
                    double v = 0;
                    foreach (string p in f.palabras[c])
                    {
                        double x;
                        if (p == t) x = 3;
                        else if (p.StartsWith(t, StringComparison.Ordinal)) x = 2;
                        else if (t.Length >= 3 && p.IndexOf(t, StringComparison.Ordinal) >= 0) x = 1.2;
                        else if (t.Length >= 4 && Math.Abs(p.Length - t.Length) <= 2
                                 && Distancia(p, t, t.Length >= 7 ? 2 : 1)) x = 1;
                        else x = 0;
                        if (x > v) v = x;
                    }
                    v *= Pesos[c];
                    if (v > mejor) mejor = v;
                }
                if (mejor > 0)
                {
                    coinciden++;
                    total += mejor;
                }
            }
            if (frase.Length > 0)
            {
                if (f.nNombre == frase) total += 6;
                else if (f.nNombre.StartsWith(frase, StringComparison.Ordinal)) total += 2.5;
                if (f.nArtista == frase) total += 4;
                if (f.nTodo.IndexOf(frase, StringComparison.Ordinal) >= 0) total += 3;
                if ((f.nArtista + " " + f.nNombre) == frase || (f.nNombre + " " + f.nArtista) == frase) total += 5;
            }
            f.Puntos = total;
            f.Coinciden = coinciden;
        }

        // Distancia de edicion <= max (con corte temprano).
        private static bool Distancia(string a, string b, int max)
        {
            int n = a.Length, m = b.Length;
            int[] prev = new int[m + 1], cur = new int[m + 1];
            for (int j = 0; j <= m; j++) prev[j] = j;
            for (int i = 1; i <= n; i++)
            {
                cur[0] = i;
                int filaMin = cur[0];
                for (int j = 1; j <= m; j++)
                {
                    int costo = a[i - 1] == b[j - 1] ? 0 : 1;
                    cur[j] = Math.Min(Math.Min(prev[j] + 1, cur[j - 1] + 1), prev[j - 1] + costo);
                    if (cur[j] < filaMin) filaMin = cur[j];
                }
                if (filaMin > max) return false;
                int[] tmp = prev; prev = cur; cur = tmp;
            }
            return prev[m] <= max;
        }

        // --------------------------------------------------------- acciones --
        public static string Editar(List<FichaChart> fichas, EdicionChart e, IReporte rep)
        {
            int hechas = 0, errores = 0;
            // una vez para todas, y antes de tocar nada
            Portada.Imagen portada = e.Portada == null ? null : Portada.Preparar(e.Portada, rep.Cancelacion);
            for (int i = 0; i < fichas.Count; i++)
            {
                if (rep.Cancelacion.IsCancellationRequested) throw new CanceladoException();
                FichaChart f = fichas[i];
                rep.Progreso((double)i / fichas.Count, "Saving " + (i + 1) + " of " + fichas.Count);
                try
                {
                    if (e.Artista != null || e.Cancion != null || e.Album != null || e.Anio != null)
                    {
                        SongIni ini = File.Exists(f.C.RutaIni) ? SongIni.Cargar(f.C.RutaIni) : SongIni.Nuevo(f.C.RutaIni);
                        if (e.Artista != null) ini.Poner("artist", e.Artista);
                        if (e.Cancion != null) ini.Poner("name", e.Cancion);
                        if (e.Album != null) ini.Poner("album", e.Album);
                        if (e.Anio != null) ini.Poner("year", e.Anio);
                        ini.Guardar();
                    }
                    if (portada != null) Portada.Poner(f.C.Carpeta, portada);
                    string nueva = e.Carpeta;
                    if (e.CarpetaDesdeNombre)
                    {
                        Cancion leida = Core.Cancion.Leer(f.C.Carpeta);
                        nueva = Texto.NombreArchivo(Texto.SinEtiquetas(leida.Artista) + " - " + Texto.SinEtiquetas(leida.Nombre));
                    }
                    string ruta = f.C.Carpeta;
                    if (!string.IsNullOrEmpty(nueva) && nueva != Path.GetFileName(ruta))
                    {
                        ruta = RenombrarCarpeta(ruta, nueva);
                        rep.Log(Path.GetFileName(f.C.Carpeta) + " → " + nueva, Nivel.Detalle);
                    }
                    Recargar(f, ruta);
                    f.Estado = "Saved";
                    hechas++;
                }
                catch (Exception ex)
                {
                    errores++;
                    f.Estado = "Error";
                    rep.Log("Error in " + f.C.Carpeta + ": " + ex.Message, Nivel.Error);
                    try { Recargar(f, f.C.Carpeta); } catch (Exception) { }
                }
            }
            string msg = hechas + " song(s) saved" + (errores > 0 ? "; " + errores + " failed (see the log)." : ".");
            if (errores > 0 && hechas == 0) throw new IOException(msg);
            return msg;
        }

        private static string RenombrarCarpeta(string ruta, string nombre)
        {
            nombre = Texto.NombreArchivo(nombre);
            if (nombre.Length == 0) throw new IOException("the folder name is empty");
            ruta = Path.GetFullPath(ruta).TrimEnd('\\');
            string padre = Path.GetDirectoryName(ruta);
            string destino = Path.Combine(padre, nombre);
            if (string.Equals(destino, ruta, StringComparison.OrdinalIgnoreCase))
            {
                // solo cambian mayusculas: Windows no deja moverla sobre si misma
                string tmp = ruta + ".ccm-" + Guid.NewGuid().ToString("N").Substring(0, 6);
                Directory.Move(ruta, tmp);
                Directory.Move(tmp, destino);
                return destino;
            }
            if (Directory.Exists(destino) || File.Exists(destino))
            {
                throw new IOException("a folder named \"" + nombre + "\" already exists");
            }
            Directory.Move(ruta, destino);
            return destino;
        }

        private static void Recargar(FichaChart f, string ruta)
        {
            int antes = f.GlobalCalculada ? f.Global : -1;
            f.C = Core.Cancion.Leer(ruta);
            LeerIni(f);
            if (f.Global < 0 && antes >= 0)
            {
                // la calculada sigue valiendo: el chart no cambio
                f.Global = antes;
                f.GlobalCalculada = true;
            }
            f.Video = Biblioteca.VideoDeFondo(ruta);
            f.VideoTxt = f.Video == null && Biblioteca.ArchivoVideoCualquiera(ruta) != null;
        }

        public static string BorrarVideo(List<FichaChart> fichas, bool bloquear, IReporte rep)
        {
            int hechas = 0, errores = 0;
            for (int i = 0; i < fichas.Count; i++)
            {
                if (rep.Cancelacion.IsCancellationRequested) throw new CanceladoException();
                FichaChart f = fichas[i];
                rep.Progreso((double)i / fichas.Count, "Deleting video " + (i + 1) + " of " + fichas.Count);
                try
                {
                    foreach (string a in Directory.GetFiles(f.C.Carpeta))
                    {
                        if (Path.GetFileNameWithoutExtension(a).Equals("video", StringComparison.OrdinalIgnoreCase)
                            && Biblioteca.EsVideo(a))
                        {
                            File.SetAttributes(a, FileAttributes.Normal);
                            FileSystem.DeleteFile(a, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                            rep.Log("Deleted: " + a, Nivel.Detalle);
                        }
                    }
                    string txt = Path.Combine(f.C.Carpeta, "video.txt");
                    if (bloquear && !File.Exists(txt))
                    {
                        File.WriteAllText(txt, "Do not download a video for this song (Cool Chart Manager).\r\n");
                    }
                    f.Video = Biblioteca.VideoDeFondo(f.C.Carpeta);
                    f.VideoTxt = f.Video == null && Biblioteca.ArchivoVideoCualquiera(f.C.Carpeta) != null;
                    f.Estado = bloquear ? "Video deleted (video.txt)" : "Video deleted";
                    f.Refrescar();
                    hechas++;
                }
                catch (Exception ex)
                {
                    errores++;
                    f.Estado = "Error";
                    rep.Log("Error in " + f.C.Carpeta + ": " + ex.Message, Nivel.Error);
                }
            }
            string msg = hechas + " video(s) deleted (sent to the Recycle Bin)" + (errores > 0 ? "; " + errores + " failed." : ".");
            if (errores > 0 && hechas == 0) throw new IOException(msg);
            return msg;
        }

        // Mover a otra carpeta. Si en el destino ya hay una con ese nombre se
        // le anade " (2)", " (3)"...; nunca se mezclan dos canciones.
        public static string Mover(List<FichaChart> fichas, string destino, IReporte rep)
        {
            if (!Directory.Exists(destino)) throw new DirectoryNotFoundException("The folder does not exist: " + destino);
            string dest = Path.GetFullPath(destino).TrimEnd('\\');
            int hechas = 0, errores = 0, iguales = 0;
            for (int i = 0; i < fichas.Count; i++)
            {
                if (rep.Cancelacion.IsCancellationRequested) throw new CanceladoException();
                FichaChart f = fichas[i];
                rep.Progreso((double)i / fichas.Count, "Moving " + (i + 1) + " of " + fichas.Count);
                string origen = Path.GetFullPath(f.C.Carpeta).TrimEnd('\\');
                try
                {
                    if (string.Equals(Path.GetDirectoryName(origen), dest, StringComparison.OrdinalIgnoreCase))
                    {
                        iguales++;
                        f.Estado = "Already there";
                        continue;
                    }
                    if ((dest + "\\").StartsWith(origen + "\\", StringComparison.OrdinalIgnoreCase))
                    {
                        throw new IOException("can't move a folder into itself");
                    }
                    string nombre = Path.GetFileName(origen);
                    string final = Path.Combine(dest, nombre);
                    for (int k = 2; Directory.Exists(final) || File.Exists(final); k++)
                    {
                        final = Path.Combine(dest, nombre + " (" + k + ")");
                    }
                    if (string.Equals(Path.GetPathRoot(origen), Path.GetPathRoot(final), StringComparison.OrdinalIgnoreCase))
                    {
                        Directory.Move(origen, final);
                    }
                    else
                    {
                        // a otra unidad: copiar y, si todo salio bien, borrar
                        FileSystem.CopyDirectory(origen, final, UIOption.OnlyErrorDialogs);
                        FileSystem.DeleteDirectory(origen, DeleteDirectoryOption.DeleteAllContents);
                    }
                    rep.Log(origen + " → " + final, Nivel.Detalle);
                    Recargar(f, final);
                    f.Estado = "Moved";
                    f.Refrescar();
                    hechas++;
                }
                catch (Exception ex)
                {
                    errores++;
                    f.Estado = "Error";
                    rep.Log("Error moving " + origen + ": " + ex.Message, Nivel.Error);
                }
            }
            string msg = hechas + " song(s) moved to " + dest
                + (iguales > 0 ? "; " + iguales + " were already there" : "")
                + (errores > 0 ? "; " + errores + " failed (see the log)." : ".");
            if (errores > 0 && hechas == 0) throw new IOException(msg);
            return msg;
        }

        public static string Eliminar(List<FichaChart> fichas, IReporte rep)
        {
            int hechas = 0, errores = 0;
            for (int i = 0; i < fichas.Count; i++)
            {
                if (rep.Cancelacion.IsCancellationRequested) throw new CanceladoException();
                FichaChart f = fichas[i];
                rep.Progreso((double)i / fichas.Count, "Deleting " + (i + 1) + " of " + fichas.Count);
                try
                {
                    FileSystem.DeleteDirectory(f.C.Carpeta, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                    rep.Log("Deleted: " + f.C.Carpeta, Nivel.Detalle);
                    f.Estado = "Deleted";
                    hechas++;
                }
                catch (Exception ex)
                {
                    errores++;
                    f.Estado = "Error";
                    rep.Log("Error deleting " + f.C.Carpeta + ": " + ex.Message, Nivel.Error);
                }
            }
            string msg = hechas + " song(s) sent to the Recycle Bin" + (errores > 0 ? "; " + errores + " failed." : ".");
            if (errores > 0 && hechas == 0) throw new IOException(msg);
            return msg;
        }
    }
}
