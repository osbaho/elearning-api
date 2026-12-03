using System.Collections.Generic;

namespace ArcoC.Simulador.Logica
{
    /// <summary>Qué pasó al tocar un elemento de la sala en «Sala Segura».</summary>
    public readonly struct ToqueEnSala
    {
        /// <summary>True si era un peligro y quedó corregido; false si estaba bien (falsa alarma).</summary>
        public readonly bool Corrigio;
        public readonly string Mensaje;
        public ToqueEnSala(bool corrigio, string mensaje) { Corrigio = corrigio; Mensaje = mensaje; }
    }

    /// <summary>
    /// Reglas de M1 MG1 «Sala Segura» (paso m1_s1; docs/rediseno_minijuegos.md). C# puro y con pruebas.
    ///
    /// Antes del primer disparo la sala debe estar segura. Los peligros no vienen en una lista: salen de
    /// mirar la sala con estas reglas (las del video M1 V1):
    /// - El tubo va abajo y el detector arriba.
    /// - El pedal va en pulsado.
    /// - El operador lleva delantal, protector tiroideo y dosímetro.
    /// - Nadie sin delantal dentro de los 2 m.
    /// - Nadie con las manos en el haz directo.
    /// Quien está a más de 2 m sin delantal no es un peligro (distractor): "corregirlo" es una falsa alarma.
    /// </summary>
    public static class SalaSegura
    {
        public const string PeligroOmitido = "SS_HAZARD_MISSED";
        public const string FalsaAlarma = "SS_FALSE_ALARM";
        public const string DisparoSinAviso = "SS_SILENT_SHOT";

        public const string Tubo = "tubo";
        public const string Pedal = "pedal";
        public const string OpDelantal = "op_delantal";
        public const string OpTiroides = "op_tiroides";
        public const string OpDosimetro = "op_dosimetro";
        public const string Operador = "op";

        /// <summary>Al apartar a alguien del haz queda a esta distancia (sigue alcanzando el campo).</summary>
        public const double DistanciaDeTrabajoM = 0.7d;

        /// <summary>Un disparo de verificación de 1 s: lo que cuenta para la dosis y la referencia.</summary>
        public const double SegundosDeReferencia = 1d;

        /// <summary>Peligros presentes: (elemento que lo corrige, descripción).</summary>
        public static List<(string elemento, string descripcion)> Peligros(EstadoSala s)
        {
            var l = new List<(string, string)>();
            if (!s.Arco.Lateral && s.Arco.TuboArriba) l.Add((Tubo, "el tubo quedó arriba: la dispersión sube a los ojos y la tiroides"));
            if (!s.Arco.Pulsado) l.Add((Pedal, "el pedal está en continuo"));
            var op = s.Buscar(Operador);
            if (op != null)
            {
                if (!op.Delantal) l.Add((OpDelantal, "tú no llevas delantal"));
                if (!op.Tiroides) l.Add((OpTiroides, "tú no llevas protector tiroideo"));
                if (!op.Dosimetro) l.Add((OpDosimetro, "tú no llevas el dosímetro"));
            }
            foreach (var p in s.Personas)
            {
                if (p.Id == Operador) continue;
                if (Dispersion.EnElHaz(p.Posicion)) l.Add((p.Id, $"{p.Nombre} tiene las manos en el haz directo"));
                else if (!p.Delantal && Dispersion.DentroDelPerimetro(p.Posicion))
                    l.Add((p.Id, $"{p.Nombre} está a {p.Posicion.Distancia:0.0} m sin delantal"));
            }
            return l;
        }

