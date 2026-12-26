using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using CoolChartManager.Core;

namespace CoolChartManager.Funciones
{
    public enum TipoJuego
    {
        Ninguno,        // no es una carpeta de Clone Hero
        Il2Cpp,         // 1.1: el mod se carga con MelonLoader
        Mono4080,       // 1.0.0.4080: el mod es un Assembly-CSharp.dll parcheado
        NoCompatible    // Clone Hero, pero de una version sin mod
    }

    public enum EstadoMod { NoInstalado, AlDia, OtraVersion, SinComprobar }

    // Una copia de Clone Hero y lo que tiene puesto.
    public class CopiaJuego
    {
        public string Carpeta { get; set; }
        public TipoJuego Tipo;
        public string Version { get; set; }
        public bool VersionProbada;      // el mod se publico para esta version
        public EstadoMod Mod;
        public string Cargador;          // winmm.dll o version.dll, si es MelonLoader
        public Version VersionCargador;  // null: no esta, o esta incompleto
        public bool CargadorAntiguo;
        public string Problema;          // por que no se puede instalar, o null
        public string Aviso;             // algo que conviene saber antes

        public bool ModPuesto { get { return Mod != EstadoMod.NoInstalado; } }

        public string TextoMod
        {
            get
            {
                if (Tipo == TipoJuego.Ninguno || Tipo == TipoJuego.NoCompatible) return "Not supported";
                switch (Mod)
                {
                    case EstadoMod.NoInstalado: return "Not installed";
                    case EstadoMod.AlDia: return "Up to date";
                    case EstadoMod.OtraVersion: return "Update available";
                    default: return "Installed";
                }
            }
        }
    }

    // Instalar Cool Mod (github.com/sergioadair/Cool-Mod-For-CloneHero) en una
    // copia de Clone Hero, siguiendo los pasos de su README:
    //
    //   1.1        el paquete AllInOne (MelonLoader + mod + fondos) en la
    //              carpeta del juego. Si MelonLoader ya esta, no se toca; si
    //              el mod ya esta, solo se cambia su .dll.
    //   1.0.0.4080 Clone Hero_Data\Managed\Assembly-CSharp.dll, guardando antes
    //              el original al lado.
    //
    // Los archivos se bajan siempre del repositorio, asi que se instala lo
    // ultimo publicado. Primero se baja y se comprueba todo; solo despues se
    // toca el juego, y si algo falla a medias se deja como estaba.
    public static class InstaladorMod
    {
        public const string Repo = "sergioadair/Cool-Mod-For-CloneHero";
        private const string DirMod = "v1.1-final";
        private const string DllMod = "CloneHeroMod.dll";
        private const string Paquete = "CoolMod-v1.1-AllInOne.zip";
        private const string Dir4080 = "v1.0.0.4080-final";
        private const string DllJuego = "Assembly-CSharp.dll";
        public const string Respaldo = "Assembly-CSharp.dll.original";

        // El MelonLoader que trae el paquete, contra el que se compila el mod.
        private static readonly Version CargadorMinimo = new Version(0, 7, 3);

        private static readonly string[] VersionesProbadas = { "1.1.0.6142", "1.1.0.6161", "1.1.0.6169" };

        // Marca de compilacion (cabecera PE) del Assembly-CSharp.dll de la
        // 1.0.0.4080. Los editores de .dll la conservan, asi que identifica la
        // version aunque el archivo ya este modificado.
        private const uint Marca4080 = 0x9467FDCF;

        // --------------------------------------------------------- analizar --
        // La carpeta del juego a partir de lo que se elija: ella misma, la que
        // la contiene o Clone Hero_Data.
        public static string Resolver(string ruta)
        {
            if (string.IsNullOrWhiteSpace(ruta)) return null;
            try
            {
                ruta = Path.GetFullPath(ruta).TrimEnd('\\');
                foreach (string c in new[] { ruta, Path.Combine(ruta, "Clone Hero"), Path.GetDirectoryName(ruta) })
                {
                    if (c == null) continue;
                    if (c != ruta && !c.StartsWith(ruta, StringComparison.OrdinalIgnoreCase)
                        && !Path.GetFileName(ruta).Equals("Clone Hero_Data", StringComparison.OrdinalIgnoreCase)) continue;
                    if (File.Exists(Path.Combine(c, "Clone Hero.exe"))) return c;
                }
            }
            catch (Exception)
            {
            }
            return null;
        }

