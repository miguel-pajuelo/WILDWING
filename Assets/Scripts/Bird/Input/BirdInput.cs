/// <summary>
/// "Intenciones" del jugador en un instante. No sabe nada de teclas:
/// cualquier fuente de control (teclado, mando...) rellena esto.
/// </summary>
public struct BirdInput
{
    /// <summary>0..1 — Planear (W): alas extendidas y quietas, más velocidad.</summary>
    public float Forward;

    /// <summary>-1..1 — Girar. -1 = izquierda (A), 1 = derecha.</summary>
    public float Turn;

    /// <summary>
    /// true = ha habido UN aleteo desde la última lectura. Es un evento: cada true = un aletazo
    /// (en teclado, una pulsación de Espacio).
    /// Si llega mientras el pájaro aún está aleteando, el controlador lo guarda y lo hace después.
    /// </summary>
    public bool Flap;

    /// <summary>0..1 — Picado (Shift).</summary>
    public float Dive;

    /// <summary>0..1 — Frenado / Air-brake (S): cuerpo perpendicular al avance y alas abiertas aleteando.</summary>
    public float Brake;

    public static BirdInput None => new BirdInput();
}
