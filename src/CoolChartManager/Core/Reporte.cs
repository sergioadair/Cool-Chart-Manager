using System;
using System.IO;
using System.Text;
using System.Threading;

namespace CoolChartManager.Core
{
    public enum Nivel { Info, Aviso, Error, Exito, Detalle }

    // Lo que una tarea larga necesita para contar como va: una linea de
    // registro, el avance y saber si el usuario pidio cancelar. Lo implementa
    // el panel de tarea de cada pagina (Paginas\PanelTarea.xaml.cs).
    public interface IReporte
    {
        void Log(string texto, Nivel nivel = Nivel.Info);

        // fraccion entre 0 y 1; negativa = avance indeterminado
        void Progreso(double fraccion, string estado);

        CancellationToken Cancelacion { get; }
    }

    // El codigo portado del mod llamaba a MelonLogger desde cualquier sitio.
    // Esto hace lo mismo: escribe en el reporte de la tarea que esta
    // corriendo en ESTE flujo (AsyncLocal viaja con Task.Run y con los hilos
    // de Parallel), asi dos herramientas a la vez no mezclan sus registros.
    // Ademas todo va al archivo de registro del dia, en data\logs.
    public static class Log
    {
        private static readonly AsyncLocal<IReporte> actual = new AsyncLocal<IReporte>();
        private static readonly object candado = new object();

        public static IReporte Actual
        {
            get { return actual.Value; }
            set { actual.Value = value; }
        }

        public static void Msg(string texto) { Escribir(texto, Nivel.Info); }
        public static void Detalle(string texto) { Escribir(texto, Nivel.Detalle); }
        public static void Warning(string texto) { Escribir(texto, Nivel.Aviso); }
        public static void Error(string texto) { Escribir(texto, Nivel.Error); }
        public static void Exito(string texto) { Escribir(texto, Nivel.Exito); }

        public static void Escribir(string texto, Nivel nivel)
        {
            IReporte r = actual.Value;
            if (r != null)
            {
                // el panel ya lo pasa al archivo
                try { r.Log(texto, nivel); } catch (Exception) { }
                return;
            }
            AlArchivo(texto, nivel);
        }

        public static void AlArchivo(string texto, Nivel nivel)
        {
            try
            {
                string carpeta = Path.Combine(Herramientas.CarpetaDatos, "logs");
                Directory.CreateDirectory(carpeta);
                string ruta = Path.Combine(carpeta, DateTime.Now.ToString("yyyy-MM-dd") + ".log");
                string linea = DateTime.Now.ToString("HH:mm:ss") + " ["
                    + nivel.ToString().ToUpperInvariant() + "] " + texto + Environment.NewLine;
                lock (candado)
                {
                    File.AppendAllText(ruta, linea, new UTF8Encoding(false));
                }
            }
            catch (Exception)
            {
            }
        }
    }

    // Se lanza cuando el usuario pulsa Cancelar; el panel lo reconoce y no lo
    // trata como error.
    public class CanceladoException : OperationCanceledException
    {
        public CanceladoException() : base("Cancelado por el usuario.") { }
    }
}
