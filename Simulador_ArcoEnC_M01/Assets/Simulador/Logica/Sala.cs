using System;
using System.Collections.Generic;

namespace ArcoC.Simulador.Logica
{
    /// <summary>Un punto del plano del quirófano, en metros, con el centro del haz en (0, 0).</summary>
    public readonly struct Pos
    {
        public readonly double X, Y;
        public Pos(double x, double y) { X = x; Y = y; }
        public double Distancia => Math.Sqrt(X * X + Y * Y);
        public static Pos operator *(Pos p, double k) => new Pos(p.X * k, p.Y * k);
        public override string ToString() => $"({X:0.00}; {Y:0.00})";
    }

    /// <summary>Una persona en la sala (kit K3). El operador es "op".</summary>
    public sealed class PersonaEnSala
    {
        public string Id;
        public string Nombre;
        public Pos Posicion;
        public bool Delantal;
        public bool Tiroides;
        public bool Dosimetro;

        public PersonaEnSala Copia() => (PersonaEnSala)MemberwiseClone();
    }

    /// <summary>Cómo está el arco: proyección, lado del tubo, detector, colimación y modo.</summary>
    public sealed class ArcoEnSala
    {
        /// <summary>False = AP (haz vertical); true = lateral (haz horizontal, de lado a lado de la mesa).</summary>
        public bool Lateral;
        /// <summary>Solo en AP: el tubo quedó sobre la mesa (la dispersión sube a la altura de los ojos).</summary>
        public bool TuboArriba;
        /// <summary>Solo en lateral: lado de la mesa donde está el tubo (−1 abajo en el plano, +1 arriba).</summary>
        public int LadoTubo = 1;
        /// <summary>Distancia del detector a la piel en cm (cerca = 5–10 cm).</summary>
        public double DetectorCm = 5;
        /// <summary>Fracción del campo abierta (1 = sin colimar).</summary>
        public double Colimacion = 0.5;
        public bool Pulsado = true;
        /// <summary>Paciente grueso (IMC alto, pelvis, columna lateral): más dispersión Compton.</summary>
        public bool PacienteGrueso;

        public ArcoEnSala Copia() => (ArcoEnSala)MemberwiseClone();
    }

    /// <summary>
    /// Modelo de dispersión de la sala (docs/rediseno_minijuegos.md, K3). Didáctico: respeta las relaciones
    /// que enseña el curso, no pretende ser dosimetría real.
    /// - Sale del paciente y cae con 1/d² (con un mínimo de 0,3 m).
    /// - En lateral pesa varias veces más del lado del tubo (los estudios reportan de 2,7 a 10 veces; se usa 4).
    /// - Con el tubo arriba sube a la altura de los ojos y la tiroides (≈5 veces, Schippers/AAPM).
    /// - Crece con el área irradiada, con el grosor y con el detector lejos (el control automático sube la técnica).
    /// - El pulsado la reduce ("menos pulsos, menos dosis"; sin cifras por marca) y el delantal deja ~10 %.
    /// - Dentro del haz directo (a menos de 0,35 m del centro) es al menos 20 veces la dispersa.
    /// </summary>
    public static class Dispersion
    {
        public const double PerimetroSeguroM = 2.0;
        public const double DistanciaMinimaM = 0.3;
        public const double RadioHazM = 0.35;
        /// <summary>µSv/s a 1 m, del lado del detector, en AP con tubo abajo, campo abierto y paciente estándar.</summary>
        public const double TasaA1mUSv = 2.0;
        public const double FactorLadoTubo = 4.0;
        public const double FactorTuboArriba = 5.0;
        public const double FactorPulsado = 0.35;
        public const double FactorDelantal = 0.1;
        public const double FactorGrueso = 1.6;
        public const double FactorHazDirecto = 20.0;
        public const double DetectorCercaCm = 10.0;

        /// <summary>Tasa de dosis en µSv/s en el punto <paramref name="p"/> mientras hay haz.</summary>
        public static double Tasa(ArcoEnSala a, Pos p, bool delantal = false)
        {
            double d = Math.Max(DistanciaMinimaM, p.Distancia);
            double k = TasaA1mUSv * (0.3d + 0.7d * Clamp01(a.Colimacion));
            if (a.PacienteGrueso) k *= FactorGrueso;
            k *= FactorDetector(a.DetectorCm);
            if (a.Pulsado) k *= FactorPulsado;
            k *= FactorLado(a, p);
            if (!a.Lateral && a.TuboArriba) k *= FactorTuboArriba;
            if (EnElHaz(p)) k *= FactorHazDirecto;
            if (delantal) k *= FactorDelantal;
            return k / (d * d);
        }

        public static double Tasa(ArcoEnSala a, PersonaEnSala p) => Tasa(a, p.Posicion, p.Delantal);

        public static bool EnElHaz(Pos p) => p.Distancia < RadioHazM;

        public static bool DentroDelPerimetro(Pos p) => p.Distancia < PerimetroSeguroM;

        /// <summary>En lateral: el punto está del lado del tubo (más de ~25° hacia él).</summary>
        public static bool LadoDelTubo(ArcoEnSala a, Pos p)
        {
            if (!a.Lateral || p.Distancia < 1e-6) return false;
            return p.Y * Math.Sign(a.LadoTubo) / p.Distancia > 0.42d;
        }

        /// <summary>1 del lado del detector, <see cref="FactorLadoTubo"/> frente al tubo, suave entre ambos.</summary>
        public static double FactorLado(ArcoEnSala a, Pos p)
        {
            if (!a.Lateral || p.Distancia < 1e-6) return 1d;
            double cos = p.Y * Math.Sign(a.LadoTubo) / p.Distancia;
            return 1d + (FactorLadoTubo - 1d) * Math.Max(0d, cos);
        }

        /// <summary>1 con el detector pegado (≤ 10 cm); sube hasta 1,5 a los 40 cm.</summary>
        public static double FactorDetector(double cm)
        {
            if (cm <= DetectorCercaCm) return 1d;
            return 1d + 0.5d * Math.Min(1d, (cm - DetectorCercaCm) / 30d);
        }

        /// <summary>Punto a <paramref name="metros"/> del centro en la misma dirección que <paramref name="p"/>.</summary>
        public static Pos AlejarA(Pos p, double metros)
        {
            double d = p.Distancia;
            if (d < 1e-6) return new Pos(0, -metros);
            return p * (metros / d);
        }

        private static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;
    }

    /// <summary>Estado completo de la sala que comparten los juegos de dispersión.</summary>
    public sealed class EstadoSala
    {
        public ArcoEnSala Arco = new ArcoEnSala();
        public readonly List<PersonaEnSala> Personas = new List<PersonaEnSala>();

        public PersonaEnSala Buscar(string id)
        {
            foreach (var p in Personas) if (p.Id == id) return p;
            return null;
        }

        public EstadoSala Copia()
        {
            var c = new EstadoSala { Arco = Arco.Copia() };
            foreach (var p in Personas) c.Personas.Add(p.Copia());
            return c;
        }
    }
}
