using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CoolChartManager.Core
{
    // Un song.ini leido y reescrito SIN ESTROPEARLO.
    //
    // Los scripts de Python probaban utf-8, cp1252 y latin-1 y volvian a
    // escribir con la misma codificacion. Aqui igual, y ademas se conservan el
    // BOM y el fin de linea, y una clave se cambia en su sitio en vez de
    // borrarla y anadirla al final (los scripts quitaban cualquier linea que
    // CONTUVIERA "playlist_track", aunque fuera otra clave).
    public class SongIni
    {
        public string Ruta { get; private set; }
        private readonly List<string> lineas = new List<string>();
        private Encoding codificacion;
        private bool bom;
        private string fin = "\r\n";
        private bool cambiado;

        private static readonly Encoding Utf8Estricto = new UTF8Encoding(false, true);

        public static SongIni Cargar(string ruta)
        {
            SongIni s = new SongIni();
            s.Ruta = ruta;
            byte[] raw = File.ReadAllBytes(ruta);
            int desde = 0;
            if (raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF)
            {
                s.bom = true;
                desde = 3;
            }
            string texto;
            try
            {
                texto = Utf8Estricto.GetString(raw, desde, raw.Length - desde);
                s.codificacion = new UTF8Encoding(false);
            }
            catch (DecoderFallbackException)
            {
                s.codificacion = Encoding.GetEncoding(1252);
                texto = s.codificacion.GetString(raw, desde, raw.Length - desde);
            }
            if (texto.IndexOf("\r\n", StringComparison.Ordinal) < 0 && texto.IndexOf('\n') >= 0)
            {
                s.fin = "\n";
            }
            string[] partes = texto.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            int n = partes.Length;
            // el ultimo "trozo" vacio es solo el salto de linea final
            if (n > 0 && partes[n - 1].Length == 0) n--;
            for (int i = 0; i < n; i++) s.lineas.Add(partes[i]);
            return s;
        }

        // Nueva, para canciones que todavia no tienen song.ini.
        public static SongIni Nuevo(string ruta)
        {
            SongIni s = new SongIni();
            s.Ruta = ruta;
            s.codificacion = new UTF8Encoding(false);
            s.lineas.Add("[song]");
            s.cambiado = true;
            return s;
        }

        // Rango de la seccion [song] (la que lee el juego): primera linea de
        // contenido y la de despues de la ultima. Si no hay seccion, todo.
        private void Seccion(out int desde, out int hasta)
        {
            desde = 0;
            hasta = lineas.Count;
            int cab = -1;
            for (int i = 0; i < lineas.Count; i++)
            {
                string t = lineas[i].Trim();
                if (t.StartsWith("[", StringComparison.Ordinal) && t.EndsWith("]", StringComparison.Ordinal))
                {
                    if (cab >= 0)
                    {
                        hasta = i;
                        break;
                    }
                    if (t.Equals("[song]", StringComparison.OrdinalIgnoreCase))
                    {
                        cab = i;
                        desde = i + 1;
                    }
                }
            }
            if (cab < 0)
            {
                desde = 0;
                hasta = lineas.Count;
            }
        }

        private int Indice(string clave)
        {
            int desde, hasta;
            Seccion(out desde, out hasta);
            for (int i = desde; i < hasta; i++)
            {
                if (EsClave(lineas[i], clave)) return i;
            }
            return -1;
        }

        private static bool EsClave(string linea, string clave)
        {
            int eq = linea.IndexOf('=');
            if (eq <= 0) return false;
            return linea.Substring(0, eq).Trim().TrimStart('﻿')
                .Equals(clave, StringComparison.OrdinalIgnoreCase);
        }

        public string Obtener(string clave)
        {
            int i = Indice(clave);
            if (i < 0) return null;
            return lineas[i].Substring(lineas[i].IndexOf('=') + 1).Trim();
        }

        public int? Entero(string clave)
        {
            string v = Obtener(clave);
            if (string.IsNullOrEmpty(v)) return null;
            int n;
            if (int.TryParse(v.Trim(), System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out n))
            {
                return n;
            }
            double d;
            if (double.TryParse(v.Replace(',', '.'), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out d))
            {
                return (int)Math.Round(d);
            }
            return null;
        }

        public void Poner(string clave, string valor)
        {
            string nueva = clave + " = " + valor;
            int i = Indice(clave);
            if (i >= 0)
            {
                if (lineas[i] == nueva) return;
                lineas[i] = nueva;
                // si la clave estaba repetida, que no quede la otra mandando
                for (int j = lineas.Count - 1; j > i; j--)
                {
                    if (EsClave(lineas[j], clave)) lineas.RemoveAt(j);
                }
                cambiado = true;
                return;
            }
            int desde, hasta;
            Seccion(out desde, out hasta);
            // detras de la ultima linea con contenido de la seccion
            int donde = hasta;
            while (donde > desde && lineas[donde - 1].Trim().Length == 0) donde--;
            lineas.Insert(donde, nueva);
            cambiado = true;
        }

        public void Poner(string clave, int valor)
        {
            Poner(clave, valor.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        public void Quitar(string clave)
        {
            for (int i = lineas.Count - 1; i >= 0; i--)
            {
                if (EsClave(lineas[i], clave))
                {
                    lineas.RemoveAt(i);
                    cambiado = true;
                }
            }
        }

        public void Guardar()
        {
            if (!cambiado) return;
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < lineas.Count; i++)
            {
                sb.Append(lineas[i]).Append(fin);
            }
            byte[] cuerpo = codificacion.GetBytes(sb.ToString());
            byte[] todo = cuerpo;
            if (bom)
            {
                todo = new byte[cuerpo.Length + 3];
                todo[0] = 0xEF; todo[1] = 0xBB; todo[2] = 0xBF;
                Array.Copy(cuerpo, 0, todo, 3, cuerpo.Length);
            }
            if (File.Exists(Ruta))
            {
                FileAttributes a = File.GetAttributes(Ruta);
                if ((a & FileAttributes.ReadOnly) != 0)
                {
                    File.SetAttributes(Ruta, a & ~FileAttributes.ReadOnly);
                }
            }
            // La fecha de creacion del song.ini es un criterio de orden: no
            // se debe perder al reescribir. WriteAllBytes sobre un archivo que
            // ya existe la conserva (lo trunca, no lo recrea).
            File.WriteAllBytes(Ruta, todo);
            cambiado = false;
        }
    }
}
