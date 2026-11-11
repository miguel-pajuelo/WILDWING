using UnityEngine;

/// <summary>
/// Cámara en tercera persona que sigue al pájaro desde detrás y algo por encima.
/// Solo sigue el giro horizontal (yaw), no el cabeceo, para no marear.
/// Abre el campo de visión con la velocidad para dar sensación de rapidez en el picado.
///
/// Va en la "Main Camera". Arrastra el objeto "Player" al campo Target.
/// </summary>
public class BirdCameraFollow : MonoBehaviour
{
    [SerializeField] private Transform target;

    [Header("Posición")]
    [Tooltip("Distancia detrás del pájaro (metros).")]
    [SerializeField] private float distance = 7f;
    [Tooltip("Altura por encima del pájaro (metros).")]
    [SerializeField] private float height = 3.5f;
    [Tooltip("Punto al que mira, relativo al pájaro. Con Y > 0 la cámara mira por encima del pájaro y este queda en la parte baja de la pantalla (estilo tercera persona).")]
    [SerializeField] private Vector3 lookOffset = new Vector3(0f, 1f, 0f);
    [SerializeField] private float positionSmoothing = 6f;
    [SerializeField] private float rotationSmoothing = 10f;

    [Header("Campo de visión")]
    [SerializeField] private float baseFov = 60f;
    [SerializeField] private float maxSpeedFov = 80f;
    [SerializeField] private float fovSmoothing = 3f;

    private Camera cam;
    private BirdController bird;

    private void Awake()
    {
        cam = GetComponent<Camera>();

        // Si no se ha asignado Target, buscar el pájaro en la escena automáticamente.
        if (target == null)
        {
            BirdController found = FindAnyObjectByType<BirdController>();
            if (found != null) target = found.transform;
        }

        if (target != null) bird = target.GetComponent<BirdController>();
        if (target == null) Debug.LogWarning("BirdCameraFollow: falta asignar el Target (arrastra el Player).", this);
    }

    // Al empezar, colocarse directamente detrás del pájaro (sin viajar desde donde estuviera la cámara).
    private void Start() => SnapToTarget();

    [ContextMenu("Snap To Target")]
    public void SnapToTarget()
    {
        if (target == null) return;
        transform.position = DesiredPosition();
        transform.rotation = Quaternion.LookRotation(target.position + lookOffset - transform.position);
    }

    private Vector3 DesiredPosition()
    {
        Quaternion yawOnly = Quaternion.Euler(0f, target.eulerAngles.y, 0f);
        return target.position + yawOnly * new Vector3(0f, height, -distance);
    }

    private void LateUpdate()
    {
        if (target == null) return;

        Vector3 desiredPosition = DesiredPosition();

        float t = 1f - Mathf.Exp(-positionSmoothing * Time.deltaTime);
        transform.position = Vector3.Lerp(transform.position, desiredPosition, t);

        Quaternion desiredRotation = Quaternion.LookRotation(target.position + lookOffset - transform.position);
        float r = 1f - Mathf.Exp(-rotationSmoothing * Time.deltaTime);
        transform.rotation = Quaternion.Slerp(transform.rotation, desiredRotation, r);

        if (cam != null && bird != null)
        {
            float targetFov = Mathf.Lerp(baseFov, maxSpeedFov, bird.NormalizedSpeed);
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, 1f - Mathf.Exp(-fovSmoothing * Time.deltaTime));
        }
    }
}
