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
                    dirAsc.Content = "Más antiguo primero"; dirDesc.Content = "Más reciente primero"; break;
                case CriterioOrden.FechaCreacion:
                    dirAsc.Content = "Más antiguo primero"; dirDesc.Content = "Más reciente primero"; break;
                case CriterioOrden.Vistas:
                    dirAsc.Content = "Menos vistas primero"; dirDesc.Content = "Más vistas primero"; break;
                default:
                    dirAsc.Content = "De la A a la Z"; dirDesc.Content = "De la Z a la A"; break;
            }
            bool vistas = c == CriterioOrden.Vistas;
            chkRefrescar.Visibility = vistas ? Visibility.Visible : Visibility.Collapsed;
            txtAyudaVistas.Visibility = vistas ? Visibility.Visible : Visibility.Collapsed;
            colValor.Header = c == CriterioOrden.Anio ? "Año" : c == CriterioOrden.FechaCreacion ? "Creado"
                : c == CriterioOrden.Vistas ? "Vistas" : "Clave de orden";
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
            txtResumen.Text = "Las opciones cambiaron: vuelve a analizar para ver el nuevo orden.";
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
            bool ok = await tarea.Ejecutar("Analizando", rep =>
            {
                resultado = Ordenar.Analizar(raiz, rec, porCarpeta, c, desc, refrescar, rep);
                return null;
            });
            if (!ok) return;
            filas = resultado;
            Mostrar();
            if (filas.Count == 0)
            {
                txtResumen.Text = rec ? "No hay canciones (carpetas con song.ini) en esa ruta."
                    : "No hay canciones en esa carpeta. Si están en subcarpetas, marca \"recursivo\".";
                btnAplicar.IsEnabled = false;
                return;
            }
            int cambian = filas.Count(f => f.Cambia);
            int sin = filas.Count(f => f.SinValor);
            int grupos = filas.Select(f => f.Grupo).Distinct().Count();
            txtResumen.Text = filas.Count + " canciones"
                + (porCarpeta ? " en " + grupos + " carpetas" : "")
                + " · " + cambian + " cambian de posición"
                + (sin > 0 ? " · " + sin + " sin " + (c == CriterioOrden.Vistas ? "video" : "valor") + " (al final)" : "");
            txtResumen.Tag = "listo";
            btnAplicar.IsEnabled = cambian > 0;
            if (cambian == 0) txtResumen.Text += " — ya están en este orden.";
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
            if (MessageBox.Show(Window.GetWindow(this), "Se actualizará playlist_track en " + cambian
                    + " song.ini.\n\n¿Aplicar el orden?", "Ordenar canciones", MessageBoxButton.YesNo,
                    MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                return;
            }
            List<FilaOrden> copia = filas;
            bool ok = await tarea.Ejecutar("Aplicando orden", rep => Ordenar.Aplicar(copia, rep));
            if (ok)
            {
                foreach (FilaOrden f in copia) f.Actual = f.Nuevo.ToString(CultureInfo.InvariantCulture);
                tabla.Items.Refresh();
                txtResumen.Text = "Orden aplicado a " + copia.Count + " canciones.";
                txtResumen.Tag = null;
                btnAplicar.IsEnabled = false;
            }
        }
    }
}
