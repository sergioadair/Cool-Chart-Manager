using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;

namespace CoolChartManager.Core
{
    // Las vistas de YouTube ya consultadas, para no volver a preguntar.
    //
    // Mismo archivo y mismo formato que el script "Ordenar por Vistas"
    // (youtube_cache.json: "Artista|Cancion" -> {views, youtube_title}), asi
    // que su cache vale tal cual: basta copiarla a la carpeta data.
    //
    // Lo que no se encontro se apunta aparte, con la fecha: el script lo
    // volvia a buscar cada vez; aqui se reintenta pasadas dos semanas o
    // cuando se pide refrescar.
    public static class CacheVistas
    {
        public class Dato
        {
            public long Vistas;
            public string Titulo;
        }

        private static Dictionary<string, object> cache;
        private static Dictionary<string, object> fallos;
        private static readonly object candado = new object();
        private static int sinGuardar;

        private static string RutaCache { get { return Path.Combine(Herramientas.CarpetaDatos, "youtube_cache.json"); } }
        private static string RutaFallos { get { return Path.Combine(Herramientas.CarpetaDatos, "youtube_no_encontradas.json"); } }

        // La clave del script: artista y nombre sin lo que va entre
        // parentesis o corchetes.
        public static string Clave(string artista, string nombre)
        {
            return Texto.SinParentesis(Texto.SinEtiquetas(artista)) + "|"
                 + Texto.SinParentesis(Texto.SinEtiquetas(nombre));
        }

        private static void Cargar()
        {
            if (cache != null) return;
            cache = LeerDic(RutaCache);
            fallos = LeerDic(RutaFallos);
        }

        private static Dictionary<string, object> LeerDic(string ruta)
        {
            try
            {
                if (File.Exists(ruta))
                {
                    Dictionary<string, object> d = Json.Objeto(Json.LeerArchivo(ruta));
                    if (d != null) return d;
                }
            }
            catch (Exception ex)
            {
                Log.AlArchivo("cache ilegible (" + ruta + "): " + ex.Message, Nivel.Aviso);
            }
            return new Dictionary<string, object>();
        }

        public static bool EnCache(string clave, out Dato dato)
        {
            dato = null;
            lock (candado)
            {
                Cargar();
                object o;
                if (!cache.TryGetValue(clave, out o)) return false;
                Dictionary<string, object> d = Json.Objeto(o);
                if (d == null) return false;
                dato = new Dato
                {
                    Vistas = (long)(Json.Numero(d, "views") ?? 0),
                    Titulo = Json.Cadena(d, "youtube_title") ?? ""
                };
                return true;
            }
        }

        public static bool FalloReciente(string clave)
        {
            lock (candado)
            {
                Cargar();
                object o;
                if (!fallos.TryGetValue(clave, out o)) return false;
                DateTime f;
                return DateTime.TryParseExact(Convert.ToString(o, CultureInfo.InvariantCulture), "yyyy-MM-dd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out f)
                    && (DateTime.Today - f).TotalDays < 14;
            }
        }

        // Busca en cache y, si no esta (o se pide refrescar), en YouTube.
        // null = no se encontro un video adecuado.
        public static Dato Obtener(string artista, string nombre, bool refrescar, CancellationToken ct,
                                   out bool consultado)
        {
            consultado = false;
            string clave = Clave(artista, nombre);
            Dato d;
            if (!refrescar)
            {
                if (EnCache(clave, out d)) return d;
                if (FalloReciente(clave)) return null;
            }
            consultado = true;
            VideoYouTube v = YouTube.MasVisto(Texto.SinParentesis(Texto.SinEtiquetas(artista)),
                                              Texto.SinParentesis(Texto.SinEtiquetas(nombre)), ct);
            lock (candado)
            {
                Cargar();
                if (v == null)
                {
                    fallos[clave] = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    d = null;
                }
                else
                {
                    Dictionary<string, object> e = new Dictionary<string, object>();
                    e["views"] = v.Vistas;
                    e["youtube_title"] = v.Titulo;
                    cache[clave] = e;
                    fallos.Remove(clave);
                    d = new Dato { Vistas = v.Vistas, Titulo = v.Titulo };
                }
                if (++sinGuardar >= 10) GuardarSinCandado();
            }
            return d;
        }

        public static void Guardar()
        {
            lock (candado)
            {
                if (cache == null) return;
                GuardarSinCandado();
            }
        }

        private static void GuardarSinCandado()
        {
            sinGuardar = 0;
            try
            {
                Json.EscribirArchivo(RutaCache, cache);
                Json.EscribirArchivo(RutaFallos, fallos);
            }
            catch (Exception ex)
            {
                Log.AlArchivo("no se pudo guardar la cache de vistas: " + ex.Message, Nivel.Aviso);
            }
        }

        public static int Cuantas
        {
            get
            {
                lock (candado)
                {
                    Cargar();
                    return cache.Count;
                }
            }
        }

        // Junta otra cache con el mismo formato (la del script, por ejemplo).
        // Lo que ya habia no se pisa. Devuelve cuantas entradas eran nuevas.
        public static int Importar(string ruta)
        {
            Dictionary<string, object> otra = Json.Objeto(Json.LeerArchivo(ruta));
            if (otra == null) throw new InvalidDataException("el archivo no es una caché de vistas");
            int nuevas = 0;
            lock (candado)
            {
                Cargar();
                foreach (KeyValuePair<string, object> kv in otra)
                {
                    Dictionary<string, object> d = Json.Objeto(kv.Value);
                    if (d == null || !d.ContainsKey("views") || cache.ContainsKey(kv.Key)) continue;
                    cache[kv.Key] = d;
                    fallos.Remove(kv.Key);
                    nuevas++;
                }
                GuardarSinCandado();
            }
            return nuevas;
        }

        public static void Vaciar()
        {
            lock (candado)
            {
                cache = new Dictionary<string, object>();
                fallos = new Dictionary<string, object>();
                GuardarSinCandado();
            }
        }
    }
}
