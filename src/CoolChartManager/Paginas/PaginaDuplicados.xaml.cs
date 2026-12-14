using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CoolChartManager.Core;
using CoolChartManager.Funciones;

namespace CoolChartManager.Paginas
{
    public partial class PaginaDuplicados : UserControl
    {
        private List<FilaDuplicado> filas;

        public PaginaDuplicados()
        {
            InitializeComponent();
            chkRecursivo.IsChecked = Ajustes.Bool("duplicados_recursivo", true);
            chkParentesis.IsChecked = Ajustes.Bool("duplicados_parentesis", false);
            chkPapelera.IsChecked = Ajustes.Bool("duplicados_papelera", true);
            tarea.OcupadoCambio += delegate { Bloquear(tarea.Ocupado); };
            carpeta.RutaCambiada += delegate { Invalidar(); };
        }

        private void Opcion_Changed(object sender, RoutedEventArgs e)
        {
            Ajustes.Poner("duplicados_recursivo", chkRecursivo.IsChecked == true);
            Ajustes.Poner("duplicados_parentesis", chkParentesis.IsChecked == true);
            Invalidar();
        }

        private void Papelera_Click(object sender, RoutedEventArgs e)
        {
            Ajustes.Poner("duplicados_papelera", chkPapelera.IsChecked == true);
        }

        private void Invalidar()
        {
            if (filas == null) return;
            filas = null;
            tabla.ItemsSource = null;
            Bloquear(tarea.Ocupado);
            txtResumen.Text = "Las opciones cambiaron: vuelve a buscar.";
        }

        private void Bloquear(bool ocupado)
        {
            opciones.IsEnabled = !ocupado;
            btnBuscar.IsEnabled = !ocupado;
            tabla.IsReadOnly = ocupado;
            bool hay = filas != null && filas.Count > 0;
            btnNinguna.IsEnabled = !ocupado && hay;
            btnEliminar.IsEnabled = !ocupado && hay && filas.Any(f => f.Eliminar && f.Estado != "Eliminada");
        }

        private async void Buscar_Click(object sender, RoutedEventArgs e)
        {
            if (!carpeta.Valida()) return;
            string raiz = carpeta.Ruta;
            bool rec = chkRecursivo.IsChecked == true;
            bool par = chkParentesis.IsChecked == true;
            List<FilaDuplicado> r = null;
            filas = null;
            tabla.ItemsSource = null;
            bool ok = await tarea.Ejecutar("Buscando repetidas", rep => { r = Duplicados.Buscar(raiz, rec, par, rep); return null; });
            if (!ok) return;
            filas = r;
            tabla.ItemsSource = filas;
            Resumen();
            Bloquear(false);
        }

        private void Resumen()
        {
            if (filas == null) return;
            int grupos = filas.Select(f => f.NumeroGrupo).Distinct().Count();
            if (grupos == 0)
            {
                txtResumen.Text = "No hay canciones repetidas.";
                return;
            }
            int marcadas = filas.Count(f => f.Eliminar && f.Estado != "Eliminada");
            txtResumen.Text = grupos + " canciones repetidas (" + filas.Count + " carpetas) · " + marcadas + " marcadas para eliminar";
        }

        private void Marca_Click(object sender, RoutedEventArgs e)
        {
            Resumen();
            Bloquear(tarea.Ocupado);
        }

        private void Ninguna_Click(object sender, RoutedEventArgs e)
        {
            if (filas == null) return;
            foreach (FilaDuplicado f in filas) f.Eliminar = false;
            Resumen();
            Bloquear(tarea.Ocupado);
        }

        private void Tabla_DobleClic(object sender, MouseButtonEventArgs e)
        {
            FilaDuplicado f = tabla.SelectedItem as FilaDuplicado;
            if (f == null || !Directory.Exists(f.Ruta)) return;
            if (e.OriginalSource is FrameworkElement fe && fe.TemplatedParent is CheckBox) return;
            try { Process.Start("explorer.exe", "\"" + f.Ruta + "\""); } catch (System.Exception) { }
        }

        private async void Eliminar_Click(object sender, RoutedEventArgs e)
        {
            if (filas == null) return;
            tabla.CommitEdit(DataGridEditingUnit.Row, true);
            List<string> sinCopia = Duplicados.GruposSinCopia(filas.Where(f => f.Estado != "Eliminada").ToList());
            if (sinCopia.Count > 0)
            {
                MessageBox.Show(Window.GetWindow(this), "En estas canciones marcaste TODAS las copias, y te quedarías sin ninguna:\n\n"
                    + string.Join("\n", sinCopia.Take(10)) + (sinCopia.Count > 10 ? "\n..." : "")
                    + "\n\nDeja al menos una sin marcar en cada una.", "Canciones repetidas",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            int n = filas.Count(f => f.Eliminar && f.Estado != "Eliminada");
            if (n == 0) return;
            bool papelera = chkPapelera.IsChecked == true;
            string texto = "Se eliminarán " + n + " carpeta(s) de canción completas"
                + (papelera ? ", enviándolas a la papelera de reciclaje." : " DE FORMA PERMANENTE (sin papelera).")
                + "\n\n¿Continuar?";
            if (MessageBox.Show(Window.GetWindow(this), texto, "Canciones repetidas", MessageBoxButton.YesNo,
                    papelera ? MessageBoxImage.Question : MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            List<FilaDuplicado> copia = filas;
            await tarea.Ejecutar("Eliminando repetidas", rep => Duplicados.Eliminar(copia, papelera, rep));
            Resumen();
            Bloquear(tarea.Ocupado);
        }
    }
}
