using System;
using System.Collections.Generic;

namespace ArcoC.Simulador.Logica
{
    /// <summary>Un error de la partida tal como lo recibe la plataforma (código, mensaje, segundo y caso).</summary>
    public sealed class ErrorAnotado
    {
        public string Codigo { get; }
        public string Mensaje { get; }
        public double Segundo { get; }
        public string CasoId { get; }

        public ErrorAnotado(string codigo, string mensaje, double segundo, string casoId)
        {
            Codigo = string.IsNullOrEmpty(codigo) ? "ERROR" : codigo;
            Mensaje = mensaje ?? string.Empty;
            Segundo = segundo;
            CasoId = casoId ?? string.Empty;
        }
    }

    /// <summary>Lo que pasó en un caso, para el puntaje y el cierre de la partida.</summary>
    public sealed class ResultadoCaso
    {
        public string CasoId;
        public string Titulo;
        public bool Resuelto;
        public int Disparos;
        public double DosisOperadorMsv;
        public double DosisPacienteMGy;
        public int IntentosFallidos;
        public int Bono;
        public bool UsoTutor;
        public ReferenciaExperta Referencia;
    }

    /// <summary>
    /// Estado de una partida, sin nada de Unity: casos, puntaje con deuda, errores, tutor, dosis y tiempo.
    /// Cada minijuego decide qué es un acierto o un error; la sesión aplica las reglas comunes
    /// (<see cref="ReglasDePuntaje"/>) y avisa a la vista con eventos.
    ///
    /// Un intento fallido puede traer varios errores a la vez (se muestran juntos, pilar R3): todos quedan
    /// anotados para la analítica, pero el intento descuenta una sola vez y cuenta un solo fallo para el tutor.
    /// </summary>
    public sealed class SesionDeJuego
    {
        private readonly List<ErrorAnotado> errores = new List<ErrorAnotado>();
        private readonly List<ResultadoCaso> resultados = new List<ResultadoCaso>();
        private int ganados;
        private int penalizaciones;
        private ResultadoCaso casoEnCurso;

        public int TotalCasos { get; }
        public int IndiceCaso { get; private set; } = -1;
        public string CasoId => casoEnCurso?.CasoId ?? string.Empty;
        public ResultadoCaso CasoEnCurso => casoEnCurso;

        public double Segundos { get; private set; }
        public bool TiempoCongelado { get; private set; }
        public bool Terminada { get; private set; }
        public bool Aprobada { get; private set; }

        public int Puntaje => Math.Max(0, Math.Min(ReglasDePuntaje.PuntajeMaximo, ganados - penalizaciones));
        public int FallosSeguidos { get; private set; }
        /// <summary>El tutor ya se mostró en este caso: desde ahí la vista puede enseñar las metas.</summary>
        public bool TutorActivo { get; private set; }

        public IReadOnlyList<ErrorAnotado> Errores => errores;
        public IReadOnlyList<ResultadoCaso> Resultados => resultados;
        public int DisparosTotales { get; private set; }
        public double DosisOperadorMsv { get; private set; }
        public double DosisPacienteMGy { get; private set; }

        /// <summary>(puntaje nuevo, diferencia)</summary>
        public event Action<int, int> PuntajeCambio;
        /// <summary>Intento fallido con sus errores y la penalización aplicada.</summary>
        public event Action<IReadOnlyList<ErrorAnotado>, int> IntentoFallido;
        public event Action TutorSolicitado;
        public event Action<int> CasoIniciado;
        public event Action<ResultadoCaso> CasoResuelto;
        public event Action Terminado;
        /// <summary>(dosis del operador acumulada en mSv, dosis del paciente acumulada en mGy)</summary>
        public event Action<double, double> DosisCambio;

        public SesionDeJuego(int totalCasos)
        {
            if (totalCasos < 1) throw new ArgumentOutOfRangeException(nameof(totalCasos));
            TotalCasos = totalCasos;
        }

        // ── Tiempo ────────────────────────────────────────────────────────────

        public void Avanzar(double segundos)
        {
            if (Terminada || TiempoCongelado || segundos <= 0d) return;
            Segundos += segundos;
        }

        public void CongelarTiempo(bool congelar) => TiempoCongelado = congelar;

        // ── Casos ─────────────────────────────────────────────────────────────

        public void IniciarCaso(string casoId, string titulo, ReferenciaExperta referencia)
        {
            if (Terminada) return;
            if (casoEnCurso != null && !casoEnCurso.Resuelto)
                throw new InvalidOperationException("El caso en curso no se resolvió.");
            if (IndiceCaso + 1 >= TotalCasos)
                throw new InvalidOperationException("No quedan casos en la partida.");

            IndiceCaso++;
            casoEnCurso = new ResultadoCaso { CasoId = casoId ?? string.Empty, Titulo = titulo ?? string.Empty, Referencia = referencia };
            resultados.Add(casoEnCurso);
            FallosSeguidos = 0;
            TutorActivo = false;
            CasoIniciado?.Invoke(IndiceCaso);
        }

