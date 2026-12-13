using UnityEngine;
using UnityEngine.UI;

namespace ArcoC.Simulador.Kit
{
    /// <summary>
    /// Recibe toques sin dibujar nada. Agranda lo que se toca de un control (una ficha de la sala, la barra de una
    /// perilla) sin cambiar cómo se ve: el toque sube por la jerarquía hasta el control, como el de su imagen. El
    /// medidor táctil lo cuenta como parte del control (Editor/MedidorTactil.cs).
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class AreaDeToque : Graphic
    {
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

        // Sin vértices: no dibuja nada, y el GraphicRaycaster lo encuentra por su rectángulo
        protected override void OnPopulateMesh(VertexHelper vh) => vh.Clear();
    }
}
