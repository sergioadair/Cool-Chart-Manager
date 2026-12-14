using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CoolChartManager.Core;
using CoolChartManager.Funciones;

namespace CoolChartManager.Paginas
{
    public partial class PaginaComprimir : UserControl
    {
        private static readonly int[] Alturas = { 360, 480, 720, 1080, 1440 };
        private static readonly int[] Calidades = { 23, 27, 31 };

        private List<FilaVideo> filas;
        private bool cargando = true;
        private int alturaAnalizada;

        public PaginaComprimir()
        {
            InitializeComponent();
            int a = System.Array.IndexOf(Alturas, Ajustes.Entero("comprimir_altura", 720));
            cmbAltura.SelectedIndex = a < 0 ? 2 : a;
            cmbCalidad.SelectedIndex = Ajustes.Entero("comprimir_calidad", 1);
            cmbParalelos.SelectedIndex = System.Math.Max(0, System.Math.Min(3, Ajustes.Entero("comprimir_paralelos", 2) - 1));
            chkRecursivo.IsChecked = Ajustes.Bool("comprimir_recursivo", true);
            chkSinAudio.IsChecked = Ajustes.Bool("comprimir_sin_audio", true);
            chkRecomprimir.IsChecked = Ajustes.Bool("comprimir_recomprimir", false);
            cargando = false;
            tarea.OcupadoCambio += delegate { Bloquear(tarea.Ocupado); };
            carpeta.RutaCambiada += delegate { Invalidar(); };
        }

        private int Altura { get { return Alturas[System.Math.Max(0, cmbAltura.SelectedIndex)]; } }
        private int Calidad { get { return Calidades[System.Math.Max(0, cmbCalidad.SelectedIndex)]; } }
        private int Paralelos { get { return cmbParalelos.SelectedIndex + 1; } }

        private void Opcion_Changed(object sender, RoutedEventArgs e)
        {
            if (cargando) return;
            Ajustes.Poner("comprimir_altura", Altura);
            Ajustes.Poner("comprimir_calidad", cmbCalidad.SelectedIndex);
            Ajustes.Poner("comprimir_paralelos", Paralelos);
            Ajustes.Poner("comprimir_recursivo", chkRecursivo.IsChecked == true);
            Ajustes.Poner("comprimir_sin_audio", chkSinAudio.IsChecked == true);
            Ajustes.Poner("comprimir_recomprimir", chkRecomprimir.IsChecked == true);
            // calidad, audio y paralelos no cambian que videos entran
            if (sender == chkRecursivo || sender == chkRecomprimir || sender == cmbAltura) Invalidar();
        }

        private void Invalidar()
        {
            if (filas == null) return;
            filas = null;
            tabla.ItemsSource = null;
            btnComprimir.IsEnabled = false;
            txtResumen.Text = "Las opciones cambiaron: vuelve a analizar.";
        }

        private void Bloquear(bool ocupado)
        {
            opciones.IsEnabled = !ocupado;
            btnBuscar.IsEnabled = !ocupado;
            btnComprimir.IsEnabled = !ocupado && filas != null && filas.Any(f => f.Procesar);
        }

        private void Mostrar()
        {
            tabla.ItemsSource = chkSoloProcesar.IsChecked == true && filas != null ? filas.Where(f => f.Procesar).ToList() : filas;
        }

        private void SoloProcesar_Click(object sender, RoutedEventArgs e) { Mostrar(); }

        private async void Buscar_Click(object sender, RoutedEventArgs e)
        {
            if (!carpeta.Valida()) return;
            string raiz = carpeta.Ruta;
            bool rec = chkRecursivo.IsChecked == true;
            bool recomp = chkRecomprimir.IsChecked == true;
            int alto = Altura;
            List<FilaVideo> r = null;
            filas = null;
            bool ok = await tarea.Ejecutar("Analizando videos", rep => { r = Comprimir.Buscar(raiz, rec, alto, recomp, rep); return null; });
            if (!ok) return;
            filas = r;
            alturaAnalizada = alto;
            Mostrar();
            List<FilaVideo> proc = filas.Where(f => f.Procesar).ToList();
            txtResumen.Text = filas.Count == 0 ? "No hay videos en carpetas de canciones."
                : filas.Count + " videos · " + proc.Count + " por procesar (" + Texto.Tamano(proc.Sum(f => f.Bytes)) + ")";
            btnComprimir.IsEnabled = proc.Count > 0;
        }

        private async void Comprimir_Click(object sender, RoutedEventArgs e)
        {
            if (filas == null) return;
            int n = filas.Count(f => f.Procesar);
            if (n == 0) return;
            if (MessageBox.Show(Window.GetWindow(this), "Se procesarán " + n + " video(s). Cada original se reemplaza por su versión comprimida "
                    + "(si el resultado no es más pequeño, se conserva el original).\n\n¿Continuar?", "Comprimir videos",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            List<FilaVideo> copia = filas;
            int alto = alturaAnalizada, cal = Calidad, par = Paralelos;
            bool sinAudio = chkSinAudio.IsChecked == true;
            await tarea.Ejecutar("Comprimiendo videos", rep => Comprimir.Aplicar(copia, alto, cal, sinAudio, par, rep));
            filas = null;
            btnComprimir.IsEnabled = false;
            txtResumen.Text = "Terminado. Vuelve a analizar para ver el estado actual.";
        }
    }
}
