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

namespace CoolChartManager.Funciones
{
    public enum ModoSincronizar { Pendientes, SinValor, Todos }

    public class FilaSync : INotifyPropertyChanged
    {
        private string nuevo = "", confianza = "", estado = "Pendiente";

        public string Artista { get; set; }
        public string Cancion { get; set; }
        public string Carpeta { get; set; }
        public string Video { get; set; }
        public string Actual { get; set; }
        public string Ruta;

        public string Nuevo { get { return nuevo; } set { nuevo = value; Cambio("Nuevo"); } }
        public string Confianza { get { return confianza; } set { confianza = value; Cambio("Confianza"); } }
        public string Estado { get { return estado; } set { estado = value; Cambio("Estado"); } }

        public event PropertyChangedEventHandler PropertyChanged;
        private void Cambio(string p) { PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p)); }
    }

    // Sincronizar el video de fondo con el audio del chart: escribir en
    // song.ini el video_start_time que hace que los dos vayan a la par.
    //
    // COMO. El script promediaba los MFCC de cada instante (una curva de
    // "volumen") y correlacionaba, con pasos de 23 ms. Aqui se usa la
    // envolvente de ATAQUES del analizador del generador (flujo espectral,
    // pasos de 11,6 ms): un golpe de bateria o una silaba son picos finos en
    // los dos audios aunque las mezclas sean distintas, y eso da un maximo
    // mucho mas nitido. La correlacion se hace con FFT sobre todo el tramo y
    // el maximo se afina por debajo del paso con una parabola.
    //
    // CONFIANZA: cuanto destaca el maximo sobre el resto de desfases
    // (desviaciones tipicas). Un video que no es la cancion, o es otra
    // version, no da ningun maximo claro; entonces no se escribe nada.
    //
    // EL SIGNO. video_start_time es cuanto se adelanta (positivo) o se
    // retrasa (negativo) el video respecto al chart. Si la musica empieza en
    // el segundo 5 del video y en el 0 del audio, hay que saltarse 5 s de
    // video: +5000. Y "delay" retrasa el audio, asi que se suma (es lo que
    // hace el generador: delay -2000 y video_start_time -2000).
    public static class Sincronizar
    {
        public const double SegundosAudio = 150;     // del audio se mira esto
        public const double IntroMaxima = 120;       // el video puede llevar hasta esto de intro
        public const double RecorteMaximo = 30;      // o empezar hasta esto mas tarde
        public const double ConfianzaMinima = 6.0;

        public static List<FilaSync> Buscar(string raiz, bool recursivo, ModoSincronizar modo, IReporte rep)
        {
            rep.Progreso(-1, "Buscando canciones con video...");
            List<string> carpetas = Biblioteca.Canciones(raiz, recursivo, rep.Cancelacion,
                d => rep.Progreso(-1, "Buscando canciones... " + Biblioteca.Relativa(raiz, d)));
            List<FilaSync> salida = new List<FilaSync>();
            int conVideo = 0;
            foreach (string c in carpetas)
            {
                if (rep.Cancelacion.IsCancellationRequested) throw new CanceladoException();
                string video = Biblioteca.VideoDeFondo(c);
                if (video == null) continue;
                conVideo++;
                Cancion s;
                try { s = Cancion.Leer(c); }
                catch (Exception) { continue; }
                int? vst = s.VideoStartTime;
                bool entra = modo == ModoSincronizar.Todos
                    || (modo == ModoSincronizar.Pendientes && vst == -1)
                    || (modo == ModoSincronizar.SinValor && (vst == null || vst == -1));
                if (!entra) continue;
                salida.Add(new FilaSync
                {
                    Ruta = c,
                    Artista = s.ArtistaLimpio,
                    Cancion = s.NombreLimpio,
                    Carpeta = Biblioteca.Relativa(raiz, c),
                    Video = Path.GetFileName(video),
                    Actual = vst.HasValue ? vst.Value.ToString(CultureInfo.InvariantCulture) : "(sin valor)"
                });
            }
            rep.Log("Canciones: " + carpetas.Count + "; con video: " + conVideo + "; por sincronizar: " + salida.Count);
            return salida;
        }

        public static string Aplicar(List<FilaSync> filas, IReporte rep)
        {
            int hechas = 0, dudosas = 0, errores = 0, terminadas = 0;
            object candado = new object();
            ParallelOptions op = new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = rep.Cancelacion };
            Parallel.ForEach(filas, op, f =>
            {
                f.Estado = "Sincronizando...";
                try
                {
                    Resultado r = Una(f.Ruta, true, rep.Cancelacion);
                    f.Nuevo = r.Escrito ? r.VideoStartTime.ToString(CultureInfo.InvariantCulture) : "";
                    f.Confianza = r.Confianza.ToString("0.0", CultureInfo.InvariantCulture);
                    f.Estado = r.Escrito ? "Sincronizado" : "Dudoso: no se escribió";
                    lock (candado) { if (r.Escrito) hechas++; else dudosas++; }
                    rep.Log((r.Escrito ? "✓ " : "? ") + f.Carpeta + ": video_start_time = " + r.VideoStartTime
                        + " ms (confianza " + f.Confianza + ")", r.Escrito ? Nivel.Info : Nivel.Aviso);
                }
                catch (CanceladoException)
                {
                    f.Estado = "Cancelado";
                    throw;
                }
                catch (Exception ex)
                {
                    lock (candado) errores++;
                    f.Estado = "Error: " + ex.Message;
                    rep.Log("Error en " + f.Carpeta + ": " + ex.Message, Nivel.Error);
                }
                lock (candado)
                {
                    terminadas++;
                    rep.Progreso((double)terminadas / filas.Count, "Sincronizadas " + terminadas + " de " + filas.Count);
                }
            });
            string msg = hechas + " video(s) sincronizado(s)"
                + (dudosas > 0 ? "; " + dudosas + " sin un resultado claro (probablemente el video es otra versión; no se tocaron)" : "")
                + (errores > 0 ? "; " + errores + " con error (ver registro)" : "") + ".";
            if (errores > 0 && hechas == 0 && dudosas == 0) throw new IOException(msg);
            return msg;
        }

        public class Resultado
        {
            public int VideoStartTime;
            public double Desfase;      // segundos: video - audio
            public double Confianza;
            public bool Escrito;
        }

        // Sincroniza una carpeta. Con escribir, deja el resultado en song.ini
        // si la confianza alcanza.
        public static Resultado Una(string carpeta, bool escribir, CancellationToken ct)
        {
            string video = Biblioteca.VideoDeFondo(carpeta);
            if (video == null) throw new IOException("no hay archivo de video llamado 'video'");
            List<string> pistas = Biblioteca.Pistas(carpeta);
            if (pistas.Count == 0) throw new IOException("no hay audio en la carpeta");

            int fr = AnalisisAudio.Frecuencia;
            // la mezcla de todas las pistas, como suena en el juego
            float[] audio = null;
            foreach (string p in pistas)
            {
                float[] x = Medios.LeerMono(p, fr, SegundosAudio, ct);
                if (x == null) continue;
                if (audio == null) audio = x;
                else
                {
                    if (x.Length > audio.Length) { float[] t = audio; audio = x; x = t; }
                    for (int i = 0; i < x.Length; i++) audio[i] += x[i];
                }
            }
            if (audio == null) throw new IOException("no se pudo leer el audio de la cancion");
            float[] deVideo = Medios.LeerMono(video, fr, SegundosAudio + IntroMaxima, ct);
            if (deVideo == null) throw new IOException("el video no tiene audio (¿se comprimió sin audio?)");
            if (Pico(deVideo) < 0.001f) throw new IOException("el audio del video está en silencio");
            if (Pico(audio) < 0.001f) throw new IOException("el audio de la canción está en silencio");

            float[] ea = Tipificar(AnalisisAudio.Envolvente(audio));
            float[] ev = Tipificar(AnalisisAudio.Envolvente(deVideo));
            if (ea.Length < 100 || ev.Length < 100) throw new IOException("audio demasiado corto para sincronizar");

            double paso = (double)AnalisisAudio.Salto / fr;
            int minLag = -(int)(RecorteMaximo / paso);
            int maxLag = (int)(IntroMaxima / paso);
            double[] c = Correlacion(ea, ev, minLag, maxLag);

            int mejor = 0;
            for (int i = 1; i < c.Length; i++) if (c[i] > c[mejor]) mejor = i;
            // confianza: el maximo frente al resto, lejos de el
            double media = 0, n = 0;
            for (int i = 0; i < c.Length; i++)
            {
                if (Math.Abs(i - mejor) < 20) continue;
                media += c[i]; n++;
            }
            media /= Math.Max(1, n);
            double var = 0;
            for (int i = 0; i < c.Length; i++)
            {
                if (Math.Abs(i - mejor) < 20) continue;
                var += (c[i] - media) * (c[i] - media);
            }
            double desv = Math.Sqrt(var / Math.Max(1, n));
            double confianza = desv > 0 ? (c[mejor] - media) / desv : 0;

            double fino = mejor;
            if (mejor > 0 && mejor < c.Length - 1)
            {
                double y0 = c[mejor - 1], y1 = c[mejor], y2 = c[mejor + 1];
                double abajo = y0 - 2 * y1 + y2;
                if (Math.Abs(abajo) > 1e-12)
                {
                    double ajuste = 0.5 * (y0 - y2) / abajo;
                    if (ajuste > -1 && ajuste < 1) fino += ajuste;
                }
            }
            double lag = fino + minLag;
            Resultado r = new Resultado();
            r.Desfase = lag * paso;
            r.Confianza = confianza;

            SongIni ini = null;
            string rutaIni = Path.Combine(carpeta, "song.ini");
            int delay = 0;
            if (File.Exists(rutaIni))
            {
                ini = SongIni.Cargar(rutaIni);
                delay = ini.Entero("delay") ?? 0;
            }
            r.VideoStartTime = (int)Math.Round(r.Desfase * 1000) + delay;
            // -1 es la marca de "pendiente": un resultado de -1 de verdad se
            // queda en 0 para no volver a la lista
            if (r.VideoStartTime == -1) r.VideoStartTime = 0;
            if (escribir && confianza >= ConfianzaMinima)
            {
                if (ini == null) ini = SongIni.Nuevo(rutaIni);
                ini.Poner("video_start_time", r.VideoStartTime);
                ini.Guardar();
                r.Escrito = true;
            }
            return r;
        }

        private static float Pico(float[] x)
        {
            float m = 0;
            for (int i = 0; i < x.Length; i++) { float a = Math.Abs(x[i]); if (a > m) m = a; }
            return m;
        }

        // Media 0 y desviacion 1: asi la escala de cada audio no pesa.
        private static float[] Tipificar(float[] x)
        {
            if (x.Length == 0) return x;
            double m = 0;
            for (int i = 0; i < x.Length; i++) m += x[i];
            m /= x.Length;
            double v = 0;
            for (int i = 0; i < x.Length; i++) v += (x[i] - m) * (x[i] - m);
            double d = Math.Sqrt(v / x.Length);
            if (d <= 0) d = 1;
            float[] s = new float[x.Length];
            for (int i = 0; i < x.Length; i++) s[i] = (float)((x[i] - m) / d);
            return s;
        }

        // c[k] = media de a[n] * v[n + lag] con lag = minLag + k, contando
        // solo donde se solapan.
        private static double[] Correlacion(float[] a, float[] v, int minLag, int maxLag)
        {
            int n = 1;
            while (n < a.Length + v.Length + Math.Abs(minLag) + 1) n <<= 1;
            double[] ar = new double[n], ai = new double[n];
            double[] vr = new double[n], vi = new double[n];
            for (int i = 0; i < a.Length; i++) ar[i] = a[i];
            for (int i = 0; i < v.Length; i++) vr[i] = v[i];
            Fft(ar, ai, false);
            Fft(vr, vi, false);
            // V * conj(A): en el indice L queda sum a[n] v[n+L]
            for (int i = 0; i < n; i++)
            {
                double re = vr[i] * ar[i] + vi[i] * ai[i];
                double im = vi[i] * ar[i] - vr[i] * ai[i];
                vr[i] = re;
                vi[i] = im;
            }
            Fft(vr, vi, true);
            double[] c = new double[maxLag - minLag + 1];
            for (int k = 0; k < c.Length; k++)
            {
                int lag = minLag + k;
                int idx = lag >= 0 ? lag : n + lag;
                // cuantas muestras se solapan con ese desfase
                int desde = Math.Max(0, -lag);
                int hasta = Math.Min(a.Length, v.Length - lag);
                int solape = hasta - desde;
                c[k] = solape > a.Length / 4 ? vr[idx] / n / solape : double.NegativeInfinity;
            }
            double min = c.Where(x => !double.IsNegativeInfinity(x)).DefaultIfEmpty(0).Min();
            for (int k = 0; k < c.Length; k++) if (double.IsNegativeInfinity(c[k])) c[k] = min;
            return c;
        }

        private static void Fft(double[] re, double[] im, bool inversa)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j)
                {
                    double t = re[i]; re[i] = re[j]; re[j] = t;
                    t = im[i]; im[i] = im[j]; im[j] = t;
                }
            }
            for (int largo = 2; largo <= n; largo <<= 1)
            {
                double ang = 2 * Math.PI / largo * (inversa ? 1 : -1);
                double wr = Math.Cos(ang), wi = Math.Sin(ang);
                for (int i = 0; i < n; i += largo)
                {
                    double cr = 1, ci = 0;
                    for (int k = 0; k < largo / 2; k++)
                    {
                        int a = i + k, b = i + k + largo / 2;
                        double xr = re[b] * cr - im[b] * ci;
                        double xi = re[b] * ci + im[b] * cr;
                        re[b] = re[a] - xr; im[b] = im[a] - xi;
                        re[a] += xr; im[a] += xi;
                        double t = cr * wr - ci * wi;
                        ci = cr * wi + ci * wr;
                        cr = t;
                    }
                }
            }
        }
    }
}
