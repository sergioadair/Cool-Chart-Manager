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
    //   CoolChartManager.exe --prueba <salida.txt> generar <carpeta> [descartar] [album=X] [year=X] [cover=imagen]
    //   CoolChartManager.exe --prueba <salida.txt> sincronizar <carpeta> [escribir]
    //   CoolChartManager.exe --prueba <salida.txt> buscar <consulta>
    //   CoolChartManager.exe --prueba <salida.txt> ordenar <carpeta> <criterio 0-5> [desc]
    //   CoolChartManager.exe --prueba <salida.txt> explorar <carpeta> <consulta> [filtros] [accion]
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

        private static void PonerAlbum(FilaConVideo f, string[] args)
        {
            foreach (string a in args)
            {
                if (a.StartsWith("album=")) f.Album = a.Substring(6);
                else if (a.StartsWith("year=")) f.Anio = a.Substring(5);
                else if (a.StartsWith("cover=")) f.Portada = a.Substring(6);
            }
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
                        foreach (FilaGenerar x in f) PonerAlbum(x, args);
                        rep.Log(GenerarCharts.DesdeArchivos(f, rep), Nivel.Exito);
                        foreach (FilaGenerar x in f) rep.Log("video: " + x.Carpeta + " | " + x.Video);
                        if (Array.IndexOf(args, "descartar") > 0)
                        {
                            rep.Log(GenerarCharts.DescartarVideos(f.ConvertAll(x => (FilaConVideo)x), rep), Nivel.Exito);
                            foreach (FilaGenerar x in f) rep.Log("estado: " + x.Carpeta + " | " + x.Estado + " | " + x.TieneVideo);
                        }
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
                        PonerAlbum(f[0], args);
                        rep.Log(GenerarCharts.DesdeYouTube(f, rep), Nivel.Exito);
                    }
                    else if (que == "lineas")
                    {
                        for (int i = 3; i < args.Length; i++)
                        {
                            string u, n, a, y;
                            bool ok = GenerarCharts.LeerLinea(args[i], out u, out n, out a, out y);
                            rep.Log(args[i].Replace("\t", "<tab>") + "  ->  " + ok + " [" + u + "] [" + n + "] [" + a + "] [" + y + "]");
                        }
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
                    else if (que == "explorar")
                    {
                        // explorar <carpeta> <consulta> [filtro...] [accion]
                        // filtros: a= c= al= ch= y=desde-hasta g=desde-hasta
                        //          ins=Guitar i=desde-hasta n=mascara v=0|1|2
                        // accion:  editar:campo=valor,... | mover:<destino>
                        //          | borrarvideo | bloquearvideo | eliminar
                        //          (sobre el primer resultado)
                        DateTime t0 = DateTime.Now;
                        List<FichaChart> todas = Explorador.Cargar(args[3], true, rep);
                        rep.Log("cargadas " + todas.Count + " en " + (DateTime.Now - t0).TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s");
                        FiltroExplorador fl = new FiltroExplorador { General = args.Length > 4 ? args[4] : "" };
                        string accion = null;
                        for (int i = 5; i < args.Length; i++)
                        {
                            string a = args[i];
                            int eq = a.IndexOf('=');
                            string k = eq > 0 ? a.Substring(0, eq) : a, v = eq > 0 ? a.Substring(eq + 1) : "";
                            Func<int, int?> parte = n => { string[] r = v.Split('-'); return n < r.Length && r[n].Length > 0 ? int.Parse(r[n]) : (int?)null; };
                            if (k == "a") fl.Artista = v;
                            else if (k == "c") fl.Cancion = v;
                            else if (k == "al") fl.Album = v;
                            else if (k == "ch") fl.Charter = v;
                            else if (k == "y") { fl.AnioDesde = parte(0); fl.AnioHasta = parte(1); }
                            else if (k == "g") { fl.GlobalDesde = parte(0); fl.GlobalHasta = parte(1); }
                            else if (k == "i") { fl.IntensidadDesde = parte(0); fl.IntensidadHasta = parte(1); }
                            else if (k == "ins") fl.Instrumento = Array.Find(InstrumentoExplorador.Todos, x => x.Nombre == v);
                            else if (k == "n") fl.Niveles = int.Parse(v);
                            else if (k == "v") fl.Video = int.Parse(v);
                            else accion = a;
                        }
                        t0 = DateTime.Now;
                        List<FichaChart> r2 = Explorador.Filtrar(todas, fl);
                        rep.Log("resultados " + r2.Count + " en " + (DateTime.Now - t0).TotalMilliseconds.ToString("0") + " ms");
                        foreach (FichaChart x in r2.GetRange(0, Math.Min(15, r2.Count)))
                        {
                            rep.Log(x.Coinciden + "/" + x.Puntos.ToString("0.0", CultureInfo.InvariantCulture) + " | " + x.Artista + " | " + x.Cancion
                                + " | " + x.Album + " | " + x.Anio + " | " + x.Charter + " | g=" + x.TextoGlobal + (x.GlobalCalculada ? "*" : "")
                                + " | int=" + x.TextoIntensidad + " | " + x.TextoNiveles + " | video=" + x.TextoVideo + " | " + x.Carpeta);
                        }
                        if (accion != null && r2.Count > 0)
                        {
                            List<FichaChart> una = new List<FichaChart> { r2[0] };
                            if (accion.StartsWith("editar:"))
                            {
                                EdicionChart ed = new EdicionChart();
                                foreach (string par in accion.Substring(7).Split(','))
                                {
                                    string[] kv = par.Split(new[] { '=' }, 2);
                                    if (kv[0] == "artist") ed.Artista = kv[1];
                                    else if (kv[0] == "name") ed.Cancion = kv[1];
                                    else if (kv[0] == "album") ed.Album = kv[1];
                                    else if (kv[0] == "year") ed.Anio = kv[1];
                                    else if (kv[0] == "cover") ed.Portada = kv[1];
                                    else if (kv[0] == "folder") ed.Carpeta = kv[1];
                                    else if (kv[0] == "auto") ed.CarpetaDesdeNombre = true;
                                }
                                rep.Log(Explorador.Editar(una, ed, rep), Nivel.Exito);
                            }
                            else if (accion.StartsWith("mover:")) rep.Log(Explorador.Mover(una, accion.Substring(6), rep), Nivel.Exito);
                            else if (accion == "borrarvideo" || accion == "bloquearvideo") rep.Log(Explorador.BorrarVideo(una, accion == "bloquearvideo", rep), Nivel.Exito);
                            else if (accion == "eliminar") rep.Log(Explorador.Eliminar(una, rep), Nivel.Exito);
                            FichaChart x = r2[0];
                            rep.Log("despues: " + x.Artista + " | " + x.Cancion + " | " + x.Album + " | " + x.Anio + " | video=" + x.TextoVideo + " | " + x.Ruta + " | " + x.Estado);
                        }
                    }
                    else if (que == "coolmod")
                    {
                        // coolmod buscar | coolmod <carpeta> [instalar] [sinfondos]
                        InstaladorMod.Publicado p = InstaladorMod.Consultar();
                        rep.Log("publicado: " + (p == null ? "sin conexion" : p.Commit));
                        List<string> l = args[3] == "buscar" ? InstaladorMod.BuscarCopias(CancellationToken.None) : new List<string> { args[3] };
                        for (int v = 0; v < 2; v++)
                        {
                            foreach (string c in l)
                            {
                                CopiaJuego j = InstaladorMod.Analizar(c, p);
                                rep.Log(j.Carpeta + " | " + j.Tipo + " | " + j.Version + " | " + j.TextoMod + " | cargador " + j.Cargador + " " + j.VersionCargador
                                    + " | problema: " + j.Problema + " | aviso: " + j.Aviso);
                            }
                            if (v == 1 || Array.IndexOf(args, "instalar") < 0) break;
                            try { rep.Log(InstaladorMod.Instalar(args[3], Array.IndexOf(args, "sinfondos") < 0, rep), Nivel.Exito); }
                            catch (Exception ex) { rep.Log("FALLO: " + ex.Message, Nivel.Error); }
                        }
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
