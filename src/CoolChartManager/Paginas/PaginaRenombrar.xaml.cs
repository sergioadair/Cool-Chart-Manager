using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using CoolChartManager.Core;
using CoolChartManager.Funciones;

namespace CoolChartManager.Paginas
{
    public partial class PaginaRenombrar : UserControl
    {
        private List<FilaArchivo> filas;

        public PaginaRenombrar()
        {
            InitializeComponent();
            chkRecursivo.IsChecked = Ajustes.Bool("renombrar_recursivo", true);
            chkTodas.IsChecked = Ajustes.Bool("renombrar_todas", false);
            tarea.OcupadoCambio += delegate { Bloquear(tarea.Ocupado); };
            carpeta.RutaCambiada += delegate { Invalidar(); };
        }

        private void Opcion_Changed(object sender, RoutedEventArgs e)
        {
            Ajustes.Poner("renombrar_recursivo", chkRecursivo.IsChecked == true);
            Ajustes.Poner("renombrar_todas", chkTodas.IsChecked == true);
            Invalidar();
        }

        private void Invalidar()
        {
            if (filas == null) return;
            filas = null;
            tabla.ItemsSource = null;
            btnRenombrar.IsEnabled = false;
            txtResumen.Text = "The options changed: search again.";
        }

        private void Bloquear(bool ocupado)
        {
            opciones.IsEnabled = !ocupado;
            btnBuscar.IsEnabled = !ocupado;
            btnRenombrar.IsEnabled = !ocupado && filas != null && filas.Count > 0;
        }

        private async void Buscar_Click(object sender, RoutedEventArgs e)
        {
            if (!carpeta.Valida()) return;
            string raiz = carpeta.Ruta;
            bool rec = chkRecursivo.IsChecked == true;
            bool todas = chkTodas.IsChecked == true;
            List<FilaArchivo> r = null;
            filas = null;
            bool ok = await tarea.Ejecutar("Looking for videos", rep => { r = RenombrarVideos.Buscar(raiz, rec, todas, rep); return null; });
            if (!ok) return;
            filas = r;
            tabla.ItemsSource = filas;
            txtResumen.Text = filas.Count == 0 ? "No videos to rename: every song with a video already has it as 'video'."
                : filas.Count + " video(s) to rename.";
            btnRenombrar.IsEnabled = filas.Count > 0;
        }

        private async void Renombrar_Click(object sender, RoutedEventArgs e)
        {
            if (filas == null || filas.Count == 0) return;
            if (MessageBox.Show(Window.GetWindow(this), "This will rename " + filas.Count + " video(s) to 'video'.\n\nContinue?",
                    "Rename videos", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            List<FilaArchivo> copia = filas;
            bool ok = await tarea.Ejecutar("Renaming videos", rep => RenombrarVideos.Renombrar(copia, rep));
            filas = null;
            btnRenombrar.IsEnabled = false;
            if (ok) txtResumen.Text = "Done.";
            tabla.Items.Refresh();
        }
    }
}
