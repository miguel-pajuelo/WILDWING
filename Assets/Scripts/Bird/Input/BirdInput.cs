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
    /// (0..1] — Fuerza de ese aletazo. Teclado/ratón: siempre 1 (todo o nada). Cámara: amplitud del arco de los brazos.
    /// 0 (sin rellenar) cuenta como 1.
    /// </summary>
    public float FlapStrength;

    /// <summary>true si FlapAim trae una dirección; si no, el aletazo usa la mezcla normal de subida y avance.</summary>
    public bool HasFlapAim;

    /// <summary>0..1 — Dirección del aletazo: 0 = recto (todo avance), 0.5 = diagonal (normal), 1 = vertical (todo subida).</summary>
    public float FlapAim;

    /// <summary>0..1 — Picado (Shift / brazos pegados al torso).</summary>
    public float Dive;

    /// <summary>0..1 — Frenado / Air-brake (S / palmas hacia delante): cuerpo perpendicular al avance y alas abiertas aleteando.</summary>
    public float Brake;

    public static BirdInput None => new BirdInput();
}
