using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using CoolChartManager.Core;
using CoolChartManager.Funciones;

namespace CoolChartManager.Paginas
{
    public partial class PaginaDesktopIni : UserControl
    {
        private List<FilaArchivo> filas;

        public PaginaDesktopIni()
        {
            InitializeComponent();
            chkRecursivo.IsChecked = Ajustes.Bool("desktopini_recursivo", true);
            tarea.OcupadoCambio += delegate { Bloquear(tarea.Ocupado); };
            carpeta.RutaCambiada += delegate { Invalidar(); };
        }

        private void Opcion_Changed(object sender, RoutedEventArgs e)
        {
            Ajustes.Poner("desktopini_recursivo", chkRecursivo.IsChecked == true);
            Invalidar();
        }

        private void Invalidar()
        {
            if (filas == null) return;
            filas = null;
            tabla.ItemsSource = null;
            btnBorrar.IsEnabled = false;
            txtResumen.Text = "The options changed: search again.";
        }

        private void Bloquear(bool ocupado)
        {
            opciones.IsEnabled = !ocupado;
            btnBuscar.IsEnabled = !ocupado;
            btnBorrar.IsEnabled = !ocupado && filas != null && filas.Count > 0;
        }

        private async void Buscar_Click(object sender, RoutedEventArgs e)
        {
            if (!carpeta.Valida()) return;
            string raiz = carpeta.Ruta;
            bool rec = chkRecursivo.IsChecked == true;
            List<FilaArchivo> r = null;
            filas = null;
            bool ok = await tarea.Ejecutar("Looking for desktop.ini", rep => { r = DesktopIni.Buscar(raiz, rec, rep); return null; });
            if (!ok) return;
            filas = r;
            tabla.ItemsSource = filas;
            txtResumen.Text = filas.Count == 0 ? "There are no desktop.ini files in that folder."
                : filas.Count + " desktop.ini file(s) found.";
            btnBorrar.IsEnabled = filas.Count > 0;
        }

        private async void Borrar_Click(object sender, RoutedEventArgs e)
        {
            if (filas == null || filas.Count == 0) return;
            if (MessageBox.Show(Window.GetWindow(this), "This will delete " + filas.Count + " desktop.ini file(s).\n\nContinue?",
                    "Delete desktop.ini", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            List<FilaArchivo> copia = filas;
            bool ok = await tarea.Ejecutar("Deleting desktop.ini", rep => DesktopIni.Borrar(copia, rep));
            filas = null;
            btnBorrar.IsEnabled = false;
            if (ok) txtResumen.Text = "Done. Search again to check.";
            tabla.Items.Refresh();
        }
    }
}
