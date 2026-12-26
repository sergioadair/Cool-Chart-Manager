using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CoolChartManager.Core;
using Microsoft.Win32;

namespace CoolChartManager.Paginas
{
    // Miniatura con boton para elegir la imagen de la portada. Admite
    // arrastrar una imagen encima.
    public class SelectorPortada : StackPanel
    {
        private readonly Image imagen = new Image { Stretch = Stretch.Uniform };
        private readonly Border marco;
        private readonly Button elegir = new Button { Content = "Choose image..." };
        private readonly Button quitar = new Button { Content = "Clear", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        private readonly TextBlock nombre = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0),
            MaxWidth = 170, TextTrimming = TextTrimming.CharacterEllipsis };
        private string ruta;
        private string rutaBase, textoBase = "";

        public double Lado { get { return marco.Width; } set { marco.Width = value; marco.Height = value; } }

        // La imagen elegida; null = ninguna (se queda lo que hubiera).
        public string Ruta
        {
            get { return ruta; }
            set { ruta = string.IsNullOrEmpty(value) ? null : value; Pintar(); }
        }

        public event EventHandler Cambiada;

        public SelectorPortada()
        {
            Orientation = Orientation.Horizontal;
            Background = Brushes.Transparent;      // para que reciba lo arrastrado
            marco = new Border { Width = 30, Height = 30, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 8, 0),
                SnapsToDevicePixels = true, VerticalAlignment = VerticalAlignment.Center, Child = imagen };
            marco.SetResourceReference(Border.BorderBrushProperty, "Borde");
            marco.SetResourceReference(Border.BackgroundProperty, "Fondo");
            nombre.SetResourceReference(TextBlock.ForegroundProperty, "TextoSuave");
            quitar.SetResourceReference(StyleProperty, "BotonEnlace");
            elegir.VerticalAlignment = VerticalAlignment.Center;
            Children.Add(marco);
            Children.Add(elegir);
            Children.Add(nombre);
            Children.Add(quitar);
            elegir.Click += delegate
            {
                string r = Pedir(Window.GetWindow(this));
                if (r != null) Elegida(r);
            };
            quitar.Click += delegate { Ruta = null; Cambiada?.Invoke(this, EventArgs.Empty); };
            AllowDrop = true;
            DragOver += delegate (object s, DragEventArgs e)
            {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            Drop += delegate (object s, DragEventArgs e)
            {
                string[] f = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (f != null && f.Length > 0 && Comprobar(Window.GetWindow(this), f[0])) Elegida(f[0]);
            };
            Pintar();
        }

        // Lo que se ve mientras no se elija otra: la portada que ya tiene.
        public void Base(string portada, string texto)
        {
            rutaBase = portada;
            textoBase = texto;
            Pintar();
        }

        private void Elegida(string r)
        {
            Ruta = r;
            Cambiada?.Invoke(this, EventArgs.Empty);
        }

        private void Pintar()
        {
            string ver = ruta ?? rutaBase;
            imagen.Source = null;
            if (ver != null)
            {
                try { imagen.Source = Portada.Miniatura(ver, 256); } catch (Exception) { }
            }
            nombre.Text = ruta != null ? Path.GetFileName(ruta) : textoBase;
            nombre.ToolTip = ver;
            nombre.Visibility = nombre.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            quitar.Visibility = ruta != null ? Visibility.Visible : Visibility.Collapsed;
        }

        // El dialogo de Windows; null si se cancela o no es una imagen.
        public static string Pedir(Window duena)
        {
            OpenFileDialog d = new OpenFileDialog { Title = "Choose the album cover", Filter = Portada.Filtro, CheckFileExists = true };
            string antes = Ajustes.Texto("portada_carpeta", "");
            if (Directory.Exists(antes)) d.InitialDirectory = antes;
            if (d.ShowDialog(duena) != true) return null;
            Ajustes.Poner("portada_carpeta", Path.GetDirectoryName(d.FileName));
            return Comprobar(duena, d.FileName) ? d.FileName : null;
        }

        private static bool Comprobar(Window duena, string ruta)
        {
            try
            {
                Portada.Miniatura(ruta, 16);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(duena, "This file can't be used as a cover:\n" + ex.Message, "Album cover",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
        }
    }
}
