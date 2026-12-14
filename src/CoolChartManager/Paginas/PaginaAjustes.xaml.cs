using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using CoolChartManager.Core;

namespace CoolChartManager.Paginas
{
    public partial class PaginaAjustes : UserControl
    {
        private static readonly string[] Programas = { "ffmpeg.exe", "ffprobe.exe", "yt-dlp.exe", "deno.exe" };
        private bool cargando = true;

        public PaginaAjustes()
        {
            InitializeComponent();
            cmbCodificador.Items.Add(new ComboBoxItem { Content = "Automático (probar el mejor)", Tag = "auto" });
            foreach (Medios.Codificador c in Medios.Codificadores)
            {
                cmbCodificador.Items.Add(new ComboBoxItem { Content = c.Descripcion, Tag = c.Nombre });
            }
            string elegido = Ajustes.Texto("codificador", "auto");
            cmbCodificador.SelectedIndex = 0;
            for (int i = 0; i < cmbCodificador.Items.Count; i++)
            {
                if ((string)((ComboBoxItem)cmbCodificador.Items[i]).Tag == elegido) cmbCodificador.SelectedIndex = i;
            }
            txtCodificador.Text = elegido == "auto" ? "Se prueba la tarjeta gráfica al comprimir; si no hay, x264 (procesador)." : "";
            txtNps.Text = Ajustes.Decimal("difficulty_reference_nps", 14.0).ToString(CultureInfo.InvariantCulture);
            cargando = false;
            tarea.OcupadoCambio += delegate { contenido.IsEnabled = !tarea.Ocupado; };
            Loaded += delegate { Comprobar(); TextoCache(); };
        }

