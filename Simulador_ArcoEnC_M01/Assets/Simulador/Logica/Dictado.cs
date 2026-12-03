using System;

namespace ArcoC.Simulador.Logica
{
    public enum MovimientoArco
    {
        Ninguno = 0,
        TraslacionLongitudinal,
        TraslacionHorizontal,
        ElevacionVertical,
        RotacionOrbital,
        Angulacion,
        WigWag,
        Vago,
    }

    public enum DireccionAnatomica
    {
        Ninguna = 0,
        Cefalico,
        Caudal,
        IzquierdaPaciente,
        DerechaPaciente,
        Superior,
        Inferior,
        ApALateral,
        LateralAAp,
        Vaga,
    }

    /// <summary>Orden dictada en el selector de 3 columnas (kit K4).</summary>
    public sealed class OrdenDictada
    {
        public MovimientoArco Movimiento;
        public DireccionAnatomica Direccion;
        public double Magnitud;
        public bool EsVaga => Movimiento == MovimientoArco.Vago || Direccion == DireccionAnatomica.Vaga || Magnitud <= 0d;

        public string TextoTecnologo()
        {
            if (EsVaga)
                return "Tecnólogo: «¿Un poco hacia allá? Moví el arco a ojo; dime si te sirve.»";
            return $"Tecnólogo: «Entendido: {NombreMovimiento(Movimiento)}, {NombreDireccion(Direccion)}, {Magnitud:0} {Unidad(Movimiento)}.»";
        }

        public static string NombreMovimiento(MovimientoArco m) => m switch
        {
            MovimientoArco.TraslacionLongitudinal => "traslación longitudinal",
            MovimientoArco.TraslacionHorizontal => "traslación horizontal",
            MovimientoArco.ElevacionVertical => "elevación vertical",
            MovimientoArco.RotacionOrbital => "rotación orbital",
            MovimientoArco.Angulacion => "angulación",
            MovimientoArco.WigWag => "wig-wag",
            _ => "movimiento impreciso",
        };

        public static string NombreDireccion(DireccionAnatomica d) => d switch
        {
            DireccionAnatomica.Cefalico => "hacia cefálico",
            DireccionAnatomica.Caudal => "hacia caudal",
            DireccionAnatomica.IzquierdaPaciente => "hacia la izquierda del paciente",
            DireccionAnatomica.DerechaPaciente => "hacia la derecha del paciente",
            DireccionAnatomica.Superior => "hacia arriba",
            DireccionAnatomica.Inferior => "hacia abajo",
            DireccionAnatomica.ApALateral => "de AP a lateral",
            DireccionAnatomica.LateralAAp => "de lateral a AP",
            _ => "dirección imprecisa",
        };

        public static string Unidad(MovimientoArco m) =>
            m == MovimientoArco.RotacionOrbital || m == MovimientoArco.Angulacion || m == MovimientoArco.WigWag ? "°" : "cm";

        public static MovimientoArco ParsearMovimiento(string s) => s switch
        {
            "LongitudinalTranslation" => MovimientoArco.TraslacionLongitudinal,
            "HorizontalExtension" => MovimientoArco.TraslacionHorizontal,
            "VerticalElevation" => MovimientoArco.ElevacionVertical,
            "OrbitalRotation" => MovimientoArco.RotacionOrbital,
            "Angulation" => MovimientoArco.Angulacion,
            "WigWagSwivel" => MovimientoArco.WigWag,
            _ => MovimientoArco.Vago,
        };

        public static DireccionAnatomica ParsearDireccion(string s) => s switch
        {
            "Cephalic" => DireccionAnatomica.Cefalico,
            "Caudal" => DireccionAnatomica.Caudal,
            "PatientLeft" => DireccionAnatomica.IzquierdaPaciente,
            "PatientRight" => DireccionAnatomica.DerechaPaciente,
            "Superior" => DireccionAnatomica.Superior,
            "Inferior" => DireccionAnatomica.Inferior,
            "APToLateral" => DireccionAnatomica.ApALateral,
            "LateralToAP" => DireccionAnatomica.LateralAAp,
            _ => DireccionAnatomica.Vaga,
        };
    }

    /// <summary>Posición y ángulos actuales del arco en C (para K4 y M1/M3 MG3).</summary>
    public sealed class EstadoArcoCinematografico
    {
        public double LongitudinalCm;
        public double HorizontalCm;
        public double VerticalCm;
        public double OrbitalGrados;
        public double AngulacionGrados;
        public double WigWagGrados;

        public EstadoArcoCinematografico Copia() => (EstadoArcoCinematografico)MemberwiseClone();

        /// <summary>
        /// Mueve el arco según lo dictado. Una orden vaga produce un movimiento pequeño e impredecible
        /// (consecuencia directa de no usar lenguaje espacial estandarizado).
        /// </summary>
        public void Aplicar(OrdenDictada orden, int semillaVaga = 1)
        {
            if (orden == null) return;
            if (orden.EsVaga)
            {
                int signo = (semillaVaga % 2 == 0) ? 1 : -1;
                LongitudinalCm += signo * 1.5d;
                OrbitalGrados += -signo * 4d;
                return;
            }

            double signoDir = orden.Direccion switch
            {
                DireccionAnatomica.Cefalico => 1d,
                DireccionAnatomica.Caudal => -1d,
                DireccionAnatomica.IzquierdaPaciente => 1d,
                DireccionAnatomica.DerechaPaciente => -1d,
                DireccionAnatomica.Superior => 1d,
                DireccionAnatomica.Inferior => -1d,
                DireccionAnatomica.ApALateral => 1d,
                DireccionAnatomica.LateralAAp => -1d,
                _ => 0d,
            };

            switch (orden.Movimiento)
            {
                case MovimientoArco.TraslacionLongitudinal:
                    LongitudinalCm += signoDir * orden.Magnitud;
                    break;
                case MovimientoArco.TraslacionHorizontal:
                    HorizontalCm += signoDir * orden.Magnitud;
                    break;
                case MovimientoArco.ElevacionVertical:
                    VerticalCm += signoDir * orden.Magnitud;
                    break;
                case MovimientoArco.RotacionOrbital:
                    OrbitalGrados += signoDir * orden.Magnitud;
                    break;
                case MovimientoArco.Angulacion:
                    AngulacionGrados += signoDir * orden.Magnitud;
                    break;
                case MovimientoArco.WigWag:
                    WigWagGrados += signoDir * orden.Magnitud;
                    break;
            }
        }

        public double ValorDe(MovimientoArco m) => m switch
        {
            MovimientoArco.TraslacionLongitudinal => LongitudinalCm,
            MovimientoArco.TraslacionHorizontal => HorizontalCm,
            MovimientoArco.ElevacionVertical => VerticalCm,
            MovimientoArco.RotacionOrbital => OrbitalGrados,
            MovimientoArco.Angulacion => AngulacionGrados,
            MovimientoArco.WigWag => WigWagGrados,
            _ => 0d,
        };
    }
}
