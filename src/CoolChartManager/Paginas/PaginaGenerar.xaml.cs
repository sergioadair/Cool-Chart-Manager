using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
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
                RevisarVideos();
                txtResumenArch.Text = "The folder changed: search again.";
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
            btnAlbumYt.IsEnabled = !ocupado && PendientesSel(tablaYt).Count > 0;
            btnAlbumArch.IsEnabled = !ocupado && PendientesSel(tablaArch).Count > 0;
            tablaArch.IsReadOnly = ocupado;
            btnLimpiar.IsEnabled = !ocupado && cola.Any(f => f.Hecho);
            btnGenerarYt.IsEnabled = !ocupado && cola.Any(f => !f.Hecho);
            opcionesArch.IsEnabled = !ocupado;
            btnBuscarArch.IsEnabled = !ocupado;
            btnGenerarArch.IsEnabled = !ocupado && filasArch != null && filasArch.Any(f => !f.Hecho);
            RevisarVideos();
        }

        // ------------------------------------- videos de lo ya generado ----
        private List<FilaConVideo> ConVideo(bool yt)
        {
            IEnumerable<FilaConVideo> l = yt ? cola : (IEnumerable<FilaConVideo>)filasArch ?? new FilaConVideo[0];
            return l.Where(f => f.TieneVideo).ToList();
        }

        // La barra y la columna para descartar solo salen cuando hay algun
        // chart generado con su video.
        private void RevisarVideos()
        {
            RevisarVideos(ConVideo(true), barraVideosYt, colVideoYt, txtVideosYt, btnMarcarYt, btnDescartarYt);
            RevisarVideos(ConVideo(false), barraVideosArch, colVideoArch, txtVideosArch, btnMarcarArch, btnDescartarArch);
        }

        private void RevisarVideos(List<FilaConVideo> l, Border barra, DataGridColumn columna, TextBlock texto,
                                   Button marcar, Button descartar)
        {
            Visibility v = l.Count > 0 && !tarea.Ocupado ? Visibility.Visible : Visibility.Collapsed;
            barra.Visibility = v;
            columna.Visibility = v;
            int n = l.Count(f => f.Descartar);
            texto.Text = "Don't want some of these videos? Mark them in the table to discard them. "
                + n + " of " + l.Count + " marked.";
            marcar.Content = n == l.Count ? "Unmark all" : "Mark all";
            descartar.IsEnabled = n > 0;
        }

        private void MarcaVideo_Click(object sender, RoutedEventArgs e)
        {
            RevisarVideos();
        }

        private void MarcarTodos_Click(object sender, RoutedEventArgs e)
        {
            List<FilaConVideo> l = ConVideo(sender == btnMarcarYt);
            bool marcar = l.Any(f => !f.Descartar);
            foreach (FilaConVideo f in l) f.Descartar = marcar;
            RevisarVideos();
        }

        private void VerVideo_Click(object sender, RoutedEventArgs e)
        {
            FilaConVideo f = (sender as FrameworkElement)?.DataContext as FilaConVideo;
            if (f == null || f.Video == null) return;
            try
            {
                System.Diagnostics.Process.Start(f.Video);
            }
            catch (Exception ex)
            {
                MessageBox.Show(Window.GetWindow(this), "Could not open the video:\n" + ex.Message, "Generate charts",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void Descartar_Click(object sender, RoutedEventArgs e)
        {
            List<FilaConVideo> l = ConVideo(sender == btnDescartarYt).Where(f => f.Descartar).ToList();
            if (l.Count == 0 || tarea.Ocupado) return;
            if (MessageBox.Show(Window.GetWindow(this), "Discard " + l.Count + " video(s)? They go to the Recycle Bin and a video.txt is left "
                    + "in each folder, so \"Download videos\" skips those songs.\n\nThe charts and their audio stay.",
                    "Generate charts", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            await tarea.Ejecutar("Discarding videos", rep => GenerarCharts.DescartarVideos(l, rep));
            RevisarVideos();
        }

        private void ResumenYt()
        {
            int pend = cola.Count(f => !f.Hecho);
            txtResumenYt.Text = cola.Count == 0 ? "Add YouTube links with their \"Artist - Song\" name."
                : pend + " to generate" + (cola.Count > pend ? " · " + (cola.Count - pend) + " done" : "");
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
                MessageBox.Show(Window.GetWindow(this), "Type or paste a YouTube link.", "Generate charts",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                txtUrl.Focus();
                return;
            }
            if (!GenerarCharts.AnioValido(txtAnio.Text.Trim()))
            {
                AvisarAnio();
                txtAnio.Focus();
                return;
            }
            if (!destino.Valida()) return;
            if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) url = "https://" + url;
            FilaYouTube f = Nueva(url, txtNombre.Text.Trim());
            f.Album = txtAlbum.Text;
            f.Anio = txtAnio.Text;
            f.Portada = portada.Ruta;
            cola.Add(f);
            txtUrl.Clear();
            txtNombre.Clear();
            txtAlbum.Clear();
            txtAnio.Clear();
            portada.Ruta = null;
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
            await tarea.Ejecutar("Reading titles", rep =>
            {
                Herramientas.Exigir("yt-dlp.exe");
                for (int i = 0; i < sin.Count; i++)
                {
                    if (rep.Cancelacion.IsCancellationRequested) throw new CanceladoException();
                    FilaYouTube f = sin[i];
                    rep.Progreso((double)i / sin.Count, "Reading title " + (i + 1) + " of " + sin.Count);
                    f.Estado = "Reading title...";
                    try
                    {
                        VideoYouTube v = YouTube.Info(f.Url, rep.Cancelacion);
                        f.Nombre = Texto.NombreArchivo(Texto.TituloACancion(v.Titulo, v.Canal));
                        f.Estado = "Pending (check the name)";
                        rep.Log("\"" + v.Titulo + "\" [" + v.Canal + "] → " + f.Nombre);
                    }
                    catch (CanceladoException) { f.Estado = "Pending"; throw; }
                    catch (Exception ex)
                    {
                        f.Estado = "No name: type it";
                        rep.Log("Could not read the title of " + f.Url + ": " + ex.Message, Nivel.Aviso);
                    }
                }
                return null;
            }, false);
            Guardar();
        }

        private async void Pegar_Click(object sender, RoutedEventArgs e)
        {
            if (!destino.Valida()) return;
            string texto = DialogoTexto.Pedir(Window.GetWindow(this), "Paste list",
                "One song per line: the link and, optionally, the \"Artist - Song\" name (before or after the link, "
                + "separated by a space, tab, | or ;). After the name you can add the album and the year, separated by |:\n"
                + "link | Artist - Song | Album | 1999\nSongs without a name take it from the video title.",
                Clipboard.ContainsText() && GenerarCharts.ReUrl.IsMatch(Clipboard.GetText()) ? Clipboard.GetText() : "");
            if (texto == null) return;
            int n = 0;
            foreach (string linea in texto.Split('\n'))
            {
                string url, nombre, album, anio;
                if (!GenerarCharts.LeerLinea(linea, out url, out nombre, out album, out anio)) continue;
                FilaYouTube f = Nueva(url, nombre);
                f.Album = album;
                f.Anio = anio;
                cola.Add(f);
                n++;
            }
            Guardar();
            if (n == 0)
            {
                MessageBox.Show(Window.GetWindow(this), "No links found in the text.", "Paste list",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            tarea.Log(n + " song(s) added to the list.");
            await CompletarNombres();
        }

        // ---------------------------------------------------------- tabla ----
        private void TablaYt_Seleccion(object sender, SelectionChangedEventArgs e)
        {
            Bloquear(tarea.Ocupado);
        }

        private void TablaArch_Seleccion(object sender, SelectionChangedEventArgs e)
        {
            Bloquear(tarea.Ocupado);
        }

        // Lo ya generado no se cambia desde aqui: para eso esta Explorer.
        private void Tabla_BeginningEdit(object sender, DataGridBeginningEditEventArgs e)
        {
            FilaConVideo f = e.Row.Item as FilaConVideo;
            if (f != null && f.Hecho) e.Cancel = true;
        }

        private static List<FilaConVideo> PendientesSel(DataGrid tabla)
        {
            return tabla.SelectedItems.OfType<FilaConVideo>().Where(f => !f.Hecho).ToList();
        }

        private void Album_Click(object sender, RoutedEventArgs e)
        {
            DataGrid tabla = sender == btnAlbumYt ? tablaYt : tablaArch;
            tabla.CommitEdit(DataGridEditingUnit.Row, true);
            List<FilaConVideo> sel = PendientesSel(tabla);
            if (sel.Count == 0 || tarea.Ocupado) return;
            if (new VentanaAlbum(sel) { Owner = Window.GetWindow(this) }.ShowDialog() == true) Guardar();
        }

        private void PortadaFila_Click(object sender, RoutedEventArgs e)
        {
            FilaConVideo f = (sender as FrameworkElement)?.DataContext as FilaConVideo;
            if (f == null || f.Hecho || tarea.Ocupado) return;
            string r = SelectorPortada.Pedir(Window.GetWindow(this));
            if (r == null) return;
            f.Portada = r;
            Guardar();
        }

        private void AvisarAnio()
        {
            MessageBox.Show(Window.GetWindow(this), "The year must have four digits, like 1999. Leave it empty if you don't know it.",
                "Generate charts", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // Antes de generar: año y portada de cada fila. Mejor ahora que
        // despues de bajar diez videos.
        private bool AlbumValido(IEnumerable<FilaConVideo> filas)
        {
            FilaConVideo mal = filas.FirstOrDefault(f => !GenerarCharts.AnioValido(f.Anio));
            if (mal != null)
            {
                MessageBox.Show(Window.GetWindow(this), "The year of \"" + mal.Etiqueta + "\" must have four digits, like 1999. Leave it empty if you don't know it.",
                    "Generate charts", MessageBoxButton.OK, MessageBoxImage.Information);
                return false;
            }
            mal = filas.FirstOrDefault(f => f.Portada.Length > 0 && !File.Exists(f.Portada));
            if (mal != null)
            {
                MessageBox.Show(Window.GetWindow(this), "The cover of \"" + mal.Etiqueta + "\" no longer exists:\n" + mal.Portada,
                    "Generate charts", MessageBoxButton.OK, MessageBoxImage.Information);
                return false;
            }
            return true;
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
                MessageBox.Show(Window.GetWindow(this), "Select the rows in the table to apply the destination and resolution to.",
                    "Generate charts", MessageBoxButton.OK, MessageBoxImage.Information);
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
            // lo marcado para descartar todavia esta pendiente de algo
            foreach (FilaYouTube f in cola.Where(x => x.Hecho && !x.Descartar).ToList()) cola.Remove(f);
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
                MessageBox.Show(Window.GetWindow(this), sinNombre.Count + " row(s) have no \"Artist - Song\" name. Type it in the table.",
                    "Generate charts", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (!AlbumValido(pend)) return;
            // dos filas que irian a la misma carpeta
            var repetidas = pend.GroupBy(f => Path.Combine(f.Destino, Texto.NombreArchivo(f.Nombre)).ToLowerInvariant())
                .Where(g => g.Count() > 1).Select(g => g.First().Nombre).ToList();
            if (repetidas.Count > 0)
            {
                MessageBox.Show(Window.GetWindow(this), "These songs appear twice with the same destination:\n\n"
                    + string.Join("\n", repetidas), "Generate charts", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (pend.Count == 0) return;
            List<FilaYouTube> copia = cola.ToList();
            await tarea.Ejecutar("Generating charts", rep => GenerarCharts.DesdeYouTube(copia, rep));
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
            bool ok = await tarea.Ejecutar("Looking for audio and video files", rep => { r = GenerarCharts.Buscar(raiz, rep); return null; });
            if (!ok) return;
            filasArch = r;
            tablaArch.ItemsSource = filasArch;
            txtResumenArch.Text = filasArch.Count == 0
                ? "No audio or video files without a chart in that folder."
                : filasArch.Count + " song(s) to generate. Check the artist and song. Album, year and cover are optional.";
            Bloquear(false);
        }

        private async void GenerarArch_Click(object sender, RoutedEventArgs e)
        {
            if (filasArch == null) return;
            int n = filasArch.Count(f => !f.Hecho);
            if (n == 0) return;
            tablaArch.CommitEdit(DataGridEditingUnit.Row, true);
            if (!AlbumValido(filasArch.Where(f => !f.Hecho))) return;
            if (MessageBox.Show(Window.GetWindow(this), "This will generate " + n + " chart(s). Loose files will be moved into their own folder."
                    + "\n\nContinue?", "Generate charts", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            List<FilaGenerar> copia = filasArch;
            await tarea.Ejecutar("Generating charts", rep => GenerarCharts.DesdeArchivos(copia, rep));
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
            Button ok = new Button { Content = "Add", IsDefault = false, Style = (Style)Application.Current.FindResource("BotonPrimario") };
            Button cancelar = new Button { Content = "Cancel", IsCancel = true, Margin = new Thickness(8, 0, 0, 0) };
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