        public bool QuedanCasos => IndiceCaso + 1 < TotalCasos;

        /// <summary>El estudiante resolvió el caso: 25 puntos más el bono de eficiencia.</summary>
        public ResultadoCaso ResolverCaso()
        {
            RequiereCaso();
            if (casoEnCurso.Resuelto) return casoEnCurso;
            casoEnCurso.Resuelto = true;
            casoEnCurso.Bono = ReglasDePuntaje.BonoEficiencia(casoEnCurso.Disparos, casoEnCurso.DosisOperadorMsv, casoEnCurso.Referencia);
            Sumar(ReglasDePuntaje.PuntosPorCaso + casoEnCurso.Bono);
            FallosSeguidos = 0;
            CasoResuelto?.Invoke(casoEnCurso);
            return casoEnCurso;
        }

        // ── Disparos y dosis ──────────────────────────────────────────────────

        public void RegistrarDisparo()
        {
            RequiereCaso();
            casoEnCurso.Disparos++;
            DisparosTotales++;
        }

        public void SumarDosis(double operadorMsv, double pacienteMGy)
        {
            RequiereCaso();
            if (operadorMsv < 0d || pacienteMGy < 0d) throw new ArgumentOutOfRangeException(nameof(operadorMsv), "La dosis no puede ser negativa.");
            casoEnCurso.DosisOperadorMsv += operadorMsv;
            casoEnCurso.DosisPacienteMGy += pacienteMGy;
            DosisOperadorMsv += operadorMsv;
            DosisPacienteMGy += pacienteMGy;
            DosisCambio?.Invoke(DosisOperadorMsv, DosisPacienteMGy);
        }

        // ── Errores y tutor ───────────────────────────────────────────────────

        public void AnotarError(string codigo, string mensaje) => AnotarIntentoFallido(new[] { (codigo, mensaje) });

        /// <summary>
        /// Un intento fallido con uno o más errores: se anotan todos, se descuenta una vez y, al tercer
        /// intento fallido del caso, se pide el tutor (una sola vez por caso).
        /// </summary>
        public void AnotarIntentoFallido(IEnumerable<(string codigo, string mensaje)> erroresDelIntento)
        {
            RequiereCaso();
            if (erroresDelIntento == null) throw new ArgumentNullException(nameof(erroresDelIntento));

            var nuevos = new List<ErrorAnotado>();
            foreach (var (codigo, mensaje) in erroresDelIntento)
            {
                var e = new ErrorAnotado(codigo, mensaje, Segundos, casoEnCurso.CasoId);
                nuevos.Add(e);
                if (errores.Count < ReglasDePuntaje.MaximoErroresAnotados) errores.Add(e);
            }
            if (nuevos.Count == 0) throw new ArgumentException("Un intento fallido necesita al menos un error.", nameof(erroresDelIntento));

            casoEnCurso.IntentosFallidos++;
            FallosSeguidos++;
            int antes = Puntaje;
            penalizaciones += ReglasDePuntaje.Penalizacion;
            IntentoFallido?.Invoke(nuevos, ReglasDePuntaje.Penalizacion);
            if (Puntaje != antes) PuntajeCambio?.Invoke(Puntaje, Puntaje - antes);

            if (!TutorActivo && FallosSeguidos >= ReglasDePuntaje.FallosParaTutor)
            {
                TutorActivo = true;
                casoEnCurso.UsoTutor = true;
                TutorSolicitado?.Invoke();
            }
        }

        // ── Cierre ────────────────────────────────────────────────────────────

        /// <summary>Cierra la partida: +1 si no hubo errores y todos los casos se resolvieron.</summary>
        public void Terminar()
        {
            if (Terminada) return;
            bool todosResueltos = resultados.Count == TotalCasos && resultados.TrueForAll(r => r.Resuelto);
            if (todosResueltos && errores.Count == 0) Sumar(ReglasDePuntaje.BonoSinErrores);
            Terminada = true;
            Aprobada = todosResueltos && Puntaje >= ReglasDePuntaje.PuntajeAprobacion;
            Terminado?.Invoke();
        }

        private void Sumar(int puntos)
        {
            int antes = Puntaje;
            ganados += puntos;
            if (Puntaje != antes) PuntajeCambio?.Invoke(Puntaje, Puntaje - antes);
        }

        private void RequiereCaso()
        {
            if (casoEnCurso == null) throw new InvalidOperationException("No hay un caso en curso.");
        }
    }
}
