using System;
using System.Collections.Generic;
using ArcoC.Simulador.Kit;
using ArcoC.Simulador.Logica;
using ArcoC.Simulador.Nucleo;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ArcoC.Simulador.Juegos.Dev
{
    /// <summary>
    /// Juego de desarrollo para probar el núcleo de punta a punta (etapa F0): pedal sostenido, dosímetro con
    /// clics, intento con varios errores, tutor al tercer fallo con metas visibles, caso resuelto, bono de
    /// eficiencia y cierre. NO es contenido del curso: sus números son de prueba y solo aparece en el editor
    /// y en builds de desarrollo.
    ///
    /// Mecánica: mantener el pedal hasta que la imagen se forme y soltar a tiempo, después de dar un paso atrás.
    /// </summary>
    public class JuegoPruebaNucleo : JuegoBase
    {
        [Serializable]
        private class Caso : CasoBase
        {
            public float segundosNecesarios = 1.2f;
            public float holgura = 0.6f;
            public float tasaOperadorMsv = 0.004f;
            public float tasaPacienteMGy = 0.8f;
        }

        [Serializable] private class Lista { public Caso[] cases; }

        private const string Casos = "{\"cases\":[" +
            "{\"id\":\"dev_c1\",\"title\":\"Muñeca (prueba)\",\"context\":\"Imagen corta: suelta el pedal apenas aparezca el hueso. Antes, da un paso atrás.\",\"segundosNecesarios\":0.8,\"holgura\":0.6,\"tasaOperadorMsv\":0.003,\"tasaPacienteMGy\":0.5,\"referencia\":{\"disparos\":1,\"dosisMsv\":0.0012}}," +
            "{\"id\":\"dev_c2\",\"title\":\"Fémur (prueba)\",\"context\":\"Más grosor: la imagen tarda más en formarse.\",\"segundosNecesarios\":1.6,\"holgura\":0.6,\"tasaOperadorMsv\":0.004,\"tasaPacienteMGy\":0.9,\"referencia\":{\"disparos\":1,\"dosisMsv\":0.0022}}," +
            "{\"id\":\"dev_c3\",\"title\":\"Pelvis (prueba)\",\"context\":\"Máximo grosor y más dispersión.\",\"segundosNecesarios\":2.4,\"holgura\":0.5,\"tasaOperadorMsv\":0.006,\"tasaPacienteMGy\":1.4,\"referencia\":{\"disparos\":1,\"dosisMsv\":0.0045}}]}";

        private Caso[] casos;
        private Caso caso;

        private PedalDeExposicion pedal;
        private Dosimetro dosimetro;
        private Image imagen;
        private RectTransform medidor;
        private Image ventanaMeta;
        private Button pasoAtras;
        private TMP_Text estadoPaso;

        private bool alejado;
        private float haz;
        private bool pausa = true;

        public override string Titulo => "Prueba del núcleo";
        public override string Mision => "Prueba técnica del simulador nuevo: mantén el pedal hasta que se forme la imagen y suéltalo a tiempo, después de dar un paso atrás.";
        public override string CasosIncorporados => Casos;

        public override int CargarCasos(string json)
        {
            casos = JsonUtility.FromJson<Lista>(json)?.cases ?? Array.Empty<Caso>();
            return Mathf.Min(casos.Length, 3);
        }

        public override (string titulo, string contexto) DescribirCaso(int i) => (casos[i].title, casos[i].context);

        public override void Construir(RectTransform area)
        {
            // Monitor (izquierda)
            var monitor = Ui.Caja("Monitor", area, Color.black, new Vector2(0.04f, 0.3f), new Vector2(0.5f, 0.95f));
            imagen = Ui.Caja("Imagen", monitor.transform, new Color(1f, 1f, 1f, 0f), new Vector2(0.3f, 0.15f), new Vector2(0.7f, 0.85f));
            Ui.Texto("Rotulo", monitor.transform, "MONITOR (prueba)", 18, Ui.TextoTenue, TextAlignmentOptions.TopLeft,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -34f), new Vector2(-12f, -6f));

            // Medidor de exposición: se llena mientras el pedal está presionado; la meta solo con el tutor
            var fondoMedidor = Ui.Caja("Medidor", area, new Color(1f, 1f, 1f, 0.08f), new Vector2(0.04f, 0.22f), new Vector2(0.5f, 0.26f));
            ventanaMeta = Ui.Caja("Meta", fondoMedidor.transform, new Color(Ui.Verde.r, Ui.Verde.g, Ui.Verde.b, 0.35f), Vector2.zero, Vector2.one);
            ventanaMeta.gameObject.SetActive(false);
            medidor = (RectTransform)Ui.Caja("Relleno", fondoMedidor.transform, Ui.Cian, Vector2.zero, new Vector2(0f, 1f)).transform;

            pedal = PedalDeExposicion.Crear(area, new Vector2(0.04f, 0.04f), new Vector2(0.5f, 0.18f));
            pedal.AlPresionar += () => { haz = 0f; dosimetro.FijarTasa("op", TasaOperador()); };
            pedal.AlMantener += Mantener;
            pedal.AlSoltar += Soltar;

            // Derecha: dosímetro y paso atrás
            dosimetro = Dosimetro.Crear(area, "DOSÍMETRO ACTIVO", new Vector2(0.54f, 0.55f), new Vector2(0.96f, 0.95f));
            dosimetro.AgregarPersona("op", "Tú", 0.02, "mSv", propia: true, tasaReferenciaClics: 0.004);
            dosimetro.AgregarPersona("pac", "Paciente", 10, "mGy");

            pasoAtras = Ui.BotonAnclado("PasoAtras", area, "DAR UN PASO ATRÁS", Ui.Boton, CambiarDistancia,
                new Vector2(0.54f, 0.38f), new Vector2(0.96f, 0.5f));
            estadoPaso = Ui.Texto("Distancia", area, "", 20, Ui.TextoTenue, TextAlignmentOptions.Center,
                new Vector2(0.54f, 0.3f), new Vector2(0.96f, 0.37f));
        }

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            Sesion.IniciarCaso(caso.id, caso.title, caso.Referencia);
            alejado = false;
            PintarDistancia();
            imagen.color = new Color(1f, 1f, 1f, 0f);
            medidor.anchorMax = new Vector2(0f, 1f);
            ventanaMeta.gameObject.SetActive(false);
            dosimetro.Reiniciar();
        }

        public override void Pausar(bool p)
        {
            pausa = p;
            if (pedal != null) pedal.Habilitar(!p, "EN PAUSA");
        }

        public override string TextoTutor() =>
            $"La imagen de este caso se forma con {caso.segundosNecesarios:0.0} s de haz y tolera hasta {caso.segundosNecesarios + caso.holgura:0.0} s.\n" +
            "1. Da un paso atrás antes de pisar (a doble distancia recibes la cuarta parte).\n" +
            "2. Mantén el pedal y suelta cuando el medidor entre en la franja verde.";

        public override void AlActivarTutor()
        {
            float escala = MaximoMedidor();
            ventanaMeta.rectTransform.anchorMin = new Vector2(caso.segundosNecesarios / escala, 0f);
            ventanaMeta.rectTransform.anchorMax = new Vector2((caso.segundosNecesarios + caso.holgura) / escala, 1f);
            ventanaMeta.gameObject.SetActive(true);
        }

        public override string ConceptoDe(string codigo) => codigo switch
        {
            "DEV_SUBEXPUESTA" => "Soltar antes de que se forme la imagen obliga a repetir el disparo.",
            "DEV_EXCESO" => "Mantener el pedal más de lo necesario solo suma dosis.",
            "DEV_SIN_DISTANCIA" => "Distancia: un paso atrás reduce tu dosis a la cuarta parte (1/d²).",
            _ => codigo,
        };

        // ── Mecánica ─────────────────────────────────────────────────────────

        private float MaximoMedidor() => (caso.segundosNecesarios + caso.holgura) * 1.6f;
        private double TasaOperador() => FisicaDeDosis.InversoDelCuadrado(caso.tasaOperadorMsv, 1d, alejado ? 2d : 1d);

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

        private void Mantener(float dt)
        {
            haz += dt;
            Sesion.SumarDosis(TasaOperador() * dt, caso.tasaPacienteMGy * dt);
            dosimetro.FijarDosis("op", Sesion.CasoEnCurso.DosisOperadorMsv);
            dosimetro.FijarDosis("pac", Sesion.CasoEnCurso.DosisPacienteMGy);
            medidor.anchorMax = new Vector2(Mathf.Clamp01(haz / MaximoMedidor()), 1f);
            imagen.color = new Color(1f, 1f, 1f, Mathf.Clamp01(haz / caso.segundosNecesarios) * 0.9f);
        }

        private void Soltar(float segundos)
        {
            dosimetro.FijarTasa("op", 0);
            Ctx.Disparo();

            var errores = new List<(string, string)>();
            if (segundos < caso.segundosNecesarios)
                errores.Add(("DEV_SUBEXPUESTA", $"Soltó a los {segundos:0.0} s: la imagen no alcanzó a formarse."));
            else if (segundos > caso.segundosNecesarios + caso.holgura)
                errores.Add(("DEV_EXCESO", $"Mantuvo el pedal {segundos:0.0} s: más dosis de la necesaria."));
            if (!alejado)
                errores.Add(("DEV_SIN_DISTANCIA", "Disparó junto al paciente sin dar un paso atrás."));

            if (errores.Count == 0)
            {
                Ctx.Audio.Acierto();
                Ctx.Nova.Consecuencia("Imagen diagnóstica", new[] { "Se formó la imagen sin dosis de más y lejos del paciente." }, Tono.Exito, 2.5f);
                Ctx.ResolverCaso();
                return;
            }

            Sesion.AnotarIntentoFallido(errores);
            var lineas = new List<string>();
            foreach (var (_, mensaje) in errores) lineas.Add(mensaje);
            Ctx.Nova.Consecuencia(errores.Count > 1 ? "Este disparo tuvo varios problemas" : "Disparo no válido", lineas, Tono.Peligro);
            imagen.color = new Color(1f, 1f, 1f, 0f);
        }
    }
}