        // "ultimo" son los .dll publicados; null si no se pudieron consultar.
        public static CopiaJuego Analizar(string ruta, Publicado ultimo)
        {
            string carpeta = Resolver(ruta);
            CopiaJuego j = new CopiaJuego { Carpeta = carpeta ?? ruta, Version = "" };
            if (carpeta == null)
            {
                j.Problema = "Clone Hero.exe is not in this folder.";
                return j;
            }
            string datos = Path.Combine(carpeta, "Clone Hero_Data");
            if (File.Exists(Path.Combine(carpeta, "GameAssembly.dll"))) AnalizarIl2Cpp(j, datos, ultimo);
            else AnalizarMono(j, datos, ultimo);
            return j;
        }

        private static void AnalizarIl2Cpp(CopiaJuego j, string datos, Publicado ultimo)
        {
            j.Tipo = TipoJuego.Il2Cpp;
            try
            {
                j.Version = (Json.Cadena(Json.Objeto(Json.LeerArchivo(Path.Combine(datos, "version.json"))), "version") ?? "")
                    .TrimStart('v', 'V');
            }
            catch (Exception)
            {
            }
            j.VersionProbada = VersionesProbadas.Any(v => j.Version == v || j.Version.StartsWith(v + "-", StringComparison.Ordinal));
            List<string> avisos = new List<string>();
            if (!j.VersionProbada)
            {
                avisos.Add("Cool Mod has not been tested with this version of the game"
                    + (j.Version.Length > 0 ? " (" + j.Version + ")" : "") + ". It may not work.");
            }

            foreach (string n in new[] { "winmm.dll", "version.dll" })
            {
                if (j.Cargador == null && EsMelonLoader(Path.Combine(j.Carpeta, n))) j.Cargador = n;
            }
            string nucleo = Path.Combine(j.Carpeta, "MelonLoader", "net6", "MelonLoader.dll");
            if (j.Cargador != null && File.Exists(nucleo))
            {
                FileVersionInfo v = FileVersionInfo.GetVersionInfo(nucleo);
                j.VersionCargador = new Version(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart);
                j.CargadorAntiguo = j.VersionCargador < CargadorMinimo;
            }
            if (j.CargadorAntiguo)
            {
                avisos.Add("MelonLoader " + j.VersionCargador + " will be replaced with " + CargadorMinimo
                    + ", which is the one Cool Mod needs.");
            }
            // solo estorba si hay que poner el cargador: se escribiria encima
            string ajeno = Path.Combine(j.Carpeta, "winmm.dll");
            if ((j.VersionCargador == null || j.CargadorAntiguo) && File.Exists(ajeno) && !EsMelonLoader(ajeno))
            {
                j.Problema = "There is a winmm.dll from another program in the game folder, and MelonLoader needs that name.";
            }
            if (Directory.Exists(Path.Combine(j.Carpeta, "BepInEx")))
            {
                avisos.Add("This copy also has BepInEx. Two mod loaders in the same game can conflict.");
            }
            j.Aviso = avisos.Count > 0 ? string.Join("\n", avisos) : null;
            j.Mod = Comparar(RutaMod(j.Carpeta), ultimo == null ? null : ultimo.Mod);
            // sin su cargador, el mod esta copiado pero no funciona
            if (j.VersionCargador == null) j.Mod = EstadoMod.NoInstalado;
        }

        private static void AnalizarMono(CopiaJuego j, string datos, Publicado ultimo)
        {
            string dll = Path.Combine(datos, "Managed", DllJuego);
            if (MarcaPE(dll) != Marca4080)
            {
                j.Tipo = TipoJuego.NoCompatible;
                j.Problema = "Cool Mod only supports Clone Hero 1.1 and 1.0.0.4080, and this copy is another version.";
                return;
            }
            j.Tipo = TipoJuego.Mono4080;
            j.Version = "1.0.0.4080-final";
            j.VersionProbada = true;
            j.Mod = EsModificado(dll) ? Comparar(dll, ultimo == null ? null : ultimo.Dll4080) : EstadoMod.NoInstalado;
        }

        private static string RutaMod(string carpeta)
        {
            return Path.Combine(carpeta, "Mods", DllMod);
        }

