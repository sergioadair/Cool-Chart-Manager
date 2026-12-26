using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.VisualBasic.FileIO;

namespace CoolChartManager.Core
{
    // La portada del album: el archivo "album" de la carpeta de la cancion.
    //
    // El juego busca album.png, album.jpg y album.jpeg, en ese orden, y usa
    // el primero que encuentra. Por eso al poner una se retiran las otras: un
    // album.jpg nuevo al lado de un album.png viejo no se veria nunca.
    public static class Portada
    {
        private static readonly string[] Nombres = { "album.png", "album.jpg", "album.jpeg" };

        // Lado mayor. Las de la biblioteca rondan los 500; mas grande solo
        // tarda mas en cargar al pasar por la lista de canciones.
        private const int LadoMaximo = 1024;

        public const string Filtro = "Images|*.png;*.jpg;*.jpeg;*.jfif;*.webp;*.avif;*.bmp;*.gif;*.tif;*.tiff|All files|*.*";

        // La que ensena el juego, o null.
        public static string Actual(string carpeta)
        {
            return Existentes(carpeta).FirstOrDefault();
        }

        private static List<string> Existentes(string carpeta)
        {
            try
            {
                return Directory.GetFiles(carpeta, "album.*")
                    .Where(f => Orden(f) >= 0).OrderBy(Orden).ToList();
            }
            catch (Exception)
            {
                return new List<string>();
            }
        }

        private static int Orden(string f)
        {
            return Array.IndexOf(Nombres, Path.GetFileName(f).ToLowerInvariant());
        }

        // Una imagen lista para escribir como album.png o album.jpg.
        public class Imagen
        {
            internal byte[] Datos;
            internal string Extension;
        }

        // Lee la imagen elegida. Un PNG o JPG normal se copia tal cual; lo
        // demas (otro formato, enorme, girada por el movil, CMYK) se convierte
        // a algo que el juego abra. Lanza si no es una imagen.
        public static Imagen Preparar(string ruta, CancellationToken ct)
        {
            byte[] datos, original = File.Exists(ruta) ? File.ReadAllBytes(ruta) : new byte[0];
            BitmapFrame f = Abrir(ruta, out datos, ct);
            bool png = EsPng(original), jpg = EsJpg(datos);
            Rotation giro = jpg ? Giro(f) : Rotation.Rotate0;
            int lado = Math.Max(f.PixelWidth, f.PixelHeight);
            if ((png || jpg) && lado <= LadoMaximo && giro == Rotation.Rotate0 && f.Format != PixelFormats.Cmyk32)
            {
                return new Imagen { Datos = datos, Extension = png ? ".png" : ".jpg" };
            }
            BitmapSource b = Decodificar(datos, f, Math.Min(lado, LadoMaximo), giro);
            // PNG solo si ya lo era o tiene transparencia: una foto pesa mucho
            bool aJpg = jpg || (!EsPng(original) && !Transparente(b));
            BitmapEncoder enc = aJpg ? new JpegBitmapEncoder { QualityLevel = 92 } : (BitmapEncoder)new PngBitmapEncoder();
            if (f.Format == PixelFormats.Cmyk32) b = new FormatConvertedBitmap(b, PixelFormats.Bgr24, null, 0);
            enc.Frames.Add(BitmapFrame.Create(b));
            using (MemoryStream m = new MemoryStream())
            {
                enc.Save(m);
                return new Imagen { Datos = m.ToArray(), Extension = aJpg ? ".jpg" : ".png" };
            }
        }

        // Para ensenarla en la interfaz. Lanza si no es una imagen.
        public static ImageSource Miniatura(string ruta, int lado)
        {
            byte[] datos;
            BitmapFrame f = Abrir(ruta, out datos, CancellationToken.None);
            return Decodificar(datos, f, Math.Min(lado, Math.Max(f.PixelWidth, f.PixelHeight)), EsJpg(datos) ? Giro(f) : Rotation.Rotate0);
        }

