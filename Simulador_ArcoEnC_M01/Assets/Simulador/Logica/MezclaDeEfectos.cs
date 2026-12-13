using System.Collections.Generic;

namespace ArcoC.Simulador.Logica
{
    /// <summary>
    /// Reglas con que <c>AudioSimulador</c> mezcla los efectos de sonido (desde el 2026-12-12). Están aquí, sin Unity,
    /// para probarlas con tiempos exactos: la primera versión tuvo tres errores que solo se veían oyendo.
    /// Los efectos se piden durante el cuadro y se resuelven juntos al final (<see cref="Resolver"/>):
    /// - Un mismo efecto pedido dos veces en menos de su separación mínima suena una vez: 0,12 s para los veredictos,
    ///   45 ms para el toque (una perilla arrastrada suena como un trinquete). El disparo nunca se descarta.
    /// - Solo cuenta lo que va a sonar: un pedido descartado por repetido no tapa a otro.
    /// - Si el caso se resolvió en ese cuadro, suena la campana del caso y no el acierto.
    /// - El toque de un control no suena en un cuadro con un veredicto.
    /// - Un veredicto que llega hasta 0,12 s después del pitido de un disparo suena 0,12 s después del pitido, no de su
    ///   propio pedido: primero se oye el disparo y después el resultado.
    /// </summary>
    public sealed class MezclaDeEfectos
    {
        public enum Efecto { Toque, Acierto, Error, CasoResuelto, Tutor, Aprobado, NoAprobado, DisparoCorto }

        public const int CantidadEfectos = 8;
        public const float RetrasoTrasDisparo = 0.12f;
        public const float SeparacionVeredicto = 0.12f;
        public const float SeparacionToque = 0.045f;

        /// <summary>Un efecto que debe sonar en el instante <see cref="Cuando"/> (tiempo sin escala, en segundos).</summary>
        public struct Sonido
        {
            public Efecto Efecto;
            public float Volumen;
            public float Cuando;
        }

        private struct Pedido
        {
            public Efecto efecto;
            public float volumen;
        }

        private readonly List<Pedido> pedidos = new List<Pedido>(8);
        private readonly List<Sonido> diferidos = new List<Sonido>(4);
        private readonly float[] ultimaVez = new float[CantidadEfectos];

        public MezclaDeEfectos()
        {
            for (int i = 0; i < CantidadEfectos; i++) ultimaVez[i] = float.NegativeInfinity;
        }

        /// <summary>Pedidos del cuadro que todavía no se resolvieron.</summary>
        public int Pendientes => pedidos.Count;

        /// <summary>Veredictos que esperan su turno detrás de un disparo.</summary>
        public int Diferidos => diferidos.Count;

        public static bool EsVeredicto(Efecto e) => e != Efecto.Toque && e != Efecto.DisparoCorto;

        public static float SeparacionMinima(Efecto e) =>
            e == Efecto.Toque ? SeparacionToque : e == Efecto.DisparoCorto ? 0f : SeparacionVeredicto;

        public void Pedir(Efecto e, float volumen) => pedidos.Add(new Pedido { efecto = e, volumen = volumen });

        /// <summary>Pasa a <paramref name="salida"/> los veredictos diferidos cuyo instante ya llegó.</summary>
        public void Vencidos(float ahora, List<Sonido> salida)
        {
            for (int i = 0; i < diferidos.Count;)
            {
                if (diferidos[i].Cuando > ahora) { i++; continue; }
                salida.Add(diferidos[i]);
                diferidos.RemoveAt(i);
            }
        }

        /// <summary>
        /// Resuelve los pedidos del cuadro: pasa a <paramref name="suenanYa"/> los que suenan en este instante y deja en
        /// espera los veredictos que van detrás de un disparo.
        /// </summary>
        public void Resolver(float ahora, List<Sonido> suenanYa)
        {
            if (pedidos.Count == 0) return;

            bool hayCaso = false, hayVeredicto = false;
            float instanteDisparo = ultimaVez[(int)Efecto.DisparoCorto];
            bool hayDisparo = ahora - instanteDisparo < RetrasoTrasDisparo;
            foreach (var p in pedidos)
            {
                if (Repetido(p.efecto, ahora)) continue; // lo que no va a sonar no tapa a nadie
                if (p.efecto == Efecto.CasoResuelto) hayCaso = true;
                if (p.efecto == Efecto.DisparoCorto) { hayDisparo = true; instanteDisparo = ahora; }
                if (EsVeredicto(p.efecto)) hayVeredicto = true;
            }

            foreach (var p in pedidos)
            {
                if (Repetido(p.efecto, ahora)) continue; // también el repetido dentro del mismo cuadro
                if (p.efecto == Efecto.Acierto && hayCaso) continue;
                if (p.efecto == Efecto.Toque && hayVeredicto) continue;
                ultimaVez[(int)p.efecto] = ahora;
                if (EsVeredicto(p.efecto) && hayDisparo)
                    diferidos.Add(new Sonido { Efecto = p.efecto, Volumen = p.volumen, Cuando = instanteDisparo + RetrasoTrasDisparo });
                else
                    suenanYa.Add(new Sonido { Efecto = p.efecto, Volumen = p.volumen, Cuando = ahora });
            }
            pedidos.Clear();
        }

        private bool Repetido(Efecto e, float ahora) => ahora - ultimaVez[(int)e] < SeparacionMinima(e);
    }

    /// <summary>Valor de una perilla: redondeado a su paso y dentro de su rango.</summary>
    public static class PasoDePerilla
    {
        /// <summary>
        /// Con un mínimo o un máximo fuera de la cuadrícula del paso (Hombro y Codo: 10–50 en pasos de 3), el redondeo
        /// solo daba 9 o 51, fuera del rango. El redondeo es el de <c>Mathf.Round</c> (al par en el punto medio).
        /// </summary>
        public static float Ajustar(float valor, float paso, float min, float max)
        {
            float r = paso > 0f ? (float)System.Math.Round(valor / paso) * paso : valor;
            return r < min ? min : r > max ? max : r;
        }
    }
}
