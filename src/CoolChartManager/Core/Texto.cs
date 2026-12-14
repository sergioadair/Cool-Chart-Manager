using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CoolChartManager.Core
{
    public static class Texto
    {
        private static readonly Regex Etiquetas = new Regex(@"<[^>]*>", RegexOptions.Compiled);
        private static readonly Regex Parentesis = new Regex(@"\([^)]*\)", RegexOptions.Compiled);
        private static readonly Regex Corchetes = new Regex(@"\[[^\]]*\]", RegexOptions.Compiled);
        private static readonly Regex Espacios = new Regex(@"\s+", RegexOptions.Compiled);
        private static readonly Regex NoAlfanumerico = new Regex(@"[^a-z0-9 ]", RegexOptions.Compiled);

        // Clone Hero admite etiquetas de formato en los nombres
        // ("<color=#FF0000>Cancion</color>"); para ordenar y comparar estorban.
        public static string SinEtiquetas(string t)
        {
            if (string.IsNullOrEmpty(t)) return "";
            return Espacios.Replace(Etiquetas.Replace(t, ""), " ").Trim();
        }

        // Quita lo que va entre parentesis y corchetes: "(2x Bass Pedal)",
        // "[RB3 version]"... Es lo que hacian los scripts antes de buscar en
        // YouTube (limpiar_nombre).
        public static string SinParentesis(string t)
        {
            if (string.IsNullOrEmpty(t)) return "";
            t = Parentesis.Replace(t, "");
            t = Corchetes.Replace(t, "");
            return Espacios.Replace(t, " ").Trim();
        }

        public static string SinAcentos(string t)
        {
            if (string.IsNullOrEmpty(t)) return "";
            string d = t.Normalize(NormalizationForm.FormD);
            StringBuilder sb = new StringBuilder(d.Length);
            foreach (char c in d)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                {
                    sb.Append(c);
                }
            }
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        // La normalizacion del script de vistas (normalizar), con acentos
        // quitados en vez de convertidos en espacio: "Canción" y "Cancion"
        // tienen que coincidir.
        public static string Normalizar(string t)
        {
            if (string.IsNullOrEmpty(t)) return "";
            t = SinEtiquetas(t);
            t = Parentesis.Replace(t, " ");
            t = Corchetes.Replace(t, " ");
            t = t.Replace("&", " and ");
            t = SinAcentos(t).ToLowerInvariant();
            t = t.Replace("'", "").Replace("’", "");
            t = NoAlfanumerico.Replace(t, " ");
            t = " " + Espacios.Replace(t, " ").Trim() + " ";
            t = t.Replace(" part ", " pt ").Replace(" y ", " and ");
            return t.Trim();
        }

        // Para detectar canciones repetidas: como Normalizar pero conservando
        // (si se pide) lo que va entre parentesis, porque "(Live)" suele ser
        // otra version y no un duplicado.
        public static string Clave(string t, bool ignorarParentesis)
        {
            if (string.IsNullOrEmpty(t)) return "";
            t = SinEtiquetas(t);
            if (ignorarParentesis) t = SinParentesis(t);
            t = t.Replace("&", " and ");
            t = SinAcentos(t).ToLowerInvariant();
            t = t.Replace("'", "").Replace("’", "");
            t = NoAlfanumerico.Replace(t, " ");
            return Espacios.Replace(t, " ").Trim();
        }

        // Orden alfabetico "humano": sin distinguir mayusculas ni acentos.
        private static readonly CompareInfo Comparacion = new CultureInfo("es-MX").CompareInfo;

        public static int Comparar(string a, string b)
        {
            return Comparacion.Compare(a ?? "", b ?? "",
                CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace
                | CompareOptions.IgnoreKanaType | CompareOptions.IgnoreWidth);
        }

        public static string Tamano(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            double v = bytes / 1024.0;
            string[] u = { "KB", "MB", "GB", "TB" };
            int i = 0;
            while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
            return v.ToString(v < 10 ? "0.0" : "0", CultureInfo.InvariantCulture) + " " + u[i];
        }

        public static string Duracion(double segundos)
        {
            if (segundos < 0 || double.IsNaN(segundos)) return "";
            TimeSpan t = TimeSpan.FromSeconds(segundos);
            return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
        }

        public static string Miles(long n)
        {
            return n.ToString("#,0", CultureInfo.GetCultureInfo("es-MX"));
        }

        // "Artista - Cancion" partido en dos (como GeneradorAudio.Partir).
        public static bool PartirArtistaCancion(string t, out string artista, out string cancion)
        {
            artista = "";
            cancion = t ?? "";
            if (string.IsNullOrEmpty(t)) return false;
            int g = t.IndexOf(" - ", StringComparison.Ordinal);
            if (g > 0 && g + 3 < t.Length)
            {
                artista = t.Substring(0, g).Trim();
                cancion = t.Substring(g + 3).Trim();
                return true;
            }
            return false;
        }

        // Lo que no puede ir en un nombre de carpeta de Windows.
        public static string NombreArchivo(string t)
        {
            if (string.IsNullOrEmpty(t)) return "";
            StringBuilder sb = new StringBuilder();
            foreach (char c in t)
            {
                if (c == '"') sb.Append('\'');
                else if (c == ':') sb.Append(" -");
                else if (c == '/' || c == '\\' || c == '|') sb.Append('-');
                else if (c == '?' || c == '*' || c == '<' || c == '>' || c < 32) { }
                else sb.Append(c);
            }
            string r = Espacios.Replace(sb.ToString(), " ").Trim().TrimEnd('.', ' ');
            return r;
        }

        // Un titulo de YouTube convertido en "Artista - Cancion": se quita lo
        // que sobra ("(Official Video)", "[HD]", "| Letra") y se deja lo demas.
        public static string TituloACancion(string titulo, string canal)
        {
            if (string.IsNullOrEmpty(titulo)) return "";
            string t = titulo;
            int barra = t.IndexOf('|');
            if (barra > 0) t = t.Substring(0, barra);
            t = Regex.Replace(t, "[“”„«»]", "\"");
            // Artista "Cancion (Video Oficial)" HD; con un guion ya separado,
            // las comillas son parte del nombre ("Weird Al" Yankovic - ...)
            bool conGuion = Regex.IsMatch(t, @"\s[-–—]\s");
            Match q = Regex.Match(t, "^\\s*([^\"]*?)\\s*\"([^\"]+)\"");
            if (!conGuion && q.Success && q.Groups[2].Value.Trim().Length > 0)
            {
                string antes = q.Groups[1].Value.Trim(' ', '-', ':');
                t = (antes.Length > 0 ? antes + " - " : "") + q.Groups[2].Value;
            }
            t = SinParentesis(t).Replace("\"", "");
            t = Regex.Replace(t, @"\b(official\s+(music\s+)?video|video\s*clip\s+oficial|video\s+oficial|official\s+audio|audio\s+oficial|lyrics?|letra|hd|hq|4k)\b",
                "", RegexOptions.IgnoreCase);
            t = t.Replace("–", "-").Replace("—", "-");
            t = Regex.Replace(t, @"\s+-\s*|\s*-\s+", " - ");      // "Blink-182" se queda igual
            t = Espacios.Replace(t, " ").Trim(' ', '-', '"', '\'');
            string a, c;
            if (!PartirArtistaCancion(t, out a, out c) && !string.IsNullOrEmpty(canal))
            {
                string artista = Regex.Replace(canal, @"\s*(VEVO|-\s*Topic|Oficial|Official|Music|TV)$", "",
                    RegexOptions.IgnoreCase).Trim();
                if (artista.Length > 0) t = artista + " - " + t;
            }
            return NombreArchivo(t);
        }

        public static List<string> Palabras(string normalizado)
        {
            return new List<string>(normalizado.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
        }
    }
}