        private static EstadoMod Comparar(string dll, string sha)
        {
            if (!File.Exists(dll)) return EstadoMod.NoInstalado;
            if (sha == null) return EstadoMod.SinComprobar;
            try { return ShaGit(File.ReadAllBytes(dll)) == sha ? EstadoMod.AlDia : EstadoMod.OtraVersion; }
            catch (IOException) { return EstadoMod.SinComprobar; }
        }

        private static bool EsMelonLoader(string ruta)
        {
            if (!File.Exists(ruta)) return false;
            string p = FileVersionInfo.GetVersionInfo(ruta).ProductName;
            return p != null && p.StartsWith("MelonLoader", StringComparison.OrdinalIgnoreCase);
        }

        private static uint MarcaPE(string dll)
        {
            try
            {
                using (BinaryReader r = new BinaryReader(File.OpenRead(dll)))
                {
                    r.BaseStream.Position = 0x3C;
                    r.BaseStream.Position = r.ReadInt32() + 8;
                    return r.ReadUInt32();
                }
            }
            catch (Exception)
            {
                return 0;
            }
        }

        // Alguna version del mod: todas llevan estas clases nuestras.
        private static bool EsModificado(string dll)
        {
            string t = Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(dll));
            return t.IndexOf("DifficultyCalculator", StringComparison.Ordinal) >= 0
                || t.IndexOf("CustomBackgrounds", StringComparison.Ordinal) >= 0
                || t.IndexOf("CustomSfx", StringComparison.Ordinal) >= 0;
        }

        // ------------------------------------------------- lo ya instalado --
        // Copias de Clone Hero en los sitios donde se suelen dejar. Con tope
        // de tiempo: es una ayuda, siempre se puede elegir la carpeta a mano.
        public static List<string> BuscarCopias(CancellationToken ct)
        {
            List<string> raices = new List<string>();
            foreach (Environment.SpecialFolder f in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments,
                Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
            {
                raices.Add(Environment.GetFolderPath(f));
            }
            string perfil = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            raices.Add(Path.Combine(perfil, "Downloads"));
            raices.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"));
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                if (d.DriveType != DriveType.Fixed) continue;
                foreach (string n in new[] { "Games", "Juegos", "Clone Hero" }) raices.Add(Path.Combine(d.Name, n));
            }
            List<string> salida = new List<string>();
            Stopwatch reloj = Stopwatch.StartNew();
            Queue<KeyValuePair<string, int>> cola = new Queue<KeyValuePair<string, int>>();
            foreach (string r in raices.Where(r => !string.IsNullOrEmpty(r)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (Directory.Exists(r)) cola.Enqueue(new KeyValuePair<string, int>(r, 0));
            }
            while (cola.Count > 0 && reloj.Elapsed.TotalSeconds < 8 && !ct.IsCancellationRequested)
            {
                KeyValuePair<string, int> c = cola.Dequeue();
                if (File.Exists(Path.Combine(c.Key, "Clone Hero.exe")))
                {
                    salida.Add(c.Key);
                    continue;
                }
                if (c.Value >= 4) continue;
                foreach (string s in Biblioteca.Subcarpetas(c.Key)) cola.Enqueue(new KeyValuePair<string, int>(s, c.Value + 1));
            }
            return salida.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // --------------------------------------------------- lo publicado ----
        // Los identificadores (SHA de git) de los archivos del ultimo commit.
        // Sirven para saber si lo instalado esta al dia y para comprobar que
        // lo descargado llego entero.
        public class Publicado
        {
            public string Commit;
            public string Mod, Zip, Dll4080;
            internal DateTime Cuando;
        }

        private static Publicado memoria;

        // null si no hay conexion o GitHub no responde.
        public static Publicado Consultar()
        {
            Publicado p = memoria;
            if (p != null && (DateTime.Now - p.Cuando).TotalMinutes < 5) return p;
            try
            {
                p = new Publicado { Cuando = DateTime.Now };
                string api = "https://api.github.com/repos/" + Repo;
                p.Commit = Pedir(api + "/commits/main", "application/vnd.github.sha").Trim();
                Dictionary<string, string> a = Listar(api + "/contents/" + DirMod + "?ref=" + p.Commit);
                Dictionary<string, string> b = Listar(api + "/contents/" + Dir4080 + "?ref=" + p.Commit);
                a.TryGetValue(DllMod, out p.Mod);
                a.TryGetValue(Paquete, out p.Zip);
                b.TryGetValue(DllJuego, out p.Dll4080);
                memoria = p;
                return p;
            }
            catch (Exception ex)
            {
                Log.AlArchivo("could not check the latest Cool Mod: " + ex.GetBaseException().Message, Nivel.Aviso);
                return null;
            }
        }

        private static Dictionary<string, string> Listar(string url)
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            foreach (object o in Json.Lista(Json.Leer(Pedir(url, "application/vnd.github+json"))))
            {
                Dictionary<string, object> x = Json.Objeto(o);
                if (x != null) d[Json.Cadena(x, "name")] = Json.Cadena(x, "sha");
            }
            return d;
        }

        private static string Pedir(string url, string acepta)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288;
            using (HttpClient cli = new HttpClient())
            {
                cli.Timeout = TimeSpan.FromSeconds(20);
                cli.DefaultRequestHeaders.UserAgent.ParseAdd("CoolChartManager/1.0");
                cli.DefaultRequestHeaders.Accept.ParseAdd(acepta);
                using (HttpResponseMessage r = cli.GetAsync(url).Result)
                {
                    r.EnsureSuccessStatusCode();
                    return r.Content.ReadAsStringAsync().Result;
                }
            }
        }

