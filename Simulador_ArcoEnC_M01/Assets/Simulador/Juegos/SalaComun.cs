using ArcoC.Simulador.Kit;
using ArcoC.Simulador.Logica;
using UnityEngine;

namespace ArcoC.Simulador.Juegos
{
    /// <summary>Lo que comparten los juegos de la sala (Sala Segura, Centinela y Zona Segura).</summary>
    public static class SalaComun
    {
        public static Color ColorDe(string id) => id switch
        {
            "op" => new Color(0.30f, 0.90f, 1.00f, 1f),
            "cirujano" => new Color(0.55f, 0.70f, 1.00f, 1f),
            "ayudante" => new Color(0.50f, 0.95f, 0.60f, 1f),
            "instrumentador" => new Color(0.80f, 0.65f, 1.00f, 1f),
            "circulante" => new Color(1.00f, 0.85f, 0.45f, 1f),
            "anestesia" => new Color(0.80f, 0.80f, 0.80f, 1f),
            _ => new Color(1.00f, 0.70f, 0.75f, 1f),
        };

        public static string Iniciales(PersonaEnSala p)
        {
            if (p.Id == "op") return "TÚ";
            var n = string.IsNullOrEmpty(p.Nombre) ? p.Id : p.Nombre;
            return n.Length <= 2 ? n.ToUpperInvariant() : n.Substring(0, 2).ToUpperInvariant();
        }

        /// <summary>Nombre y protección escritos (no solo color): «Circulante · SIN DELANTAL».</summary>
        public static void Rotular(Ficha f, PersonaEnSala p)
        {
            if (f == null) return;
            if (Dispersion.EnElHaz(p.Posicion)) f.Rotular($"{p.Nombre} · EN EL HAZ", Ui.Rojo);
            else if (!p.Delantal) f.Rotular($"{p.Nombre} · SIN DELANTAL", Ui.Ambar);
            else f.Rotular(p.Nombre, Ui.Claro);
        }

        public static void ArmarFichas(SalaVista vista, EstadoSala s, System.Func<PersonaEnSala, bool> arrastrable)
        {
            vista.QuitarFichas();
            foreach (var p in s.Personas)
            {
                var f = vista.AgregarFicha(p.Id, Iniciales(p), p.Nombre, p.Posicion, ColorDe(p.Id), arrastrable(p));
                Rotular(f, p);
            }
        }

        /// <summary>
        /// Tasa "caliente" del mapa: AP en continuo, a medio metro. Es constante, así que se calcula una sola vez
        /// (antes creaba un ArcoEnSala en cada repintado del mapa y en cada ráfaga de partículas).
        /// </summary>
        public static double TasaCaliente { get; } = Dispersion.Tasa(new ArcoEnSala { Pulsado = false, Colimacion = 1 }, new Pos(0, 0.5));

        /// <summary>Dosis del paciente por segundo de haz (mGy/s) para una técnica de referencia.</summary>
        public static double TasaPacienteMGy(ArcoEnSala a) =>
            ControlDelHaz.TasaPacienteMGy(new TecnicaDisparo(a.PacienteGrueso ? 85 : 70, 2.5, a.Colimacion, true)) * (a.Pulsado ? Dispersion.FactorPulsado : 1d);
    }
}
