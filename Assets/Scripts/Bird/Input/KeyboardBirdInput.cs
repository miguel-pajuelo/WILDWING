using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Control por teclado (nuevo Input System). Las teclas salen de <see cref="PlayerControls"/>; al empezar son:
///   (nada)  -> vuela aleteando a velocidad de crucero
///   W       -> planear (alas quietas, conserva velocidad)
///   S       -> frenar / air-brake (cuerpo vertical, alas abiertas aleteando)
///   A / D   -> girar
///   Espacio / clic izquierdo -> un aleteo por pulsación (no repite al mantener)
///   Shift   -> picado
///
/// Los ejes se suavizan para que el control sea progresivo (valores continuos).
/// </summary>
[RequireComponent(typeof(PlayerControls))]
public class KeyboardBirdInput : BirdInputSource
{
    [Tooltip("Velocidad (unidades/s) a la que cada eje llega a su objetivo. Más alto = más brusco.")]
    [SerializeField] private float responsiveness = 4f;

    private KeyBindings bindings;
    private BirdInput current;
    private bool flapPending;

    private void Awake() => bindings = GetComponent<PlayerControls>().Bindings;

    private void OnDisable()
    {
        current = BirdInput.None;
        flapPending = false;
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) { current = BirdInput.None; return; }

        // Aletazo: se guarda hasta que el controlador lo lea (una pulsación o un clic = un aleteo).
        if (bindings.WasPressed(PlayerAction.Flap, kb)) flapPending = true;
        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame) flapPending = true;

        float targetForward = bindings.IsHeld(PlayerAction.Glide, kb) ? 1f : 0f;
        float targetBrake = bindings.IsHeld(PlayerAction.Brake, kb) ? 1f : 0f;
        float targetDive = bindings.IsHeld(PlayerAction.Dive, kb) ? 1f : 0f;

        float targetTurn = 0f;
        if (bindings.IsHeld(PlayerAction.TurnLeft, kb)) targetTurn -= 1f;
        if (bindings.IsHeld(PlayerAction.TurnRight, kb)) targetTurn += 1f;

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
        flapPending = false;
        return result;
    }
}
