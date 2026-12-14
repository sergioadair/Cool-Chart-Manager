using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using CoolChartManager.Core;
using CoolChartManager.Funciones;

namespace CoolChartManager.Paginas
{
    public partial class PaginaGenerar : UserControl
    {
        private readonly ObservableCollection<FilaYouTube> cola = new ObservableCollection<FilaYouTube>();
        private List<FilaGenerar> filasArch;
        private bool cargando = true;

        private static readonly Regex ReUrl = new Regex(@"(https?://|www\.|youtu\.be/|youtube\.com/|music\.youtube\.com/)\S+",
            RegexOptions.IgnoreCase);

        public PaginaGenerar()
        {
            InitializeComponent();
            foreach (int r in GenerarCharts.Resoluciones) cmbResolucion.Items.Add(r);
            colResolucion.ItemsSource = GenerarCharts.Resoluciones;
            int i = Array.IndexOf(GenerarCharts.Resoluciones, Ajustes.Entero("generar_resolucion", 720));
            cmbResolucion.SelectedIndex = i < 0 ? 2 : i;
            pestanas.SelectedIndex = Math.Max(0, Math.Min(1, Ajustes.Entero("generar_pestana", 0)));
            pestanas.SelectionChanged += delegate (object s, SelectionChangedEventArgs e)
            {
                if (e.Source == pestanas) Ajustes.Poner("generar_pestana", pestanas.SelectedIndex);
            };
            foreach (FilaYouTube f in GenerarCharts.CargarCola()) cola.Add(f);
            tablaYt.ItemsSource = cola;
            cola.CollectionChanged += delegate { ResumenYt(); };
            cargando = false;
            ResumenYt();
            tarea.OcupadoCambio += delegate { Bloquear(tarea.Ocupado); };
            carpetaArch.RutaCambiada += delegate
            {
                if (filasArch == null) return;
                filasArch = null;
                tablaArch.ItemsSource = null;
                btnGenerarArch.IsEnabled = false;
                txtResumenArch.Text = "La carpeta cambió: vuelve a buscar.";
            };
            Bloquear(false);
        }

        private int ResolucionPorDefecto
        {
            get { return GenerarCharts.Resoluciones[Math.Max(0, cmbResolucion.SelectedIndex)]; }
        }

        private void Bloquear(bool ocupado)
        {
            opcionesYt.IsEnabled = !ocupado;
            tablaYt.IsReadOnly = ocupado;
            btnPegar.IsEnabled = !ocupado;
            btnQuitar.IsEnabled = !ocupado && tablaYt.SelectedItems.Count > 0;
            btnLimpiar.IsEnabled = !ocupado && cola.Any(f => f.Hecho);
            btnGenerarYt.IsEnabled = !ocupado && cola.Any(f => !f.Hecho);
            opcionesArch.IsEnabled = !ocupado;
            btnBuscarArch.IsEnabled = !ocupado;
            btnGenerarArch.IsEnabled = !ocupado && filasArch != null && filasArch.Any(f => !f.Hecho);
        }

        private void ResumenYt()
        {
            int pend = cola.Count(f => !f.Hecho);
            txtResumenYt.Text = cola.Count == 0 ? "Añade links de YouTube con su nombre \"Artista - Canción\"."
                : pend + " por generar" + (cola.Count > pend ? " · " + (cola.Count - pend) + " terminadas" : "");
            if (!cargando) Bloquear(tarea.Ocupado);
        }

        private void Guardar()
        {
            GenerarCharts.GuardarCola(cola);
        }

