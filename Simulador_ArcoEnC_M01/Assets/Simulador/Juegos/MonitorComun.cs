using System;
using ArcoC.Simulador.Kit;
using UnityEngine;

namespace ArcoC.Simulador.Juegos
{
    /// <summary>Rellenado de textura 256×256 reutilizable para los juegos de lectura de imagen (K1).</summary>
    public static class MonitorComun
    {
        public static void Renderizar(MonitorFluoroscopico monitor, float[] buffer, Func<float, float, float> pixelFn, string rotuloLih = "LIH")
        {
            const int N = MonitorFluoroscopico.Resolucion;
            for (int y = 0; y < N; y++)
            {
                float ny = (y / (N - 1f)) * 2f - 1f;
                for (int x = 0; x < N; x++)
                {
                    float nx = (x / (N - 1f)) * 2f - 1f;
                    buffer[y * N + x] = nx * nx + ny * ny > 0.96f ? 0.02f : Mathf.Clamp01(pixelFn(nx, ny));
                }
            }
            monitor.Exponer(buffer);
            monitor.Revelar(1f);
            monitor.Retener(rotuloLih);
        }

        public static float Capsula(float x, float y, float ax, float ay, float bx, float by, float r)
        {
            float px = x - ax, py = y - ay, dx = bx - ax, dy = by - ay;
            float h = Mathf.Clamp01((px * dx + py * dy) / (dx * dx + dy * dy + 1e-6f));
            float qx = px - dx * h, qy = py - dy * h;
            return Mathf.Sqrt(qx * qx + qy * qy) - r;
        }
    }
}
