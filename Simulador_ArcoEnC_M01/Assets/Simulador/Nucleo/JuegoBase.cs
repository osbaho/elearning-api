using System;
using ArcoC.Simulador.Kit;
using ArcoC.Simulador.Logica;
using UnityEngine;

namespace ArcoC.Simulador.Nucleo
{
    /// <summary>
    /// Datos comunes de un caso clínico del banco del servidor (ArcoC/server/config/simulatorCases).
    /// Cada minijuego hereda y agrega sus propios campos; JsonUtility los lee por nombre.
    /// </summary>
    [Serializable]
    public class CasoBase
    {
        public string id;
        public string title;
        public string context;
        /// <summary>Cómo lo resuelve un experto: alimenta el bono de eficiencia y el cierre.</summary>
        public ReferenciaJson referencia;

        public ReferenciaExperta Referencia => referencia == null ? default : new ReferenciaExperta(referencia.disparos, referencia.dosisMsv);
    }

    [Serializable]
    public class ReferenciaJson
    {
        public int disparos;
        public float dosisMsv;
    }

    /// <summary>
    /// Lo que el cascarón le presta a cada minijuego: la sesión (reglas comunes), la Dra. Nova, el audio y
    /// el aviso de fin de caso. El minijuego no toca la plataforma ni el puntaje directamente.
    /// </summary>
    public sealed class ContextoDeJuego
    {
        public SesionDeJuego Sesion { get; }
        public TarjetaNova Nova { get; }
        public AudioSimulador Audio { get; }
        private readonly Action alResolverCaso;
        private readonly Action alDisparar;

        public ContextoDeJuego(SesionDeJuego sesion, TarjetaNova nova, AudioSimulador audio, Action alResolverCaso, Action alDisparar)
        {
            Sesion = sesion;
            Nova = nova;
            Audio = audio;
            this.alResolverCaso = alResolverCaso;
            this.alDisparar = alDisparar;
        }

        /// <summary>El caso en curso quedó bien: el cascarón suma los puntos y pasa al siguiente o al cierre.</summary>
        public void ResolverCaso() => alResolverCaso?.Invoke();

        /// <summary>
        /// Un disparo terminado: cuenta en la sesión, se oye (si fue de un toque; el pedal sostenido ya sonó) y
        /// produce el destello del monitor y la dosis de la barra superior.
        /// </summary>
        public void Disparo()
        {
            Sesion.RegistrarDisparo();
            if (Audio != null) Audio.DisparoCorto();
            alDisparar?.Invoke();
        }
    }

    /// <summary>
    /// Base de los 15 minijuegos nuevos (docs/rediseno_minijuegos.md). Un minijuego:
    /// 1. lee sus casos (<see cref="CargarCasos"/>),
    /// 2. arma su pantalla una vez (<see cref="Construir"/>),
    /// 3. prepara cada caso (<see cref="EmpezarCaso"/>, que debe llamar a Sesion.IniciarCaso),
    /// 4. decide aciertos (Ctx.ResolverCaso) y errores (Sesion.AnotarIntentoFallido + Nova.Consecuencia),
    /// 5. da el texto del tutor con los datos del caso en juego (<see cref="TextoTutor"/>).
    /// </summary>
    public abstract class JuegoBase : MonoBehaviour
    {
        protected ContextoDeJuego Ctx { get; private set; }
        protected SesionDeJuego Sesion => Ctx.Sesion;

        /// <summary>Nombre para el estudiante (el que dice el video).</summary>
        public abstract string Titulo { get; }

        /// <summary>Una frase: qué hay que lograr en esta partida. Se muestra al empezar.</summary>
        public abstract string Mision { get; }

        /// <summary>Lee el JSON { "cases": [...] } de la partida y devuelve cuántos casos hay (1 a 3).</summary>
        public abstract int CargarCasos(string json);

        /// <summary>Casos incorporados en el build (solo para juegos de desarrollo sin banco en el servidor).</summary>
        public virtual string CasosIncorporados => null;

        public void Preparar(ContextoDeJuego ctx) => Ctx = ctx;

        /// <summary>Arma la interfaz dentro del área de trabajo (todo menos la barra superior).</summary>
        public abstract void Construir(RectTransform area);

        /// <summary>Prepara el caso <paramref name="indice"/>; debe llamar a Sesion.IniciarCaso.</summary>
        public abstract void EmpezarCaso(int indice);

        /// <summary>Título y contexto del caso, para la tarjeta de presentación del caso.</summary>
        public abstract (string titulo, string contexto) DescribirCaso(int indice);

        /// <summary>Guía del tutor con los datos del caso en juego (aquí sí aparecen las metas).</summary>
        public abstract string TextoTutor();

        /// <summary>Se activó el tutor en este caso: el juego puede empezar a mostrar las metas.</summary>
        public virtual void AlActivarTutor() { }

        /// <summary>Concepto para repasar asociado a un código de error (cierre de la partida).</summary>
        public virtual string ConceptoDe(string codigoError) => codigoError;

        /// <summary>
        /// Segundos entre el acierto y la tarjeta de caso resuelto. Si el premio es una imagen (el monitor), el
        /// estudiante necesita verla antes de que la tape la tarjeta.
        /// </summary>
        public virtual float SegundosParaVerResultado => 1.1f;

        /// <summary>El juego queda en pausa mientras hay una tarjeta modal (presentación, tutor, cierre).</summary>
        public virtual void Pausar(bool pausa) { }
    }
}
