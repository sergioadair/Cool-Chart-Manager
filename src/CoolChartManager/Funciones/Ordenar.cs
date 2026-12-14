using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CoolChartManager.Core;

namespace CoolChartManager.Funciones
{
    public enum CriterioOrden { Cancion, Artista, ArtistaCancion, Anio, FechaCreacion, Vistas }

    public class FilaOrden
    {
        public int Nuevo { get; set; }
        public string Actual { get; set; }
        public string Artista { get; set; }
        public string Cancion { get; set; }
        public string Valor { get; set; }
        public string Carpeta { get; set; }
        public string Grupo { get; set; }
        public string Ruta;
        public Cancion Datos;
        public bool SinValor;
        public long Vistas;
        public bool Cambia { get { return Actual != Nuevo.ToString(CultureInfo.InvariantCulture); } }
    }

    // Ordenar una carpeta de canciones: el juego, en el orden "Playlist",
    // pone las canciones por playlist_track (y a igualdad, por nombre). Asi
    // que ordenar es escribir playlist_track = 0, 1, 2... en cada song.ini.
    //
    // Reune los tres scripts: alfabetico, alfabetico recursivo y por vistas.
    // Los alfabeticos ordenaban por NOMBRE DE CARPETA; aqui por lo que dice
    // el song.ini, que es lo que se ve en el juego.
    public static class Ordenar
    {
        public static string NombreCriterio(CriterioOrden c)
        {
            switch (c)
            {
                case CriterioOrden.Cancion: return "Song name";
                case CriterioOrden.Artista: return "Artist name";
                case CriterioOrden.ArtistaCancion: return "Artist and song";
                case CriterioOrden.Anio: return "Year";
                case CriterioOrden.FechaCreacion: return "Creation date";
                default: return "YouTube views";
            }
        }

        public static List<FilaOrden> Analizar(string raiz, bool recursivo, bool porCarpeta,
            CriterioOrden criterio, bool descendente, bool refrescarVistas, IReporte rep)
        {
            CancellationToken ct = rep.Cancelacion;
            rep.Progreso(-1, "Looking for songs...");
            List<string> carpetas = Biblioteca.Canciones(raiz, recursivo, ct,
                d => rep.Progreso(-1, "Looking for songs... " + Biblioteca.Relativa(raiz, d)));
            rep.Log("Songs found: " + carpetas.Count);
            if (carpetas.Count == 0) return new List<FilaOrden>();

            List<FilaOrden> filas = new List<FilaOrden>();
            for (int i = 0; i < carpetas.Count; i++)
            {
                if (ct.IsCancellationRequested) throw new CanceladoException();
                if (i % 25 == 0) rep.Progreso((double)i / carpetas.Count, "Reading song.ini " + (i + 1) + " of " + carpetas.Count);
                try
                {
                    Cancion c = Cancion.Leer(carpetas[i]);
                    filas.Add(new FilaOrden
                    {
                        Datos = c,
                        Ruta = c.Carpeta,
                        Artista = c.ArtistaLimpio,
                        Cancion = c.NombreLimpio,
                        Actual = c.PlaylistTrack.HasValue ? c.PlaylistTrack.Value.ToString(CultureInfo.InvariantCulture) : "",
                        Carpeta = Biblioteca.Relativa(raiz, c.Carpeta),
                        Grupo = Biblioteca.Relativa(raiz, Path.GetDirectoryName(c.Carpeta))
                    });
                }
                catch (Exception ex)
                {
                    rep.Log("Could not read " + carpetas[i] + ": " + ex.Message, Nivel.Aviso);
                }
            }

            if (criterio == CriterioOrden.Vistas)
            {
                Vistas(filas, refrescarVistas, rep);
            }

            foreach (FilaOrden f in filas) Valor(f, criterio);

            // Grupos: con "por carpeta", cada carpeta se numera aparte (lo que
            // hacian los scripts recursivos); si no, todo es una lista.
            IEnumerable<IGrouping<string, FilaOrden>> grupos = recursivo && porCarpeta
                ? filas.GroupBy(f => f.Grupo, StringComparer.OrdinalIgnoreCase)
                : filas.GroupBy(f => "");
            List<FilaOrden> salida = new List<FilaOrden>();
            foreach (IGrouping<string, FilaOrden> g in grupos.OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                List<FilaOrden> l = g.ToList();
                l.Sort((a, b) => Comparar(a, b, criterio, descendente));
                for (int i = 0; i < l.Count; i++) l[i].Nuevo = i;
                salida.AddRange(l);
            }
            int sin = salida.Count(f => f.SinValor);
            if (sin > 0)
            {
                rep.Log(sin + " song(s) without " + NombreCriterio(criterio).ToLowerInvariant()
                    + ": they go last, by artist and song.", Nivel.Aviso);
            }
            return salida;
        }

