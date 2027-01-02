using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Teclas de la cámara: cambiar de vista y volver a ponerla detrás del pájaro.</summary>
[RequireComponent(typeof(PlayerControls))]
public sealed class CameraKeys : MonoBehaviour
{
    [SerializeField] private BirdCameraFollow birdCamera;

    private KeyBindings bindings;

    private void Awake() => bindings = GetComponent<PlayerControls>().Bindings;

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;
        if (bindings.WasPressed(PlayerAction.SwitchCamera, keyboard)) birdCamera.SetFirstPersonMode(!birdCamera.IsFirstPersonMode);
        if (bindings.WasPressed(PlayerAction.RecenterCamera, keyboard)) birdCamera.RecenterHeadView();
    }
}
