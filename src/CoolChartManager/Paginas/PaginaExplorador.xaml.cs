using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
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
    public partial class PaginaExplorador : UserControl
    {
        private List<FichaChart> todas;
        private List<FichaChart> vistas;
        private readonly DispatcherTimer espera;
        private bool cargando = true;

        public PaginaExplorador()
        {
            InitializeComponent();
            chkRecursivo.IsChecked = Ajustes.Bool("explorador_recursivo", true);
            cmbInstrumento.ItemsSource = InstrumentoExplorador.Todos;
            cmbInstrumento.SelectedIndex = 0;
            cmbVideo.SelectedIndex = 0;
            if (Ajustes.Bool("explorador_avanzada", false)) MostrarAvanzada(true);
            espera = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            espera.Tick += delegate { espera.Stop(); Aplicar(); };
            tarea.OcupadoCambio += delegate { Bloquear(); };
            carpeta.RutaCambiada += delegate
            {
                if (todas == null) return;
                todas = null;
                vistas = null;
                tabla.ItemsSource = null;
                txtResumen.Text = "The folder changed: click Load songs.";
                Bloquear();
            };
            cargando = false;
        }

        private void Recursivo_Click(object sender, RoutedEventArgs e)
        {
            Ajustes.Poner("explorador_recursivo", chkRecursivo.IsChecked == true);
        }

        private void Avanzada_Click(object sender, RoutedEventArgs e)
        {
            bool ver = avanzada.Visibility != Visibility.Visible;
            MostrarAvanzada(ver);
            Ajustes.Poner("explorador_avanzada", ver);
            Aplicar();
        }

        private void MostrarAvanzada(bool ver)
        {
            avanzada.Visibility = ver ? Visibility.Visible : Visibility.Collapsed;
            btnAvanzada.Content = ver ? "Advanced search ▴" : "Advanced search ▾";
        }

        private void Limpiar_Click(object sender, RoutedEventArgs e)
        {
            cargando = true;
            foreach (TextBox t in new[] { txtArtista, txtCancion, txtAlbum, txtCharter, txtAnioDesde, txtAnioHasta,
                                          txtGlobalDesde, txtGlobalHasta, txtIntDesde, txtIntHasta })
            {
                t.Text = "";
            }
            foreach (CheckBox c in new[] { chkFacil, chkMedio, chkDificil, chkExperto }) c.IsChecked = false;
            cmbVideo.SelectedIndex = 0;
            cmbInstrumento.SelectedIndex = 0;
            cargando = false;
            Aplicar();
        }

        private void Bloquear()
        {
            bool ocupado = tarea.Ocupado;
            opciones.IsEnabled = !ocupado;
            int sel = Seleccion().Count;
            btnEditar.IsEnabled = !ocupado && sel > 0;
            btnVideo.IsEnabled = !ocupado && Seleccion().Any(f => f.Video != null);
            btnMover.IsEnabled = !ocupado && sel > 0;
            btnEliminar.IsEnabled = !ocupado && sel > 0;
        }

        // Lo seleccionado que sigue existiendo (lo borrado se queda en la
        // tabla con su estado hasta la siguiente busqueda).
        private List<FichaChart> Seleccion()
        {
            return tabla.SelectedItems.OfType<FichaChart>().Where(f => f.Estado != "Deleted").ToList();
        }

        // -------------------------------------------------------------- cargar
        private async void Analizar_Click(object sender, RoutedEventArgs e)
        {
            if (!carpeta.Valida()) return;
            string raiz = carpeta.Ruta;
            bool rec = chkRecursivo.IsChecked == true;
            List<FichaChart> r = null;
            bool ok = await tarea.Ejecutar("Loading songs", rep => { r = Explorador.Cargar(raiz, rec, rep); return null; }, false);
            if (!ok) return;
            todas = r;
            tarea.LimpiarAviso();
            tarea.OcultarRegistro();
            Aplicar();
            txtBuscar.Focus();
        }

        // ------------------------------------------------------------- filtrar
        private void Filtro_Changed(object sender, RoutedEventArgs e)
        {
            if (cargando) return;
            if (sender == txtBuscar) hintBuscar.Visibility = txtBuscar.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            espera.Stop();
            espera.Start();
        }

        private void Buscar_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                espera.Stop();
                if (todas == null && !tarea.Ocupado) Analizar_Click(sender, e);
                else Aplicar();
            }
            else if (e.Key == Key.Down && tabla.Items.Count > 0)
            {
                tabla.SelectedIndex = 0;
                tabla.Focus();
                e.Handled = true;
            }
        }

        private FiltroExplorador Filtro()
        {
            bool av = avanzada.Visibility == Visibility.Visible;
            FiltroExplorador f = new FiltroExplorador { General = txtBuscar.Text };
            InstrumentoExplorador ins = cmbInstrumento.SelectedItem as InstrumentoExplorador ?? InstrumentoExplorador.Todos[0];
            f.Instrumento = ins;
            if (!av) return f;
            f.Artista = txtArtista.Text;
            f.Cancion = txtCancion.Text;
            f.Album = txtAlbum.Text;
            f.Charter = txtCharter.Text;
            f.AnioDesde = Numero(txtAnioDesde);
            f.AnioHasta = Numero(txtAnioHasta);
            f.GlobalDesde = Numero(txtGlobalDesde);
            f.GlobalHasta = Numero(txtGlobalHasta);
            f.IntensidadDesde = Numero(txtIntDesde);
            f.IntensidadHasta = Numero(txtIntHasta);
            f.Niveles = (chkFacil.IsChecked == true ? 1 : 0) | (chkMedio.IsChecked == true ? 2 : 0)
                | (chkDificil.IsChecked == true ? 4 : 0) | (chkExperto.IsChecked == true ? 8 : 0);
            f.Video = Math.Max(0, cmbVideo.SelectedIndex);
            return f;
        }

        private static int? Numero(TextBox t)
        {
            int n;
            return int.TryParse(t.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : (int?)null;
        }

        private void Aplicar()
        {
            FiltroExplorador fl = Filtro();
            string ins = fl.Instrumento.EsCualquiera ? "" : " · Int. and Levels: " + fl.Instrumento.Nombre;
            if (todas == null)
            {
                Bloquear();
                return;
            }
            List<FichaChart> antes = tabla.SelectedItems.OfType<FichaChart>().ToList();
            vistas = Explorador.Filtrar(todas.Where(f => f.Estado != "Deleted"), fl);
            tabla.ItemsSource = vistas;
            foreach (FichaChart f in antes)
            {
                if (vistas.Contains(f)) tabla.SelectedItems.Add(f);
            }
            int conVideo = vistas.Count(f => f.Video != null);
            int vivas = todas.Count(f => f.Estado != "Deleted");
            txtResumen.Text = (vistas.Count == vivas ? Texto.Miles(vivas) + " songs"
                    : Texto.Miles(vistas.Count) + " of " + Texto.Miles(vivas) + " songs")
                + " · " + Texto.Miles(conVideo) + " with video" + ins;
            if (vistas.Count > 0 && !string.IsNullOrWhiteSpace(fl.General)) tabla.ScrollIntoView(vistas[0]);
            Bloquear();
        }

        // ------------------------------------------------------------- tabla
        private void Tabla_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            Bloquear();
            int n = tabla.SelectedItems.Count;
            if (vistas != null && n > 1)
            {
                string t = txtResumen.Text;
                int i = t.IndexOf(" · selected", StringComparison.Ordinal);
                if (i >= 0) t = t.Substring(0, i);
                txtResumen.Text = t + " · selected: " + n;
            }
            else if (vistas != null)
            {
                string t = txtResumen.Text;
                int i = t.IndexOf(" · selected", StringComparison.Ordinal);
                if (i >= 0) txtResumen.Text = t.Substring(0, i);
            }
        }

        private void Tabla_DobleClic(object sender, MouseButtonEventArgs e)
        {
            if (!(e.OriginalSource is DependencyObject d) || ItemsControl.ContainerFromElement(tabla, d) == null) return;
            AbrirCarpeta_Click(sender, e);
        }

        private void Tabla_KeyDown(object sender, KeyEventArgs e)
        {
            if (tarea.Ocupado) return;
            if (e.Key == Key.Delete && btnEliminar.IsEnabled)
            {
                Eliminar_Click(sender, e);
                e.Handled = true;
            }
            else if (e.Key == Key.F2 && btnEditar.IsEnabled)
            {
                Editar_Click(sender, e);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                AbrirCarpeta_Click(sender, e);
                e.Handled = true;
            }
        }

        private void AbrirCarpeta_Click(object sender, RoutedEventArgs e)
        {
            FichaChart f = tabla.SelectedItem as FichaChart;
            if (f == null || !Directory.Exists(f.Ruta)) return;
            try { Process.Start("explorer.exe", "\"" + f.Ruta + "\""); } catch (Exception) { }
        }

        // ------------------------------------------------------------ acciones
        private async void Editar_Click(object sender, RoutedEventArgs e)
        {
            List<FichaChart> sel = Seleccion();
            if (sel.Count == 0 || tarea.Ocupado) return;
            VentanaEditar v = new VentanaEditar(sel) { Owner = Window.GetWindow(this) };
            if (v.ShowDialog() != true || v.Resultado == null) return;
            EdicionChart ed = v.Resultado;
            if (sel.Count > 1)
            {
                List<string> que = new List<string>();
                if (ed.Artista != null) que.Add("artist = " + ed.Artista);
                if (ed.Cancion != null) que.Add("song = " + ed.Cancion);
                if (ed.Album != null) que.Add("album = " + ed.Album);
                if (ed.Anio != null) que.Add("year = " + ed.Anio);
                if (ed.Portada != null) que.Add("cover = " + Path.GetFileName(ed.Portada) + " (the current ones go to the Recycle Bin)");
                if (ed.CarpetaDesdeNombre) que.Add("folder = \"Artist - Song\"");
                if (MessageBox.Show(Window.GetWindow(this), "This will change " + sel.Count + " songs:\n\n"
                        + string.Join("\n", que) + "\n\nContinue?", "Explorer", MessageBoxButton.YesNo,
                        MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            }
            if (await tarea.Ejecutar("Saving changes", rep => Explorador.Editar(sel, ed, rep), sel.Count > 1) && sel.All(f => f.Estado != "Error")) tarea.OcultarRegistro();
            foreach (FichaChart f in sel) f.Refrescar();
            Aplicar();
        }

        private async void BorrarVideo_Click(object sender, RoutedEventArgs e)
        {
            List<FichaChart> sel = Seleccion().Where(f => f.Video != null).ToList();
            if (sel.Count == 0 || tarea.Ocupado) return;
            MessageBoxResult r = MessageBox.Show(Window.GetWindow(this),
                "Delete the background video of " + sel.Count + " song(s)? It goes to the Recycle Bin.\n\n"
                + "Yes: delete it and leave a video.txt, so \"Download videos\" won't download another one.\n"
                + "No: just delete it (a new one can be downloaded later).",
                "Explorer", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
            if (r == MessageBoxResult.Cancel) return;
            bool bloquear = r == MessageBoxResult.Yes;
            if (await tarea.Ejecutar("Deleting videos", rep => Explorador.BorrarVideo(sel, bloquear, rep), false) && sel.All(f => f.Estado != "Error")) tarea.OcultarRegistro();
            Aplicar();
        }

        private async void Mover_Click(object sender, RoutedEventArgs e)
        {
            List<FichaChart> sel = Seleccion();
            if (sel.Count == 0 || tarea.Ocupado) return;
            string inicial = Ajustes.Texto("explorador_mover", "");
            if (!Directory.Exists(inicial)) inicial = carpeta.Ruta;
            string destino = DialogoCarpeta.Elegir(Window.GetWindow(this), inicial);
            if (destino == null) return;
            Ajustes.Poner("explorador_mover", destino);
            if (MessageBox.Show(Window.GetWindow(this), "Move " + sel.Count + " song folder(s) to:\n" + destino + "\n\nContinue?",
                    "Explorer", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            if (await tarea.Ejecutar("Moving songs", rep => Explorador.Mover(sel, destino, rep), false) && sel.All(f => f.Estado != "Error")) tarea.OcultarRegistro();
            Aplicar();
        }

        private async void Eliminar_Click(object sender, RoutedEventArgs e)
        {
            List<FichaChart> sel = Seleccion();
            if (sel.Count == 0 || tarea.Ocupado) return;
            string lista = string.Join("\n", sel.Take(8).Select(f => "• " + f.C.Titulo))
                + (sel.Count > 8 ? "\n... and " + (sel.Count - 8) + " more" : "");
            if (MessageBox.Show(Window.GetWindow(this), "Delete " + sel.Count + " whole song folder(s)? They go to the Recycle Bin.\n\n"
                    + lista, "Explorer", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            if (await tarea.Ejecutar("Deleting songs", rep => Explorador.Eliminar(sel, rep), false) && sel.All(f => f.Estado != "Error")) tarea.OcultarRegistro();
            Aplicar();
        }
    }
}
