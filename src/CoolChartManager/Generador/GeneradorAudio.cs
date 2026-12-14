using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using CoolChartManager.Core;

namespace CoolChartManager.Generador
{
    // "Generate Charts From Audio/Video" del mod, fuera del juego.
    //
    // La logica es la del mod (GeneradorAudio.cs): que carpetas son
    // candidatas, como se acomodan los audios sueltos, de donde salen artista
    // y titulo, que se renombra y que se escribe. Lo que cambia:
    //
    //   - El mod buscaba en las carpetas de canciones del juego; aqui se le da
    //     una carpeta cualquiera.
    //   - Antes de tocar nada se PLANIFICA (Planificar) y se ensena la lista;
    //     el mod movia los sueltos a su carpeta en el mismo barrido.
    //   - El audio sacado de un video se guarda como song.opus, no song.wav.
    //   - El juego se reescaneaba solo; aqui hay que reescanear en el juego.
    //
    // NUNCA TOCA UNA CARPETA QUE YA TENGA CHART. Ni .chart, ni .mid, ni .sng.
    public static class GeneradorAudio
    {
        public static readonly string[] Extensiones = { ".ogg", ".opus", ".mp3", ".wav", ".flac" };

        public static readonly string[] ExtensionesVideo =
            { ".mp4", ".webm", ".avi", ".mov", ".mpeg", ".mpg", ".ogv", ".mkv" };

        // Lo que se le puede sacar audio (AudioVideo.Extensiones del mod, mas
        // lo que ffmpeg abre y Media Foundation no).
        public static readonly string[] ConAudioDentro =
            { ".mp4", ".m4a", ".mov", ".avi", ".wmv", ".mkv", ".webm", ".m4v", ".mpeg", ".mpg", ".ogv", ".aac" };

        public static readonly string[] NombresPista =
        {
            "song", "guitar", "rhythm", "bass", "keys", "drums",
            "drums_1", "drums_2", "drums_3", "drums_4", "vocals", "crowd", "preview"
        };

        public const string ArtistaSinNombre = "Cool Mod";

        // Una cancion por generar: una carpeta que ya existe, o una que se
        // creara para unos archivos sueltos.
        public class Plan
        {
            public string Carpeta;
            public bool Existe;
            public List<string> Mover = new List<string>();
            public string Fuente = "";      // el audio o video del que saldra
            public string Artista = "";
            public string Titulo = "";
        }

        // ------------------------------------------------------ planificar --
        public static List<Plan> Planificar(string raiz)
        {
            List<Plan> salida = new List<Plan>();
            HashSet<string> reservadas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Recorrer(raiz, salida, 0, reservadas);
            foreach (Plan p in salida)
            {
                string nombreAudio = null, nombreVideo = null;
                if (p.Existe)
                {
                    string a = AudioDe(p.Carpeta);
                    string v = VideoDe(p.Carpeta);
                    nombreAudio = a == null ? null : Path.GetFileNameWithoutExtension(a);
                    nombreVideo = v == null ? null : Path.GetFileNameWithoutExtension(v);
                    p.Fuente = a ?? v ?? "";
                }
                else if (p.Mover.Count > 0)
                {
                    p.Fuente = p.Mover[0];
                    nombreAudio = Path.GetFileNameWithoutExtension(p.Mover[0]);
                }
                string artista, titulo;
                Titular(Path.GetFileName(p.Carpeta), nombreAudio, nombreVideo, out artista, out titulo);
                p.Artista = artista;
                p.Titulo = titulo;
            }
            return salida;
        }

        private static void Recorrer(string carpeta, List<Plan> salida, int hondura,
                                     HashSet<string> reservadas)
        {
            if (hondura > 8) return;
            try
            {
                if (TieneChart(carpeta)) return;      // ya es una cancion: ni se entra
                if (EsContenedora(carpeta, hondura == 0))
                {
                    // sus sueltos pasaran a carpeta propia
                    salida.AddRange(Sueltos(carpeta, reservadas));
                }
                else if (AudioDe(carpeta) != null || VideoDe(carpeta) != null)
                {
                    salida.Add(new Plan { Carpeta = carpeta, Existe = true });
                    return;
                }
                foreach (string sub in Biblioteca.Subcarpetas(carpeta))
                {
                    Recorrer(sub, salida, hondura + 1, reservadas);
                }
            }
            catch (Exception)
            {
            }
        }

