using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Control por teclado (nuevo Input System).
///   (nada)  -> vuela aleteando a velocidad de crucero
///   W       -> planear (alas quietas, conserva velocidad)
///   S       -> frenar / air-brake (cuerpo vertical, alas abiertas aleteando)
///   A / D   -> girar
///   Espacio / clic izquierdo -> un aleteo por pulsación (no repite al mantener), siempre a fuerza 1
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

        // Aletazo: se guarda hasta que el controlador lo lea (una pulsación o un clic = un aleteo a fuerza 1).
        if (kb.spaceKey.wasPressedThisFrame) flapPending = true;
        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame) flapPending = true;

        float targetForward = (kb.wKey.isPressed || kb.upArrowKey.isPressed) ? 1f : 0f;
        float targetBrake = (kb.sKey.isPressed || kb.downArrowKey.isPressed) ? 1f : 0f;
        float targetDive = (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed) ? 1f : 0f;

        float targetTurn = 0f;
        if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) targetTurn -= 1f;
        if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) targetTurn += 1f;

        float step = responsiveness * Time.deltaTime;
        current.Forward = Mathf.MoveTowards(current.Forward, targetForward, step);
        current.Brake = Mathf.MoveTowards(current.Brake, targetBrake, step);
        current.Turn = Mathf.MoveTowards(current.Turn, targetTurn, step);
        current.Dive = Mathf.MoveTowards(current.Dive, targetDive, step);
    }

    public override BirdInput ReadInput()
    {
        BirdInput result = current;
        result.Flap = flapPending; // un aleteo puntual por pulsación
        result.FlapStrength = 1f;  // teclado/ratón: todo o nada
        result.HasFlapAim = false; // dirección normal (subida + avance)
        flapPending = false;
        return result;
    }
}
