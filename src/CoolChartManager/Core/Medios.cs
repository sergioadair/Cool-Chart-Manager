using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace CoolChartManager.Core
{
    public class InfoMedio
    {
        public double Duracion;          // segundos; 0 si no se sabe
        public int Ancho, Alto;
        public string CodecVideo = "";
        public string CodecAudio = "";
        public bool TieneAudio;
        public bool TieneVideo;
        public string Formato = "";
        public string Comentario = "";
        public long BitRate;
    }

    // Todo lo que pasa por ffmpeg y ffprobe.
    public static class Medios
    {
        // Lo que se escribe en los videos ya comprimidos por el programa, para
        // no volver a comprimirlos (y perder calidad) en la siguiente pasada.
        public const string MarcaComprimido = "CoolChartManager:comprimido";

        // ------------------------------------------------------------ probar --
        public static InfoMedio Probar(string ruta, CancellationToken ct)
        {
            Herramientas.Exigir("ffprobe.exe");
            ResultadoProceso r = Proceso.Ejecutar(Herramientas.Ffprobe, new[]
            {
                "-v", "error", "-print_format", "json", "-show_format", "-show_streams", ruta
            }, ct);
            if (!r.Bien)
            {
                throw new IOException("ffprobe no pudo leer " + Path.GetFileName(ruta) + ": " + r.Cola(2));
            }
            InfoMedio info = new InfoMedio();
            Dictionary<string, object> raiz = Json.Objeto(Json.Leer(r.Salida));
            Dictionary<string, object> formato = raiz != null && raiz.ContainsKey("format")
                ? Json.Objeto(raiz["format"]) : null;
            if (formato != null)
            {
                info.Duracion = Numero(Json.Cadena(formato, "duration"));
                info.BitRate = (long)Numero(Json.Cadena(formato, "bit_rate"));
                info.Formato = Json.Cadena(formato, "format_name") ?? "";
                if (formato.ContainsKey("tags"))
                {
                    Dictionary<string, object> tags = Json.Objeto(formato["tags"]);
                    if (tags != null)
                    {
                        foreach (KeyValuePair<string, object> t in tags)
                        {
                            if (t.Key.Equals("comment", StringComparison.OrdinalIgnoreCase))
                                info.Comentario = Convert.ToString(t.Value, CultureInfo.InvariantCulture);
                        }
                    }
                }
            }
            if (raiz != null && raiz.ContainsKey("streams"))
            {
                foreach (object o in Json.Lista(raiz["streams"]))
                {
                    Dictionary<string, object> s = Json.Objeto(o);
                    string tipo = Json.Cadena(s, "codec_type");
                    Dictionary<string, object> disp = s.ContainsKey("disposition") ? Json.Objeto(s["disposition"]) : null;
                    bool portada = disp != null && Json.Numero(disp, "attached_pic") == 1;
                    if (tipo == "video" && !info.TieneVideo && !portada)
                    {
                        info.TieneVideo = true;
                        info.CodecVideo = Json.Cadena(s, "codec_name") ?? "";
                        info.Ancho = (int)(Json.Numero(s, "width") ?? 0);
                        info.Alto = (int)(Json.Numero(s, "height") ?? 0);
                    }
                    else if (tipo == "audio" && !info.TieneAudio)
                    {
                        info.TieneAudio = true;
                        info.CodecAudio = Json.Cadena(s, "codec_name") ?? "";
                        if (info.Duracion <= 0) info.Duracion = Numero(Json.Cadena(s, "duration"));
                    }
                }
            }
            return info;
        }

        private static double Numero(string t)
        {
            double d;
            return t != null && double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : 0;
        }

        public static double DuracionDe(string ruta, CancellationToken ct)
        {
            try { return Probar(ruta, ct).Duracion; }
            catch (CanceladoException) { throw; }
            catch (Exception) { return 0; }
        }

        // ---------------------------------------------------------- decodificar
        // Muestras mono a la frecuencia nativa del archivo, mezclando los
        // canales con la media (igual que AudioBass.Mezclar del mod). El
        // remuestreo lo hace quien llama, con el metodo que le toque.
        public static float[] LeerMonoNativo(string ruta, out int frecuencia, CancellationToken ct)
        {
            Herramientas.Exigir("ffmpeg.exe");
            int fr = 0;
            float[] salida = null;
            int escritas = 0;
            ResultadoProceso r = Proceso.EjecutarBinario(Herramientas.Ffmpeg, new[]
            {
                "-v", "error", "-nostdin", "-i", ruta, "-vn", "-map", "0:a:0",
                "-c:a", "pcm_f32le", "-f", "wav", "pipe:1"
            }, delegate (Stream s)
            {
                int canales;
                if (!CabeceraWav(s, out canales, out fr)) return;
                salida = new float[1 << 20];
                byte[] buf = new byte[canales * 4 * 8192];
                int sobra = 0;
                while (true)
                {
                    int n = s.Read(buf, sobra, buf.Length - sobra);
                    if (n <= 0) break;
                    n += sobra;
                    int cuadros = n / (canales * 4);
                    if (escritas + cuadros > salida.Length)
                    {
                        Array.Resize(ref salida, Math.Max(salida.Length * 2, escritas + cuadros));
                    }
                    for (int c = 0; c < cuadros; c++)
                    {
                        float suma = 0;
                        int b = c * canales * 4;
                        for (int k = 0; k < canales; k++)
                        {
                            suma += BitConverter.ToSingle(buf, b + k * 4);
                        }
                        salida[escritas + c] = suma / canales;
                    }
                    escritas += cuadros;
                    sobra = n - cuadros * canales * 4;
                    if (sobra > 0) Buffer.BlockCopy(buf, cuadros * canales * 4, buf, 0, sobra);
                }
            }, ct);
            frecuencia = fr;
            if (salida == null || escritas == 0)
            {
                Log.Warning("[Audio] " + Path.GetFileName(ruta) + ": " + r.Cola(2));
                return null;
            }
            Array.Resize(ref salida, escritas);
            return salida;
        }

        // Mono a la frecuencia pedida, remuestreado por ffmpeg. Para el
        // sincronizador, que compara dos audios pasados por el mismo camino.
        public static float[] LeerMono(string ruta, int frecuencia, double maxSegundos, CancellationToken ct)
        {
            Herramientas.Exigir("ffmpeg.exe");
            List<string> a = new List<string> { "-v", "error", "-nostdin", "-i", ruta, "-vn", "-map", "0:a:0" };
            if (maxSegundos > 0)
            {
                a.Add("-t");
                a.Add(maxSegundos.ToString("0.###", CultureInfo.InvariantCulture));
            }
            a.AddRange(new[] { "-ac", "1", "-ar", frecuencia.ToString(CultureInfo.InvariantCulture),
                               "-f", "f32le", "pipe:1" });
            float[] salida = new float[1 << 20];
            int escritas = 0;
            ResultadoProceso r = Proceso.EjecutarBinario(Herramientas.Ffmpeg, a, delegate (Stream s)
            {
                byte[] buf = new byte[1 << 16];
                int sobra = 0;
                while (true)
                {
                    int n = s.Read(buf, sobra, buf.Length - sobra);
                    if (n <= 0) break;
                    n += sobra;
                    int m = n / 4;
                    if (escritas + m > salida.Length)
                    {
                        Array.Resize(ref salida, Math.Max(salida.Length * 2, escritas + m));
                    }
                    Buffer.BlockCopy(buf, 0, salida, escritas * 4, m * 4);
                    escritas += m;
                    sobra = n - m * 4;
                    if (sobra > 0) Buffer.BlockCopy(buf, m * 4, buf, 0, sobra);
                }
            }, ct);
            if (escritas == 0)
            {
                Log.Warning("[Audio] " + Path.GetFileName(ruta) + ": " + r.Cola(2));
                return null;
            }
            Array.Resize(ref salida, escritas);
            return salida;
        }

        // Lee la cabecera de un WAV que llega por tuberia (ffmpeg no sabe el
        // tamano final, asi que el de "data" no vale: se lee hasta el final).
        private static bool CabeceraWav(Stream s, out int canales, out int frecuencia)
        {
            canales = 0;
            frecuencia = 0;
            byte[] cab = Leer(s, 12);
            if (cab == null || Encoding.ASCII.GetString(cab, 0, 4) != "RIFF") return false;
            while (true)
            {
                byte[] trozo = Leer(s, 8);
                if (trozo == null) return false;
                string id = Encoding.ASCII.GetString(trozo, 0, 4);
                uint largo = BitConverter.ToUInt32(trozo, 4);
                if (id == "data")
                {
                    return canales > 0 && frecuencia > 0;
                }
                byte[] cuerpo = Leer(s, (int)largo + (int)(largo & 1));
                if (cuerpo == null) return false;
                if (id == "fmt ")
                {
                    canales = BitConverter.ToUInt16(cuerpo, 2);
                    frecuencia = (int)BitConverter.ToUInt32(cuerpo, 4);
                }
            }
        }

        private static byte[] Leer(Stream s, int n)
        {
            byte[] b = new byte[n];
            int leidos = 0;
            while (leidos < n)
            {
                int k = s.Read(b, leidos, n - leidos);
                if (k <= 0) return null;
                leidos += k;
            }
            return b;
        }

        // -------------------------------------------------------- extraer ---
        // El audio de un video, normalizado y comprimido, listo para que el
        // juego lo toque como pista. Es AudioVideo.ExtraerWav del mod con los
        // mismos numeros de volumen (ver Normalizacion), pero el resultado es
        // .opus en vez de .wav: el mod no podia comprimir sin enviar una
        // biblioteca; aqui ffmpeg ya esta, y un minuto pasa de 10 MB a 1,2.
        public static string ExtraerAudio(string video, string carpeta, CancellationToken ct)
        {
            Herramientas.Exigir("ffmpeg.exe");
            string tmp = Path.Combine(carpeta, "ccm-audio.tmp.wav");
            try
            {
                double sumaCuadrados = 0;
                int pico = 0;
                long datos = 0;
                using (FileStream f = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                {
                    for (int i = 0; i < 44; i++) f.WriteByte(0);
                    ResultadoProceso r = Proceso.EjecutarBinario(Herramientas.Ffmpeg, new[]
                    {
                        "-v", "error", "-nostdin", "-i", video, "-vn", "-map", "0:a:0",
                        "-ac", "2", "-ar", "48000", "-f", "s16le", "-c:a", "pcm_s16le", "pipe:1"
                    }, delegate (Stream s)
                    {
                        byte[] buf = new byte[1 << 16];
                        int sobra = 0;
                        while (true)
                        {
                            int n = s.Read(buf, sobra, buf.Length - sobra);
                            if (n <= 0) break;
                            n += sobra;
                            int util = n & ~1;
                            for (int i = 0; i + 1 < util; i += 2)
                            {
                                int m = (short)(buf[i] | (buf[i + 1] << 8));
                                sumaCuadrados += (double)m * m;
                                int a = m < 0 ? -m : m;
                                if (a > pico) pico = a;
                            }
                            f.Write(buf, 0, util);
                            datos += util;
                            sobra = n - util;
                            if (sobra > 0) buf[0] = buf[util];
                        }
                    }, ct);
                    if (datos <= 0)
                    {
                        Log.Warning("[Video] sin pista de audio utilizable en " + Path.GetFileName(video)
                            + ": " + r.Cola(2));
                        return null;
                    }
                    f.Seek(0, SeekOrigin.Begin);
                    Normalizacion.Cabecera(f, 2, 48000, datos);
                }
                double ganancia = Normalizacion.Ganancia(sumaCuadrados, pico, datos / 2);
                if (ganancia > 0 && Math.Abs(ganancia - 1.0) > 0.06)
                {
                    Normalizacion.Aplicar(tmp, ganancia);
                }
                Log.Msg("[Video] audio extraido de " + Path.GetFileName(video) + ": "
                    + Texto.Duracion(datos / 4.0 / 48000) + ", volumen x" + ganancia.ToString("0.00", CultureInfo.InvariantCulture)
                    + " (" + (20.0 * Math.Log10(Math.Max(0.0001, ganancia))).ToString("+0.0;-0.0", CultureInfo.InvariantCulture) + " dB)");

                // A opus; si este ffmpeg no lo tiene, a ogg; y si tampoco, se
                // queda el wav como hacia el mod.
                string[][] intentos =
                {
                    new[] { "song.opus", "libopus", "160k" },
                    new[] { "song.ogg", "libvorbis", "192k" }
                };
                foreach (string[] i in intentos)
                {
                    string destino = Path.Combine(carpeta, i[0]);
                    ResultadoProceso e = Proceso.Ejecutar(Herramientas.Ffmpeg, new[]
                    {
                        "-v", "error", "-nostdin", "-y", "-i", tmp, "-c:a", i[1], "-b:a", i[2], destino
                    }, ct);
                    if (e.Bien && File.Exists(destino) && new FileInfo(destino).Length > 0)
                    {
                        return destino;
                    }
                    try { if (File.Exists(destino)) File.Delete(destino); } catch (Exception) { }
                }
                string wav = Path.Combine(carpeta, "song.wav");
                File.Move(tmp, wav);
                return wav;
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { }
            }
        }

        // ------------------------------------------------------- encoder h264
        public class Codificador
        {
            public string Nombre;
            public string Descripcion;
            public Func<int, string[]> Opciones;      // calidad (estilo CRF) -> argumentos
        }

        public static readonly Codificador[] Codificadores =
        {
            new Codificador { Nombre = "h264_nvenc", Descripcion = "NVIDIA (NVENC)",
                Opciones = q => new[] { "-c:v", "h264_nvenc", "-preset", "p4", "-rc", "vbr", "-cq", q.ToString(), "-b:v", "0", "-pix_fmt", "yuv420p" } },
            new Codificador { Nombre = "h264_amf", Descripcion = "AMD (AMF)",
                Opciones = q => new[] { "-c:v", "h264_amf", "-quality", "balanced", "-rc", "cqp", "-qp_i", q.ToString(), "-qp_p", (q + 2).ToString(), "-pix_fmt", "nv12" } },
            new Codificador { Nombre = "h264_qsv", Descripcion = "Intel (Quick Sync)",
                Opciones = q => new[] { "-c:v", "h264_qsv", "-preset", "veryfast", "-global_quality", q.ToString(), "-pix_fmt", "nv12" } },
            new Codificador { Nombre = "libx264", Descripcion = "Procesador (x264)",
                Opciones = q => new[] { "-c:v", "libx264", "-preset", "veryfast", "-crf", q.ToString(), "-pix_fmt", "yuv420p" } },
        };

        private static Codificador detectado;
        private static readonly object candadoCod = new object();

        // El primero que funcione de verdad en esta maquina: que ffmpeg lo
        // traiga no basta, tiene que haber tarjeta y controlador. Se prueba
        // una vez por sesion, codificando un fotograma.
        public static Codificador Detectar(string preferido, CancellationToken ct)
        {
            if (!string.IsNullOrEmpty(preferido) && preferido != "auto")
            {
                foreach (Codificador c in Codificadores)
                {
                    if (c.Nombre == preferido) return c;
                }
            }
            lock (candadoCod)
            {
                if (detectado != null) return detectado;
                Herramientas.Exigir("ffmpeg.exe");
                foreach (Codificador c in Codificadores)
                {
                    List<string> a = new List<string> { "-v", "error", "-nostdin", "-f", "lavfi",
                        "-i", "nullsrc=s=1280x720:d=1", "-frames:v", "1" };
                    a.AddRange(c.Opciones(26));
                    a.AddRange(new[] { "-f", "null", "-" });
                    ResultadoProceso r = Proceso.Ejecutar(Herramientas.Ffmpeg, a, ct);
                    if (r.Bien)
                    {
                        detectado = c;
                        Log.Msg("[Video] codificador: " + c.Descripcion + " (" + c.Nombre + ")");
                        return c;
                    }
                }
                detectado = Codificadores[Codificadores.Length - 1];
                return detectado;
            }
        }

        // Lleva la linea "out_time_us=..." de -progress a una fraccion.
        public static double FraccionProgreso(string linea, double duracion)
        {
            if (duracion <= 0 || linea == null) return -1;
            if (!linea.StartsWith("out_time_us=", StringComparison.Ordinal)
                && !linea.StartsWith("out_time_ms=", StringComparison.Ordinal))
            {
                return -1;
            }
            long us;
            if (!long.TryParse(linea.Substring(linea.IndexOf('=') + 1), out us)) return -1;
            return Math.Max(0, Math.Min(1, us / 1e6 / duracion));
        }
    }

    // Los numeros de volumen del mod (AudioVideo.cs), tal cual: salen de
    // medir 70 canciones de una biblioteca real. Volumen medio -14 dB y pico
    // sin pasar de -1 dB, con un limitador suave en vez de recortar.
    public static class Normalizacion
    {
        public const double MediaObjetivo = 0.1995;      // -14 dB
        public const double PicoMaximo = 0.891;          // -1 dB
        public const double GananciaMaxima = 32.0;       // +30 dB y no mas
        public const double CodoLimitador = 0.6;

        public static double Ganancia(double sumaCuadrados, int pico, long muestras)
        {
            if (muestras <= 0 || sumaCuadrados <= 0 || pico <= 0) return 1.0;
            double media = Math.Sqrt(sumaCuadrados / muestras) / 32768.0;
            if (media <= 0.0001) return 1.0;
            double g = MediaObjetivo / media;
            if (g > GananciaMaxima) g = GananciaMaxima;
            if (g < 1.0 / GananciaMaxima) g = 1.0 / GananciaMaxima;
            return g;
        }

        public static double Limitar(double x)
        {
            double a = x < 0 ? -x : x;
            double codo = CodoLimitador * PicoMaximo;
            if (a <= codo) return x;
            double margen = PicoMaximo - codo;
            double doblado = codo + margen * Math.Tanh((a - codo) / margen);
            return x < 0 ? -doblado : doblado;
        }

        public static void Aplicar(string ruta, double ganancia)
        {
            using (FileStream f = new FileStream(ruta, FileMode.Open, FileAccess.ReadWrite))
            {
                byte[] trozo = new byte[1 << 16];
                long pos = 44;
                f.Seek(pos, SeekOrigin.Begin);
                while (true)
                {
                    int leidos = f.Read(trozo, 0, trozo.Length);
                    if (leidos <= 0) break;
                    for (int i = 0; i + 1 < leidos; i += 2)
                    {
                        int m = (short)(trozo[i] | (trozo[i + 1] << 8));
                        int v = (int)Math.Round(Limitar(m / 32768.0 * ganancia) * 32767.0);
                        if (v > 32767) v = 32767;
                        if (v < -32768) v = -32768;
                        trozo[i] = (byte)(v & 0xFF);
                        trozo[i + 1] = (byte)((v >> 8) & 0xFF);
                    }
                    f.Seek(pos, SeekOrigin.Begin);
                    f.Write(trozo, 0, leidos);
                    pos += leidos;
                    f.Seek(pos, SeekOrigin.Begin);
                }
            }
        }

        public static void Cabecera(Stream f, int canales, int frecuencia, long datos)
        {
            BinaryWriter w = new BinaryWriter(f);
            int porSegundo = frecuencia * canales * 2;
            w.Write(new[] { 'R', 'I', 'F', 'F' });
            w.Write((uint)(36 + datos));
            w.Write(new[] { 'W', 'A', 'V', 'E' });
            w.Write(new[] { 'f', 'm', 't', ' ' });
            w.Write((uint)16);
            w.Write((ushort)1);
            w.Write((ushort)canales);
            w.Write((uint)frecuencia);
            w.Write((uint)porSegundo);
            w.Write((ushort)(canales * 2));
            w.Write((ushort)16);
            w.Write(new[] { 'd', 'a', 't', 'a' });
            w.Write((uint)datos);
            w.Flush();
        }
    }
}
