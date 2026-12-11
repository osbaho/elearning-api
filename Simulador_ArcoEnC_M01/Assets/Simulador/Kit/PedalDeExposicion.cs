using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ArcoC.Simulador.Kit
{
    /// <summary>
    /// Pedal de exposición (kit K2): se dispara mientras se mantiene presionado, con el tono de exposición
    /// sonando. El minijuego recibe los segundos de haz y decide la dosis y la imagen.
    ///
    /// Se mantiene con el puntero o el dedo (soltar o salir del botón corta el haz) y también con la barra
    /// espaciadora, para quien no usa el ratón. Un toque muy corto cuenta igual como un disparo.
    /// </summary>
    public class PedalDeExposicion : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        /// <summary>Empezó el haz.</summary>
        public event Action AlPresionar;
        /// <summary>El haz sigue activo (segundos de este cuadro).</summary>
        public event Action<float> AlMantener;
        /// <summary>Se cortó el haz (segundos totales de este disparo).</summary>
        public event Action<float> AlSoltar;

        public bool Pulsado { get; set; } = true;
        public bool Activo => activo;

        private bool habilitado = true;
        private bool activo;
        private bool porTeclado;
        private float segundos;
        private Image fondo;
        private Image anillo;
        private TMP_Text etiqueta;
        private string textoReposo = "MANTÉN PARA DISPARAR";

        public static PedalDeExposicion Crear(Transform padre, Vector2 aMin, Vector2 aMax, Vector2 oMin = default, Vector2 oMax = default)
        {
            var fondo = Ui.Caja("Pedal", padre, new Color(0.05f, 0.16f, 0.22f, 1f), aMin, aMax, oMin, oMax, recibeToques: true);
            var pedal = fondo.gameObject.AddComponent<PedalDeExposicion>();
            pedal.fondo = fondo;
            var borde = fondo.gameObject.AddComponent<Outline>();
            borde.effectColor = Ui.Cian;
            borde.effectDistance = new Vector2(2f, -2f);
            pedal.anillo = Ui.Caja("Brillo", fondo.transform, new Color(Ui.Cian.r, Ui.Cian.g, Ui.Cian.b, 0f), Vector2.zero, Vector2.one);
            pedal.etiqueta = Ui.Texto("Etiqueta", fondo.transform, pedal.textoReposo, 26, Ui.Claro, TextAlignmentOptions.Center,
                Vector2.zero, Vector2.one, new Vector2(10f, 6f), new Vector2(-10f, -6f), negrita: true);
            return pedal;
        }

        public void Habilitar(bool si, string textoBloqueo = null)
        {
            habilitado = si;
            if (!si && activo) Soltar();
            etiqueta.text = si ? textoReposo : (textoBloqueo ?? "PEDAL BLOQUEADO");
            etiqueta.color = si ? Ui.Claro : Ui.TextoTenue;
        }

        public void TextoEnReposo(string texto)
        {
            textoReposo = texto;
            if (habilitado && !activo) etiqueta.text = texto;
        }

        public void OnPointerDown(PointerEventData e) { if (!porTeclado) Presionar(); }
        public void OnPointerUp(PointerEventData e) { if (!porTeclado) Soltar(); }
        public void OnPointerExit(PointerEventData e) { if (!porTeclado && activo) Soltar(); }

        private void Update()
        {
            var teclado = Keyboard.current;
            if (teclado != null)
            {
                if (teclado.spaceKey.wasPressedThisFrame && !activo) { porTeclado = true; Presionar(); }
                else if (porTeclado && teclado.spaceKey.wasReleasedThisFrame) { Soltar(); porTeclado = false; }
            }

            if (activo)
            {
                float dt = Time.deltaTime;
                segundos += dt;
                AlMantener?.Invoke(dt);
                if (!activo) return; // el juego cortó el haz dentro de AlMantener (p. ej., ánodo bloqueado)
                // Brillo que late a 8 Hz en pulsado y queda fijo en continuo
                // Con movimiento reducido el brillo queda fijo: el modo se distingue por el texto y el sonido
                float a = Pulsado && !CArmSimulator.Web.WebLaunchContext.ReducedMotion ? (Mathf.Repeat(Time.unscaledTime, 0.125f) < 0.06f ? 0.55f : 0.15f) : 0.45f;
                anillo.color = new Color(Ui.Cian.r, Ui.Cian.g, Ui.Cian.b, a);
            }
        }

        private void OnDisable()
        {
            if (activo) Soltar();
        }

        /// <summary>Pruebas automatizadas (PuenteDePruebas): pisar y soltar el pedal como el estudiante.</summary>
        public void SimularPresionar() => Presionar();
        public void SimularSoltar() => Soltar();

        private void Presionar()
        {
            if (!habilitado || activo) return;
            activo = true;
            segundos = 0f;
            fondo.color = new Color(0.10f, 0.32f, 0.40f, 1f);
            etiqueta.text = Pulsado ? "EXPONIENDO · PULSADO" : "EXPONIENDO · CONTINUO";
            if (AudioSimulador.Instancia != null) AudioSimulador.Instancia.EmpezarExposicion(Pulsado);
            AlPresionar?.Invoke();
        }

        private void Soltar()
        {
            if (!activo) return;
            activo = false;
            fondo.color = new Color(0.05f, 0.16f, 0.22f, 1f);
            anillo.color = new Color(Ui.Cian.r, Ui.Cian.g, Ui.Cian.b, 0f);
            etiqueta.text = habilitado ? textoReposo : etiqueta.text;
            if (AudioSimulador.Instancia != null) AudioSimulador.Instancia.TerminarExposicion();
            AlSoltar?.Invoke(segundos);
        }
    }
}
