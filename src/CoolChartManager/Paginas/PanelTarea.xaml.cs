using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using CoolChartManager.Core;

namespace CoolChartManager.Paginas
{
    // El panel de abajo de cada herramienta: estado, barra de progreso,
    // registro y boton de cancelar. Corre el trabajo en otro hilo y al
    // terminar dice como fue (mensaje de fin, de error o de cancelado).
    public partial class PanelTarea : UserControl, IReporte
    {
        public class Entrada
        {
            public string Texto { get; set; }
            public Brush Color { get; set; }
            public Nivel Nivel;
        }

        private static readonly Brush ColInfo = Congelar(new SolidColorBrush(Color.FromRgb(0x2B, 0x2F, 0x3C)));
        private static readonly Brush ColDetalle = Congelar(new SolidColorBrush(Color.FromRgb(0x8A, 0x8F, 0x9C)));
        private static readonly Brush ColAviso = Congelar(new SolidColorBrush(Color.FromRgb(0xB4, 0x53, 0x09)));
        private static readonly Brush ColError = Congelar(new SolidColorBrush(Color.FromRgb(0xDC, 0x26, 0x26)));
        private static readonly Brush ColExito = Congelar(new SolidColorBrush(Color.FromRgb(0x15, 0x80, 0x3D)));

        private static Brush Congelar(Brush b) { b.Freeze(); return b; }

        private const int MaximoLineas = 20000;

        private readonly ObservableCollection<Entrada> visibles = new ObservableCollection<Entrada>();
        private readonly List<Entrada> todas = new List<Entrada>();
        private readonly ConcurrentQueue<Entrada> pendientes = new ConcurrentQueue<Entrada>();
        private readonly DispatcherTimer reloj;
        private CancellationTokenSource cts;
        private double fraccion = -1;
        private string estado;
        private volatile bool sucio;

        public bool Ocupado { get; private set; }
        public event EventHandler OcupadoCambio;

        public PanelTarea()
        {
            InitializeComponent();
            lista.ItemsSource = visibles;
            reloj = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(120) };
            reloj.Tick += delegate { Volcar(); };
            reloj.Start();
        }

        // ------------------------------------------------------------ IReporte
        public CancellationToken Cancelacion
        {
            get { return cts != null ? cts.Token : CancellationToken.None; }
        }

        public void Log(string texto, Nivel nivel = Nivel.Info)
        {
            if (texto == null) return;
            Brush c = nivel == Nivel.Error ? ColError : nivel == Nivel.Aviso ? ColAviso
                : nivel == Nivel.Exito ? ColExito : nivel == Nivel.Detalle ? ColDetalle : ColInfo;
            pendientes.Enqueue(new Entrada { Texto = texto, Color = c, Nivel = nivel });
            Core.Log.AlArchivo(texto, nivel);
        }

        public void Progreso(double f, string e)
        {
            fraccion = f;
            if (e != null) estado = e;
            sucio = true;
        }

        private void Volcar()
        {
            bool alFinal = false;
            Entrada en;
            int n = 0;
            while (n < 2000 && pendientes.TryDequeue(out en))
            {
                n++;
                todas.Add(en);
                if (en.Nivel != Nivel.Detalle || chkDetalle.IsChecked == true)
                {
                    visibles.Add(en);
                    alFinal = true;
                }
            }
            if (todas.Count > MaximoLineas)
            {
                todas.RemoveRange(0, todas.Count - MaximoLineas);
                while (visibles.Count > MaximoLineas) visibles.RemoveAt(0);
            }
            if (alFinal && visibles.Count > 0)
            {
                lista.ScrollIntoView(visibles[visibles.Count - 1]);
            }
            if (sucio)
            {
                sucio = false;
                if (estado != null) txtEstado.Text = estado;
                if (Ocupado)
                {
                    barra.IsIndeterminate = fraccion < 0;
                    if (fraccion >= 0) barra.Value = fraccion;
                }
            }
        }

