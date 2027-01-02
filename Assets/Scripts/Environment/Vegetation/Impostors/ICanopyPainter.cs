using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>
    /// Pinta por CPU las dos imágenes de un tipo de árbol, para cuando no se puede fotografiar el modelo. Devuelve
    /// píxeles RGBA (fila 0 = abajo); la misma semilla da siempre la misma imagen.
    /// </summary>
    public interface ICanopyPainter
    {
        /// <summary>Copa vista desde arriba.</summary>
        byte[] PaintTop(int size, Color leaf, int seed);

        /// <summary>Silueta lateral (tronco abajo, copa arriba).</summary>
        byte[] PaintSide(int size, Color leaf, Color bark, int seed);
    }
}