        // ----------------------------------------------------- herramientas --
        private async void Comprobar()
        {
            gridHerramientas.Children.Clear();
            gridHerramientas.RowDefinitions.Clear();
            Dictionary<string, TextBlock> estados = new Dictionary<string, TextBlock>();
            for (int i = 0; i < Programas.Length; i++)
            {
                gridHerramientas.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                TextBlock n = new TextBlock { Text = Programas[i].Replace(".exe", ""), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 4) };
                TextBlock e = new TextBlock { Text = "comprobando...", Foreground = (System.Windows.Media.Brush)FindResource("TextoSuave"),
                    TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 0, 4) };
                Grid.SetRow(n, i);
                Grid.SetRow(e, i);
                Grid.SetColumn(e, 1);
                gridHerramientas.Children.Add(n);
                gridHerramientas.Children.Add(e);
                estados[Programas[i]] = e;
            }
            bool faltaAlguno = false;
            foreach (string p in Programas)
            {
                string exe = p;
                string ruta = await Task.Run(() => Herramientas.Buscar(exe));
                string version = ruta == null ? null : await Task.Run(() => Herramientas.Version(exe));
                TextBlock e = estados[p];
                if (ruta == null)
                {
                    bool opcional = p == "deno.exe";
                    if (!opcional) faltaAlguno = true;
                    e.Text = opcional ? "No está (opcional)" : "No encontrado";
                    e.Foreground = (System.Windows.Media.Brush)FindResource(opcional ? "TextoSuave" : "Peligro");
                }
                else
                {
                    e.Text = "✓ " + Version(p, version) + "   ·   " + ruta;
                    e.ToolTip = ruta + "\n" + version;
                    e.Foreground = (System.Windows.Media.Brush)FindResource("Texto");
                }
            }
            btnDescargar.IsEnabled = faltaAlguno;
            btnDeno.Visibility = Herramientas.Deno == null ? Visibility.Visible : Visibility.Collapsed;
            (Window.GetWindow(this) as MainWindow)?.RevisarHerramientas();
        }

        // "ffmpeg version N-1234-g... Copyright" -> "N-1234-g..."
        private static string Version(string exe, string linea)
        {
            if (string.IsNullOrEmpty(linea)) return "?";
            string[] p = linea.Split(' ');
            if (p.Length >= 3 && p[1] == "version") return p[2];
            if (exe == "deno.exe" && p.Length >= 2) return p[1];
            return linea;
        }

        private void Comprobar_Click(object sender, RoutedEventArgs e) { Comprobar(); }

        private async void Descargar_Click(object sender, RoutedEventArgs e)
        {
            bool ffmpeg = Herramientas.Ffmpeg == null || Herramientas.Ffprobe == null;
            bool yt = Herramientas.YtDlp == null;
            await tarea.Ejecutar("Descargando herramientas", rep =>
            {
                if (yt) Herramientas.DescargarYtDlp(rep);
                if (ffmpeg) Herramientas.DescargarFfmpeg(rep);
                return "Listo: los programas están en " + Herramientas.CarpetaTools;
            });
            Comprobar();
        }

        private async void Actualizar_Click(object sender, RoutedEventArgs e)
        {
            await tarea.Ejecutar("Actualizando yt-dlp", rep => { Herramientas.ActualizarYtDlp(rep); return null; });
            Comprobar();
        }

        private async void Deno_Click(object sender, RoutedEventArgs e)
        {
            await tarea.Ejecutar("Descargando deno", rep => { Herramientas.DescargarDeno(rep); return null; });
            Comprobar();
        }

        private void AbrirTools_Click(object sender, RoutedEventArgs e)
        {
            Directory.CreateDirectory(Herramientas.CarpetaTools);
            Abrir(Herramientas.CarpetaTools);
        }

        // ---------------------------------------------------------- general --
        private void Codificador_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (cargando) return;
            string n = (string)((ComboBoxItem)cmbCodificador.SelectedItem).Tag;
            Ajustes.Poner("codificador", n);
            txtCodificador.Text = n == "auto" ? "Se prueba la tarjeta gráfica al comprimir; si no hay, x264 (procesador)."
                : n == "libx264" ? "Más lento, funciona en cualquier equipo." : "Si falla, se usa x264 automáticamente.";
        }

        private void Nps_LostFocus(object sender, RoutedEventArgs e)
        {
            double v;
            if (double.TryParse(txtNps.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= 4 && v <= 40)
            {
                Ajustes.Poner("difficulty_reference_nps", v);
            }
            txtNps.Text = Ajustes.Decimal("difficulty_reference_nps", 14.0).ToString(CultureInfo.InvariantCulture);
        }

        // ------------------------------------------------------------ cache --
        private void TextoCache()
        {
            int n = CacheVistas.Cuantas;
            txtCache.Text = n + " canciones con sus vistas guardadas. \"Ordenar por vistas\" solo consulta YouTube para las que no están aquí "
                + "(o si marcas \"Volver a consultar YouTube\").";
        }

        private void Importar_Click(object sender, RoutedEventArgs e)
        {
            Microsoft.Win32.OpenFileDialog d = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Importar caché de vistas",
                Filter = "Caché de vistas (*.json)|*.json|Todos los archivos|*.*",
                FileName = "youtube_cache.json"
            };
            if (d.ShowDialog(Window.GetWindow(this)) != true) return;
            try
            {
                int nuevas = CacheVistas.Importar(d.FileName);
                TextoCache();
                MessageBox.Show(Window.GetWindow(this), nuevas + " canciones nuevas añadidas a la caché.", "Importar caché",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(Window.GetWindow(this), "No se pudo importar: " + ex.Message, "Importar caché",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Vaciar_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(Window.GetWindow(this), "Se borrarán las " + CacheVistas.Cuantas + " vistas guardadas y habrá que volver a "
                    + "consultar YouTube para cada canción.\n\n¿Vaciar la caché?", "Caché de vistas", MessageBoxButton.YesNo,
                    MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            CacheVistas.Vaciar();
            TextoCache();
        }

        // --------------------------------------------------------- carpetas --
        private void AbrirLogs_Click(object sender, RoutedEventArgs e)
        {
            string d = Path.Combine(Herramientas.CarpetaDatos, "logs");
            Directory.CreateDirectory(d);
            Abrir(d);
        }

        private void AbrirDatos_Click(object sender, RoutedEventArgs e) { Abrir(Herramientas.CarpetaDatos); }

        private static void Abrir(string carpeta)
        {
            try { Process.Start("explorer.exe", "\"" + carpeta + "\""); } catch (Exception) { }
        }
    }
}
