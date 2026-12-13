using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ArcoC.Simulador.Kit
{
    public enum Tono { Info, Peligro, Tutor, Exito }

    /// <summary>
    /// La voz de la Dra. Nova en pantalla (kit K5).
    ///
    /// - <see cref="Consecuencia"/>: tarjeta abajo a la derecha, sin tapar el pedal ni el dosímetro y sin bloquear el juego. Llega <b>después</b> de que el
    ///   error se vio en la escena y dice el porqué; si el intento tuvo varios errores van todos juntos.
    /// - <see cref="Modal"/>: presentación de la partida, caso resuelto y avisos que esperan un clic.
    /// - <see cref="Tutor"/>: al tercer intento fallido del caso. Detiene el reloj y exige una lectura
    ///   mínima antes de seguir (regla vigente: 15 s).
    /// </summary>
    public class TarjetaNova : MonoBehaviour
    {
        private RectTransform capaTarjeta;
        private RectTransform capaModal;

        private Image tarjetaFondo, tarjetaFranja;
        private TMP_Text tarjetaTitulo, tarjetaCuerpo;
        private Coroutine ocultar;

        private GameObject modal;
        private Image modalFranja;
        private TMP_Text modalTitulo, modalCuerpo;
        private Button modalBoton;
        private Action modalAccion;
        private Coroutine cuentaAtras;

        public bool ModalAbierto => modal != null && modal.activeSelf;

        public static TarjetaNova Crear(RectTransform raiz)
        {
            var go = new GameObject("TarjetaNova", typeof(RectTransform));
            go.transform.SetParent(raiz, false);
            Ui.Anclar((RectTransform)go.transform, Vector2.zero, Vector2.one);
            var t = go.AddComponent<TarjetaNova>();
            t.Construir();
            return t;
        }

        private void Construir()
        {
            capaTarjeta = Ui.Rect("CapaTarjeta", transform, Vector2.zero, Vector2.one);
            capaModal = Ui.Rect("CapaModal", transform, Vector2.zero, Vector2.one);
            // En el teléfono (Kit/Pantalla.cs), la tarjeta y el mensaje son más grandes y con letras más grandes, y la
            // tarjeta entera se cierra con un toque: la «×» queda como señal
            bool c = Pantalla.Compacta;

            // Tarjeta de consecuencia: franja inferior central, por encima del pedal
            tarjetaFondo = Ui.Caja("Consecuencia", capaTarjeta, new Color(0.03f, 0.10f, 0.14f, 0.97f),
                c ? new Vector2(0.50f, 0f) : new Vector2(0.53f, 0f), c ? new Vector2(0.99f, 0f) : new Vector2(0.98f, 0f),
                c ? new Vector2(0f, 12f) : new Vector2(0f, 24f), c ? new Vector2(0f, 412f) : new Vector2(0f, 214f), recibeToques: true);
            // Rebota al aparecer: su lienzo evita rehacer el juego de abajo. El botón de cerrar sigue recibiendo toques
            // por el GraphicRaycaster que agrega LienzoPropio
            Ui.LienzoPropio(tarjetaFondo);
            tarjetaFranja = Ui.Caja("Franja", tarjetaFondo.transform, Ui.Cian, new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(8f, 0f));
            tarjetaTitulo = Ui.Texto("Titulo", tarjetaFondo.transform, "", c ? 30 : 22, Ui.Cian, TextAlignmentOptions.TopLeft,
                new Vector2(0f, 1f), new Vector2(1f, 1f), c ? new Vector2(26f, -58f) : new Vector2(26f, -44f),
                c ? new Vector2(-84f, -12f) : new Vector2(-70f, -12f), negrita: true);
            tarjetaCuerpo = Ui.Texto("Cuerpo", tarjetaFondo.transform, "", c ? 26 : 21, Ui.Claro, TextAlignmentOptions.TopLeft,
                Vector2.zero, Vector2.one, c ? new Vector2(26f, 14f) : new Vector2(26f, 12f), c ? new Vector2(-26f, -66f) : new Vector2(-26f, -48f));
            if (c)
            {
                var cerrar = tarjetaFondo.gameObject.AddComponent<Button>();
                cerrar.transition = Selectable.Transition.None;
                cerrar.navigation = new Navigation { mode = Navigation.Mode.None };
                cerrar.onClick.AddListener(OcultarConsecuencia);
                Ui.Texto("Cerrar", tarjetaFondo.transform, "×", 44, Ui.TextoTenue, TextAlignmentOptions.Center,
                    new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-74f, -66f), new Vector2(-14f, -8f), negrita: true);
            }
            else
            {
                Ui.BotonAnclado("Cerrar", tarjetaFondo.transform, "×", Ui.Boton, OcultarConsecuencia,
                    new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-56f, -52f), new Vector2(-10f, -8f), 26);
            }
            tarjetaFondo.gameObject.SetActive(false);

            // Modal
            modal = new GameObject("Modal", typeof(RectTransform));
            modal.transform.SetParent(capaModal, false);
            Ui.Anclar((RectTransform)modal.transform, Vector2.zero, Vector2.one);
            Ui.Velo("Velo", modal.transform);
            var caja = Ui.Caja("Caja", modal.transform, new Color(0.03f, 0.10f, 0.14f, 0.99f),
                c ? new Vector2(0.05f, 0.04f) : new Vector2(0.22f, 0.2f), c ? new Vector2(0.95f, 0.96f) : new Vector2(0.78f, 0.8f),
                Vector2.zero, Vector2.zero, recibeToques: true);
            var borde = caja.gameObject.AddComponent<Outline>();
            borde.effectColor = new Color(Ui.Cian.r, Ui.Cian.g, Ui.Cian.b, 0.5f);
            borde.effectDistance = new Vector2(2f, -2f);
            modalFranja = Ui.Caja("Franja", caja.transform, Ui.Cian, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -8f), Vector2.zero);
            Ui.Texto("Firma", caja.transform, "DRA. NOVA", c ? 24 : 18, Ui.TextoTenue, TextAlignmentOptions.TopLeft,
                new Vector2(0f, 1f), new Vector2(1f, 1f), c ? new Vector2(40f, -62f) : new Vector2(36f, -52f),
                c ? new Vector2(-40f, -22f) : new Vector2(-36f, -22f), negrita: true);
            modalTitulo = Ui.Texto("Titulo", caja.transform, "", c ? 40 : 34, Ui.Cian, TextAlignmentOptions.TopLeft,
                new Vector2(0f, 1f), new Vector2(1f, 1f), c ? new Vector2(40f, -128f) : new Vector2(36f, -106f),
                c ? new Vector2(-40f, -64f) : new Vector2(-36f, -52f), negrita: true);
            modalCuerpo = Ui.Texto("Cuerpo", caja.transform, "", c ? 30 : 24, Ui.Claro, TextAlignmentOptions.TopLeft,
                Vector2.zero, Vector2.one, c ? new Vector2(40f, 172f) : new Vector2(36f, 100f), c ? new Vector2(-40f, -140f) : new Vector2(-36f, -118f));
            modalBoton = Ui.BotonAnclado("Continuar", caja.transform, "CONTINUAR", Ui.Accion, () =>
            {
                var accion = modalAccion;
                modalAccion = null;
                modal.SetActive(false);
                accion?.Invoke();
            }, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), c ? new Vector2(-320f, 28f) : new Vector2(-190f, 26f),
                c ? new Vector2(320f, 28f + Pantalla.Tactil + 4f) : new Vector2(190f, 86f), c ? 30 : 24);
            modal.SetActive(false);
        }

        // ── Consecuencia ─────────────────────────────────────────────────────

        public void Consecuencia(string titulo, IList<string> lineas, Tono tono, float segundosVisible = 0f)
        {
            Color c = ColorDe(tono);
            tarjetaFranja.color = c;
            tarjetaTitulo.color = c;
            tarjetaTitulo.text = titulo;
            tarjetaCuerpo.text = lineas == null || lineas.Count == 0 ? "" :
                lineas.Count == 1 ? lineas[0] : "• " + string.Join("\n• ", lineas);
            tarjetaFondo.gameObject.SetActive(true);
            StartCoroutine(Rebote((RectTransform)tarjetaFondo.transform));
            if (ocultar != null) StopCoroutine(ocultar);
            ocultar = segundosVisible > 0f ? StartCoroutine(OcultarEn(segundosVisible)) : null;
        }

        public void OcultarConsecuencia()
        {
            if (ocultar != null) { StopCoroutine(ocultar); ocultar = null; }
            tarjetaFondo.gameObject.SetActive(false);
        }

        // ── Modal ────────────────────────────────────────────────────────────

        public void Modal(string titulo, string cuerpo, string boton, Action alContinuar, Tono tono = Tono.Info)
        {
            if (cuentaAtras != null) { StopCoroutine(cuentaAtras); cuentaAtras = null; }
            OcultarConsecuencia();
            Color c = ColorDe(tono);
            modalFranja.color = c;
            modalTitulo.color = c;
            modalTitulo.text = titulo;
            modalCuerpo.text = cuerpo;
            Ui.EtiquetaDe(modalBoton, boton);
            modalBoton.interactable = true;
            modalBoton.gameObject.SetActive(!string.IsNullOrEmpty(boton));
            modalAccion = alContinuar;
            modal.SetActive(true);
            modal.transform.SetAsLastSibling();
        }

        /// <summary>Pruebas automatizadas (PuenteDePruebas): pulsa el botón del modal si está habilitado.</summary>
        public bool SimularBotonModal()
        {
            if (!ModalAbierto || modalBoton == null || !modalBoton.gameObject.activeInHierarchy || !modalBoton.interactable) return false;
            modalBoton.onClick.Invoke();
            return true;
        }

        public string TextoModal => ModalAbierto ? modalTitulo.text : "";

        /// <summary>Tutor: lectura obligatoria con cuenta atrás; el botón se habilita al terminar.</summary>
        public void Tutor(string titulo, string cuerpo, float segundosLectura, Action alTerminar)
        {
            Modal(titulo, cuerpo, "", alTerminar, Tono.Tutor);
            modalBoton.gameObject.SetActive(true);
            modalBoton.interactable = false;
            cuentaAtras = StartCoroutine(CuentaAtras(segundosLectura));
        }

        private IEnumerator CuentaAtras(float segundos)
        {
            int mostrado = -1;
            for (float t = segundos; t > 0f; t -= Time.unscaledDeltaTime)
            {
                // Una vez por segundo: el texto armado en cada cuadro era basura para el recolector
                int s = Mathf.CeilToInt(t);
                if (s != mostrado)
                {
                    mostrado = s;
                    Ui.EtiquetaDe(modalBoton, $"LEE CON CALMA · {s} s");
                }
                yield return null;
            }
            Ui.EtiquetaDe(modalBoton, "ENTENDIDO, SEGUIR");
            modalBoton.interactable = true;
            cuentaAtras = null;
        }

        private IEnumerator OcultarEn(float s)
        {
            yield return new WaitForSecondsRealtime(s);
            tarjetaFondo.gameObject.SetActive(false);
            ocultar = null;
        }

        private static IEnumerator Rebote(RectTransform rt)
        {
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.18f)
            {
                float k = 1f + 0.04f * Mathf.Sin(t * Mathf.PI);
                rt.localScale = new Vector3(k, k, 1f);
                yield return null;
            }
            rt.localScale = Vector3.one;
        }

        public static Color ColorDe(Tono tono) => tono switch
        {
            Tono.Peligro => Ui.Rojo,
            Tono.Tutor => Ui.Ambar,
            Tono.Exito => Ui.Verde,
            _ => Ui.Cian,
        };
    }
}
