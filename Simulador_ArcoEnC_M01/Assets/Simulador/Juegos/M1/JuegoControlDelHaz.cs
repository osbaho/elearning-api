using System.Collections;
using System;
using System.Collections.Generic;
using ArcoC.Simulador.Kit;
using ArcoC.Simulador.Logica;
using ArcoC.Simulador.Nucleo;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ArcoC.Simulador.Juegos.M1
{
    /// <summary>
    /// M1 MG2 «Control del Haz» (paso m1_s2; docs/rediseno_minijuegos.md). Reemplaza a Beam Master.
    ///
    /// Verbo: ajustar y disparar. El estudiante elige kVp, mA y campo (colimación) sin ver la meta, da (o no)
    /// el paso atrás y sostiene el pedal. El monitor muestra la consecuencia: hueso blanco sin detalle (kVp
    /// bajo), imagen lavada (kVp alto), granulado (mA bajo) o velo de dispersión (campo abierto). La dosis y el
    /// calor del ánodo suben mientras dura el haz. La técnica correcta sale del caso (grosor y anatomía).
    ///
    /// Casos: banco del servidor ArcoC/server/config/simulatorCases/m1_s2.json.
    /// </summary>
    public class JuegoControlDelHaz : JuegoBase, IJugableEnPruebas
    {
        [Serializable]
        private class Caso : CasoBase
        {
            public string plantilla = ImagenFluoroscopica.Hombro;
            public float grosorCm = 15f;
            public float minKvpForPenetration;
            public float maxKvp;
            public float minmA;
            public float maxSafemA;
            public float colimacionMaxima = 0.6f;

            public CasoDeHaz Haz => new CasoDeHaz(minKvpForPenetration, maxKvp, minmA, maxSafemA, colimacionMaxima, grosorCm);
        }

        [Serializable] private class Lista { public Caso[] cases; }

        private const float KvpInicial = 60f, MaInicial = 1.5f;

        private Caso[] casos;
        private Caso caso;
        private CasoDeHaz haz;

        private MonitorFluoroscopico monitor;
        private PedalDeExposicion pedal;
        private Perilla kvp, mA, campo;
        private Dosimetro dosimetro;
        private Button pasoAtras;
        private TMP_Text estadoPaso;
        private RectTransform barraAnodo;
        private Image rellenoAnodo;
        private TMP_Text textoAnodo;

        private bool pausa = true;
        private bool alejado;
        private double calorAnodo;
        private bool anodoBloqueado;
        private int anodoMostrado = int.MinValue; // porcentaje que dice el texto (×2, +1 si bloqueado)
        private bool bloqueoEnEsteDisparo;
        private TecnicaDisparo tecnicaEnCurso;
        private float haceSegundos;
        private int semilla;

        public override string Titulo => "Control del Haz";

        /// <summary>La imagen diagnóstica es el premio: se deja ver antes de la tarjeta de caso resuelto.</summary>
        public override float SegundosParaVerResultado => 2.6f;

        public override string Mision =>
            "Consigue una imagen diagnóstica de cada paciente con la menor dosis posible.\n\n" +
            "Ajusta kVp, mA y el campo en la consola, ubícate y sostén el pedal. La imagen te dirá si acertaste: " +
            "nadie te dará los valores. El grosor del paciente decide la técnica.";

        public override int CargarCasos(string json)
        {
            var todos = JsonUtility.FromJson<Lista>(json)?.cases ?? Array.Empty<Caso>();
            var validos = new List<Caso>();
            foreach (var c in todos) if (c != null && c.Haz.Valido) validos.Add(c);
            casos = validos.ToArray();
            return Mathf.Min(casos.Length, 3);
        }

        public override (string titulo, string contexto) DescribirCaso(int i) =>
            (casos[i].title, $"{casos[i].context}\n\nGrosor a atravesar: {casos[i].grosorCm:0} cm.");

        // ── Pantalla ─────────────────────────────────────────────────────────

        public override void Construir(RectTransform area)
        {
            // Teléfono (Kit/Pantalla.cs): tres columnas. A la izquierda, el monitor y el pedal; al centro, la consola con
            // sus tres perillas compactas, y a la derecha, el dosímetro, el ánodo y el paso atrás. Renglones de alto fijo,
            // con controles de 44 px o más. El monitor no se achica, salvo con el iframe en la página.
            bool c = Pantalla.Compacta;
            const float T = Pantalla.Tactil;
            monitor = c
                ? MonitorFluoroscopico.Crear(area, new Vector2(0.02f, 0f), new Vector2(0.34f, 0.98f), new Vector2(0f, 24f + T), Vector2.zero)
                : MonitorFluoroscopico.Crear(area, new Vector2(0.02f, 0.23f), new Vector2(0.52f, 0.98f));

            pedal = c
                ? PedalDeExposicion.Crear(area, new Vector2(0.02f, 0f), new Vector2(0.34f, 0f), new Vector2(0f, 12f), new Vector2(0f, 12f + T))
                : PedalDeExposicion.Crear(area, new Vector2(0.02f, 0.03f), new Vector2(0.52f, 0.19f));
            pedal.AlPresionar += Presionar;
            pedal.AlMantener += Mantener;
            pedal.AlSoltar += Soltar;

            // Consola
            var consola = Ui.Caja("Consola", area, new Color(0.03f, 0.10f, 0.14f, 0.95f),
                c ? new Vector2(0.36f, 0.02f) : new Vector2(0.55f, 0.62f), c ? new Vector2(0.66f, 0.98f) : new Vector2(0.98f, 0.98f));
            Ui.Texto("Titulo", consola.transform, "CONSOLA DEL ARCO", Pantalla.Letra(20, 26), Ui.Cian, TextAlignmentOptions.TopLeft,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(18f, c ? -50f : -38f), new Vector2(-18f, -8f), negrita: true);
            Func<float, string> fKvp = v => $"{v:0} kVp", fMa = v => $"{v:0.0} mA", fCampo = v => $"{v * 100f:0} %";
            if (c)
            {
                // Debajo del título: terminan a 624 del borde, y la consola mide unas 710 aun con el iframe en la página
                // (unos 812×292)
                kvp = Perilla.CrearCompacta(consola.transform, "kVp · penetración", 40f, 120f, KvpInicial, 1f, fKvp, 0.04f, 0.96f, 60f, 180f);
                mA = Perilla.CrearCompacta(consola.transform, "mA · cantidad", 0.5f, 8f, MaInicial, 0.1f, fMa, 0.04f, 0.96f, 252f, 180f);
                campo = Perilla.CrearCompacta(consola.transform, "Campo · colimación", 0.3f, 1f, 1f, 0.05f, fCampo, 0.04f, 0.96f, 444f, 180f);
            }
            else
            {
                kvp = Perilla.Crear(consola.transform, "kVp · penetración", 40f, 120f, KvpInicial, 1f, fKvp,
                    new Vector2(0.03f, 0.58f), new Vector2(0.97f, 0.84f));
                mA = Perilla.Crear(consola.transform, "mA · cantidad", 0.5f, 8f, MaInicial, 0.1f, fMa,
                    new Vector2(0.03f, 0.30f), new Vector2(0.97f, 0.56f));
                campo = Perilla.Crear(consola.transform, "Campo · colimación", 0.3f, 1f, 1f, 0.05f, fCampo,
                    new Vector2(0.03f, 0.02f), new Vector2(0.97f, 0.28f));
            }
            campo.AlCambiar += v => monitor.MarcoColimacion(v);
            kvp.AlCambiar += _ => Ctx.Audio.Toque();
            mA.AlCambiar += _ => Ctx.Audio.Toque();

            // En el teléfono, la columna derecha (sin fondo) con renglones desde arriba: terminan a 436 del borde
            var colDer = c ? Ui.Rect("ColumnaDerecha", area, new Vector2(0.68f, 0.02f), new Vector2(0.98f, 0.98f)) : null;
            dosimetro = c
                ? Dosimetro.Crear(colDer, "DOSÍMETRO ACTIVO", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -160f), Vector2.zero)
                : Dosimetro.Crear(area, "DOSÍMETRO ACTIVO", new Vector2(0.55f, 0.41f), new Vector2(0.98f, 0.60f));
            // Escala de 5 µSv: un disparo justo desde 2 m apenas mueve la barra; uno largo y de cerca la llena
            dosimetro.AgregarPersona("op", "Tú", 0.005, "mSv", propia: true, tasaReferenciaClics: 0.0005);
            dosimetro.AgregarPersona("pac", "Paciente", 5, "mGy");

            // Ánodo: 99 % del trabajo del tubo es calor
            Image fondoAnodo;
            if (c)
            {
                Pantalla.Texto("AnodoRotulo", colDer, "ÁNODO", 24, Ui.TextoTenue, TextAlignmentOptions.Left, 0f, 1f, 176f, 36f, negrita: true);
                fondoAnodo = Ui.Caja("Anodo", colDer, new Color(1f, 1f, 1f, 0.08f), Vector2.zero, Vector2.one);
                Pantalla.Renglon(fondoAnodo.rectTransform, 0f, 1f, 218f, 30f);
            }
            else
            {
                Ui.Texto("AnodoRotulo", area, "ÁNODO", 18, Ui.TextoTenue, TextAlignmentOptions.Left,
                    new Vector2(0.55f, 0.345f), new Vector2(0.75f, 0.385f), negrita: true);
                fondoAnodo = Ui.Caja("Anodo", area, new Color(1f, 1f, 1f, 0.08f), new Vector2(0.55f, 0.30f), new Vector2(0.75f, 0.34f));
            }
            Ui.LienzoPropio(fondoAnodo); // el calor sube en cada cuadro con el pedal pisado
            rellenoAnodo = Ui.Caja("Calor", fondoAnodo.transform, Ui.Cian, Vector2.zero, new Vector2(0f, 1f));
            barraAnodo = rellenoAnodo.rectTransform;
            if (c)
            {
                textoAnodo = Pantalla.Texto("AnodoValor", colDer, "0 %", 24, Ui.TextoTenue, TextAlignmentOptions.Right, 0f, 1f, 176f, 36f);
                pasoAtras = Pantalla.Boton("PasoAtras", colDer, "DAR UN PASO ATRÁS", Ui.Boton, CambiarDistancia, 0f, 1f, 268f);
                estadoPaso = Pantalla.Texto("Distancia", colDer, "", 22, Ui.TextoTenue, TextAlignmentOptions.Center, 0f, 1f, 276f + T, 40f);
            }
            else
            {
                textoAnodo = Ui.Texto("AnodoValor", area, "0 %", 18, Ui.TextoTenue, TextAlignmentOptions.Right,
                    new Vector2(0.55f, 0.345f), new Vector2(0.75f, 0.385f));
                pasoAtras = Ui.BotonAnclado("PasoAtras", area, "DAR UN PASO ATRÁS", Ui.Boton, CambiarDistancia,
                    new Vector2(0.77f, 0.29f), new Vector2(0.98f, 0.39f), Vector2.zero, Vector2.zero, 20);
                estadoPaso = Ui.Texto("Distancia", area, "", 18, Ui.TextoTenue, TextAlignmentOptions.Center,
                    new Vector2(0.77f, 0.235f), new Vector2(0.98f, 0.285f));
            }

            monitor.MarcoColimacion(campo.Valor);
            semilla = Environment.TickCount;
        }

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            haz = caso.Haz;
            Sesion.IniciarCaso(caso.id, caso.title, ControlDelHaz.Referencia(haz));
            alejado = false;
            PintarDistancia();
            campo.Fijar(1f);
            monitor.MarcoColimacion(1f);
            monitor.Limpiar();
            kvp.OcultarMeta(); mA.OcultarMeta(); campo.OcultarMeta();
            dosimetro.Reiniciar();
        }

        public override void Pausar(bool p)
        {
            pausa = p;
            HabilitarControles();
        }

        private void HabilitarControles()
        {
            bool libre = !pausa && !pedal.Activo;
            kvp?.Habilitar(libre); mA?.Habilitar(libre); campo?.Habilitar(libre);
            if (pedal != null) pedal.Habilitar(!pausa && !anodoBloqueado, anodoBloqueado ? "ÁNODO EN ENFRIAMIENTO" : "EN PAUSA");
        }

        // ── Tutor y cierre ───────────────────────────────────────────────────

        public override string TextoTutor() =>
            $"{caso.title}: {haz.GrosorCm:0} cm a atravesar.\n" +
            $"1. kVp entre {haz.KvpMin:0} y {haz.KvpMax:0}: penetra sin lavar la imagen.\n" +
            $"2. mA entre {haz.MaMin:0.0} y {haz.MaMax:0.0}: sin ruido y sin dosis de más.\n" +
            $"3. Campo al {haz.ColimacionMax * 100:0} % o menos: colima a la zona de interés.\n" +
            "4. Da el paso atrás antes de pisar y suelta el pedal apenas aparezca la imagen.\n" +
            "Las franjas verdes de la consola marcan los rangos de este caso.";

        public override void AlActivarTutor()
        {
            kvp.MostrarMeta((float)haz.KvpMin, (float)haz.KvpMax);
            mA.MostrarMeta((float)haz.MaMin, (float)haz.MaMax);
            campo.MostrarMeta(0.3f, (float)haz.ColimacionMax);
        }

        public override string ConceptoDe(string codigo) => codigo switch
        {
            ControlDelHaz.Subpenetrada => "kVp = penetración: un paciente más grueso necesita más kVp; si falta, el hueso sale blanco sin detalle.",
            ControlDelHaz.Lavada => "kVp de más: la imagen se lava (gris) y se pierde contraste. Busca el kVp justo para el grosor.",
            ControlDelHaz.Ruidosa => "mA = cantidad de fotones: con muy pocos, la imagen sale granulada (ruido cuántico).",
            ControlDelHaz.DosisDeMas => "Más mA o más tiempo de pedal = más dosis. Si la imagen ya es buena, lo demás sobra (ALARA).",
            ControlDelHaz.SinColimar => "Colimar a la zona de interés reduce la dispersión Compton: menos dosis para el equipo y más contraste.",
            ControlDelHaz.SinPasoAtras => "Distancia: un paso atrás (de 1 a 2 m) es la cuarta parte de tu dosis (1/d²).",
            ControlDelHaz.AnodoBloqueado => "El 99 % de la energía del tubo es calor: el pedal sostenido bloquea el ánodo y detiene la cirugía.",
            _ => codigo,
        };

        // ── Mecánica ─────────────────────────────────────────────────────────

        private TecnicaDisparo TecnicaActual() => new TecnicaDisparo(kvp.Valor, mA.Valor, campo.Valor, alejado);

        private void CambiarDistancia()
        {
            if (pausa || pedal.Activo) return;
            alejado = !alejado;
            Ctx.Audio.Toque();
            PintarDistancia();
        }

        private void PintarDistancia()
        {
            Ui.EtiquetaDe(pasoAtras, alejado ? "VOLVER JUNTO AL PACIENTE" : "DAR UN PASO ATRÁS");
            estadoPaso.text = alejado ? "Estás a 2 m del paciente." : "Estás a 1 m del paciente.";
        }

        private void Presionar()
        {
            tecnicaEnCurso = TecnicaActual();
            haceSegundos = 0f;
            bloqueoEnEsteDisparo = false;
            HabilitarControles();
            var calidad = ControlDelHaz.Calidad(haz, tecnicaEnCurso);
            monitor.Exponer(ImagenFluoroscopica.Generar(caso.plantilla, haz.GrosorCm, calidad, MonitorFluoroscopico.Resolucion, ++semilla));
            dosimetro.FijarTasa("op", ControlDelHaz.TasaOperadorMsv(haz, tecnicaEnCurso));
        }

        private void Mantener(float dt)
        {
            haceSegundos += dt;
            Sesion.SumarDosis(ControlDelHaz.TasaOperadorMsv(haz, tecnicaEnCurso) * dt, ControlDelHaz.TasaPacienteMGy(tecnicaEnCurso) * dt);
            dosimetro.FijarDosis("op", Sesion.CasoEnCurso.DosisOperadorMsv);
            dosimetro.FijarDosis("pac", Sesion.CasoEnCurso.DosisPacienteMGy);
            monitor.Revelar(haceSegundos / (float)ControlDelHaz.SegundosParaImagen);

            calorAnodo = ControlDelHaz.Calentar(calorAnodo, tecnicaEnCurso, dt);
            PintarAnodo();
            if (calorAnodo >= 100d && !anodoBloqueado)
            {
                anodoBloqueado = true;
                bloqueoEnEsteDisparo = true;
                pedal.Habilitar(false, "ÁNODO EN ENFRIAMIENTO"); // corta el haz: dispara AlSoltar
            }
        }

        private void Soltar(float segundos)
        {
            dosimetro.FijarTasa("op", 0);
            Ctx.Disparo();
            HabilitarControles();

            if (bloqueoEnEsteDisparo)
            {
                monitor.Retener("HAZ CORTADO · ÁNODO BLOQUEADO");
                Fallar(new List<(string, string)> { (ControlDelHaz.AnodoBloqueado, $"El ánodo llegó al 100 % tras {segundos:0.0} s de pedal: el equipo cortó el haz hasta enfriarse.") });
                return;
            }

            if (segundos < ControlDelHaz.SegundosParaImagen)
            {
                monitor.Revelar(segundos / (float)ControlDelHaz.SegundosParaImagen);
                monitor.Retener("IMAGEN INCOMPLETA");
                Ctx.Nova.Consecuencia("La imagen no alcanzó a formarse", new[] { "Soltaste el pedal muy pronto: hubo dosis, pero no imagen. Sostén hasta que aparezca." }, Tono.Info, 4f);
                return;
            }

            monitor.Revelar(1f);
            monitor.Retener();
            var errores = ControlDelHaz.Evaluar(haz, tecnicaEnCurso, segundos);
            if (errores.Count == 0)
            {
                Ctx.Audio.Acierto();
                Ctx.Nova.Consecuencia("Imagen diagnóstica", new[] { "Hueso con detalle, sin ruido y con el campo justo, desde 2 m." }, Tono.Exito, 2.5f);
                Ctx.ResolverCaso();
                return;
            }
            Fallar(errores);
        }

        private void Fallar(List<(string codigo, string mensaje)> errores)
        {
            Sesion.AnotarIntentoFallido(errores);
            var lineas = new List<string>();
            foreach (var (_, m) in errores) lineas.Add(m);
            Ctx.Nova.Consecuencia(errores.Count > 1 ? "Esta imagen no sirve: varios problemas" : "Esta imagen no sirve", lineas, Tono.Peligro);
        }

        private void Update()
        {
            if (pausa || pedal == null || pedal.Activo) return;
            if (calorAnodo <= 0d) return;
            calorAnodo = ControlDelHaz.Enfriar(calorAnodo, Time.deltaTime);
            if (anodoBloqueado && calorAnodo <= ControlDelHaz.CalorDeRearme)
            {
                anodoBloqueado = false;
                HabilitarControles();
            }
            PintarAnodo();
        }

        private void PintarAnodo()
        {
            float f = Mathf.Clamp01((float)calorAnodo / 100f);
            barraAnodo.anchorMax = new Vector2(f, 1f);
            // El ánodo "se enrojece" con el pedal sostenido
            rellenoAnodo.color = f < 0.5f ? Color.Lerp(Ui.Cian, Ui.Ambar, f * 2f) : Color.Lerp(Ui.Ambar, Ui.Rojo, (f - 0.5f) * 2f);
            // Se pinta en cada cuadro con el pedal y mientras se enfría: el texto se rehace solo si cambia
            int porcentaje = (int)Math.Round(calorAnodo, MidpointRounding.AwayFromZero);
            int mostrado = porcentaje * 2 + (anodoBloqueado ? 1 : 0);
            if (mostrado == anodoMostrado) return;
            anodoMostrado = mostrado;
            textoAnodo.text = anodoBloqueado ? $"{porcentaje} % · BLOQUEADO" : $"{porcentaje} %";
            textoAnodo.color = anodoBloqueado ? Ui.Rojo : Ui.TextoTenue;
        }

        // ── Pruebas automatizadas (PuenteDePruebas; solo editor y builds de desarrollo) ──

        public IEnumerator JugarCaso(PuenteDePruebas p)
        {
            var t = ControlDelHaz.TecnicaExperta(haz);
            yield return p.Perilla(kvp, (float)t.Kvp);
            yield return p.Perilla(mA, (float)t.MA);
            yield return p.Perilla(campo, (float)t.Colimacion);
            if (!alejado) yield return p.Clic(pasoAtras);
            while (anodoBloqueado) yield return null;
            yield return p.Disparo(pedal, 0.7f);
        }
    }
}
