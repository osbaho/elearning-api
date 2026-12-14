using System;
using UnityEngine;
using UnityEngine.UI;

namespace ArcoC.Simulador.Kit
{
    /// <summary>
    /// Recibe toques sin dibujar nada. Agranda lo que se toca de un control (una ficha de la sala, la barra de una
    /// perilla) sin cambiar cómo se ve: el toque sube por la jerarquía hasta el control, como el de su imagen. El
    /// medidor táctil lo cuenta como parte del control (Editor/MedidorTactil.cs).
    ///
    /// <see cref="Acepta"/> reparte los toques donde el área se monta sobre otro control: si da false para un punto, el
    /// toque sigue hacia lo que está debajo (Kit/SalaVista.cs, las fichas y el arco).
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class AreaDeToque : Graphic, ICanvasRaycastFilter
    {
        /// <summary>Si no es null, decide qué puntos de la pantalla son de este control.</summary>
        public Func<Vector2, Camera, bool> Acepta;

        /// <summary>Un área de <paramref name="tamano"/> centrada en <paramref name="padre"/>.</summary>
        public static AreaDeToque Crear(Transform padre, Vector2 tamano) =>
            Crear(padre, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), -tamano / 2f, tamano / 2f);

        /// <summary>Un área anclada en <paramref name="padre"/>, detrás de lo que ya tiene.</summary>
        public static AreaDeToque Crear(Transform padre, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax)
        {
            var go = new GameObject("AreaDeToque", typeof(RectTransform), typeof(CanvasRenderer));
            go.transform.SetParent(padre, false);
            go.transform.SetAsFirstSibling();
            Ui.Anclar((RectTransform)go.transform, aMin, aMax, oMin, oMax);
            var a = go.AddComponent<AreaDeToque>();
            a.raycastTarget = true;
            return a;
        }

        public bool IsRaycastLocationValid(Vector2 sp, Camera cam) => Acepta == null || Acepta(sp, cam);

        // Sin vértices: no dibuja nada, y el GraphicRaycaster lo encuentra por su rectángulo
        protected override void OnPopulateMesh(VertexHelper vh) => vh.Clear();
    }

    /// <summary>
    /// Un control que reparte con otro los toques donde sus áreas se montan (<see cref="AreaDeToque.Acepta"/>): el
    /// medidor táctil no lo cuenta como encimado.
    /// </summary>
    public interface IReparteToques
    {
        bool ReparteCon(GameObject otro);
    }
}