        private static string ShaGit(byte[] datos)
        {
            using (SHA1 sha = SHA1.Create())
            {
                byte[] cab = Encoding.ASCII.GetBytes("blob " + datos.Length + "\0");
                sha.TransformBlock(cab, 0, cab.Length, null, 0);
                sha.TransformFinalBlock(datos, 0, datos.Length);
                return BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
            }
        }

        private static byte[] Descargar(string dir, string nombre, string sha, string tmp, Publicado p, IReporte rep)
        {
            string destino = Path.Combine(tmp, nombre + ".part");
            string motivo = "";
            // GitHub a veces responde 503 a un commit concreto; la rama esta
            // en su cache y suele ir. Da igual de donde venga: se comprueba.
            for (int intento = 0; intento < 4; intento++)
            {
                if (intento > 0)
                {
                    rep.Log(nombre + ": " + motivo + " Retrying...", Nivel.Detalle);
                    rep.Progreso(-1, "GitHub is busy, retrying...");
                    if (rep.Cancelacion.WaitHandle.WaitOne(1500 * intento)) throw new CanceladoException();
                }
                string url = "https://raw.githubusercontent.com/" + Repo + "/" + (intento % 2 == 0 ? p.Commit : "main") + "/" + dir + "/" + nombre;
                rep.Log("Downloading " + url, Nivel.Detalle);
                try
                {
                    Herramientas.DescargarArchivo(url, destino, nombre, rep);
                    byte[] datos = File.ReadAllBytes(destino);
                    if (sha != null && ShaGit(datos) == sha) return datos;
                    motivo = "the file did not arrive complete.";
                }
                catch (Exception ex)
                {
                    if (rep.Cancelacion.IsCancellationRequested) throw new CanceladoException();
                    Exception b = ex.GetBaseException();
                    if (!(b is HttpRequestException || b is WebException || b is IOException || b is OperationCanceledException
                        || b is System.Net.Sockets.SocketException)) throw;
                    motivo = b.Message;
                }
            }
            throw new IOException("Could not download " + nombre + " from GitHub (" + motivo.TrimEnd('.') + "). Nothing was changed. Try again in a few minutes.");
        }

