using System;
using System.Collections.Generic;

namespace ArcoC.Simulador.Logica
{
    /// <summary>Un disparo del cirujano virtual: empieza en <see cref="Desde"/> y dura <see cref="Segundos"/>.</summary>
    public readonly struct Rafaga
    {
        public readonly double Desde, Segundos;
        public Rafaga(double desde, double segundos) { Desde = desde; Segundos = segundos; }
        public double Hasta => Desde + Segundos;
    }

    /// <summary>Un momento de la cirugía en que el ayudante tiene que alcanzar el campo.</summary>
    public readonly struct TareaAyudante
    {
        public readonly double Desde, Hasta;
        public readonly string Texto;
        public TareaAyudante(double desde, double hasta, string texto) { Desde = desde; Hasta = hasta; Texto = texto; }
    }

    /// <summary>Datos de un tramo de cirugía (un caso del banco m2_s1.json).</summary>
    public sealed class TramoDeCirugia
    {
        public double Duracion = 36;
        public readonly List<Rafaga> Rafagas = new List<Rafaga>();
        public readonly List<TareaAyudante> Tareas = new List<TareaAyudante>();
        public bool PacienteGrueso;
        public bool EmpiezaContinuo = true;
        /// <summary>Dosis anual proyectada al cristalino del cirujano al empezar (mSv).</summary>
        public double LenteInicialMsv = 14;
        /// <summary>Cuánto sube la proyección por cada segundo de haz en continuo (mSv/s).</summary>
        public double LentePorSegundoMsv = 0.4;
        /// <summary>Dosis máxima del tramo para cada persona del equipo, en µSv.</summary>
        public double UmbralPersonaUSv = 20;

        public double SegundosDeHaz
        {
            get { double s = 0; foreach (var r in Rafagas) s += r.Segundos; return s; }
        }
    }

    /// <summary>
    /// Reglas de M2 MG1 «Centinela Dosimétrico» (paso m2_s1; docs/rediseno_minijuegos.md). C# puro y con pruebas.
    ///
    /// La cirugía corre sola: el cirujano virtual pisa el pedal a su ritmo. El estudiante, con el dosímetro
    /// activo a la vista, corrige en vivo con lo que enseña el video M2 V1: tiempo (pulsado) y distancia
    /// (1/d²), sin abandonar las tareas del ayudante. Al terminar el tramo se juzga.
    /// </summary>
    public sealed class CentinelaDosimetrico
    {
        public const string ExposicionContinua = "DS_CONTINUOUS_EXPOSURE";
        public const string DemasiadoCerca = "DS_TOO_CLOSE";
        public const string TareaAbandonada = "DS_TASK_ABANDONED";
        public const string UmbralCristalino = "DS_LENS_THRESHOLD";

        public const string Cirujano = "cirujano";
        public const string Ayudante = "ayudante";

        /// <summary>Límite anual de dosis equivalente al cristalino (ICRP 118): 20 mSv.</summary>
        public const double LimiteCristalinoMsv = 20d;
        /// <summary>Desde dónde el ayudante alcanza el campo.</summary>
        public const double AlcanceAyudanteM = 0.8d;
        /// <summary>Segundos de haz en continuo que se toleran antes de cambiar a pulsado.</summary>
        public const double ToleranciaContinuoS = 3d;
        /// <summary>Segundos fuera de alcance que se toleran durante una tarea.</summary>
        public const double ToleranciaTareaS = 1.5d;

        public TramoDeCirugia Tramo { get; }
        public EstadoSala Sala { get; }
        public double Reloj { get; private set; }
        public bool Terminado => Reloj >= Tramo.Duracion;
        public double SegundosContinuo { get; private set; }
        public double LenteProyectadaMsv { get; private set; }
        public readonly Dictionary<string, double> DosisUSv = new Dictionary<string, double>();
        private readonly double[] fueraDeAlcance;

        public CentinelaDosimetrico(TramoDeCirugia tramo, EstadoSala sala)
        {
            Tramo = tramo ?? throw new ArgumentNullException(nameof(tramo));
            Sala = sala ?? throw new ArgumentNullException(nameof(sala));
            Sala.Arco.Pulsado = !tramo.EmpiezaContinuo;
            Sala.Arco.PacienteGrueso = tramo.PacienteGrueso;
            LenteProyectadaMsv = tramo.LenteInicialMsv;
            foreach (var p in sala.Personas) DosisUSv[p.Id] = 0d;
            fueraDeAlcance = new double[tramo.Tareas.Count];
        }

        /// <summary>¿El cirujano está pisando el pedal en este instante?</summary>
        public bool HazActivo => RafagaEn(Reloj) >= 0;

