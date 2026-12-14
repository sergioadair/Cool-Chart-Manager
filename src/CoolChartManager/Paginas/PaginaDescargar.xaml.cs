using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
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
    public partial class PaginaDescargar : UserControl
    {
        private ObservableCollection<FilaDescarga> filas;
        private bool cargando = true;

        public PaginaDescargar()
        {
            InitializeComponent();
            foreach (int r in GenerarCharts.Resoluciones) cmbAltura.Items.Add(r + "p");
            int i = Array.IndexOf(GenerarCharts.Resoluciones, Ajustes.Entero("descargar_altura", 720));
            cmbAltura.SelectedIndex = i < 0 ? 2 : i;
            chkRecursivo.IsChecked = Ajustes.Bool("descargar_recursivo", true);
            chkSincronizar.IsChecked = Ajustes.Bool("descargar_sincronizar", true);
            cargando = false;
            tarea.OcupadoCambio += delegate { Bloquear(tarea.Ocupado); };
            carpeta.RutaCambiada += delegate { Invalidar(); };
        }

        private int Altura { get { return GenerarCharts.Resoluciones[Math.Max(0, cmbAltura.SelectedIndex)]; } }

        private void Opcion_Changed(object sender, RoutedEventArgs e)
        {
            if (cargando) return;
            Ajustes.Poner("descargar_altura", Altura);
            Ajustes.Poner("descargar_recursivo", chkRecursivo.IsChecked == true);
            Ajustes.Poner("descargar_sincronizar", chkSincronizar.IsChecked == true);
            if (sender == chkRecursivo) Invalidar();
        }

        private void Invalidar()
        {
            if (filas == null) return;
            filas = null;
            tabla.ItemsSource = null;
            Bloquear(tarea.Ocupado);
            txtResumen.Text = "La carpeta cambió: vuelve a buscar.";
        }

        private void Bloquear(bool ocupado)
        {
            opciones.IsEnabled = !ocupado;
            btnBuscar.IsEnabled = !ocupado;
            btnDescargar.IsEnabled = !ocupado && filas != null && filas.Any(f => !f.Descargado);
            bool sel = tabla.SelectedItems.Count > 0;
            btnRechazar.IsEnabled = !ocupado && sel;
            btnQuitar.IsEnabled = !ocupado && sel;
        }

        private void Tabla_Seleccion(object sender, SelectionChangedEventArgs e)
        {
            Bloquear(tarea.Ocupado);
        }

        private async void Buscar_Click(object sender, RoutedEventArgs e)
        {
            if (!carpeta.Valida()) return;
            string raiz = carpeta.Ruta;
            bool rec = chkRecursivo.IsChecked == true;
            List<FilaDescarga> r = null;
            filas = null;
            tabla.ItemsSource = null;
            bool ok = await tarea.Ejecutar("Buscando canciones sin video", rep => { r = DescargarVideos.Buscar(raiz, rec, rep); return null; });
            if (!ok) return;
            filas = new ObservableCollection<FilaDescarga>(r);
            tabla.ItemsSource = filas;
            Resumen();
            Bloquear(false);
        }

        private void Resumen()
        {
            if (filas == null) return;
            int pend = filas.Count(f => !f.Descargado);
            txtResumen.Text = filas.Count == 0 ? "Todas las canciones tienen video (o video.txt)."
                : filas.Count + " canciones sin video · " + pend + " por descargar. Quita de la lista las que no quieras.";
        }

        private async void Descargar_Click(object sender, RoutedEventArgs e)
        {
            if (filas == null) return;
            List<FilaDescarga> copia = filas.ToList();
            int alto = Altura;
            bool sinc = chkSincronizar.IsChecked == true;
            await tarea.Ejecutar("Descargando videos", rep => DescargarVideos.Aplicar(copia, alto, sinc, rep));
            Resumen();
            Bloquear(tarea.Ocupado);
        }

        private void Rechazar_Click(object sender, RoutedEventArgs e)
        {
            List<FilaDescarga> sel = tabla.SelectedItems.Cast<FilaDescarga>().ToList();
            if (sel.Count == 0) return;
            if (MessageBox.Show(Window.GetWindow(this), "En " + sel.Count + " canción(es) se borrará el video (si lo hay) y se creará video.txt "
                    + "para que no se vuelva a descargar.\n\n¿Continuar?", "Rechazar video",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            foreach (FilaDescarga f in sel)
            {
                try
                {
                    DescargarVideos.Rechazar(f);
                    f.Estado = "Rechazado (video.txt)";
                    f.Descargado = true;
                    tarea.Log("Rechazado: " + f.Carpeta + (string.IsNullOrEmpty(f.Video) ? "" : " (" + f.Video + ")"));
                }
                catch (Exception ex)
                {
                    f.Estado = "Error: " + ex.Message;
                    tarea.Log("Error al rechazar " + f.Carpeta + ": " + ex.Message, Nivel.Error);
                }
            }
            Resumen();
            Bloquear(tarea.Ocupado);
        }

        private void Quitar_Click(object sender, RoutedEventArgs e)
        {
            if (filas == null) return;
            foreach (FilaDescarga f in tabla.SelectedItems.Cast<FilaDescarga>().ToList()) filas.Remove(f);
            Resumen();
            Bloquear(tarea.Ocupado);
        }

        private void Tabla_DobleClic(object sender, MouseButtonEventArgs e)
        {
            FilaDescarga f = tabla.SelectedItem as FilaDescarga;
            if (f == null || !Directory.Exists(f.Ruta)) return;
            try { Process.Start("explorer.exe", "\"" + f.Ruta + "\""); } catch (Exception) { }
        }
    }
}
