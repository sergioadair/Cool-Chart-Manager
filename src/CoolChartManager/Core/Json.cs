using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace CoolChartManager.Core
{
    // JSON sin dependencias: .NET Framework trae el lector
    // (JavaScriptSerializer); la escritura se hace aqui para que salga
    // indentada y legible, como la cache que escribia el script de Python.
    public static class Json
    {
        public static object Leer(string texto)
        {
            JavaScriptSerializer s = new JavaScriptSerializer();
            s.MaxJsonLength = int.MaxValue;
            s.RecursionLimit = 256;
            return s.DeserializeObject(texto);
        }

        public static object LeerArchivo(string ruta)
        {
            return Leer(File.ReadAllText(ruta, Encoding.UTF8));
        }

        public static void EscribirArchivo(string ruta, object valor)
        {
            string tmp = ruta + ".tmp";
            File.WriteAllText(tmp, Escribir(valor), new UTF8Encoding(false));
            if (File.Exists(ruta)) File.Delete(ruta);
            File.Move(tmp, ruta);
        }

        public static string Escribir(object valor)
        {
            StringBuilder sb = new StringBuilder();
            Valor(sb, valor, 0);
            return sb.ToString();
        }

        private static void Valor(StringBuilder sb, object v, int nivel)
        {
            if (v == null) { sb.Append("null"); return; }
            if (v is string) { Cadena(sb, (string)v); return; }
            if (v is bool) { sb.Append((bool)v ? "true" : "false"); return; }
            if (v is IDictionary)
            {
                IDictionary d = (IDictionary)v;
                if (d.Count == 0) { sb.Append("{}"); return; }
                sb.Append("{\n");
                int i = 0;
                foreach (DictionaryEntry e in d)
                {
                    sb.Append(' ', (nivel + 1) * 2);
                    Cadena(sb, Convert.ToString(e.Key, CultureInfo.InvariantCulture));
                    sb.Append(": ");
                    Valor(sb, e.Value, nivel + 1);
                    if (++i < d.Count) sb.Append(',');
                    sb.Append('\n');
                }
                sb.Append(' ', nivel * 2).Append('}');
                return;
            }
            if (v is IEnumerable)
            {
                List<object> l = new List<object>();
                foreach (object o in (IEnumerable)v) l.Add(o);
                if (l.Count == 0) { sb.Append("[]"); return; }
                sb.Append("[\n");
                for (int i = 0; i < l.Count; i++)
                {
                    sb.Append(' ', (nivel + 1) * 2);
                    Valor(sb, l[i], nivel + 1);
                    if (i + 1 < l.Count) sb.Append(',');
                    sb.Append('\n');
                }
                sb.Append(' ', nivel * 2).Append(']');
                return;
            }
            if (v is double || v is float || v is decimal)
            {
                sb.Append(Convert.ToDouble(v).ToString("R", CultureInfo.InvariantCulture));
                return;
            }
            if (v is IConvertible)
            {
                sb.Append(Convert.ToString(v, CultureInfo.InvariantCulture));
                return;
            }
            Cadena(sb, v.ToString());
        }

        private static void Cadena(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        // --- lectura comoda de lo que devuelve DeserializeObject -------------
        public static Dictionary<string, object> Objeto(object o)
        {
            return o as Dictionary<string, object>;
        }

        public static object[] Lista(object o)
        {
            if (o is object[]) return (object[])o;
            if (o is ArrayList) return ((ArrayList)o).ToArray();
            return new object[0];
        }

        public static string Cadena(Dictionary<string, object> d, string clave)
        {
            object v;
            if (d == null || !d.TryGetValue(clave, out v) || v == null) return null;
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        public static double? Numero(Dictionary<string, object> d, string clave)
        {
            object v;
            if (d == null || !d.TryGetValue(clave, out v) || v == null) return null;
            try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); }
            catch (Exception) { return null; }
        }
    }
}
