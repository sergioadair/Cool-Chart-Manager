using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using CoolChartManager.Funciones;

namespace CoolChartManager.Core
{
    // Modo de prueba sin ventana, para comprobar las herramientas desde la
    // linea de comandos:
    //
    //   CoolChartManager.exe --prueba <salida.txt> generar <carpeta>
    //   CoolChartManager.exe --prueba <salida.txt> sincronizar <carpeta> [escribir]
    //   CoolChartManager.exe --prueba <salida.txt> buscar <consulta>
    //   CoolChartManager.exe --prueba <salida.txt> ordenar <carpeta> <criterio 0-5> [desc]
    public static class Pruebas
    {
        private class ReporteArchivo : IReporte
        {
            private readonly StreamWriter w;
            public ReporteArchivo(StreamWriter w) { this.w = w; }
            public CancellationToken Cancelacion { get { return CancellationToken.None; } }
            public void Log(string texto, Nivel nivel = Nivel.Info)
            {
                lock (w) { w.WriteLine("[" + nivel + "] " + texto); w.Flush(); }
            }
            public void Progreso(double fraccion, string estado) { }
        }

        public static int Correr(string[] args)
        {
            string salida = args[1];
            using (StreamWriter w = new StreamWriter(salida, false, new UTF8Encoding(false)))
            {
                ReporteArchivo rep = new ReporteArchivo(w);
                Log.Actual = rep;
                try
                {
                    string que = args[2];
                    if (que == "generar")
                    {
                        List<FilaGenerar> f = GenerarCharts.Buscar(args[3], rep);
                        foreach (FilaGenerar x in f) rep.Log("plan: " + x.Carpeta + " <- " + x.Fuente + " | " + x.Artista + " | " + x.Titulo + " | " + x.Accion);
                        rep.Log(GenerarCharts.DesdeArchivos(f, rep), Nivel.Exito);
                    }
                    else if (que == "sincronizar")
                    {
                        bool escribir = args.Length > 4 && args[4] == "escribir";
                        DateTime t0 = DateTime.Now;
                        Sincronizar.Resultado r = Sincronizar.Una(args[3], escribir, CancellationToken.None);
                        rep.Log("desfase " + r.Desfase.ToString("0.000", CultureInfo.InvariantCulture) + " s; video_start_time "
                            + r.VideoStartTime + "; confianza " + r.Confianza.ToString("0.0", CultureInfo.InvariantCulture)
                            + "; escrito " + r.Escrito + "; " + (DateTime.Now - t0).TotalSeconds.ToString("0.0") + " s", Nivel.Exito);
                    }
                    else if (que == "buscar")
                    {
                        List<VideoYouTube> l = YouTube.Buscar(args[3], 8, CancellationToken.None);
                        foreach (VideoYouTube v in l) rep.Log(v.Vistas + " | " + v.Duracion + " | " + v.Titulo + " | " + v.Canal);
                    }
                    else if (que == "desktopini")
                    {
                        List<FilaArchivo> f = DesktopIni.Buscar(args[3], true, rep);
                        foreach (FilaArchivo x in f) rep.Log("encontrado: " + x.Carpeta + "\\" + x.Archivo);
                        if (args.Length > 4) rep.Log(DesktopIni.Borrar(f, rep), Nivel.Exito);
                    }
                    else if (que == "renombrar")
                    {
                        List<FilaArchivo> f = RenombrarVideos.Buscar(args[3], true, false, rep);
                        foreach (FilaArchivo x in f) rep.Log(x.Carpeta + ": " + x.Archivo + " -> " + x.Nuevo + " | " + x.Nota);
                        if (args.Length > 4) rep.Log(RenombrarVideos.Renombrar(f, rep), Nivel.Exito);
                    }
                    else if (que == "duplicados")
                    {
                        List<FilaDuplicado> f = Duplicados.Buscar(args[3], true, false, rep);
                        foreach (FilaDuplicado x in f) rep.Log((x.Titulo ?? "") + " | " + x.Carpeta + " | eliminar=" + x.Eliminar + " | " + x.Motivo);
                        rep.Log("sin copia: " + string.Join(", ", Duplicados.GruposSinCopia(f)));
                        if (args.Length > 4) rep.Log(Duplicados.Eliminar(f, true, rep), Nivel.Exito);
                    }
                    else if (que == "comprimir")
                    {
                        int alto = int.Parse(args[4]);
                        List<FilaVideo> f = Comprimir.Buscar(args[3], true, alto, false, rep);
                        foreach (FilaVideo x in f) rep.Log(x.Carpeta + "\\" + x.Archivo + " | " + x.Resolucion + " " + x.Codec + " " + x.Tamano + " | " + x.Accion);
                        if (args.Length > 5) rep.Log(Comprimir.Aplicar(f, alto, 27, true, 2, rep), Nivel.Exito);
                        foreach (FilaVideo x in f) if (x.Procesar) rep.Log("estado: " + x.Archivo + " | " + x.Estado);
                    }
                    else if (que == "descargar")
                    {
                        List<FilaDescarga> f = DescargarVideos.Buscar(args[3], true, rep);
                        foreach (FilaDescarga x in f) rep.Log("sin video: " + x.Carpeta);
                        if (args.Length > 4) rep.Log(DescargarVideos.Aplicar(f, 480, true, rep), Nivel.Exito);
                        foreach (FilaDescarga x in f) rep.Log("estado: " + x.Carpeta + " | " + x.Estado + " | " + x.Video + " | " + x.Url);
                    }
                    else if (que == "sincronizartodo")
                    {
                        List<FilaSync> f = Sincronizar.Buscar(args[3], true, ModoSincronizar.Pendientes, rep);
                        rep.Log(Sincronizar.Aplicar(f, rep), Nivel.Exito);
                        foreach (FilaSync x in f) rep.Log("estado: " + x.Carpeta + " | " + x.Actual + " -> " + x.Nuevo + " | " + x.Confianza + " | " + x.Estado);
                    }
                    else if (que == "youtube")
                    {
                        List<FilaYouTube> f = new List<FilaYouTube> { new FilaYouTube { Url = args[4], Nombre = args[5], Destino = args[3], Resolucion = 360 } };
                        rep.Log(GenerarCharts.DesdeYouTube(f, rep), Nivel.Exito);
                    }
                    else if (que == "parsear")
                    {
                        for (int i = 3; i + 1 < args.Length; i += 2) rep.Log(args[i] + "  [" + args[i + 1] + "]  ->  " + Texto.TituloACancion(args[i], args[i + 1]));
                    }
                    else if (que == "titulo")
                    {
                        VideoYouTube v = YouTube.Info(args[3], CancellationToken.None);
                        rep.Log(v.Titulo + " | " + v.Canal + " -> " + Texto.TituloACancion(v.Titulo, v.Canal));
                    }
                    else if (que == "ordenaraplicar")
                    {
                        List<FilaOrden> f = Ordenar.Analizar(args[3], true, false, (CriterioOrden)int.Parse(args[4]), false, false, rep);
                        foreach (FilaOrden x in f) rep.Log(x.Nuevo + " (antes " + x.Actual + ") | " + x.Valor + " | " + x.Carpeta);
                        rep.Log(Ordenar.Aplicar(f, rep), Nivel.Exito);
                    }
                    else if (que == "ordenar")
                    {
                        List<FilaOrden> f = Ordenar.Analizar(args[3], false, false, (CriterioOrden)int.Parse(args[4]),
                            args.Length > 5 && args[5] == "desc", false, rep);
                        foreach (FilaOrden x in f) rep.Log(x.Nuevo + " (antes " + x.Actual + ") | " + x.Valor + " | " + x.Carpeta);
                    }
                    return 0;
                }
                catch (Exception ex)
                {
                    rep.Log("EXCEPCION: " + ex, Nivel.Error);
                    return 1;
                }
            }
        }
    }
}
