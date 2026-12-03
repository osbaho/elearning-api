using System;
using System.Collections.Generic;

namespace ArcoC.Simulador.Logica
{
    public enum EtapaNavegador
    {
        Freno = 0,
        Rodeo = 1,
        Manos = 2,
        Dictado = 3,
        Completado = 4,
    }

    /// <summary>Una palanca/freno en la leyenda del equipo propio del caso (sin código universal de colores).</summary>
    [Serializable]
    public sealed class FrenoLeyenda
    {
        public string colorNombre;
        public string ejeId;
        public string etiqueta;
    }

    /// <summary>
    /// Reglas de M3 MG3 «Navegador del Arco» (paso m3_s3; docs/rediseno_minijuegos.md). C# puro.
    ///
    /// Cuatro etapas:
    /// 1. Liberar el freno según la leyenda del equipo del caso (cada fabricante cambia los colores).
    /// 2. Rodear la mesa auxiliar sin chocar en el plano superior.
    /// 3. Angular el haz para sacar las manos del cirujano del cono manteniendo la fractura.
    /// 4. Dictar la orden final en bucle cerrado (K4) dentro del presupuesto de disparos.
    /// </summary>
    public sealed class NavegadorDelArco
    {
        public const string FrenoIncorrecto = "KN_WRONG_BRAKE";
        public const string ColisionEsteril = "KN_STERILE_COLLISION";
        public const string ManosEnElHaz = "KN_HANDS_IN_PRIMARY_BEAM";
        public const string OrdenAmbigua = "KN_AMBIGUOUS_COMMAND";

        public EtapaNavegador Etapa { get; private set; } = EtapaNavegador.Freno;
        public string EjeRequerido { get; }
        public bool ManosALaDerecha { get; }
        public ComandoIsocentro DictadoFinal { get; }

        // Geometría en metros del rodeo (etapa 2)
        public Pos PosicionArco { get; private set; } = new Pos(-1.8, -1.1);
        public Pos ObstaculoMesa { get; } = new Pos(-0.7, -0.45);
        public double RadioColisionM { get; } = 0.58d;
        public Pos MetaArco { get; } = new Pos(0.0, 0.0);
        public double RadioMetaM { get; } = 0.35d;

        // Angulación de manos (etapa 3): el haz se angula hacia el lado contrario a las manos
        public double AnguloManosGrados { get; private set; }
        public double AnguloSeguroObjetivo => ManosALaDerecha ? -15d : 15d;

        public NavegadorDelArco(
            string ejeRequerido,
            bool manosALaDerecha,
            MovimientoArco movFinal,
            DireccionAnatomica dirFinal,
            double magFinal)
        {
            EjeRequerido = ejeRequerido;
            ManosALaDerecha = manosALaDerecha;
            DictadoFinal = new ComandoIsocentro(movFinal, dirFinal, magFinal, presupuestoDisparos: 3);
        }

        /// <summary>Etapa 1: intenta liberar un freno según la leyenda del caso.</summary>
        public (bool ok, string codigo, string mensaje) LiberarFreno(string ejeSeleccionado)
        {
            if (ejeSeleccionado == EjeRequerido)
            {
                if (Etapa == EtapaNavegador.Freno) Etapa = EtapaNavegador.Rodeo;
                return (true, null, "Freno correcto liberado según la leyenda del equipo.");
            }
            return (false, FrenoIncorrecto, "Freno equivocado: revisa la leyenda de este fabricante, no todos usan los mismos colores.");
        }

        /// <summary>Etapa 2: mueve el arco en el plano; devuelve si chocó con la mesa auxiliar o si llegó a la meta.</summary>
        public (bool choco, bool llego, string mensaje) MoverArco(Pos nuevaPos)
        {
            double dx = nuevaPos.X - ObstaculoMesa.X;
            double dy = nuevaPos.Y - ObstaculoMesa.Y;
            if (Math.Sqrt(dx * dx + dy * dy) < RadioColisionM)
            {
                return (true, false, "Colisión con la mesa auxiliar estéril: rodea el obstáculo por el lado libre.");
            }
            PosicionArco = nuevaPos;
            double mx = nuevaPos.X - MetaArco.X;
            double my = nuevaPos.Y - MetaArco.Y;
            if (Math.Sqrt(mx * mx + my * my) <= RadioMetaM)
            {
                if (Etapa == EtapaNavegador.Rodeo) Etapa = EtapaNavegador.Manos;
                return (false, true, "Arco posicionado junto a la mesa sin contaminar el campo.");
            }
            return (false, false, null);
        }

        /// <summary>Etapa 3: ajusta el ángulo del haz para sacar los dedos del cono y verifica con un disparo.</summary>
        public void FijarAnguloManos(double grados) => AnguloManosGrados = grados;

        public bool ManosFueraDelHaz =>
            ManosALaDerecha ? AnguloManosGrados <= -12d : AnguloManosGrados >= 12d;

        public (bool ok, string codigo, string mensaje) VerificarManos()
        {
            if (ManosFueraDelHaz)
            {
                if (Etapa == EtapaNavegador.Manos) Etapa = EtapaNavegador.Dictado;
                return (true, null, "Dedos fuera del haz primario manteniendo la fractura centrada.");
            }
            string lado = ManosALaDerecha ? "negativo (hacia la izquierda)" : "positivo (hacia la derecha)";
            return (false, ManosEnElHaz, $"Las manos siguen dentro del cono primario: angula el haz en sentido {lado} para alejar el cono de los dedos.");
        }

        /// <summary>Etapa 4: dictado final en bucle cerrado (K4).</summary>
        public List<(string codigo, string mensaje)> DictarFinal(OrdenDictada orden)
        {
            var err = DictadoFinal.DictarYDisparar(orden);
            var salida = new List<(string, string)>();
            foreach (var (c, m) in err)
            {
                string codigo = c == ComandoIsocentro.OrdenAmbigua ? OrdenAmbigua : c;
                salida.Add((codigo, m));
            }
            if (DictadoFinal.Resuelto) Etapa = EtapaNavegador.Completado;
            return salida;
        }

        public static ReferenciaExperta Referencia() => new ReferenciaExperta(2, 0.0004d);
    }
}
