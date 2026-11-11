/// <summary>
/// "Intenciones" del jugador en un instante. No sabe nada de teclas ni de cámara:
/// cualquier fuente de control (teclado, visión por computador, mando...) rellena esto.
/// </summary>
public struct BirdInput
{
    /// <summary>0..1 — Planear (W): alas extendidas y quietas, más velocidad.</summary>
    public float Forward;

    /// <summary>-1..1 — Girar. -1 = izquierda (A / inclinarse a la izquierda), 1 = derecha.</summary>
    public float Turn;

    /// <summary>
    /// true = ha habido UN aleteo desde la última lectura. Es un evento: cada true = un aletazo.
    ///  - Teclado: una pulsación de Espacio.
    ///  - Cámara: un movimiento de brazos arriba-abajo detectado.
    /// Si llega mientras el pájaro aún está aleteando, el controlador lo guarda y lo hace después.
    /// </summary>
    public bool Flap;

    /// <summary>
    /// true mientras se mantiene la orden de aletear (Espacio apretado). Mientras esté a true el pájaro
    /// encadena aletazos sin parar. La cámara puede dejarlo a false si solo detecta movimientos sueltos.
    /// </summary>
    public bool FlapHeld;

    /// <summary>0..1 — Picado (Shift / brazos pegados al torso).</summary>
    public float Dive;

    public static BirdInput None => new BirdInput();
}
