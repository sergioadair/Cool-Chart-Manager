using System;
using System.Threading;
using CoolChartManager.Core;

namespace CoolChartManager.Generador
{
    // Leer un audio como muestras sueltas para analizarlo.
    //
    // En el mod lo hacia BASS (AudioBass.LeerMono), que el juego ya trae
    // cargado. Fuera del juego no hay BASS, asi que decodifica ffmpeg; pero
    // lo que viene despues es IDENTICO al mod: la mezcla a un canal por media
    // y el remuestreo a 22050 Hz con su filtro de media movil. El analisis se
    // calibro con esa cadena exacta, y cambiar el remuestreador cambiaria los
    // ataques que se detectan.
    public static class AudioDecodificado
    {
        public static float[] LeerMono(string ruta, int frecuenciaDestino)
        {
            IReporte r = Log.Actual;
            CancellationToken ct = r != null ? r.Cancelacion : CancellationToken.None;
            int frecuencia;
            float[] crudo = Medios.LeerMonoNativo(ruta, out frecuencia, ct);
            if (crudo == null || crudo.Length < 16 || frecuencia <= 0)
            {
                return null;
            }
            return Remuestrear(crudo, frecuencia, frecuenciaDestino);
        }

        // --- copiado de AudioBass.cs del mod ---------------------------------
        public static float[] Remuestrear(float[] x, int origen, int destino)
        {
            if (origen == destino)
            {
                return x;
            }
            double razon = (double)origen / destino;
            if (razon > 1.0)
            {
                int ancho = (int)Math.Round(razon);
                if (ancho > 1)
                {
                    x = MediaMovil(x, ancho);
                }
            }
            int n = (int)(x.Length / razon);
            if (n < 2)
            {
                return new float[0];
            }
            float[] salida = new float[n];
            for (int i = 0; i < n; i++)
            {
                double pos = i * razon;
                int j = (int)pos;
                if (j + 1 >= x.Length)
                {
                    salida[i] = x[x.Length - 1];
                    continue;
                }
                float f = (float)(pos - j);
                salida[i] = x[j] * (1f - f) + x[j + 1] * f;
            }
            return salida;
        }

        private static float[] MediaMovil(float[] x, int ancho)
        {
            float[] salida = new float[x.Length];
            double suma = 0;
            for (int i = 0; i < x.Length; i++)
            {
                suma += x[i];
                if (i >= ancho)
                {
                    suma -= x[i - ancho];
                }
                salida[i] = (float)(suma / Math.Min(i + 1, ancho));
            }
            return salida;
        }
    }
}