        // Escribe la portada. La anterior va a la papelera.
        public static void Poner(string carpeta, Imagen img)
        {
            string destino = Path.Combine(carpeta, "album" + img.Extension);
            List<string> viejas = Existentes(carpeta);
            if (viejas.Count == 1 && viejas[0].Equals(destino, StringComparison.OrdinalIgnoreCase)
                && File.ReadAllBytes(viejas[0]).SequenceEqual(img.Datos)) return;
            // primero la nueva, entera, con otro nombre: si algo falla, la
            // cancion no se queda sin portada
            string tmp = Path.Combine(carpeta, "album-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp");
            try
            {
                File.WriteAllBytes(tmp, img.Datos);
                foreach (string v in viejas)
                {
                    File.SetAttributes(v, FileAttributes.Normal);
                    FileSystem.DeleteFile(v, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                    if (File.Exists(v)) throw new IOException("could not replace " + Path.GetFileName(v));
                }
                File.Move(tmp, destino);
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        // ------------------------------------------------------------ leer --
        private static BitmapFrame Abrir(string ruta, out byte[] datos, CancellationToken ct)
        {
            if (!File.Exists(ruta)) throw new FileNotFoundException("the cover image does not exist: " + ruta);
            datos = File.ReadAllBytes(ruta);
            try
            {
                return Marco(datos);
            }
            catch (Exception)
            {
                // WebP, AVIF...: Windows no siempre los abre, ffmpeg si
                byte[] png = ConFfmpeg(ruta, ct);
                if (png == null) throw new IOException(Path.GetFileName(ruta) + " is not an image that can be read");
                datos = png;
                return Marco(datos);
            }
        }

        private static BitmapFrame Marco(byte[] datos)
        {
            using (MemoryStream m = new MemoryStream(datos))
            {
                BitmapFrame f = BitmapDecoder.Create(m, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile,
                    BitmapCacheOption.OnLoad).Frames[0];
                f.Freeze();
                return f;
            }
        }

        private static BitmapSource Decodificar(byte[] datos, BitmapFrame f, int lado, Rotation giro)
        {
            using (MemoryStream m = new MemoryStream(datos))
            {
                BitmapImage b = new BitmapImage();
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                if (f.PixelWidth >= f.PixelHeight) b.DecodePixelWidth = lado;
                else b.DecodePixelHeight = lado;
                b.Rotation = giro;
                b.StreamSource = m;
                b.EndInit();
                b.Freeze();
                return b;
            }
        }

        private static byte[] ConFfmpeg(string ruta, CancellationToken ct)
        {
            if (Herramientas.Ffmpeg == null) return null;
            string tmp = Path.Combine(Herramientas.CarpetaDatos, "cover-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".png");
            try
            {
                ResultadoProceso r = Proceso.Ejecutar(Herramientas.Ffmpeg, new[]
                {
                    "-v", "error", "-nostdin", "-y", "-i", ruta, "-an", "-frames:v", "1", tmp
                }, ct);
                return r.Bien && File.Exists(tmp) ? File.ReadAllBytes(tmp) : null;
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        private static bool Transparente(BitmapSource b)
        {
            FormatConvertedBitmap c = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
            byte[] px = new byte[c.PixelWidth * c.PixelHeight * 4];
            c.CopyPixels(px, c.PixelWidth * 4, 0);
            for (int i = 3; i < px.Length; i += 4) if (px[i] != 255) return true;
            return false;
        }

        private static bool EsPng(byte[] d)
        {
            return d.Length > 8 && d[0] == 0x89 && d[1] == 0x50 && d[2] == 0x4E && d[3] == 0x47;
        }

        private static bool EsJpg(byte[] d)
        {
            return d.Length > 3 && d[0] == 0xFF && d[1] == 0xD8 && d[2] == 0xFF;
        }

        // Las fotos del movil se guardan de lado, con el giro apuntado en EXIF.
        private static Rotation Giro(BitmapFrame f)
        {
            try
            {
                BitmapMetadata m = f.Metadata as BitmapMetadata;
                object o = m == null ? null : m.GetQuery("/app1/ifd/{ushort=274}");
                int n = o == null ? 1 : Convert.ToInt32(o);
                return n == 3 ? Rotation.Rotate180 : n == 6 ? Rotation.Rotate90 : n == 8 ? Rotation.Rotate270 : Rotation.Rotate0;
            }
            catch (Exception)
            {
                return Rotation.Rotate0;
            }
        }
    }
}
