using System.Collections.Generic;
using System.Linq;
using System.Windows;
using CoolChartManager.Funciones;

namespace CoolChartManager.Paginas
{
    // Album, año y portada de las canciones que se van a generar. Con varias
    // a la vez (un disco entero) solo se aplica lo que se cambie.
    public partial class VentanaAlbum : Window
    {
        private readonly List<FilaConVideo> filas;
        private readonly string album, anio, imagen;

        public VentanaAlbum(List<FilaConVideo> filas)
        {
            InitializeComponent();
            this.filas = filas;
            bool una = filas.Count == 1;
            txtTitulo.Text = una ? filas[0].Etiqueta : filas.Count + " songs";
            txtAyuda.Text = "All optional: what you leave empty keeps its default value."
                + (una ? "" : " Only what you change here is applied. A field that is empty may have different values in the selected songs.");
            album = Comun(filas.Select(f => f.Album));
            anio = Comun(filas.Select(f => f.Anio));
            imagen = Comun(filas.Select(f => f.Portada));
            txtAlbum.Text = album;
            txtAnio.Text = anio;
            portada.Ruta = imagen;
            if (!una && imagen.Length == 0 && filas.Any(f => f.Portada.Length > 0)) portada.Base(null, "Different covers");
            Loaded += delegate { txtAlbum.Focus(); txtAlbum.SelectAll(); };
        }

        private static string Comun(IEnumerable<string> valores)
        {
            List<string> l = valores.Distinct().ToList();
            return l.Count == 1 ? l[0] : "";
        }

        private void Aplicar_Click(object sender, RoutedEventArgs e)
        {
            string a = txtAlbum.Text.Trim(), y = txtAnio.Text.Trim(), p = portada.Ruta ?? "";
            if (y != anio && !GenerarCharts.AnioValido(y))
            {
                MessageBox.Show(this, "The year must have four digits, like 1999.", "Album details", MessageBoxButton.OK, MessageBoxImage.Information);
                txtAnio.Focus();
                return;
            }
            foreach (FilaConVideo f in filas)
            {
                if (a != album) f.Album = a;
                if (y != anio) f.Anio = y;
                if (p != imagen) f.Portada = p;
            }
            DialogResult = true;
        }
    }
}
