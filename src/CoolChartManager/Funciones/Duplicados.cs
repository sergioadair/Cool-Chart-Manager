using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using CoolChartManager.Core;
using Microsoft.VisualBasic.FileIO;

namespace CoolChartManager.Funciones
{
    public class FilaDuplicado : INotifyPropertyChanged
    {
        private bool eliminar;
        private string estado = "";

        public string Grupo { get; set; }
        public string Titulo { get; set; }        // solo en la primera fila de cada grupo
        public int NumeroGrupo;
        public bool GrupoPar { get { return NumeroGrupo % 2 == 0; } }
        public string Artista { get; set; }
        public string Cancion { get; set; }
        public string Carpeta { get; set; }
        public string Charter { get; set; }
        public string Video { get; set; }
        public string Tamano { get; set; }
        public string Fecha { get; set; }
        public string Motivo { get; set; }
        public string Ruta;

        public bool Eliminar
        {
            get { return eliminar; }
            set { eliminar = value; Cambio("Eliminar"); }
        }

        public string Estado
        {
            get { return estado; }
            set { estado = value; Cambio("Estado"); }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        private void Cambio(string p) { PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p)); }
    }

    // Canciones repetidas: mismo nombre y mismo artista (sin distinguir
    // mayusculas, acentos ni signos).
    //
    // Las reglas para proponer cual borrar son las del script:
    //   A. si hay versiones DLC y no DLC, sobran las DLC;
    //   B. si todas son DLC y las hay de Guitar Hero y de Rock Band, sobran
    //      las de Rock Band;
    //   C. si no, no se propone nada: decide el usuario.
    // El script borraba directamente; aqui solo se marcan, se pueden cambiar
    // y por defecto van a la papelera de reciclaje.
    public static class Duplicados
    {
        public static List<FilaDuplicado> Buscar(string raiz, bool recursivo, bool ignorarParentesis, IReporte rep)
        {
            rep.Progreso(-1, "Buscando canciones...");
            List<string> carpetas = Biblioteca.Canciones(raiz, recursivo, rep.Cancelacion,
                d => rep.Progreso(-1, "Buscando canciones... " + Biblioteca.Relativa(raiz, d)));
            rep.Log("Canciones encontradas: " + carpetas.Count);
            Dictionary<string, List<Cancion>> grupos = new Dictionary<string, List<Cancion>>();
            for (int i = 0; i < carpetas.Count; i++)
            {
                if (rep.Cancelacion.IsCancellationRequested) throw new CanceladoException();
                if (i % 25 == 0) rep.Progreso((double)i / carpetas.Count, "Leyendo song.ini " + (i + 1) + " de " + carpetas.Count);
                Cancion c;
                try { c = Cancion.Leer(carpetas[i]); }
                catch (Exception ex)
                {
                    rep.Log("No se pudo leer " + carpetas[i] + ": " + ex.Message, Nivel.Aviso);
                    continue;
                }
                string n = Texto.Clave(c.Nombre, ignorarParentesis);
                string a = Texto.Clave(c.Artista, ignorarParentesis);
                if (n.Length == 0) continue;
                string k = n + "|" + a;
                List<Cancion> l;
                if (!grupos.TryGetValue(k, out l)) grupos[k] = l = new List<Cancion>();
                l.Add(c);
            }

            List<FilaDuplicado> salida = new List<FilaDuplicado>();
            int num = 0;
            foreach (List<Cancion> g in grupos.Values
                .Where(g => g.Count > 1)
                .OrderBy(g => g[0].ArtistaLimpio, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(g => g[0].NombreLimpio, StringComparer.CurrentCultureIgnoreCase))
            {
                if (rep.Cancelacion.IsCancellationRequested) throw new CanceladoException();
                num++;
                string titulo = g[0].ArtistaLimpio + " - " + g[0].NombreLimpio;
                List<FilaDuplicado> filas = new List<FilaDuplicado>();
                foreach (Cancion c in g.OrderBy(x => x.Carpeta, StringComparer.OrdinalIgnoreCase))
                {
                    string video = Biblioteca.VideoDeFondo(c.Carpeta);
                    filas.Add(new FilaDuplicado
                    {
                        Grupo = titulo + "   (" + g.Count + " copias)",
                        NumeroGrupo = num,
                        Ruta = c.Carpeta,
                        Artista = c.ArtistaLimpio,
                        Cancion = c.NombreLimpio,
                        Carpeta = Biblioteca.Relativa(raiz, c.Carpeta),
                        Charter = Texto.SinEtiquetas(c.Charter),
                        Video = video != null ? "Sí" : "",
                        Tamano = Texto.Tamano(Biblioteca.TamanoCarpeta(c.Carpeta)),
                        Fecha = c.Creado == DateTime.MinValue ? "" : c.Creado.ToString("yyyy-MM-dd"),
                        Motivo = ""
                    });
                }
                filas[0].Titulo = titulo + "  (" + g.Count + ")";
                Proponer(filas);
                salida.AddRange(filas);
            }
            rep.Log("Grupos de canciones repetidas: " + num + " (" + salida.Count + " carpetas).");
            return salida;
        }

        private static bool EsDlc(FilaDuplicado f) { return f.Ruta.IndexOf("dlc", StringComparison.OrdinalIgnoreCase) >= 0; }
        private static bool EsGh(FilaDuplicado f) { return f.Ruta.IndexOf("guitar hero", StringComparison.OrdinalIgnoreCase) >= 0; }
        private static bool EsRb(FilaDuplicado f) { return f.Ruta.IndexOf("rock band", StringComparison.OrdinalIgnoreCase) >= 0; }

        private static void Proponer(List<FilaDuplicado> g)
        {
            List<FilaDuplicado> dlc = g.Where(EsDlc).ToList();
            List<FilaDuplicado> noDlc = g.Where(f => !EsDlc(f)).ToList();
            if (dlc.Count > 0 && noDlc.Count > 0)
            {
                foreach (FilaDuplicado f in dlc) { f.Eliminar = true; f.Motivo = "DLC (hay versión no DLC)"; }
                foreach (FilaDuplicado f in noDlc) f.Motivo = "Se conserva (no DLC)";
                return;
            }
            if (dlc.Count == g.Count)
            {
                List<FilaDuplicado> gh = dlc.Where(EsGh).ToList();
                List<FilaDuplicado> rb = dlc.Where(EsRb).ToList();
                if (gh.Count > 0 && rb.Count > 0)
                {
                    foreach (FilaDuplicado f in rb) { f.Eliminar = true; f.Motivo = "Rock Band (hay versión Guitar Hero)"; }
                    foreach (FilaDuplicado f in gh) if (!f.Eliminar) f.Motivo = "Se conserva (Guitar Hero)";
                    return;
                }
            }
            foreach (FilaDuplicado f in g) f.Motivo = "Sin regla: decide tú";
        }

        // Grupos en los que se marcaron TODAS las copias: se perderia la
        // cancion entera, asi que no se deja seguir.
        public static List<string> GruposSinCopia(List<FilaDuplicado> filas)
        {
            return filas.GroupBy(f => f.NumeroGrupo)
                .Where(g => g.All(f => f.Eliminar))
                .Select(g => g.First().Grupo)
                .ToList();
        }

        public static string Eliminar(List<FilaDuplicado> filas, bool papelera, IReporte rep)
        {
            List<FilaDuplicado> marcadas = filas.Where(f => f.Eliminar && f.Estado != "Eliminada").ToList();
            int hechas = 0, errores = 0;
            for (int i = 0; i < marcadas.Count; i++)
            {
                if (rep.Cancelacion.IsCancellationRequested) throw new CanceladoException();
                FilaDuplicado f = marcadas[i];
                rep.Progreso((double)i / marcadas.Count, "Eliminando " + (i + 1) + " de " + marcadas.Count + ": " + f.Carpeta);
                try
                {
                    if (Directory.Exists(f.Ruta))
                    {
                        if (papelera)
                        {
                            FileSystem.DeleteDirectory(f.Ruta, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                        }
                        else
                        {
                            foreach (string a in Directory.GetFiles(f.Ruta, "*", System.IO.SearchOption.AllDirectories))
                            {
                                File.SetAttributes(a, FileAttributes.Normal);
                            }
                            Directory.Delete(f.Ruta, true);
                        }
                    }
                    hechas++;
                    f.Estado = "Eliminada";
                    rep.Log("Eliminada" + (papelera ? " (papelera)" : "") + ": " + f.Ruta, Nivel.Detalle);
                }
                catch (Exception ex)
                {
                    errores++;
                    f.Estado = "Error";
                    rep.Log("Error al eliminar " + f.Ruta + ": " + ex.Message, Nivel.Error);
                }
            }
            string msg = hechas + " carpeta(s) eliminada(s)" + (papelera ? " (están en la papelera de reciclaje)" : "")
                + (errores > 0 ? "; " + errores + " con error (ver registro)." : ".")
                + (hechas > 0 ? "\n\nReescanea las canciones en Clone Hero." : "");
            if (errores > 0 && hechas == 0) throw new IOException(msg);
            return msg;
        }
    }
}