        // ------------------------------------------------------------ ejecutar
        // trabajo devuelve el mensaje de fin; null = sin dialogo.
        public async Task<bool> Ejecutar(string titulo, Func<IReporte, string> trabajo, bool dialogo = true)
        {
            if (Ocupado) return false;
            Ocupado = true;
            OcupadoCambio?.Invoke(this, EventArgs.Empty);
            cts = new CancellationTokenSource();
            btnCancelar.Visibility = Visibility.Visible;
            btnCancelar.IsEnabled = true;
            barra.Visibility = Visibility.Visible;
            barra.IsIndeterminate = true;
            aviso.Visibility = Visibility.Collapsed;
            zonaRegistro.Visibility = Visibility.Visible;
            btnRegistro.Content = "Hide log";
            punto.Fill = (Brush)FindResource("Acento");
            fraccion = -1;
            estado = titulo + "...";
            sucio = true;
            Log("── " + titulo + " — " + DateTime.Now.ToString("HH:mm:ss") + " ──", Nivel.Detalle);

            string mensaje = null;
            Exception error = null;
            bool cancelado = false;
            DateTime inicio = DateTime.Now;
            try
            {
                mensaje = await Task.Run(() =>
                {
                    Core.Log.Actual = this;
                    return trabajo(this);
                });
            }
            catch (Exception ex)
            {
                Exception real = Desenvolver(ex);
                if (real is OperationCanceledException) cancelado = true;
                else error = real;
            }
            finally
            {
                Ocupado = false;
                cts.Dispose();
                cts = null;
                btnCancelar.Visibility = Visibility.Collapsed;
                barra.IsIndeterminate = false;
                OcupadoCambio?.Invoke(this, EventArgs.Empty);
            }
            Volcar();
            string tiempo = " (" + Texto.Duracion((DateTime.Now - inicio).TotalSeconds) + ")";
            if (cancelado)
            {
                Final("Canceled." + tiempo, "AvisoSuave", "AvisoCol", "The task was canceled. What was already done stays done.");
                Log("Canceled by the user.", Nivel.Aviso);
                barra.Visibility = Visibility.Collapsed;
                return false;
            }
            if (error != null)
            {
                Core.Log.AlArchivo(error.ToString(), Nivel.Error);
                Log("ERROR: " + error.Message, Nivel.Error);
                Final("Error." + tiempo, "PeligroSuave", "Peligro", error.Message);
                barra.Visibility = Visibility.Collapsed;
                if (dialogo)
                {
                    MessageBox.Show(Window.GetWindow(this), error.Message, titulo + " — error",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
                return false;
            }
            barra.Value = 1;
            Final("Done." + tiempo, "ExitoSuave", "Exito", mensaje);
            if (dialogo && !string.IsNullOrEmpty(mensaje))
            {
                Log(mensaje, Nivel.Exito);
                MessageBox.Show(Window.GetWindow(this), mensaje, titulo, MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            return true;
        }

        private static Exception Desenvolver(Exception ex)
        {
            AggregateException ag = ex as AggregateException;
            if (ag == null) return ex;
            ag = ag.Flatten();
            if (ag.InnerExceptions.All(e => e is OperationCanceledException))
            {
                return new CanceladoException();
            }
            Exception otra = ag.InnerExceptions.FirstOrDefault(e => !(e is OperationCanceledException));
            return otra ?? ag;
        }

        private void Final(string textoEstado, string fondo, string color, string mensaje)
        {
            txtEstado.Text = textoEstado;
            estado = null;
            punto.Fill = (Brush)FindResource(color);
            if (!string.IsNullOrEmpty(mensaje))
            {
                aviso.Background = (Brush)FindResource(fondo);
                txtAviso.Foreground = (Brush)FindResource(color);
                txtAviso.Text = mensaje;
                aviso.Visibility = Visibility.Visible;
            }
        }

        public void Cancelar()
        {
            if (cts != null && !cts.IsCancellationRequested)
            {
                cts.Cancel();
                btnCancelar.IsEnabled = false;
                txtEstado.Text = "Canceling...";
            }
        }

        public void OcultarRegistro()
        {
            zonaRegistro.Visibility = Visibility.Collapsed;
            btnRegistro.Content = "Show log";
        }

        public void LimpiarAviso()
        {
            aviso.Visibility = Visibility.Collapsed;
        }

        // ------------------------------------------------------------- botones
        private void BtnCancelar_Click(object sender, RoutedEventArgs e)
        {
            Cancelar();
        }

        private void BtnRegistro_Click(object sender, RoutedEventArgs e)
        {
            bool ver = zonaRegistro.Visibility != Visibility.Visible;
            zonaRegistro.Visibility = ver ? Visibility.Visible : Visibility.Collapsed;
            btnRegistro.Content = ver ? "Hide log" : "Show log";
        }

        private void ChkDetalle_Click(object sender, RoutedEventArgs e)
        {
            visibles.Clear();
            bool det = chkDetalle.IsChecked == true;
            foreach (Entrada en in todas)
            {
                if (det || en.Nivel != Nivel.Detalle) visibles.Add(en);
            }
        }

        private void BtnCopiar_Click(object sender, RoutedEventArgs e)
        {
            StringBuilder sb = new StringBuilder();
            foreach (Entrada en in todas) sb.AppendLine(en.Texto);
            try { Clipboard.SetText(sb.ToString()); } catch (Exception) { }
        }

        private void BtnLimpiar_Click(object sender, RoutedEventArgs e)
        {
            todas.Clear();
            visibles.Clear();
        }
    }
}