        // --------------------------------------------------------- instalar --
        public static string Instalar(string ruta, bool fondos, IReporte rep)
        {
            rep.Progreso(-1, "Checking the latest Cool Mod...");
            Publicado p = Consultar();
            if (p == null) throw new IOException("Could not reach GitHub to download Cool Mod. Check your internet connection and try again.");
            CopiaJuego j = Analizar(ruta, p);
            if (j.Problema != null) throw new InvalidOperationException(j.Problema);
            if (Abierto(j.Carpeta)) throw new InvalidOperationException("Clone Hero is running. Close it and try again.");
            ProbarEscritura(j.Carpeta);

            string tmp = Path.Combine(Herramientas.CarpetaDatos, "coolmod-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmp);
            try
            {
                return j.Tipo == TipoJuego.Mono4080 ? Instalar4080(j, fondos, tmp, p, rep) : InstalarIl2Cpp(j, fondos, tmp, p, rep);
            }
            finally
            {
                try { Directory.Delete(tmp, true); } catch (Exception) { }
            }
        }

        private static string InstalarIl2Cpp(CopiaJuego j, bool fondos, string tmp, Publicado p, IReporte rep)
        {
            bool cargador = j.VersionCargador == null || j.CargadorAntiguo;
            Cambios c = new Cambios(Path.Combine(tmp, "antes"));
            if (!cargador && j.ModPuesto)
            {
                // ya esta todo: solo cambia el .dll
                byte[] dll = Descargar(DirMod, DllMod, p.Mod, tmp, p, rep);
                c.Hacer(() => c.Escribir(RutaMod(j.Carpeta), dll));
                rep.Log("Mods\\" + DllMod + " updated.");
                return "Cool Mod was updated to the latest version.";
            }

            byte[] zip = Descargar(DirMod, Paquete, p.Zip, tmp, p, rep);
            int n = 0;
            rep.Progreso(-1, "Installing...");
            using (ZipArchive a = new ZipArchive(new MemoryStream(zip)))
            {
                if (a.GetEntry("Mods/" + DllMod) == null && !a.Entries.Any(e => e.FullName.Replace('\\', '/') == "Mods/" + DllMod))
                {
                    throw new IOException("the Cool Mod package doesn't have the expected files");
                }
                c.Hacer(() =>
                {
                    // un MelonLoader viejo como version.dll cargaria a la vez que el nuevo
                    if (cargador && j.Cargador == "version.dll") c.Quitar(Path.Combine(j.Carpeta, "version.dll"));
                    foreach (ZipArchiveEntry e in a.Entries)
                    {
                        if (rep.Cancelacion.IsCancellationRequested) throw new CanceladoException();
                        string r = e.FullName.Replace('\\', '/');
                        if (r.EndsWith("/", StringComparison.Ordinal) || r.Contains("..") || r.Contains(":")) continue;
                        bool deCargador = r == "winmm.dll" || r.StartsWith("MelonLoader/", StringComparison.Ordinal);
                        bool deMod = r.StartsWith("Mods/", StringComparison.Ordinal) || r.StartsWith("Plugins/", StringComparison.Ordinal);
                        bool deDatos = r.StartsWith("UserData/CoolMod/", StringComparison.Ordinal);
                        if (!deMod && !deDatos && !(deCargador && cargador)) continue;
                        if (deDatos && !fondos && r.IndexOf("/Menu Backgrounds/", StringComparison.Ordinal) >= 0) continue;
                        string destino = Path.Combine(j.Carpeta, r.Replace('/', '\\'));
                        if (deDatos && File.Exists(destino)) continue;
                        c.Escribir(destino, Leer(e));
                        n++;
                    }
                });
            }
            rep.Log("Files copied: " + n + (cargador ? " (with MelonLoader " + CargadorMinimo + ")" : " (MelonLoader " + j.VersionCargador + " was already there)"));
            return "Cool Mod was installed."
                + (cargador ? "\n\nThe first time you open the game it takes a couple of minutes and needs internet. That only happens once." : "");
        }

        private static string Instalar4080(CopiaJuego j, bool fondos, string tmp, Publicado p, IReporte rep)
        {
            string dll = Path.Combine(j.Carpeta, "Clone Hero_Data", "Managed", DllJuego);
            string original = Path.Combine(Path.GetDirectoryName(dll), Respaldo);
            bool actualizar = j.ModPuesto;
            byte[] nuevo = Descargar(Dir4080, DllJuego, p.Dll4080, tmp, p, rep);
            // los sonidos y fondos van en el paquete de la 1.1
            byte[] zip = actualizar ? null : Descargar(DirMod, Paquete, p.Zip, tmp, p, rep);
            Cambios c = new Cambios(Path.Combine(tmp, "antes"));
            string custom = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Clone Hero", "Custom");
            c.Hacer(() =>
            {
                if (!actualizar) c.Escribir(original, File.ReadAllBytes(dll));
                c.Escribir(dll, nuevo);
                if (zip == null) return;
                using (ZipArchive a = new ZipArchive(new MemoryStream(zip)))
                {
                    foreach (ZipArchiveEntry e in a.Entries)
                    {
                        string[] t = e.FullName.Replace('\\', '/').Split('/');
                        // UserData/CoolMod/<Sounds o Menu Backgrounds>/<archivo>
                        if (t.Length != 4 || t[0] != "UserData" || t[1] != "CoolMod" || t[3].Length == 0) continue;
                        if (t[2] != "Sounds" && !(fondos && t[2] == "Menu Backgrounds")) continue;
                        string destino = Path.Combine(custom, t[2], t[3]);
                        if (!File.Exists(destino)) c.Escribir(destino, Leer(e));
                    }
                }
            });
            rep.Log((actualizar ? "Updated " : "Replaced ") + dll);
            if (actualizar) return "Cool Mod was updated to the latest version.";
            rep.Log("Original kept as " + original);
            return "Cool Mod was installed.\n\nThe original game file was kept next to it as " + Respaldo + ".";
        }

        private static byte[] Leer(ZipArchiveEntry e)
        {
            using (Stream s = e.Open())
            using (MemoryStream m = new MemoryStream())
            {
                s.CopyTo(m);
                return m.ToArray();
            }
        }

        private static bool Abierto(string carpeta)
        {
            foreach (Process p in Process.GetProcessesByName("Clone Hero"))
            {
                using (p)
                {
                    try
                    {
                        if (Path.GetDirectoryName(p.MainModule.FileName).Equals(carpeta, StringComparison.OrdinalIgnoreCase)) return true;
                    }
                    catch (Win32Exception)
                    {
                        return true;      // no deja mirar: mejor suponer que es esta
                    }
                    catch (InvalidOperationException)
                    {
                    }
                }
            }
            return false;
        }

        private static void ProbarEscritura(string carpeta)
        {
            string f = Path.Combine(carpeta, "ccm-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(f, "");
                File.Delete(f);
            }
            catch (UnauthorizedAccessException)
            {
                throw new IOException("Windows doesn't allow writing to " + carpeta
                    + ". Close Cool Chart Manager and open it with \"Run as administrator\", or move the game to another folder.");
            }
        }

        // Los cambios hechos en el juego, para deshacerlos si algo falla.
        private class Cambios
        {
            private readonly string guardados;
            private readonly List<string> nuevos = new List<string>();
            private readonly List<string> carpetas = new List<string>();
            private readonly List<KeyValuePair<string, string>> previos = new List<KeyValuePair<string, string>>();

            public Cambios(string guardados)
            {
                this.guardados = guardados;
                Directory.CreateDirectory(guardados);
            }

            public void Hacer(Action accion)
            {
                try
                {
                    accion();
                }
                catch (Exception)
                {
                    Deshacer();
                    throw;
                }
            }

            public void Escribir(string destino, byte[] datos)
            {
                CrearCarpeta(Path.GetDirectoryName(destino));
                if (File.Exists(destino)) Guardar(destino);
                else nuevos.Add(destino);
                File.WriteAllBytes(destino, datos);
            }

            public void Quitar(string ruta)
            {
                Guardar(ruta);
                File.Delete(ruta);
            }

            private void Guardar(string ruta)
            {
                string copia = Path.Combine(guardados, previos.Count.ToString());
                File.Copy(ruta, copia);
                previos.Add(new KeyValuePair<string, string>(ruta, copia));
                FileAttributes a = File.GetAttributes(ruta);
                if ((a & FileAttributes.ReadOnly) != 0) File.SetAttributes(ruta, a & ~FileAttributes.ReadOnly);
            }

            private void CrearCarpeta(string d)
            {
                if (Directory.Exists(d)) return;
                CrearCarpeta(Path.GetDirectoryName(d));
                Directory.CreateDirectory(d);
                carpetas.Add(d);
            }

            private void Deshacer()
            {
                foreach (string f in nuevos)
                {
                    try { File.Delete(f); } catch (Exception) { }
                }
                foreach (KeyValuePair<string, string> kv in previos)
                {
                    try { File.Copy(kv.Value, kv.Key, true); }
                    catch (Exception ex) { Log.Error("Could not restore " + kv.Key + ": " + ex.Message); }
                }
                for (int i = carpetas.Count - 1; i >= 0; i--)
                {
                    try { Directory.Delete(carpetas[i]); } catch (Exception) { }
                }
            }
        }
    }
}