        /// <summary>Índice de la tarea del ayudante en curso (−1 si no hay).</summary>
        public int TareaEnCurso
        {
            get
            {
                for (int i = 0; i < Tramo.Tareas.Count; i++)
                    if (Reloj >= Tramo.Tareas[i].Desde && Reloj < Tramo.Tareas[i].Hasta) return i;
                return -1;
            }
        }

        public int RafagaEn(double t)
        {
            for (int i = 0; i < Tramo.Rafagas.Count; i++)
                if (t >= Tramo.Rafagas[i].Desde && t < Tramo.Rafagas[i].Hasta) return i;
            return -1;
        }

        /// <summary>Tasa en µSv/s de una persona en este instante (0 sin haz).</summary>
        public double TasaDe(PersonaEnSala p) => HazActivo ? Dispersion.Tasa(Sala.Arco, p.Posicion) : 0d;

        /// <summary>Avanza el reloj de la cirugía y acumula dosis, tiempo en continuo y abandono de tareas.</summary>
        public void Avanzar(double dt)
        {
            if (dt <= 0d || Terminado) return;
            dt = Math.Min(dt, Tramo.Duracion - Reloj);
            if (HazActivo)
            {
                foreach (var p in Sala.Personas) DosisUSv[p.Id] += Dispersion.Tasa(Sala.Arco, p.Posicion) * dt;
                if (!Sala.Arco.Pulsado) SegundosContinuo += dt;
                LenteProyectadaMsv += Tramo.LentePorSegundoMsv * (Sala.Arco.Pulsado ? Dispersion.FactorPulsado : 1d) * dt;
            }
            int t = TareaEnCurso;
            var ayudante = Sala.Buscar(Ayudante);
            if (t >= 0 && ayudante != null && ayudante.Posicion.Distancia > AlcanceAyudanteM) fueraDeAlcance[t] += dt;
            Reloj += dt;
        }

        /// <summary>Errores del tramo terminado. Lista vacía = caso resuelto.</summary>
        public List<(string codigo, string mensaje)> Evaluar()
        {
            var e = new List<(string, string)>();
            if (SegundosContinuo > ToleranciaContinuoS)
                e.Add((ExposicionContinua, $"{SegundosContinuo:0} s de haz en continuo: el pulsado da la misma guía con mucha menos dosis."));
            foreach (var p in Sala.Personas)
            {
                if (p.Id == Cirujano) continue;
                if (DosisUSv[p.Id] > Tramo.UmbralPersonaUSv)
                    e.Add((DemasiadoCerca, $"{p.Nombre} acumuló {DosisUSv[p.Id]:0} µSv (máximo {Tramo.UmbralPersonaUSv:0}): estuvo cerca del haz sin necesidad."));
            }
            for (int i = 0; i < Tramo.Tareas.Count; i++)
                if (fueraDeAlcance[i] > ToleranciaTareaS)
                    e.Add((TareaAbandonada, $"El ayudante no alcanzó el campo para «{Tramo.Tareas[i].Texto}»: alejar a todos no es la solución."));
            if (LenteProyectadaMsv > LimiteCristalinoMsv)
                e.Add((UmbralCristalino, $"El cristalino del cirujano quedó proyectado en {LenteProyectadaMsv:0.0} mSv/año (límite 20)."));
            return e;
        }

        /// <summary>Dosis total del equipo en mSv (lo que viaja a la plataforma como doseMsv).</summary>
        public double DosisEquipoMsv
        {
            get { double s = 0; foreach (var kv in DosisUSv) s += kv.Value; return s / 1000d; }
        }

        /// <summary>
        /// Referencia del caso: pulsado desde el principio, el ayudante entra a 0,6 m solo durante sus tareas y
        /// el resto del equipo trabaja a 2 m.
        /// </summary>
        public static ReferenciaExperta Referencia(TramoDeCirugia tramo, EstadoSala inicial)
        {
            var s = inicial.Copia();
            var c = new CentinelaDosimetrico(tramo, s);
            s.Arco.Pulsado = true;
            foreach (var p in s.Personas)
                if (p.Id != Cirujano) p.Posicion = Dispersion.AlejarA(p.Posicion, Dispersion.PerimetroSeguroM);
            var ayudante = s.Buscar(Ayudante);
            const double paso = 0.05;
            while (!c.Terminado)
            {
                if (ayudante != null)
                    ayudante.Posicion = Dispersion.AlejarA(ayudante.Posicion, c.TareaEnCurso >= 0 ? 0.6 : Dispersion.PerimetroSeguroM);
                c.Avanzar(paso);
            }
            return new ReferenciaExperta(tramo.Rafagas.Count, c.DosisEquipoMsv);
        }
    }
}
