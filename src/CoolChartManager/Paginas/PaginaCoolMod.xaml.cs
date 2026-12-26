using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using CoolChartManager.Core;
using CoolChartManager.Funciones;

namespace CoolChartManager.Paginas
{
    public partial class PaginaCoolMod : UserControl
    {
        private CopiaJuego juego;
        private int turno;          // para descartar analisis que ya no valen
        private bool buscado;

        public PaginaCoolMod()
        {
            InitializeComponent();
            carpeta.RutaCambiada += delegate { Analizar(); };
            tarea.OcupadoCambio += delegate { Bloquear(); };
            Loaded += delegate
            {
                if (buscado) return;
                buscado = true;
                Analizar();
                Buscar();
            };
        }

        private void Bloquear()
        {
            opciones.IsEnabled = !tarea.Ocupado;
            tabla.IsEnabled = !tarea.Ocupado;
            btnInstalar.IsEnabled = !tarea.Ocupado && juego != null && juego.Problema == null;
        }

        // ------------------------------------------------- copia elegida ----
        private async void Analizar()
        {
            int mio = ++turno;
            string ruta = carpeta.Ruta;
            juego = null;
            Bloquear();
            if (ruta.Length == 0)
            {
                Mostrar("Choose the copy of Clone Hero to install Cool Mod in.", "Pick one from the list below or browse for its folder.", null);
                return;
            }
            // primero sin red, que es inmediato; luego, si esta al dia
            CopiaJuego j = await Task.Run(() => InstaladorMod.Analizar(ruta, null));
            if (mio != turno) return;
            Mostrar(j, true);
            if (j.Problema != null) return;
            InstaladorMod.Publicado p = await Task.Run(() => InstaladorMod.Consultar());
            if (p != null) j = await Task.Run(() => InstaladorMod.Analizar(ruta, p));
            if (mio != turno) return;
            Mostrar(j, false);
        }

        private void Mostrar(string estado, string detalle, string aviso)
        {
            txtEstado.Text = estado;
            txtDetalle.Text = detalle ?? "";
            txtDetalle.Visibility = string.IsNullOrEmpty(detalle) ? Visibility.Collapsed : Visibility.Visible;
            txtAviso.Text = aviso ?? "";
            txtAviso.Visibility = string.IsNullOrEmpty(aviso) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void Mostrar(CopiaJuego j, bool comprobando)
        {
            juego = j;
            bool nueva = !j.ModPuesto;
            chkFondos.Visibility = j.Problema == null && nueva ? Visibility.Visible : Visibility.Collapsed;
            btnInstalar.Content = nueva ? "Install" : j.Mod == EstadoMod.AlDia ? "Reinstall" : "Update";
            Bloquear();
            if (j.Problema != null)
            {
                Mostrar("Cool Mod can't be installed here.", j.Problema, null);
                return;
            }
            string version = "Clone Hero " + (j.Version.Length > 0 ? j.Version : "(unknown version)");
            string mod = nueva ? "Cool Mod is not installed"
                : j.Mod == EstadoMod.AlDia ? "Cool Mod is up to date"
                : j.Mod == EstadoMod.OtraVersion ? "there is a newer Cool Mod"
                : comprobando ? "Cool Mod is installed, checking for updates..."
                : "Cool Mod is installed (could not check for updates)";
            string que;
            if (j.Tipo == TipoJuego.Mono4080)
            {
                que = nueva ? "It will replace Assembly-CSharp.dll and keep the original next to it as " + InstaladorMod.Respaldo + "."
                    : "Only Assembly-CSharp.dll changes.";
            }
            else if (!nueva && !j.CargadorAntiguo) que = "Only the mod's file changes; your settings stay.";
            else if (j.VersionCargador != null && !j.CargadorAntiguo) que = "MelonLoader " + j.VersionCargador + " is already there, so only the mod is added.";
            else que = "It will add MelonLoader (which loads the mod) and Cool Mod. No game file is changed.";
            Mostrar(version + ": " + mod + ".", que, j.Aviso);
        }

        private async void Instalar_Click(object sender, RoutedEventArgs e)
        {
            CopiaJuego j = juego;
            if (j == null || j.Problema != null || tarea.Ocupado) return;
            bool nueva = !j.ModPuesto;
            if (MessageBox.Show(Window.GetWindow(this), (nueva ? "Install Cool Mod in:" : "Update Cool Mod in:") + "\n" + j.Carpeta
                    + "\n\n" + txtDetalle.Text + (j.Aviso != null ? "\n\n" + j.Aviso : "") + "\n\nContinue?", "Install Cool Mod",
                    MessageBoxButton.YesNo, j.Aviso != null ? MessageBoxImage.Warning : MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            bool fondos = chkFondos.IsChecked == true;
            await tarea.Ejecutar(nueva ? "Installing Cool Mod" : "Updating Cool Mod", rep => InstaladorMod.Instalar(j.Carpeta, fondos, rep));
            Analizar();
            Buscar();
        }

        // --------------------------------------------- copias encontradas ----
        private void Buscar_Click(object sender, RoutedEventArgs e) { Buscar(); }

        private async void Buscar()
        {
            btnBuscar.IsEnabled = false;
            txtCopias.Text = "Looking for copies of Clone Hero on this PC...";
            List<CopiaJuego> l = await Task.Run(() =>
            {
                List<string> rutas = InstaladorMod.BuscarCopias(CancellationToken.None);
                InstaladorMod.Publicado p = rutas.Count > 0 ? InstaladorMod.Consultar() : null;
                return rutas.Select(r => InstaladorMod.Analizar(r, p)).ToList();
            });
            tabla.ItemsSource = l;
            txtCopias.Text = l.Count == 0 ? "No copies found in the usual folders. Use Browse to choose yours."
                : l.Count == 1 ? "1 copy of Clone Hero found. Click it to choose it."
                : l.Count + " copies of Clone Hero found. Click one to choose it.";
            btnBuscar.IsEnabled = true;
        }

        private void Tabla_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            CopiaJuego c = tabla.SelectedItem as CopiaJuego;
            if (c != null && c.Carpeta != carpeta.Ruta) carpeta.Ruta = c.Carpeta;
        }

        private void Repo_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start("https://github.com/" + InstaladorMod.Repo); } catch (Exception) { }
        }
    }
}
