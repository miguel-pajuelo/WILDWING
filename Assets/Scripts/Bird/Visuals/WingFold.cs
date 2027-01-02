using System;
using UnityEngine;

/// <summary>
/// Pliega las alas contra el cuerpo en picado, girando sus huesos por encima de la animación.
/// Los huesos del modelo van a lo largo de su eje Y (como en Blender): se gira el hueso raíz para que su Y apunte hacia la
/// cola (y un poco hacia fuera) y se estiran los huesos hijos para que el ala quede recta junto al cuerpo.
/// </summary>
[Serializable]
public sealed class WingFold
{
    [Tooltip("Hueso raíz del ala izquierda. Si se deja vacío se busca 'Wing.Left' dentro del modelo.")]
    [SerializeField] private Transform leftWingRoot;
    [Tooltip("Hueso raíz del ala derecha. Si se deja vacío se busca 'Wing.Right' dentro del modelo.")]
    [SerializeField] private Transform rightWingRoot;
    [Tooltip("Cuánto se pliegan las alas en picado (0 = nada, 1 = pegadas del todo al cuerpo).")]
    [Range(0f, 1f)] [SerializeField] private float diveFoldAmount = 1f;
    [Tooltip("Ángulo de las alas plegadas hacia fuera respecto a la cola (grados). 0 = totalmente pegadas.")]
    [Range(0f, 45f)] [SerializeField] private float foldedOutwardAngle = 8f;
    [Tooltip("Ángulo de las alas plegadas hacia arriba (+) o abajo (-) respecto al cuerpo (grados).")]
    [Range(-45f, 45f)] [SerializeField] private float foldedVerticalAngle = 5f;
    [Tooltip("Lo rápido que se pliegan/despliegan las alas (más alto = más rápido).")]
    [SerializeField] private float foldSmoothing = 5f;

    private float weight; // 0 = la animación, 1 = alas plegadas

    public void FindBones(Transform model)
    {
        if (leftWingRoot == null) leftWingRoot = FindDeep(model, "Wing.Left");
        if (rightWingRoot == null) rightWingRoot = FindDeep(model, "Wing.Right");
        if (leftWingRoot == null || rightWingRoot == null)
            Debug.LogWarning("WingFold: no encuentro los huesos de las alas; asígnalos a mano para plegarlas en picado.", model);
    }

    public void Tick(bool folded, float deltaTime) =>
        weight = Mathf.Lerp(weight, folded ? diveFoldAmount : 0f, 1f - Mathf.Exp(-foldSmoothing * deltaTime));

    /// <summary>Hay que llamarlo después de la animación y de colocar el modelo.</summary>
    /// <param name="body">Su forward es hacia donde mira el pájaro.</param>
    public void Apply(Transform body)
    {
        if (weight <= 0.001f) return;
        Fold(leftWingRoot, body);
        Fold(rightWingRoot, body);
    }

    private void Fold(Transform wingRoot, Transform body)
    {
        if (wingRoot == null) return;

        float side = Mathf.Sign(Vector3.Dot(wingRoot.position - body.position, body.right));
        Vector3 folded = Quaternion.AngleAxis(side * -foldedOutwardAngle, body.up)
                       * Quaternion.AngleAxis(foldedVerticalAngle, body.right)
                       * -body.forward;

        Quaternion foldedRotation = Quaternion.FromToRotation(wingRoot.up, folded) * wingRoot.rotation;
        wingRoot.rotation = Quaternion.Slerp(wingRoot.rotation, foldedRotation, weight);

        // Los huesos siguientes del ala, en línea con el primero (ala recta pegada al cuerpo).
        for (Transform bone = FirstChild(wingRoot); bone != null; bone = FirstChild(bone))
            bone.localRotation = Quaternion.Slerp(bone.localRotation, Quaternion.identity, weight);
    }

    private static Transform FirstChild(Transform bone) => bone.childCount > 0 ? bone.GetChild(0) : null;

    private static Transform FindDeep(Transform parent, string boneName)
    {
        if (parent.name == boneName) return parent;
        foreach (Transform child in parent)
        {
            Transform found = FindDeep(child, boneName);
            if (found != null) return found;
        }
        return null;
    }
}
