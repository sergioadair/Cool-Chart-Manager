using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using CoolChartManager.Core;

namespace CoolChartManager.Paginas
{
    // Caja de texto con boton "Examinar..." para elegir una carpeta. Admite
    // arrastrar una carpeta encima. Recuerda la ultima ruta bajo "Clave".
    public class SelectorCarpeta : Grid
    {
        private readonly TextBox caja = new TextBox();
        private readonly Button boton = new Button { Content = "Browse...", Margin = new Thickness(8, 0, 0, 0) };

        public string Clave { get; set; }

        // Que se quede vacia si no hay ruta guardada, en vez de proponer la
        // carpeta de canciones.
        public bool SinDefecto { get; set; }

        public string Ruta
        {
            get { return caja.Text.Trim().Trim('"'); }
            set { caja.Text = value ?? ""; }
        }

        public event EventHandler RutaCambiada;

        public SelectorCarpeta()
        {
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Children.Add(caja);
            SetColumn(boton, 1);
            Children.Add(boton);
            boton.Click += delegate { Examinar(); };
            caja.AllowDrop = true;
            caja.PreviewDragOver += delegate (object s, DragEventArgs e)
            {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            caja.Drop += delegate (object s, DragEventArgs e)
            {
                string[] f = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (f != null && f.Length > 0)
                {
                    Ruta = Directory.Exists(f[0]) ? f[0] : Path.GetDirectoryName(f[0]);
                }
            };
            caja.TextChanged += delegate
            {
                if (!string.IsNullOrEmpty(Clave) && Directory.Exists(Ruta)) Ajustes.Poner(Clave, Ruta);
                RutaCambiada?.Invoke(this, EventArgs.Empty);
            };
            Loaded += delegate
            {
                if (caja.Text.Length == 0)
                {
                    string guardada = string.IsNullOrEmpty(Clave) ? "" : Ajustes.Texto(Clave, "");
                    caja.Text = guardada.Length > 0 && Directory.Exists(guardada) ? guardada
                        : SinDefecto ? "" : Ajustes.CarpetaCanciones;
                }
            };
        }

        public void Examinar()
        {
            string r = DialogoCarpeta.Elegir(Window.GetWindow(this), Directory.Exists(Ruta) ? Ruta : Ajustes.CarpetaCanciones);
            if (r != null) Ruta = r;
        }

        // Comprueba la ruta antes de empezar una tarea.
        public bool Valida()
        {
            if (Directory.Exists(Ruta)) return true;
            MessageBox.Show(Window.GetWindow(this), "The folder does not exist:\n" + Ruta, "Cool Chart Manager",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    // El dialogo de carpetas moderno de Windows (el del Explorador). .NET
    // Framework solo trae el arbol viejo de FolderBrowserDialog.
    public static class DialogoCarpeta
    {
        public static string Elegir(Window duena, string inicial)
        {
            try
            {
                IFileOpenDialog d = (IFileOpenDialog)new FileOpenDialogRCW();
                d.SetOptions(FOS.PICKFOLDERS | FOS.FORCEFILESYSTEM | FOS.NOCHANGEDIR);
                d.SetTitle("Choose folder");
                if (!string.IsNullOrEmpty(inicial) && Directory.Exists(inicial))
                {
                    IShellItem item;
                    Guid g = typeof(IShellItem).GUID;
                    if (SHCreateItemFromParsingName(inicial, IntPtr.Zero, ref g, out item) == 0)
                    {
                        d.SetFolder(item);
                    }
                }
                IntPtr h = duena != null ? new WindowInteropHelper(duena).Handle : IntPtr.Zero;
                if (d.Show(h) != 0) return null;
                IShellItem res;
                d.GetResult(out res);
                string ruta;
                res.GetDisplayName(SIGDN.FILESYSPATH, out ruta);
                return ruta;
            }
            catch (Exception)
            {
                using (System.Windows.Forms.FolderBrowserDialog f = new System.Windows.Forms.FolderBrowserDialog())
                {
                    f.SelectedPath = inicial;
                    return f.ShowDialog() == System.Windows.Forms.DialogResult.OK ? f.SelectedPath : null;
                }
            }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SHCreateItemFromParsingName([MarshalAs(UnmanagedType.LPWStr)] string path,
            IntPtr pbc, ref Guid riid, out IShellItem item);

        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        private class FileOpenDialogRCW { }

        [Flags]
        private enum FOS : uint
        {
            NOCHANGEDIR = 0x8,
            PICKFOLDERS = 0x20,
            FORCEFILESYSTEM = 0x40
        }

        private enum SIGDN : uint
        {
            FILESYSPATH = 0x80058000
        }

        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOpenDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void SetFileTypes();
            void SetFileTypeIndex();
            void GetFileTypeIndex();
            void Advise();
            void Unadvise();
            void SetOptions(FOS fos);
            void GetOptions();
            void SetDefaultFolder(IShellItem psi);
            void SetFolder(IShellItem psi);
            void GetFolder();
            void GetCurrentSelection();
            void SetFileName();
            void GetFileName();
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel();
            void SetFileNameLabel();
            void GetResult(out IShellItem ppsi);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler();
            void GetParent();
            void GetDisplayName(SIGDN sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string name);
            void GetAttributes();
            void Compare();
        }
    }
}
