using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CoolChartManager.Core;
using CoolChartManager.Funciones;

namespace CoolChartManager.Paginas
{
    public partial class PaginaSincronizar : UserControl
    {
        private List<FilaSync> filas;
        private bool cargando = true;

        public PaginaSincronizar()
        {
            InitializeComponent();
            cmbModo.SelectedIndex = Ajustes.Entero("sincronizar_modo", 0);
            chkRecursivo.IsChecked = Ajustes.Bool("sincronizar_recursivo", true);
            cargando = false;
            tarea.OcupadoCambio += delegate { Bloquear(tarea.Ocupado); };
            carpeta.RutaCambiada += delegate { Invalidar(); };
        }

        private void Opcion_Changed(object sender, RoutedEventArgs e)
        {
            if (cargando) return;
            Ajustes.Poner("sincronizar_modo", cmbModo.SelectedIndex);
            Ajustes.Poner("sincronizar_recursivo", chkRecursivo.IsChecked == true);
            Invalidar();
        }

        private void Invalidar()
        {
            if (filas == null) return;
            filas = null;
            tabla.ItemsSource = null;
            btnSincronizar.IsEnabled = false;
            txtResumen.Text = "Las opciones cambiaron: vuelve a buscar.";
        }

        private void Bloquear(bool ocupado)
        {
            opciones.IsEnabled = !ocupado;
            btnBuscar.IsEnabled = !ocupado;
            btnSincronizar.IsEnabled = !ocupado && filas != null && filas.Count > 0;
        }

        private async void Buscar_Click(object sender, RoutedEventArgs e)
        {
            if (!carpeta.Valida()) return;
            string raiz = carpeta.Ruta;
            bool rec = chkRecursivo.IsChecked == true;
            ModoSincronizar modo = (ModoSincronizar)cmbModo.SelectedIndex;
            List<FilaSync> r = null;
            filas = null;
            bool ok = await tarea.Ejecutar("Buscando videos", rep => { r = Sincronizar.Buscar(raiz, rec, modo, rep); return null; });
            if (!ok) return;
            filas = r;
            tabla.ItemsSource = filas;
            txtResumen.Text = filas.Count == 0 ? "No hay videos por sincronizar con este criterio."
                : filas.Count + " video(s) por sincronizar.";
            btnSincronizar.IsEnabled = filas.Count > 0;
        }

        private async void Sincronizar_Click(object sender, RoutedEventArgs e)
        {
            if (filas == null || filas.Count == 0) return;
            if ((ModoSincronizar)cmbModo.SelectedIndex == ModoSincronizar.Todos
                && MessageBox.Show(Window.GetWindow(this), "Con \"Todos\" se recalculan también los videos que ya ajustaste a mano. "
                    + "Solo se sobrescribe cuando el resultado es claro.\n\n¿Continuar con " + filas.Count + " video(s)?",
                    "Sincronizar", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            List<FilaSync> copia = filas;
            await tarea.Ejecutar("Sincronizando", rep => Sincronizar.Aplicar(copia, rep));
            btnSincronizar.IsEnabled = false;
            txtResumen.Text = "Terminado. Vuelve a buscar para ver lo que quede pendiente.";
            filas = null;
        }

        private void Tabla_DobleClic(object sender, MouseButtonEventArgs e)
        {
            FilaSync f = tabla.SelectedItem as FilaSync;
            if (f == null || !Directory.Exists(f.Ruta)) return;
            try { Process.Start("explorer.exe", "\"" + f.Ruta + "\""); } catch (System.Exception) { }
        }
    }
}
