using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using CoolChartManager.Core;

namespace CoolChartManager
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            if (e.Args.Length >= 3 && e.Args[0] == "--prueba")
            {
                // sin ventana: ver Core\Pruebas.cs
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                int codigo = Pruebas.Correr(e.Args);
                Shutdown(codigo);
                return;
            }
            if (e.Args.Length >= 2 && e.Args[0] == "--captura")
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                MainWindow w = new MainWindow { Left = -5000, Top = -5000, ShowActivated = false, ShowInTaskbar = false,
                    WindowStartupLocation = WindowStartupLocation.Manual, Width = 1240, Height = 820 };
                w.Show();
                w.Dispatcher.BeginInvoke(new Action(async delegate
                {
                    try { await w.Capturar(e.Args[1]); }
                    catch (Exception ex) { System.IO.File.WriteAllText(System.IO.Path.Combine(e.Args[1], "error.txt"), ex.ToString()); }
                    Shutdown(0);
                }));
                return;
            }
            base.OnStartup(e);
            // Un fallo que nadie atrapo no debe cerrar el programa sin decir
            // nada: se registra y se ensena.
            DispatcherUnhandledException += delegate (object s, DispatcherUnhandledExceptionEventArgs a)
            {
                Log.AlArchivo("sin atrapar: " + a.Exception, Nivel.Error);
                MessageBox.Show("Ocurrio un error inesperado:\n\n" + a.Exception.Message,
                    "Cool Chart Manager", MessageBoxButton.OK, MessageBoxImage.Error);
                a.Handled = true;
            };
            TaskScheduler.UnobservedTaskException += delegate (object s, UnobservedTaskExceptionEventArgs a)
            {
                Log.AlArchivo("tarea sin observar: " + a.Exception, Nivel.Error);
                a.SetObserved();
            };
            AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs a)
            {
                Log.AlArchivo("fatal: " + a.ExceptionObject, Nivel.Error);
            };
            new MainWindow().Show();
        }
    }
}
