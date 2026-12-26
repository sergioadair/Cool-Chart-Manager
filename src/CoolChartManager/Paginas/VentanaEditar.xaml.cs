using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CoolChartManager.Core;
using CoolChartManager.Funciones;

namespace CoolChartManager.Paginas
{
    // Editar artista, cancion, album y año (en song.ini), la portada y el
    // nombre de la carpeta. Con varias canciones a la vez solo se escribe lo que se
    // cambie: un campo que se deja como estaba no toca nada.
    public partial class VentanaEditar : Window
    {
        private readonly List<FichaChart> fichas;
        private readonly Dictionary<TextBox, string> iniciales = new Dictionary<TextBox, string>();
        private bool cargando = true;

        public EdicionChart Resultado { get; private set; }

        public VentanaEditar(List<FichaChart> fichas)
        {
            InitializeComponent();
            this.fichas = fichas;
            bool una = fichas.Count == 1;
            txtTitulo.Text = una ? fichas[0].C.Titulo : "Edit " + fichas.Count + " songs";
            txtAyuda.Text = una
                ? "Changes are written to this song's song.ini; the cover is saved in its folder. Leave the folder name as it is to keep it."
                : "Only the fields you change are written; the others stay as they are in each song. A field that is empty here has different values in the selected songs.";
            Poner(txtArtista, fichas.Select(f => f.C.Artista));
            Poner(txtCancion, fichas.Select(f => f.C.Nombre));
            Poner(txtAlbum, fichas.Select(f => f.C.Album));
            Poner(txtAnio, fichas.Select(f => f.C.AnioTexto));
            if (una)
            {
                string actual = Portada.Actual(fichas[0].C.Carpeta);
                portada.Base(actual, actual == null ? "No cover" : "Current cover");
                Poner(txtCarpeta, new[] { fichas[0].C.NombreCarpeta });
                chkCarpetas.Visibility = Visibility.Collapsed;
            }
            else
            {
                portada.Base(null, "Each song keeps its cover");
                lblCarpeta.Visibility = Visibility.Collapsed;
                filaCarpeta.Visibility = Visibility.Collapsed;
            }
            cargando = false;
            Revisar();
            Loaded += delegate { txtArtista.Focus(); txtArtista.SelectAll(); };
        }

        private void Poner(TextBox t, IEnumerable<string> valores)
        {
            List<string> l = valores.Select(v => v ?? "").Distinct().ToList();
            string v0 = l.Count == 1 ? l[0] : "";
            t.Text = v0;
            iniciales[t] = v0;
        }

        // null si el campo no se toco
        private string Cambio(TextBox t)
        {
            string v = t.Text.Trim();
            return v == iniciales[t].Trim() ? null : v;
        }

        private void Campo_Changed(object sender, RoutedEventArgs e)
        {
            if (!cargando) Revisar();
        }

        private void Portada_Cambiada(object sender, EventArgs e)
        {
            Revisar();
        }

        private void UsarNombre_Click(object sender, RoutedEventArgs e)
        {
            txtCarpeta.Text = Texto.NombreArchivo(Texto.SinEtiquetas(txtArtista.Text.Trim()) + " - "
                + Texto.SinEtiquetas(txtCancion.Text.Trim()));
        }

        private void Revisar()
        {
            List<string> avisos = new List<string>();
            string carpeta = fichas.Count == 1 ? Cambio(txtCarpeta) : null;
            if (carpeta != null)
            {
                string limpio = Texto.NombreArchivo(carpeta);
                string destino = Path.Combine(Path.GetDirectoryName(fichas[0].C.Carpeta), limpio);
                if (limpio.Length == 0) avisos.Add("The folder name can't be empty.");
                else if (!string.Equals(limpio, fichas[0].C.NombreCarpeta, StringComparison.OrdinalIgnoreCase)
                         && Directory.Exists(destino)) avisos.Add("There is already a folder named \"" + limpio + "\" there.");
                else if (limpio != carpeta) avisos.Add("The folder will be named \"" + limpio + "\" (characters Windows doesn't allow were replaced).");
            }
            string anio = Cambio(txtAnio);
            if (anio != null && anio.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(anio, @"\d{4}"))
            {
                avisos.Add("The year doesn't have four digits: sorting by year won't use it.");
            }
            txtAviso.Text = string.Join("\n", avisos);
            txtAviso.Visibility = avisos.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            bool bloqueado = avisos.Any(a => a.StartsWith("There is already") || a.StartsWith("The folder name can't"));
            btnGuardar.IsEnabled = !bloqueado && Construir() != null;
        }

        private EdicionChart Construir()
        {
            EdicionChart e = new EdicionChart
            {
                Artista = Cambio(txtArtista),
                Cancion = Cambio(txtCancion),
                Album = Cambio(txtAlbum),
                Anio = Cambio(txtAnio),
                Portada = portada.Ruta
            };
            if (fichas.Count == 1)
            {
                string c = Cambio(txtCarpeta);
                if (c != null) e.Carpeta = Texto.NombreArchivo(c);
            }
            else
            {
                e.CarpetaDesdeNombre = chkCarpetas.IsChecked == true;
            }
            bool algo = e.Artista != null || e.Cancion != null || e.Album != null || e.Anio != null || e.Portada != null
                || e.Carpeta != null || e.CarpetaDesdeNombre;
            return algo ? e : null;
        }

        private void Guardar_Click(object sender, RoutedEventArgs e)
        {
            Resultado = Construir();
            if (Resultado == null) return;
            DialogResult = true;
        }
    }
}