        // Las vistas, de la cache o de YouTube, de tres en tres.
        private static void Vistas(List<FilaOrden> filas, bool refrescar, IReporte rep)
        {
            Herramientas.Exigir("yt-dlp.exe");
            int hechas = 0, consultadas = 0, fallidas = 0;
            object candado = new object();
            ParallelOptions op = new ParallelOptions { MaxDegreeOfParallelism = 3, CancellationToken = rep.Cancelacion };
            try
            {
                Parallel.ForEach(filas, op, f =>
                {
                    bool consultado = false;
                    try
                    {
                        CacheVistas.Dato d = CacheVistas.Obtener(f.Datos.Artista, f.Datos.Nombre, refrescar,
                            rep.Cancelacion, out consultado);
                        f.Vistas = d == null ? -1 : d.Vistas;
                        if (consultado)
                        {
                            rep.Log((d == null ? "  no suitable video: " : "  " + Texto.Miles(d.Vistas) + " views: ")
                                + f.Artista + " - " + f.Cancion, d == null ? Nivel.Aviso : Nivel.Detalle);
                        }
                    }
                    catch (CanceladoException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        f.Vistas = -1;
                        lock (candado) fallidas++;
                        rep.Log("  error searching " + f.Artista + " - " + f.Cancion + ": " + ex.Message, Nivel.Aviso);
                    }
                    lock (candado)
                    {
                        hechas++;
                        if (consultado) consultadas++;
                        rep.Progreso((double)hechas / filas.Count, "YouTube views: " + hechas + " of " + filas.Count
                            + " (" + consultadas + " looked up, the rest from the cache)");
                    }
                });
            }
            finally
            {
                CacheVistas.Guardar();
            }
            rep.Log("Views: " + (filas.Count - consultadas) + " from the cache, " + consultadas + " looked up on YouTube"
                + (fallidas > 0 ? ", " + fallidas + " failed" : "") + ".");
        }

        private static void Valor(FilaOrden f, CriterioOrden c)
        {
            Cancion d = f.Datos;
            switch (c)
            {
                case CriterioOrden.Cancion:
                    f.Valor = f.Cancion;
                    f.SinValor = f.Cancion.Length == 0;
                    break;
                case CriterioOrden.Artista:
                    f.Valor = f.Artista;
                    f.SinValor = f.Artista.Length == 0;
                    break;
                case CriterioOrden.ArtistaCancion:
                    f.Valor = f.Artista + " - " + f.Cancion;
                    f.SinValor = f.Artista.Length == 0 && f.Cancion.Length == 0;
                    break;
                case CriterioOrden.Anio:
                    f.Valor = d.Anio.HasValue ? d.Anio.Value.ToString(CultureInfo.InvariantCulture) : "(no year)";
                    f.SinValor = !d.Anio.HasValue;
                    break;
                case CriterioOrden.FechaCreacion:
                    f.Valor = d.Creado.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                    f.SinValor = d.Creado == DateTime.MinValue;
                    break;
                case CriterioOrden.Vistas:
                    f.Valor = f.Vistas >= 0 ? Texto.Miles(f.Vistas) : "(not found)";
                    f.SinValor = f.Vistas < 0;
                    break;
            }
        }

        private static int Comparar(FilaOrden a, FilaOrden b, CriterioOrden c, bool desc)
        {
            // las que no tienen valor, siempre al final
            if (a.SinValor != b.SinValor) return a.SinValor ? 1 : -1;
            int r = 0;
            if (!a.SinValor)
            {
                switch (c)
                {
                    case CriterioOrden.Cancion: r = Texto.Comparar(a.Cancion, b.Cancion); break;
                    case CriterioOrden.Artista: r = Texto.Comparar(a.Artista, b.Artista); break;
                    case CriterioOrden.ArtistaCancion:
                        r = Texto.Comparar(a.Artista, b.Artista);
                        if (r == 0) r = Texto.Comparar(a.Cancion, b.Cancion);
                        break;
                    case CriterioOrden.Anio: r = a.Datos.Anio.Value.CompareTo(b.Datos.Anio.Value); break;
                    case CriterioOrden.FechaCreacion: r = a.Datos.Creado.CompareTo(b.Datos.Creado); break;
                    case CriterioOrden.Vistas: r = a.Vistas.CompareTo(b.Vistas); break;
                }
                if (desc) r = -r;
            }
            // desempate: artista, cancion y carpeta, siempre de la A a la Z
            if (r == 0) r = Texto.Comparar(a.Artista, b.Artista);
            if (r == 0) r = Texto.Comparar(a.Cancion, b.Cancion);
            if (r == 0) r = string.Compare(a.Ruta, b.Ruta, StringComparison.OrdinalIgnoreCase);
            return r;
        }

        public static string Aplicar(List<FilaOrden> filas, IReporte rep)
        {
            int escritas = 0, iguales = 0, errores = 0;
            for (int i = 0; i < filas.Count; i++)
            {
                if (rep.Cancelacion.IsCancellationRequested) throw new CanceladoException();
                FilaOrden f = filas[i];
                rep.Progreso((double)i / filas.Count, "Writing " + (i + 1) + " of " + filas.Count + ": " + f.Carpeta);
                if (!f.Cambia)
                {
                    iguales++;
                    continue;
                }
                try
                {
                    SongIni ini = SongIni.Cargar(f.Datos.RutaIni);
                    ini.Poner("playlist_track", f.Nuevo);
                    ini.Guardar();
                    escritas++;
                    rep.Log(f.Carpeta + "  →  playlist_track = " + f.Nuevo, Nivel.Detalle);
                }
                catch (Exception ex)
                {
                    errores++;
                    rep.Log("Error in " + f.Carpeta + ": " + ex.Message, Nivel.Error);
                }
            }
            string msg = "Order applied to " + filas.Count + " songs: " + escritas + " song.ini updated"
                + (iguales > 0 ? ", " + iguales + " were already in place" : "")
                + (errores > 0 ? ", " + errores + " failed (see the log)" : "") + "."
                + "\n\nIn Clone Hero, sort by \"Playlist\" to see this order (rescan if it doesn't change).";
            if (errores > 0) throw new IOException(msg);
            return msg;
        }
    }
}
