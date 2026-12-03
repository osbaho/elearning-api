using System;
using System.Collections.Generic;

namespace ArcoC.Simulador.Logica
{
    /// <summary>
    /// Reglas de M1 MG3 «Comando Isocentro» (paso m1_s3; docs/rediseno_minijuegos.md). C# puro.
    ///
    /// El estudiante dicta órdenes en bucle cerrado (K4) para centrar o lograr la proyección pedida
    /// dentro del presupuesto de disparos (Yeo 2014: de 12 a 6 con lenguaje espacial estandarizado).
    /// </summary>
    public sealed class ComandoIsocentro
    {
        public const string OrdenAmbigua = "IC_AMBIGUOUS_ORDER";
        public const string DireccionErronea = "IC_WRONG_DIRECTION";
        public const string PresupuestoAgotado = "IC_SHOT_BUDGET";

        public const double ToleranciaCm = 1.5d;
        public const double ToleranciaGrados = 4d;
        public const int PresupuestoPorDefecto = 4;

        public MovimientoArco MovimientoObjetivo { get; }
        public DireccionAnatomica DireccionObjetivo { get; }
        public double MagnitudObjetivo { get; }
        public bool PacienteCabezaDerecha { get; }
        public int PresupuestoDisparos { get; }
        public EstadoArcoCinematografico Arco { get; } = new EstadoArcoCinematografico();
        public int Disparos { get; private set; }

        private readonly double valorMeta;

        public ComandoIsocentro(
            MovimientoArco movimiento,
            DireccionAnatomica direccion,
            double magnitud,
            bool pacienteCabezaDerecha = false,
            int presupuestoDisparos = PresupuestoPorDefecto)
        {
            MovimientoObjetivo = movimiento;
            DireccionObjetivo = direccion;
            MagnitudObjetivo = Math.Abs(magnitud);
            PacienteCabezaDerecha = pacienteCabezaDerecha;
            PresupuestoDisparos = Math.Max(1, presupuestoDisparos);

            var meta = new EstadoArcoCinematografico();
            meta.Aplicar(new OrdenDictada { Movimiento = movimiento, Direccion = direccion, Magnitud = MagnitudObjetivo });
            valorMeta = meta.ValorDe(movimiento);
        }

        public double ErrorActual => Math.Abs(Arco.ValorDe(MovimientoObjetivo) - valorMeta);

        public double Tolerancia =>
            MovimientoObjetivo == MovimientoArco.RotacionOrbital || MovimientoObjetivo == MovimientoArco.Angulacion || MovimientoObjetivo == MovimientoArco.WigWag
                ? ToleranciaGrados
                : ToleranciaCm;

        public bool Resuelto => ErrorActual <= Tolerancia;

        /// <summary>
        /// Ejecuta la orden dictada y toma un disparo de verificación.
        /// Devuelve los códigos de error ocurridos (lista vacía = orden limpia y disparo útil; revisar <see cref="Resuelto"/>).
        /// </summary>
        public List<(string codigo, string mensaje)> DictarYDisparar(OrdenDictada orden)
        {
            Disparos++;
            var errores = new List<(string, string)>();
            double errorAntes = ErrorActual;

            if (orden == null || orden.EsVaga)
            {
                Arco.Aplicar(orden ?? new OrdenDictada { Movimiento = MovimientoArco.Vago }, Disparos);
                errores.Add((OrdenAmbigua, "Orden ambigua: el tecnólogo movió el arco al azar y gastaste un disparo sin centrar la imagen."));
            }
            else
            {
                Arco.Aplicar(orden, Disparos);
                double errorDespues = ErrorActual;
                if (orden.Movimiento != MovimientoObjetivo || errorDespues > errorAntes + 0.01d)
                {
                    errores.Add((DireccionErronea,
                        $"Esa orden alejó el arco de la meta ({OrdenDictada.NombreMovimiento(orden.Movimiento)} {OrdenDictada.NombreDireccion(orden.Direccion)})."));
                }
            }

            if (!Resuelto && Disparos >= PresupuestoDisparos)
            {
                errores.Add((PresupuestoAgotado,
                    $"Se agotó el presupuesto de {PresupuestoDisparos} disparos sin lograr la proyección."));
            }
            return errores;
        }

        public void Reiniciar()
        {
            Disparos = 0;
            Arco.LongitudinalCm = 0;
            Arco.HorizontalCm = 0;
            Arco.VerticalCm = 0;
            Arco.OrbitalGrados = 0;
            Arco.AngulacionGrados = 0;
            Arco.WigWagGrados = 0;
        }

        /// <summary>Referencia experta: 1 disparo tras dictar la orden exacta.</summary>
        public static ReferenciaExperta Referencia() => new ReferenciaExperta(1, 0.0002d);
    }
}