        // AcomodarSueltos del mod, sin mover: dice adonde iria cada archivo.
        // Un audio y un video con el mismo nombre van a la misma carpeta.
        private static List<Plan> Sueltos(string raiz, HashSet<string> reservadas)
        {
            List<Plan> salida = new List<Plan>();
            string[] archivos;
            try { archivos = Directory.GetFiles(raiz); }
            catch (Exception) { return salida; }
            Array.Sort(archivos, StringComparer.OrdinalIgnoreCase);
            Dictionary<string, Plan> destinos = new Dictionary<string, Plan>(StringComparer.OrdinalIgnoreCase);
            foreach (string f in archivos)
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (Array.IndexOf(Extensiones, ext) < 0 && Array.IndexOf(ExtensionesVideo, ext) < 0)
                {
                    continue;
                }
                string baseNombre = Path.GetFileNameWithoutExtension(f).Trim().TrimEnd('.');
                if (baseNombre.Length == 0
                    || baseNombre.Equals("video", StringComparison.OrdinalIgnoreCase)
                    || Array.IndexOf(NombresPista, baseNombre.ToLowerInvariant()) >= 0)
                {
                    continue;      // "song.ogg", "video.mp4": no dicen de que cancion son
                }
                Plan p;
                if (!destinos.TryGetValue(baseNombre, out p))
                {
                    string artista, titulo;
                    Partir(baseNombre, out artista, out titulo);
                    string nombre = artista == "Unknown Artist"
                        ? ArtistaSinNombre + " - " + baseNombre
                        : baseNombre;
                    p = new Plan { Carpeta = CarpetaLibre(Path.Combine(raiz, nombre), reservadas), Existe = false };
                    reservadas.Add(p.Carpeta);
                    destinos[baseNombre] = p;
                    salida.Add(p);
                }
                // el audio primero: es el que manda si hay los dos
                if (Array.IndexOf(Extensiones, ext) >= 0) p.Mover.Insert(0, f);
                else p.Mover.Add(f);
            }
            return salida;
        }

        // Crea la carpeta de un plan de sueltos y mueve sus archivos.
        public static string Acomodar(Plan p)
        {
            if (p.Existe) return p.Carpeta;
            string carpeta = p.Carpeta;
            if (Directory.Exists(carpeta) && TieneChart(carpeta))
            {
                carpeta = CarpetaLibre(carpeta, null);
            }
            Directory.CreateDirectory(carpeta);
            foreach (string f in p.Mover)
            {
                if (!File.Exists(f)) continue;
                string destino = Path.Combine(carpeta, Path.GetFileName(f));
                File.Move(f, destino);
                Log.Detalle("loose file: " + Path.GetFileName(f) + " -> " + Path.GetFileName(carpeta) + "\\");
            }
            p.Carpeta = carpeta;
            p.Existe = true;
            return carpeta;
        }

        // La ruta tal cual si esta libre; si ya existe, "<ruta> (2)", (3)...
        private static string CarpetaLibre(string ruta, HashSet<string> reservadas)
        {
            Func<string, bool> ocupada = r => Directory.Exists(r) || File.Exists(r)
                || (reservadas != null && reservadas.Contains(r));
            if (!ocupada(ruta)) return ruta;
            for (int n = 2; ; n++)
            {
                string otra = ruta + " (" + n.ToString(CultureInfo.InvariantCulture) + ")";
                if (!ocupada(otra)) return otra;
            }
        }

        // Una carpeta que AGRUPA canciones (raiz, con subcarpetas, o con dos o
        // mas audios/videos de nombre distinto) y no la de una cancion.
        private static bool EsContenedora(string carpeta, bool esRaiz)
        {
            if (esRaiz) return true;
            try
            {
                if (Directory.GetDirectories(carpeta).Length > 0) return true;
                HashSet<string> nombres = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string f in Directory.GetFiles(carpeta))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (Array.IndexOf(Extensiones, ext) < 0 && Array.IndexOf(ExtensionesVideo, ext) < 0) continue;
                    string nombre = Path.GetFileNameWithoutExtension(f).Trim();
                    if (nombre.Equals("video", StringComparison.OrdinalIgnoreCase)
                        || Array.IndexOf(NombresPista, nombre.ToLowerInvariant()) >= 0)
                    {
                        continue;
                    }
                    nombres.Add(nombre);
                }
                return nombres.Count >= 2;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static bool TieneChart(string carpeta)
        {
            return Biblioteca.TieneChart(carpeta);
        }

