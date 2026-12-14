using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace CoolChartManager.Core
{
    // Lo que el programa recuerda entre usos (rutas, resoluciones, casillas),
    // en data\ajustes.json junto al .exe. Clave -> texto, sin mas.
    public static class Ajustes
    {
        private static Dictionary<string, object> valores;
        private static readonly object candado = new object();

        private static string Ruta
        {
            get { return Path.Combine(Herramientas.CarpetaDatos, "ajustes.json"); }
        }

        private static void Cargar()
        {
            if (valores != null) return;
            valores = new Dictionary<string, object>();
            try
            {
                if (File.Exists(Ruta))
                {
                    Dictionary<string, object> d = Json.Objeto(Json.LeerArchivo(Ruta));
                    if (d != null) valores = d;
                }
            }
            catch (Exception ex)
            {
                Log.AlArchivo("ajustes ilegibles: " + ex.Message, Nivel.Aviso);
            }
        }

        public static string Texto(string clave, string porDefecto = "")
        {
            lock (candado)
            {
                Cargar();
                object v;
                return valores.TryGetValue(clave, out v) && v != null
                    ? Convert.ToString(v, CultureInfo.InvariantCulture) : porDefecto;
            }
        }

        public static bool Bool(string clave, bool porDefecto)
        {
            string t = Texto(clave, null);
            bool b;
            return t != null && bool.TryParse(t, out b) ? b : porDefecto;
        }

        public static int Entero(string clave, int porDefecto)
        {
            string t = Texto(clave, null);
            int n;
            return t != null && int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)
                ? n : porDefecto;
        }

        public static double Decimal(string clave, double porDefecto)
        {
            string t = Texto(clave, null);
            double n;
            return t != null && double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out n)
                ? n : porDefecto;
        }

        public static void Poner(string clave, object valor)
        {
            lock (candado)
            {
                Cargar();
                valores[clave] = valor == null ? null
                    : Convert.ToString(valor, CultureInfo.InvariantCulture);
                try
                {
                    Json.EscribirArchivo(Ruta, valores);
                }
                catch (Exception ex)
                {
                    Log.AlArchivo("no se pudieron guardar los ajustes: " + ex.Message, Nivel.Aviso);
                }
            }
        }

        // La carpeta de canciones que se propone por defecto: la de Clone Hero
        // en Documentos, si existe.
        public static string CarpetaCanciones
        {
            get
            {
                string guardada = Texto("carpeta_canciones", "");
                if (guardada.Length > 0 && Directory.Exists(guardada)) return guardada;
                string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                string ch = Path.Combine(docs, "Clone Hero", "Songs");
                return Directory.Exists(ch) ? ch : docs;
            }
        }
    }
}
