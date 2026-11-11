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
    /// true = el jugador quiere aletear. El controlador da un aletazo completo cada vez que esto
    /// está a true y el anterior ya ha terminado, así que:
    ///  - Teclado: true mientras se mantiene Espacio (o si se pulsó desde la última lectura) -> aletea sin parar.
    ///  - Cámara: true durante el frame en que se detecte un movimiento de brazos -> un aletazo por movimiento.
    /// </summary>
    public bool Flap;

    /// <summary>0..1 — Picado (Shift / brazos pegados al torso).</summary>
    public float Dive;

    public static BirdInput None => new BirdInput();
}
