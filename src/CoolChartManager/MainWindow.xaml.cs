using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using CoolChartManager.Core;
using CoolChartManager.Paginas;

namespace CoolChartManager
{
    public partial class MainWindow : Window
    {
        public class ItemNav
        {
            public string Icono { get; set; }
            public string Nombre { get; set; }
            public Func<UserControl> Crear;
            public UserControl Pagina;
        }

        private readonly List<ItemNav> items = new List<ItemNav>();

        public MainWindow()
        {
            InitializeComponent();
            items.Add(new ItemNav { Icono = "", Nombre = "Explorer", Crear = () => new PaginaExplorador() });
            items.Add(new ItemNav { Icono = "", Nombre = "Sort songs", Crear = () => new PaginaOrdenar() });
            items.Add(new ItemNav { Icono = "", Nombre = "Generate charts", Crear = () => new PaginaGenerar() });
            items.Add(new ItemNav { Icono = "", Nombre = "Download videos", Crear = () => new PaginaDescargar() });
            items.Add(new ItemNav { Icono = "", Nombre = "Sync audio and video", Crear = () => new PaginaSincronizar() });
            items.Add(new ItemNav { Icono = "", Nombre = "Compress videos", Crear = () => new PaginaComprimir() });
            items.Add(new ItemNav { Icono = "", Nombre = "Rename videos", Crear = () => new PaginaRenombrar() });
            items.Add(new ItemNav { Icono = "", Nombre = "Duplicate songs", Crear = () => new PaginaDuplicados() });
            items.Add(new ItemNav { Icono = "", Nombre = "Delete desktop.ini", Crear = () => new PaginaDesktopIni() });
            items.Add(new ItemNav { Icono = "", Nombre = "Install Cool Mod", Crear = () => new PaginaCoolMod() });
            items.Add(new ItemNav { Icono = "", Nombre = "Settings", Crear = () => new PaginaAjustes() });
            nav.ItemsSource = items;
            Version v = Assembly.GetExecutingAssembly().GetName().Version;
            txtVersion.Text = "v" + v.Major + "." + v.Minor + "." + v.Build;
            nav.SelectedIndex = Math.Max(0, Math.Min(items.Count - 1, Ajustes.Entero("pagina", 0)));
            Loaded += delegate { RevisarHerramientas(); };
        }

        private void Nav_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ItemNav it = nav.SelectedItem as ItemNav;
            if (it == null) return;
            // Las paginas se crean una vez y se conservan: una tarea larga
            // sigue corriendo (y su registro sigue ahi) aunque se cambie de
            // herramienta.
            if (it.Pagina == null) it.Pagina = it.Crear();
            contenido.Content = it.Pagina;
            Ajustes.Poner("pagina", nav.SelectedIndex);
        }

        public void RevisarHerramientas()
        {
            List<string> faltan = new List<string>();
            foreach (string e in new[] { "ffmpeg.exe", "ffprobe.exe", "yt-dlp.exe" })
            {
                if (Herramientas.Buscar(e) == null) faltan.Add(e.Replace(".exe", ""));
            }
            if (faltan.Count == 0)
            {
                avisoHerramientas.Visibility = Visibility.Collapsed;
                return;
            }
            txtAvisoHerramientas.Text = "Missing external programs: " + string.Join(", ", faltan)
                + ". Without them, the video, YouTube and chart generation tools won't work.";
            avisoHerramientas.Visibility = Visibility.Visible;
        }

        private void IrAjustes_Click(object sender, RoutedEventArgs e)
        {
            nav.SelectedIndex = items.Count - 1;
        }

        // Solo para revisar el diseño (CoolChartManager.exe --captura <carpeta>):
        // dibuja cada pagina a un PNG sin enseñar la ventana.
        public async System.Threading.Tasks.Task Capturar(string carpeta)
        {
            int antes = nav.SelectedIndex;
            for (int i = 0; i < items.Count; i++)
            {
                nav.SelectedIndex = i;
                for (int k = 0; k < 8; k++)
                {
                    await Dispatcher.InvokeAsync(delegate { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    await System.Threading.Tasks.Task.Delay(i == items.Count - 1 ? 400 : 60);
                }
                string demo = Environment.GetEnvironmentVariable("CCM_DEMO");
                UserControl pag = items[i].Pagina;
                if (!string.IsNullOrEmpty(demo) && pag != null)
                {
                    Type tp = pag.GetType();
                    BindingFlags bf = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                    SelectorCarpeta sel = (tp.GetField("carpeta", bf) ?? tp.GetField("carpetaArch", bf))?.GetValue(pag) as SelectorCarpeta;
                    MethodInfo m = tp.GetMethod("Analizar_Click", bf) ?? tp.GetMethod("Buscar_Click", bf) ?? tp.GetMethod("BuscarArch_Click", bf);
                    if (sel != null && m != null)
                    {
                        if (tp.GetField("pestanas", bf)?.GetValue(pag) is TabControl tc) tc.SelectedIndex = 1;
                        sel.Ruta = demo;
                        m.Invoke(pag, new object[] { this, new RoutedEventArgs() });
                        PanelTarea t = (PanelTarea)pag.FindName("tarea");
                        await System.Threading.Tasks.Task.Delay(200);
                        while (t.Ocupado) await System.Threading.Tasks.Task.Delay(100);
                        await System.Threading.Tasks.Task.Delay(300);
                        await System.Threading.Tasks.Task.Delay(300);
                    }
                }
                UpdateLayout();
                FrameworkElement raiz = (FrameworkElement)Content;
                System.Windows.Media.Imaging.RenderTargetBitmap bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(
                    (int)raiz.ActualWidth, (int)raiz.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                bmp.Render(raiz);
                System.Windows.Media.Imaging.PngBitmapEncoder png = new System.Windows.Media.Imaging.PngBitmapEncoder();
                png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                using (System.IO.FileStream f = System.IO.File.Create(System.IO.Path.Combine(carpeta, i + ".png"))) png.Save(f);
            }
            nav.SelectedIndex = antes;
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            foreach (ItemNav it in items)
            {
                PanelTarea t = it.Pagina == null ? null : it.Pagina.FindName("tarea") as PanelTarea;
                if (t != null && t.Ocupado)
                {
                    MessageBoxResult r = MessageBox.Show(this, "A task is running (" + it.Nombre
                        + "). Closing now will cancel it.\n\nClose anyway?", "Cool Chart Manager",
                        MessageBoxButton.YesNo, MessageBoxImage.Warning);
                    if (r != MessageBoxResult.Yes)
                    {
                        e.Cancel = true;
                        return;
                    }
                    break;
                }
            }
            foreach (ItemNav it in items)
            {
                PanelTarea t = it.Pagina == null ? null : it.Pagina.FindName("tarea") as PanelTarea;
                if (t != null) t.Cancelar();
            }
            base.OnClosing(e);
        }
    }
}
