using UnityEngine;

/// <summary>
/// Clase base de cualquier forma de controlar al pájaro.
/// BirdController solo habla con esta clase, así que cambiar de teclado a cámara
/// es tan simple como cambiar qué componente hereda de aquí.
///
/// Para crear un control nuevo (p. ej. CameraBirdInput):
///   1. Hereda de BirdInputSource.
///   2. Implementa ReadInput() devolviendo un BirdInput.
///      Ojo: Flap es un evento. Devuélvelo a true UNA vez por aletazo detectado
///      y luego vuelve a false (ReadInput "consume" el aletazo).
///   3. Arrastra el componente al campo "Input Source" de BirdController.
/// </summary>
public abstract class BirdInputSource : MonoBehaviour
{
    /// <summary>Devuelve las intenciones actuales del jugador. Se llama una vez por paso de física.</summary>
    public abstract BirdInput ReadInput();
}
