using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CoolChartManager.Core;
using CoolChartManager.Funciones;

namespace CoolChartManager.Paginas
{
    public partial class PaginaOrdenar : UserControl
    {
        private List<FilaOrden> filas;
        private bool cargando = true;

        public PaginaOrdenar()
        {
            InitializeComponent();
            cmbCriterio.SelectedIndex = Ajustes.Entero("ordenar_criterio", 2);
            cmbDireccion.SelectedIndex = Ajustes.Entero("ordenar_direccion", 0);
            chkRecursivo.IsChecked = Ajustes.Bool("ordenar_recursivo", false);
            chkPorCarpeta.IsChecked = Ajustes.Bool("ordenar_por_carpeta", false);
            cargando = false;
            Etiquetas();
            tarea.OcupadoCambio += delegate { Bloquear(tarea.Ocupado); };
            carpeta.RutaCambiada += delegate { Invalidar(); };
        }

        private CriterioOrden Criterio { get { return (CriterioOrden)cmbCriterio.SelectedIndex; } }

        private void Etiquetas()
        {
            CriterioOrden c = Criterio;
            switch (c)
            {
                case CriterioOrden.Anio:
                    dirAsc.Content = "Oldest first"; dirDesc.Content = "Newest first"; break;
                case CriterioOrden.FechaCreacion:
                    dirAsc.Content = "Oldest first"; dirDesc.Content = "Newest first"; break;
                case CriterioOrden.Vistas:
                    dirAsc.Content = "Fewest views first"; dirDesc.Content = "Most views first"; break;
                default:
                    dirAsc.Content = "A to Z"; dirDesc.Content = "Z to A"; break;
            }
            bool vistas = c == CriterioOrden.Vistas;
            chkRefrescar.Visibility = vistas ? Visibility.Visible : Visibility.Collapsed;
            txtAyudaVistas.Visibility = vistas ? Visibility.Visible : Visibility.Collapsed;
            colValor.Header = c == CriterioOrden.Anio ? "Year" : c == CriterioOrden.FechaCreacion ? "Created"
                : c == CriterioOrden.Vistas ? "Views" : "Sort key";
            chkPorCarpeta.IsEnabled = chkRecursivo.IsChecked == true;
        }

        private void Criterio_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (cargando) return;
            // lo natural: las mas vistas arriba; el resto, de menor a mayor
            cmbDireccion.SelectedIndex = Criterio == CriterioOrden.Vistas ? 1 : 0;
            Etiquetas();
            Guardar();
            Invalidar();
        }

        private void Opcion_Changed(object sender, RoutedEventArgs e)
        {
            if (cargando) return;
            Etiquetas();
            Guardar();
            Invalidar();
        }

        private void Guardar()
        {
            Ajustes.Poner("ordenar_criterio", cmbCriterio.SelectedIndex);
            Ajustes.Poner("ordenar_direccion", cmbDireccion.SelectedIndex);
            Ajustes.Poner("ordenar_recursivo", chkRecursivo.IsChecked == true);
            Ajustes.Poner("ordenar_por_carpeta", chkPorCarpeta.IsChecked == true);
        }

        private void Invalidar()
        {
            if (filas == null) return;
            txtResumen.Tag = null;
            btnAplicar.IsEnabled = false;
            txtResumen.Text = "The options changed: analyze again to see the new order.";
        }

        private void Bloquear(bool ocupado)
        {
            opciones.IsEnabled = !ocupado;
            btnAnalizar.IsEnabled = !ocupado;
            btnAplicar.IsEnabled = !ocupado && filas != null && filas.Count > 0 && txtResumen.Tag as string == "listo";
        }

        private async void Analizar_Click(object sender, RoutedEventArgs e)
        {
            if (!carpeta.Valida()) return;
            string raiz = carpeta.Ruta;
            bool rec = chkRecursivo.IsChecked == true;
            bool porCarpeta = rec && chkPorCarpeta.IsChecked == true;
            CriterioOrden c = Criterio;
            bool desc = cmbDireccion.SelectedIndex == 1;
            bool refrescar = chkRefrescar.IsChecked == true;
            List<FilaOrden> resultado = null;
            txtResumen.Tag = null;
            bool ok = await tarea.Ejecutar("Analyzing", rep =>
            {
                resultado = Ordenar.Analizar(raiz, rec, porCarpeta, c, desc, refrescar, rep);
                return null;
            });
            if (!ok) return;
            filas = resultado;
            Mostrar();
            if (filas.Count == 0)
            {
                txtResumen.Text = rec ? "No songs (folders with song.ini) in that folder."
                    : "No songs in that folder. If they are in subfolders, check \"recursive\".";
                btnAplicar.IsEnabled = false;
                return;
            }
            int cambian = filas.Count(f => f.Cambia);
            int sin = filas.Count(f => f.SinValor);
            int grupos = filas.Select(f => f.Grupo).Distinct().Count();
            txtResumen.Text = filas.Count + " songs"
                + (porCarpeta ? " in " + grupos + " folders" : "")
                + " · " + cambian + " change position"
                + (sin > 0 ? " · " + sin + " without " + (c == CriterioOrden.Vistas ? "video" : "value") + " (at the end)" : "");
            txtResumen.Tag = "listo";
            btnAplicar.IsEnabled = cambian > 0;
            if (cambian == 0) txtResumen.Text += " — already in this order.";
        }

        private void Mostrar()
        {
            tabla.ItemsSource = chkSoloCambios.IsChecked == true && filas != null
                ? filas.Where(f => f.Cambia).ToList() : filas;
        }

        private void SoloCambios_Click(object sender, RoutedEventArgs e)
        {
            Mostrar();
        }

        private async void Aplicar_Click(object sender, RoutedEventArgs e)
        {
            if (filas == null) return;
            int cambian = filas.Count(f => f.Cambia);
            if (MessageBox.Show(Window.GetWindow(this), "playlist_track will be updated in " + cambian
                    + " song.ini files.\n\nApply the order?", "Sort songs", MessageBoxButton.YesNo,
                    MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                return;
            }
            List<FilaOrden> copia = filas;
            bool ok = await tarea.Ejecutar("Applying order", rep => Ordenar.Aplicar(copia, rep));
            if (ok)
            {
                foreach (FilaOrden f in copia) f.Actual = f.Nuevo.ToString(CultureInfo.InvariantCulture);
                tabla.Items.Refresh();
                txtResumen.Text = "Order applied to " + copia.Count + " songs.";
                txtResumen.Tag = null;
                btnAplicar.IsEnabled = false;
            }
        }
    }
}
