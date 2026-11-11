using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Control por teclado (nuevo Input System).
///   (nada)  -> vuela aleteando a velocidad lenta
///   W       -> planear (alas quietas, más rápido)
///   A / D   -> girar
///   Espacio -> un aleteo por pulsación; mantenido, aletea sin parar (gana altura)
///   Shift   -> picado
///
/// Los ejes se suavizan para parecerse a lo que dará la cámara (valores continuos).
/// </summary>
public class KeyboardBirdInput : BirdInputSource
{
    [Tooltip("Velocidad (unidades/s) a la que cada eje llega a su objetivo. Más alto = más brusco.")]
    [SerializeField] private float responsiveness = 4f;

    private BirdInput current;
    private bool flapPending;

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) { current = BirdInput.None; return; }

        // Aletazo: se guarda hasta que el controlador lo lea (Update y FixedUpdate no van sincronizados).
        if (kb.spaceKey.wasPressedThisFrame) flapPending = true;

        float targetForward = kb.wKey.isPressed ? 1f : 0f;
        float targetDive = (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed) ? 1f : 0f;

        float targetTurn = 0f;
        if (kb.aKey.isPressed) targetTurn -= 1f;
        if (kb.dKey.isPressed) targetTurn += 1f;

        float step = responsiveness * Time.deltaTime;
        current.Forward = Mathf.MoveTowards(current.Forward, targetForward, step);
        current.Turn = Mathf.MoveTowards(current.Turn, targetTurn, step);
        current.Dive = Mathf.MoveTowards(current.Dive, targetDive, step);
    }

    public override BirdInput ReadInput()
    {
        BirdInput result = current;
        result.Flap = flapPending; // un aleteo por pulsación
        Keyboard kb = Keyboard.current;
        result.FlapHeld = kb != null && kb.spaceKey.isPressed; // mantener = aletear sin parar
        flapPending = false;
        return result;
    }
}