        // El audio de la carpeta: el que ya se llame como una pista del juego
        // y si no, el mas grande.
        public static string AudioDe(string carpeta)
        {
            try
            {
                string mejor = null;
                long mayor = -1;
                foreach (string f in Directory.GetFiles(carpeta))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (Array.IndexOf(Extensiones, ext) < 0) continue;
                    string nombre = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                    long peso = new FileInfo(f).Length;
                    if (Array.IndexOf(NombresPista, nombre) >= 0) peso += 1L << 40;
                    if (peso > mayor)
                    {
                        mayor = peso;
                        mejor = f;
                    }
                }
                return mejor;
            }
            catch (Exception)
            {
                return null;
            }
        }

        // El video de la carpeta (o algo con audio dentro), el mas grande.
        public static string VideoDe(string carpeta)
        {
            try
            {
                string video = null;
                long mayor = -1;
                foreach (string f in Directory.GetFiles(carpeta))
                {
                    if (Array.IndexOf(ConAudioDentro, Path.GetExtension(f).ToLowerInvariant()) < 0) continue;
                    long peso = new FileInfo(f).Length;
                    if (peso > mayor)
                    {
                        mayor = peso;
                        video = f;
                    }
                }
                return video;
            }
            catch (Exception)
            {
                return null;
            }
        }

        // ------------------------------------------------------------- una ---
        // Genera el chart de una carpeta. Devuelve false (con el motivo en
        // "motivo") si no se pudo; lanza si algo fallo de verdad.
        public static bool Una(string carpeta, out string motivo)
        {
            motivo = "";
            if (TieneChart(carpeta))
            {
                motivo = "already has a chart";
                return false;
            }
            string audio = AudioDe(carpeta);
            string nombreAudio = audio == null ? null : Path.GetFileNameWithoutExtension(audio);
            string videoOriginal = VideoDe(carpeta);
            string nombreVideo = videoOriginal == null ? null : Path.GetFileNameWithoutExtension(videoOriginal);
            IReporte rep = Log.Actual;
            if (audio == null)
            {
                if (videoOriginal == null)
                {
                    motivo = "no audio or video";
                    return false;
                }
                if (rep != null) rep.Progreso(-1, Path.GetFileName(carpeta) + " — extracting the audio from the video...");
                audio = Medios.ExtraerAudio(videoOriginal, carpeta,
                    rep != null ? rep.Cancelacion : System.Threading.CancellationToken.None);
                if (audio == null)
                {
                    motivo = "could not extract the audio from the video";
                    return false;
                }
            }

            if (rep != null) rep.Progreso(-1, Path.GetFileName(carpeta) + " — analyzing the audio...");
            ChartDesdeAudio.Resultado r = ChartDesdeAudio.Generar(audio);
            if (r.notas.Count < 8)
            {
                motivo = r.aviso.Length > 0 ? r.aviso : "too few notes";
                return false;
            }

            string nombre, artista;
            Titular(Path.GetFileName(carpeta), nombreAudio, nombreVideo, out artista, out nombre);

            if (rep != null) rep.Progreso(-1, Path.GetFileName(carpeta) + " — writing the chart...");
            audio = Renombrar(audio);
            RenombrarVideo(carpeta);
            string chart = Path.Combine(carpeta, "notes.chart");
            EscribirChart(carpeta, r, nombre, artista);
            EscribirIni(carpeta, r, nombre, artista);
            int dificultades = Puntuar(carpeta, chart);

            motivo = r.notas.Count.ToString() + " notes, " + r.bpm.ToString("0", CultureInfo.InvariantCulture) + " bpm"
                + ", frets " + Reparto(r.notas) + " by "
                + (r.conTono >= ChartDesdeAudio.MinimoConTono ? "pitch" : "brightness")
                + (r.ternario ? ", triplet grid" : "")
                + ", " + r.compasesCopiados + "/" + r.compases + " measures repeated"
                + ", " + r.fases.Count + " Star Power phrases"
                + (dificultades > 0 ? ", difficulty rated" : "");
            return true;
        }

        private static string Reparto(List<ReduccionChart.Nota> notas)
        {
            int[] c = new int[5];
            int total = 0;
            for (int i = 0; i < notas.Count; i++)
            {
                for (int t = 0; t < 5; t++)
                {
                    if ((notas[i].trastes & (1 << t)) != 0) { c[t]++; total++; }
                }
            }
            string[] partes = new string[5];
            for (int t = 0; t < 5; t++)
            {
                partes[t] = total > 0 ? (100 * c[t] / total).ToString(CultureInfo.InvariantCulture) : "0";
            }
            return string.Join("/", partes);
        }

        // El valor de Difficulty, con el mismo calculo que "Calculate
        // Difficulty" del mod, para que la cancion no salga sin puntuacion.
        private static int Puntuar(string carpeta, string chart)
        {
            try
            {
                string ini = Path.Combine(carpeta, "song.ini");
                if (!File.Exists(ini) || !File.Exists(chart)) return 0;
                Dificultad.Perfil perfil;
                if (!Dificultad.Calcular(chart, false, out perfil) || perfil == null) return 0;
                Dificultad.EscribirIni(ini, perfil);
                return 1;
            }
            catch (Exception ex)
            {
                Log.Warning("difficulty: " + ex.Message);
                return 0;
            }
        }

        // Artista y titulo: la carpeta si se llama "Artista - Cancion"; si no,
        // el archivo (audio, luego video); si ninguno, "Cool Mod" y la carpeta.
        public static void Titular(string carpeta, string archivoAudio, string archivoVideo,
                                   out string artista, out string titulo)
        {
            Partir(carpeta, out artista, out titulo);
            if (artista != "Unknown Artist") return;
            foreach (string archivo in new[] { archivoAudio, archivoVideo })
            {
                string a, t;
                Partir(archivo, out a, out t);
                if (!string.IsNullOrEmpty(archivo) && a != "Unknown Artist")
                {
                    artista = a;
                    titulo = t;
                    return;
                }
            }
            artista = ArtistaSinNombre;
        }

        public static void Partir(string carpeta, out string artista, out string titulo)
        {
            artista = "Unknown Artist";
            titulo = carpeta;
            if (string.IsNullOrEmpty(carpeta)) return;
            int guion = carpeta.IndexOf(" - ", StringComparison.Ordinal);
            if (guion > 0 && guion + 3 < carpeta.Length)
            {
                artista = carpeta.Substring(0, guion).Trim();
                titulo = carpeta.Substring(guion + 3).Trim();
            }
        }

        // El juego solo suena si la pista se llama como el espera.
        private static string Renombrar(string audio)
        {
            try
            {
                string nombre = Path.GetFileNameWithoutExtension(audio).ToLowerInvariant();
                if (Array.IndexOf(NombresPista, nombre) >= 0) return audio;
                string destino = Path.Combine(Path.GetDirectoryName(audio), "song" + Path.GetExtension(audio));
                if (File.Exists(destino)) return audio;
                File.Move(audio, destino);
                return destino;
            }
            catch (Exception ex)
            {
                Log.Warning("rename: " + ex.Message);
                return audio;
            }
        }

        // Si hay un video con otro nombre, se le pone el que el juego espera.
        // Si ya hay uno llamado "video", no se toca nada.
        private static void RenombrarVideo(string carpeta)
        {
            try
            {
                string mejor = null;
                long mayor = -1;
                foreach (string f in Directory.GetFiles(carpeta))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (Array.IndexOf(ExtensionesVideo, ext) < 0) continue;
                    if (Path.GetFileNameWithoutExtension(f).Equals("video", StringComparison.OrdinalIgnoreCase)) return;
                    long peso = new FileInfo(f).Length;
                    if (peso > mayor)
                    {
                        mayor = peso;
                        mejor = f;
                    }
                }
                if (mejor == null) return;
                string destino = Path.Combine(carpeta, "video" + Path.GetExtension(mejor));
                if (File.Exists(destino)) return;
                File.Move(mejor, destino);
                Log.Detalle("video: " + Path.GetFileName(mejor) + " -> " + Path.GetFileName(destino));
            }
            catch (Exception ex)
            {
                Log.Warning("video: " + ex.Message);
            }
        }

        private static void EscribirChart(string carpeta, ChartDesdeAudio.Resultado r,
                                          string titulo, string artista)
        {
            ArchivoChart c = new ArchivoChart();
            c.resolucion = ChartDesdeAudio.Resolucion;

            ArchivoChart.Seccion song = new ArchivoChart.Seccion();
            song.nombre = "Song";
            song.lineas.Add("  Name = \"" + Limpiar(titulo) + "\"");
            song.lineas.Add("  Artist = \"" + Limpiar(artista) + "\"");
            song.lineas.Add("  Charter = \"Cool Mod\"");
            song.lineas.Add("  Offset = 0");
            song.lineas.Add("  Resolution = " + ChartDesdeAudio.Resolucion.ToString(CultureInfo.InvariantCulture));
            song.lineas.Add("  Player2 = bass");
            song.lineas.Add("  Difficulty = 0");
            song.lineas.Add("  PreviewStart = 0");
            song.lineas.Add("  PreviewEnd = 0");
            song.lineas.Add("  Genre = \"Generated\"");
            song.lineas.Add("  MediaType = \"Audio\"");
            c.secciones.Add(song);

            ArchivoChart.Seccion sync = new ArchivoChart.Seccion();
            sync.nombre = "SyncTrack";
            sync.lineas.Add("  0 = TS 4");
            if (r.tempos != null && r.tempos.Count > 0)
            {
                for (int i = 0; i < r.tempos.Count; i++)
                {
                    sync.lineas.Add("  " + r.tempos[i].Key.ToString(CultureInfo.InvariantCulture)
                        + " = B " + r.tempos[i].Value.ToString(CultureInfo.InvariantCulture));
                }
            }
            else
            {
                long bpmMil = (long)Math.Round(r.bpm * 1000.0);
                if (bpmMil < 1000) bpmMil = 120000;
                sync.lineas.Add("  0 = B " + bpmMil.ToString(CultureInfo.InvariantCulture));
            }
            c.secciones.Add(sync);

            ArchivoChart.Seccion eventos = new ArchivoChart.Seccion();
            eventos.nombre = "Events";
            c.secciones.Add(eventos);

            // Del audio solo sale Experto; las de abajo, con el mismo reductor
            // que "Generate Song Difficulties".
            c.PonerNotas("ExpertSingle", r.notas, r.fases, new List<string[]>(), "Single");
            string[] nombres = { "EasySingle", "MediumSingle", "HardSingle" };
            for (int d = 2; d >= 0; d--)
            {
                List<ReduccionChart.Nota> menos = ReduccionChart.Reducir(r.notas, d, ChartDesdeAudio.Resolucion);
                if (menos.Count == 0) continue;
                c.PonerNotas(nombres[d], menos, ReduccionChart.AjustarFases(r.fases, menos),
                             new List<string[]>(), "Single");
            }
            c.Escribir(Path.Combine(carpeta, "notes.chart"));
        }

        private static void EscribirIni(string carpeta, ChartDesdeAudio.Resultado r,
                                        string titulo, string artista)
        {
            string ruta = Path.Combine(carpeta, "song.ini");
            if (File.Exists(ruta)) return;      // si el usuario ya puso uno, es suyo
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("[song]");
            sb.AppendLine("name = " + titulo);
            sb.AppendLine("artist = " + artista);
            sb.AppendLine("charter = Cool Mod");
            sb.AppendLine("album = Generated from audio");
            sb.AppendLine("genre = Generated");
            sb.AppendLine("diff_guitar = -1");
            sb.AppendLine("song_length = "
                + ((int)((r.duracion + ChartDesdeAudio.Entradilla) * 1000)).ToString(CultureInfo.InvariantCulture));
            // Los dos segundos de entradilla, para el audio y para el video
            // (ver ChartDesdeAudio.Entradilla para el signo).
            int entradillaMs = (int)(-ChartDesdeAudio.Entradilla * 1000);
            sb.AppendLine("delay = " + entradillaMs.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("video_start_time = " + entradillaMs.ToString(CultureInfo.InvariantCulture));
            File.WriteAllText(ruta, sb.ToString(), new UTF8Encoding(false));
        }

        private static string Limpiar(string t)
        {
            return string.IsNullOrEmpty(t) ? "" : t.Replace("\"", "'");
        }
    }
}
