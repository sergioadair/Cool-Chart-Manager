using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace CoolChartManager.Core
{
    public class VideoYouTube
    {
        public string Id;
        public string Url;
        public string Titulo = "";
        public string Canal = "";
        public double Duracion;      // segundos, 0 si no se sabe
        public long Vistas;
        public double Puntos;        // solo para elegir video (Elegir)
        public string Motivo = "";
    }

    // Todo lo de YouTube pasa por yt-dlp: buscar, leer un titulo y descargar.
    //
    // Los scripts buscaban de dos formas: el de vistas descargaba la pagina de
    // resultados y despues la de CADA video para leer sus vistas; el de videos
    // usaba yt-dlp. Una busqueda "plana" de yt-dlp ya trae titulo, canal,
    // duracion y vistas de todos los resultados en una sola llamada, asi que
    // las dos herramientas usan esa.
    public static class YouTube
    {
        private static List<string> Base()
        {
            List<string> a = new List<string> { "--encoding", "utf-8", "--no-warnings", "--no-playlist" };
            string deno = Herramientas.Deno;
            if (deno != null)
            {
                a.Add("--js-runtimes");
                a.Add("deno:" + deno);
            }
            return a;
        }

        public static List<VideoYouTube> Buscar(string consulta, int cuantos, CancellationToken ct)
        {
            Herramientas.Exigir("yt-dlp.exe");
            List<string> a = Base();
            a.AddRange(new[] { "--flat-playlist", "-J", "ytsearch" + cuantos + ":" + consulta });
            ResultadoProceso r = null;
            for (int intento = 0; intento < 2; intento++)
            {
                r = Proceso.Ejecutar(Herramientas.YtDlp, a, ct);
                if (r.Bien) break;
                Thread.Sleep(1500);
            }
            if (!r.Bien)
            {
                throw new IOException("la busqueda en YouTube fallo: " + r.Cola(2));
            }
            List<VideoYouTube> salida = new List<VideoYouTube>();
            Dictionary<string, object> raiz = Json.Objeto(Json.Leer(r.Salida));
            if (raiz == null || !raiz.ContainsKey("entries")) return salida;
            foreach (object o in Json.Lista(raiz["entries"]))
            {
                Dictionary<string, object> e = Json.Objeto(o);
                if (e == null) continue;
                VideoYouTube v = new VideoYouTube();
                v.Id = Json.Cadena(e, "id");
                v.Url = Json.Cadena(e, "url") ?? ("https://www.youtube.com/watch?v=" + v.Id);
                if (v.Url.IndexOf("/shorts/", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                v.Titulo = Json.Cadena(e, "title") ?? "";
                v.Canal = Json.Cadena(e, "channel") ?? Json.Cadena(e, "uploader") ?? "";
                v.Duracion = Json.Numero(e, "duration") ?? 0;
                v.Vistas = (long)(Json.Numero(e, "view_count") ?? 0);
                if (string.IsNullOrEmpty(v.Id)) continue;
                salida.Add(v);
            }
            return salida;
        }

        public static VideoYouTube Info(string url, CancellationToken ct)
        {
            Herramientas.Exigir("yt-dlp.exe");
            List<string> a = Base();
            a.AddRange(new[] { "--skip-download", "--print", "%(id)s\t%(title)s\t%(channel)s\t%(duration)s", url });
            ResultadoProceso r = Proceso.Ejecutar(Herramientas.YtDlp, a, ct);
            if (!r.Bien) throw new IOException("no se pudo leer el video: " + r.Cola(2));
            string[] p = r.Salida.Trim().Split('\n')[0].Split('\t');
            VideoYouTube v = new VideoYouTube { Url = url };
            if (p.Length > 0) v.Id = p[0].Trim();
            if (p.Length > 1) v.Titulo = p[1].Trim();
            if (p.Length > 2) v.Canal = p[2].Trim() == "NA" ? "" : p[2].Trim();
            double d;
            if (p.Length > 3 && double.TryParse(p[3].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                v.Duracion = d;
            return v;
        }

        // ------------------------------------------------------------ vistas --
        // Lo mismo que buscar_mejor_video del script de vistas: de los
        // resultados de "artista cancion", los que llevan el nombre de la
        // cancion en el titulo; de los cuatro primeros, el de mas vistas.
        public static VideoYouTube MasVisto(string artista, string cancion, CancellationToken ct)
        {
            List<VideoYouTube> lista = Buscar(artista + " " + cancion, 10, ct);
            string buscado = Texto.Normalizar(cancion);
            List<VideoYouTube> candidatos = new List<VideoYouTube>();
            foreach (VideoYouTube v in lista)
            {
                if (buscado.Length > 0 && Texto.Normalizar(v.Titulo).IndexOf(buscado, StringComparison.Ordinal) < 0)
                {
                    continue;
                }
                if (v.Vistas <= 0) continue;
                candidatos.Add(v);
                if (candidatos.Count >= 4) break;
            }
            if (candidatos.Count == 0) return null;
            return candidatos.OrderByDescending(v => v.Vistas).First();
        }

        // ------------------------------------------------- elegir el video ----
        // El descargador de antes cogia el primer resultado de
        // "<carpeta> (Official Music Video)" y solo lo tiraba si salia hora y
        // media mas corto que el audio. Aqui se puntua cada resultado:
        //
        //   - el titulo tiene que nombrar la cancion (si no, ni se considera);
        //   - suma ser video oficial, del canal del artista o de VEVO;
        //   - resta lo que casi nunca es lo que se quiere de fondo: covers,
        //     karaoke, en vivo, Guitar Hero/Rock Band, reacciones...
        //     (salvo que la propia cancion lo diga: "Live", "Remix");
        //   - la duracion tiene que parecerse a la del audio; los videos
        //     musicales suelen ser algo mas largos (intro), casi nunca mas
        //     cortos.
        private static readonly string[] Malas =
        {
            "guitar hero", "rock band", "clone hero", "yarg", "fortnite", "playthrough", "expert+", "full band",
            "cover", "karaoke", "instrumental", "reaction", "reaccion", "tutorial", "lesson", "leccion",
            "como tocar", "how to play", "drum cam", "drumcam", "guitar cam", "bass cam", "nightcore",
            "slowed", "sped up", "8d", "bass boosted", "remix", "live", "en vivo", "concierto",
            "lyrics", "lyric", "letra", "subtitulada", "traducida", "sub espanol", "audio", "visualizer",
            "1 hour", "1 hora", "loop", "shorts", "tiktok", "parody", "parodia", "piano", "acoustic", "acustico"
        };

        private static readonly string[] Buenas =
        {
            "official video", "official music video", "video oficial", "videoclip", "music video"
        };

        public static List<VideoYouTube> Puntuar(List<VideoYouTube> lista, string artista, string cancion,
                                                double duracionAudio)
        {
            string can = Texto.Normalizar(cancion);
            string art = Texto.Normalizar(artista);
            List<VideoYouTube> salida = new List<VideoYouTube>();
            for (int i = 0; i < lista.Count; i++)
            {
                VideoYouTube v = lista[i];
                string t = " " + Texto.Normalizar(v.Titulo) + " ";
                string tCompleto = " " + Texto.Normalizar(Regex.Replace(v.Titulo, @"[\(\)\[\]]", " ")) + " ";
                string canal = Texto.Normalizar(v.Canal);
                if (can.Length > 0 && t.IndexOf(" " + can + " ", StringComparison.Ordinal) < 0
                    && tCompleto.IndexOf(" " + can + " ", StringComparison.Ordinal) < 0)
                {
                    continue;
                }
                double p = 10 - i;      // el orden de YouTube algo dice
                List<string> motivos = new List<string>();
                foreach (string b in Buenas)
                {
                    if (tCompleto.Contains(" " + b + " ")) { p += 25; motivos.Add("oficial"); break; }
                }
                if (canal.EndsWith("vevo") || canal.Contains(" vevo")) { p += 20; motivos.Add("VEVO"); }
                else if (art.Length > 0 && (canal.Contains(art) || art.Contains(canal) && canal.Length > 2))
                {
                    p += 15;
                    motivos.Add("canal del artista");
                }
                if (art.Length > 0 && tCompleto.Contains(" " + art + " ")) p += 8;
                string cancionCompleta = " " + Texto.Normalizar(Regex.Replace(cancion, @"[\(\)\[\]]", " ")) + " ";
                foreach (string m in Malas)
                {
                    if (tCompleto.Contains(" " + m + " ") && !cancionCompleta.Contains(" " + m + " "))
                    {
                        p -= m == "audio" || m == "lyrics" || m == "lyric" || m == "letra" || m == "visualizer" ? 18 : 40;
                        motivos.Add("\"" + m + "\"");
                    }
                }
                if (duracionAudio > 0 && v.Duracion > 0)
                {
                    double dif = v.Duracion - duracionAudio;
                    if (dif < -45 || dif > 300)
                    {
                        continue;      // otra version o un video que no es la cancion
                    }
                    p -= dif < 0 ? -dif * 0.6 : Math.Max(0, dif - 20) * 0.12;
                    motivos.Add("dura " + Texto.Duracion(v.Duracion));
                }
                if (v.Vistas > 0) p += Math.Log10(v.Vistas) * 2;
                v.Puntos = p;
                v.Motivo = string.Join(", ", motivos);
                salida.Add(v);
            }
            salida.Sort((x, y) => y.Puntos.CompareTo(x.Puntos));
            return salida;
        }

        // ----------------------------------------------------------- descarga
        // Formato: H.264 en mp4 hasta la altura pedida, que es lo que el juego
        // reproduce sin problemas. YouTube solo da H.264 hasta 1080p; si se
        // pide mas, o el video no lo tiene, se baja lo mejor que haya y luego
        // se convierte (ver AsegurarH264).
        public static string Formato(int alturaMax)
        {
            string h = alturaMax > 0 ? "[height<=" + alturaMax + "]" : "";
            return "bv*" + h + "[vcodec^=avc1]+ba[ext=m4a]/b" + h + "[vcodec^=avc1]/bv*" + h + "+ba/b" + h + "/bv*+ba/b";
        }

        // Devuelve la ruta del archivo bajado, "<carpeta>\<nombre>.mp4".
        public static string Descargar(string url, string carpeta, string nombre, int alturaMax,
                                       IReporte rep, string etiqueta)
        {
            Herramientas.Exigir("yt-dlp.exe", "ffmpeg.exe");
            Directory.CreateDirectory(carpeta);
            // en la plantilla de yt-dlp el % es especial
            string plantilla = Path.Combine(carpeta, nombre.Replace("%", "%%") + ".%(ext)s");
            List<string> a = Base();
            a.AddRange(new[]
            {
                "-f", Formato(alturaMax), "--merge-output-format", "mp4",
                "--ffmpeg-location", Path.GetDirectoryName(Herramientas.Ffmpeg),
                "--no-mtime", "--no-part", "--newline", "--force-overwrites",
                "--progress-template", "download:CCM %(progress._percent_str)s",
                "-o", plantilla, url
            });
            int paso = 0;
            double ultimo = -1;
            ResultadoProceso r = Proceso.Ejecutar(Herramientas.YtDlp, a, rep.Cancelacion, delegate (string l)
            {
                if (l.StartsWith("CCM", StringComparison.Ordinal))
                {
                    double pct;
                    string t = l.Substring(3).Trim().TrimEnd('%');
                    if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out pct))
                    {
                        // video y audio se bajan por separado: dos vueltas de 0 a 100
                        if (pct < ultimo - 50) paso++;
                        ultimo = pct;
                        rep.Progreso(-1, etiqueta + " — descargando "
                            + (paso == 0 ? "video" : "audio") + " " + pct.ToString("0", CultureInfo.InvariantCulture) + "%");
                    }
                }
                else if (l.StartsWith("[Merger]", StringComparison.Ordinal))
                {
                    rep.Progreso(-1, etiqueta + " — uniendo video y audio...");
                }
            });
            if (!r.Bien)
            {
                throw new IOException("yt-dlp: " + r.Cola(3));
            }
            string mp4 = Path.Combine(carpeta, nombre + ".mp4");
            if (File.Exists(mp4)) return mp4;
            // por si el contenedor no fue mp4
            foreach (string f in Directory.GetFiles(carpeta, nombre + ".*"))
            {
                if (Biblioteca.EsVideo(f)) return f;
            }
            throw new IOException("yt-dlp termino pero no aparece el archivo descargado.");
        }

        // Si lo descargado no es H.264 en mp4 (pasa a mas de 1080p, o con
        // videos que YouTube solo tiene en VP9/AV1), se convierte. El audio se
        // conserva: hace falta para sincronizar o para sacar la pista.
        public static string AsegurarH264(string ruta, IReporte rep, string etiqueta)
        {
            InfoMedio info = Medios.Probar(ruta, rep.Cancelacion);
            bool mp4 = Path.GetExtension(ruta).Equals(".mp4", StringComparison.OrdinalIgnoreCase);
            if (info.CodecVideo == "h264" && mp4) return ruta;
            Medios.Codificador c = Medios.Detectar(Ajustes.Texto("codificador", "auto"), rep.Cancelacion);
            string destino = Path.Combine(Path.GetDirectoryName(ruta),
                Path.GetFileNameWithoutExtension(ruta) + ".ccm-tmp.mp4");
            List<string> a = new List<string> { "-v", "error", "-nostdin", "-y", "-i", ruta, "-map", "0:v:0", "-map", "0:a:0?" };
            a.AddRange(c.Opciones(23));
            a.AddRange(new[] { "-c:a", "aac", "-b:a", "160k", "-movflags", "+faststart", "-progress", "pipe:1", destino });
            rep.Log("Convirtiendo " + info.CodecVideo + " a H.264 para que el juego lo reproduzca...", Nivel.Detalle);
            ResultadoProceso r = Proceso.Ejecutar(Herramientas.Ffmpeg, a, rep.Cancelacion, delegate (string l)
            {
                double f = Medios.FraccionProgreso(l, info.Duracion);
                if (f >= 0) rep.Progreso(-1, etiqueta + " — convirtiendo a H.264 " + (f * 100).ToString("0") + "%");
            });
            if (!r.Bien || !File.Exists(destino))
            {
                try { if (File.Exists(destino)) File.Delete(destino); } catch (Exception) { }
                rep.Log("No se pudo convertir a H.264 (" + r.Cola(2) + "); se deja el original.", Nivel.Aviso);
                return ruta;
            }
            File.Delete(ruta);
            string final = Path.Combine(Path.GetDirectoryName(ruta), Path.GetFileNameWithoutExtension(ruta) + ".mp4");
            if (File.Exists(final)) File.Delete(final);
            File.Move(destino, final);
            return final;
        }

        public static bool EsUrl(string t)
        {
            if (string.IsNullOrWhiteSpace(t)) return false;
            t = t.Trim();
            return t.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || t.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || t.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
                || t.StartsWith("youtu", StringComparison.OrdinalIgnoreCase);
        }
    }
}