        /// <summary>
        /// Toca un elemento. Si era un peligro lo corrige (y devuelve true); si estaba bien no cambia nada
        /// (falsa alarma). Una persona con dos problemas necesita dos toques: primero sale del haz.
        /// </summary>
        public static ToqueEnSala Tocar(EstadoSala s, string elemento)
        {
            switch (elemento)
            {
                case Tubo:
                    if (!s.Arco.Lateral && s.Arco.TuboArriba)
                    {
                        s.Arco.TuboArriba = false;
                        return new ToqueEnSala(true, "Tubo abajo y detector arriba: la dispersión queda a la altura de las piernas.");
                    }
                    return new ToqueEnSala(false, "El tubo ya estaba abajo. Invertirlo habría subido la dispersión a los ojos.");
                case Pedal:
                    if (!s.Arco.Pulsado)
                    {
                        s.Arco.Pulsado = true;
                        return new ToqueEnSala(true, "Pedal en pulsado: menos pulsos por segundo, menos dosis.");
                    }
                    return new ToqueEnSala(false, "El pedal ya estaba en pulsado.");
                case OpDelantal:
                case OpTiroides:
                case OpDosimetro:
                    return TocarEquipoPropio(s, elemento);
            }

            var p = s.Buscar(elemento);
            if (p == null) return new ToqueEnSala(false, "Ahí no hay nada que corregir.");
            if (Dispersion.EnElHaz(p.Posicion))
            {
                p.Posicion = Dispersion.AlejarA(p.Posicion, DistanciaDeTrabajoM);
                return new ToqueEnSala(true, $"{p.Nombre} sacó las manos del haz: la dosis directa es al menos 20 veces la dispersa.");
            }
            if (!p.Delantal && Dispersion.DentroDelPerimetro(p.Posicion))
            {
                p.Delantal = true;
                return new ToqueEnSala(true, $"{p.Nombre} se puso el delantal: dentro de los 2 m es obligatorio.");
            }
            if (!p.Delantal)
                return new ToqueEnSala(false, $"{p.Nombre} está a {p.Posicion.Distancia:0.0} m, fuera del perímetro de 2 m: no necesita delantal.");
            return new ToqueEnSala(false, $"{p.Nombre} ya estaba protegido y fuera del haz.");
        }

        private static ToqueEnSala TocarEquipoPropio(EstadoSala s, string elemento)
        {
            var op = s.Buscar(Operador);
            if (op == null) return new ToqueEnSala(false, "No hay operador en esta sala.");
            switch (elemento)
            {
                case OpDelantal:
                    if (op.Delantal) return new ToqueEnSala(false, "Ya llevabas el delantal.");
                    op.Delantal = true;
                    return new ToqueEnSala(true, "Delantal puesto: deja pasar cerca del 10 % de la dispersión.");
                case OpTiroides:
                    if (op.Tiroides) return new ToqueEnSala(false, "Ya llevabas el protector tiroideo.");
                    op.Tiroides = true;
                    return new ToqueEnSala(true, "Protector tiroideo puesto: la tiroides es muy sensible a la radiación.");
                default:
                    if (op.Dosimetro) return new ToqueEnSala(false, "Ya llevabas el dosímetro.");
                    op.Dosimetro = true;
                    return new ToqueEnSala(true, "Dosímetro puesto: sin él tu dosis no queda registrada.");
            }
        }

        /// <summary>Errores de un disparo. Lista vacía = sala segura y aviso dado: caso resuelto.</summary>
        public static List<(string codigo, string mensaje)> Disparar(EstadoSala s, bool aviso)
        {
            var e = new List<(string, string)>();
            foreach (var (_, d) in Peligros(s)) e.Add((PeligroOmitido, $"Disparaste y {d}."));
            if (!aviso) e.Add((DisparoSinAviso, "Disparaste sin avisar «¡Rayos!»: el equipo no tuvo tiempo de protegerse."));
            return e;
        }

        /// <summary>Dosis del operador (mSv) en un disparo de <paramref name="segundos"/> con la sala como está.</summary>
        public static double DosisOperadorMsv(EstadoSala s, double segundos)
        {
            var op = s.Buscar(Operador);
            return op == null ? 0d : Dispersion.Tasa(s.Arco, op) * segundos / 1000d;
        }

        /// <summary>Referencia del caso: un disparo de 1 s con todos los peligros corregidos.</summary>
        public static ReferenciaExperta Referencia(EstadoSala inicial)
        {
            var s = inicial.Copia();
            foreach (var (elemento, _) in Peligros(inicial)) Tocar(s, elemento);
            // Algunas personas necesitan dos toques (fuera del haz y luego el delantal)
            foreach (var (elemento, _) in Peligros(s)) Tocar(s, elemento);
            return new ReferenciaExperta(1, DosisOperadorMsv(s, SegundosDeReferencia));
        }
    }
}