        // ---------------------------------------------------------- añadir --
        private void Entrada_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) Anadir_Click(sender, e);
        }

        private async void Anadir_Click(object sender, RoutedEventArgs e)
        {
            string url = txtUrl.Text.Trim();
            if (!YouTube.EsUrl(url))
            {
                MessageBox.Show(Window.GetWindow(this), "Escribe o pega un link de YouTube.", "Generar charts",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                txtUrl.Focus();
                return;
            }
            if (!destino.Valida()) return;
            if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) url = "https://" + url;
            FilaYouTube f = Nueva(url, txtNombre.Text.Trim());
            cola.Add(f);
            txtUrl.Clear();
            txtNombre.Clear();
            txtUrl.Focus();
            Guardar();
            if (f.Nombre.Length == 0) await CompletarNombres();
        }

        private FilaYouTube Nueva(string url, string nombre)
        {
            return new FilaYouTube
            {
                Url = url,
                Nombre = nombre,
                Destino = destino.Ruta,
                Resolucion = ResolucionPorDefecto
            };
        }

        // Las filas sin nombre lo toman del titulo del video.
        private async System.Threading.Tasks.Task CompletarNombres()
        {
            List<FilaYouTube> sin = cola.Where(x => !x.Hecho && x.Nombre.Trim().Length == 0).ToList();
            if (sin.Count == 0) return;
            await tarea.Ejecutar("Leyendo títulos", rep =>
            {
                Herramientas.Exigir("yt-dlp.exe");
                for (int i = 0; i < sin.Count; i++)
                {
                    if (rep.Cancelacion.IsCancellationRequested) throw new CanceladoException();
                    FilaYouTube f = sin[i];
                    rep.Progreso((double)i / sin.Count, "Leyendo título " + (i + 1) + " de " + sin.Count);
                    f.Estado = "Leyendo título...";
                    try
                    {
                        VideoYouTube v = YouTube.Info(f.Url, rep.Cancelacion);
                        f.Nombre = Texto.NombreArchivo(Texto.TituloACancion(v.Titulo, v.Canal));
                        f.Estado = "Pendiente (revisa el nombre)";
                        rep.Log("\"" + v.Titulo + "\" [" + v.Canal + "] → " + f.Nombre);
                    }
                    catch (CanceladoException) { f.Estado = "Pendiente"; throw; }
                    catch (Exception ex)
                    {
                        f.Estado = "Sin nombre: escríbelo";
                        rep.Log("No se pudo leer el título de " + f.Url + ": " + ex.Message, Nivel.Aviso);
                    }
                }
                return null;
            }, false);
            Guardar();
        }

        private async void Pegar_Click(object sender, RoutedEventArgs e)
        {
            if (!destino.Valida()) return;
            string texto = DialogoTexto.Pedir(Window.GetWindow(this), "Pegar lista",
                "Una canción por línea: el link y, si quieres, el nombre \"Artista - Canción\" (antes o después del link, "
                + "separado por espacio, tabulador, | o ;). Las que no tengan nombre lo tomarán del título del video.",
                Clipboard.ContainsText() && ReUrl.IsMatch(Clipboard.GetText()) ? Clipboard.GetText() : "");
            if (texto == null) return;
            int n = 0;
            foreach (string linea in texto.Split('\n'))
            {
                Match m = ReUrl.Match(linea);
                if (!m.Success) continue;
                string url = m.Value.TrimEnd('|', ';', ',');
                string nombre = (linea.Substring(0, m.Index) + " " + linea.Substring(m.Index + m.Length))
                    .Trim().Trim('\t', '|', ';', ',', ' ', '\r').Trim();
                if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) url = "https://" + url;
                cola.Add(Nueva(url, nombre));
                n++;
            }
            Guardar();
            if (n == 0)
            {
                MessageBox.Show(Window.GetWindow(this), "No encontré ningún link en el texto.", "Pegar lista",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            tarea.Log(n + " canción(es) añadidas a la lista.");
            await CompletarNombres();
        }

        // ---------------------------------------------------------- tabla ----
        private void TablaYt_Seleccion(object sender, SelectionChangedEventArgs e)
        {
            Bloquear(tarea.Ocupado);
        }

        private void TablaYt_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            // el valor llega a la fila despues de este evento
            Dispatcher.BeginInvoke(new Action(Guardar), DispatcherPriority.Background);
        }

        private void DestinoFila_Click(object sender, RoutedEventArgs e)
        {
            FilaYouTube f = (sender as FrameworkElement)?.DataContext as FilaYouTube;
            if (f == null || tarea.Ocupado) return;
            string r = DialogoCarpeta.Elegir(Window.GetWindow(this), Directory.Exists(f.Destino) ? f.Destino : destino.Ruta);
            if (r == null) return;
            f.Destino = r;
            Guardar();
        }

        private void Resolucion_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (cargando) return;
            Ajustes.Poner("generar_resolucion", ResolucionPorDefecto);
        }

        private void AplicarSel_Click(object sender, RoutedEventArgs e)
        {
            List<FilaYouTube> sel = tablaYt.SelectedItems.OfType<FilaYouTube>().ToList();
            if (sel.Count == 0)
            {
                MessageBox.Show(Window.GetWindow(this), "Selecciona en la tabla las filas a las que aplicar el destino y la resolución.",
                    "Generar charts", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (!destino.Valida()) return;
            foreach (FilaYouTube f in sel)
            {
                f.Destino = destino.Ruta;
                f.Resolucion = ResolucionPorDefecto;
            }
            Guardar();
        }

        private void Quitar_Click(object sender, RoutedEventArgs e)
        {
            foreach (FilaYouTube f in tablaYt.SelectedItems.OfType<FilaYouTube>().ToList()) cola.Remove(f);
            Guardar();
        }

        private void Limpiar_Click(object sender, RoutedEventArgs e)
        {
            foreach (FilaYouTube f in cola.Where(x => x.Hecho).ToList()) cola.Remove(f);
            Guardar();
        }

        private async void GenerarYt_Click(object sender, RoutedEventArgs e)
        {
            tablaYt.CommitEdit(DataGridEditingUnit.Row, true);
            Guardar();
            await CompletarNombres();
            List<FilaYouTube> pend = cola.Where(f => !f.Hecho).ToList();
            List<FilaYouTube> sinNombre = pend.Where(f => Texto.NombreArchivo(f.Nombre).Length == 0).ToList();
            if (sinNombre.Count > 0)
            {
                MessageBox.Show(Window.GetWindow(this), sinNombre.Count + " fila(s) no tienen nombre \"Artista - Canción\". Escríbelo en la tabla.",
                    "Generar charts", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            // dos filas que irian a la misma carpeta
            var repetidas = pend.GroupBy(f => Path.Combine(f.Destino, Texto.NombreArchivo(f.Nombre)).ToLowerInvariant())
                .Where(g => g.Count() > 1).Select(g => g.First().Nombre).ToList();
            if (repetidas.Count > 0)
            {
                MessageBox.Show(Window.GetWindow(this), "Estas canciones están dos veces con el mismo destino:\n\n"
                    + string.Join("\n", repetidas), "Generar charts", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (pend.Count == 0) return;
            List<FilaYouTube> copia = cola.ToList();
            await tarea.Ejecutar("Generando charts", rep => GenerarCharts.DesdeYouTube(copia, rep));
            Guardar();
            ResumenYt();
        }

        // -------------------------------------------------------- archivos --
        private async void BuscarArch_Click(object sender, RoutedEventArgs e)
        {
            if (!carpetaArch.Valida()) return;
            string raiz = carpetaArch.Ruta;
            List<FilaGenerar> r = null;
            filasArch = null;
            tablaArch.ItemsSource = null;
            bool ok = await tarea.Ejecutar("Buscando audios y videos", rep => { r = GenerarCharts.Buscar(raiz, rep); return null; });
            if (!ok) return;
            filasArch = r;
            tablaArch.ItemsSource = filasArch;
            txtResumenArch.Text = filasArch.Count == 0
                ? "No hay audios ni videos sin chart en esa carpeta."
                : filasArch.Count + " canción(es) por generar. Revisa que artista y canción salgan bien del nombre del archivo.";
            Bloquear(false);
        }

        private async void GenerarArch_Click(object sender, RoutedEventArgs e)
        {
            if (filasArch == null) return;
            int n = filasArch.Count(f => !f.Hecho);
            if (n == 0) return;
            if (MessageBox.Show(Window.GetWindow(this), "Se generarán " + n + " chart(s). Los archivos sueltos se moverán a su propia carpeta."
                    + "\n\n¿Continuar?", "Generar charts", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            List<FilaGenerar> copia = filasArch;
            await tarea.Ejecutar("Generando charts", rep => GenerarCharts.DesdeArchivos(copia, rep));
            Bloquear(tarea.Ocupado);
        }
    }

    // Ventana sencilla con un cuadro de texto de varias lineas.
    public static class DialogoTexto
    {
        public static string Pedir(Window duena, string titulo, string explicacion, string inicial)
        {
            Window w = new Window
            {
                Title = titulo,
                Owner = duena,
                Width = 720,
                Height = 440,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ResizeMode = ResizeMode.CanResizeWithGrip,
                ShowInTaskbar = false,
                Background = (System.Windows.Media.Brush)Application.Current.FindResource("Fondo")
            };
            Grid g = new Grid { Margin = new Thickness(16) };
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            TextBlock t = new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
            TextBox caja = new TextBox
            {
                Text = inicial ?? "",
                AcceptsReturn = true,
                AcceptsTab = true,
                TextWrapping = TextWrapping.NoWrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalContentAlignment = VerticalAlignment.Top,
                FontFamily = new System.Windows.Media.FontFamily("Consolas")
            };
            Grid.SetRow(caja, 1);
            StackPanel botones = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            Button ok = new Button { Content = "Añadir", IsDefault = false, Style = (Style)Application.Current.FindResource("BotonPrimario") };
            Button cancelar = new Button { Content = "Cancelar", IsCancel = true, Margin = new Thickness(8, 0, 0, 0) };
            ok.Click += delegate { w.DialogResult = true; };
            botones.Children.Add(ok);
            botones.Children.Add(cancelar);
            Grid.SetRow(botones, 2);
            g.Children.Add(t);
            g.Children.Add(caja);
            g.Children.Add(botones);
            w.Content = g;
            w.Loaded += delegate { caja.Focus(); caja.CaretIndex = caja.Text.Length; };
            return w.ShowDialog() == true ? caja.Text : null;
        }
    }
}
