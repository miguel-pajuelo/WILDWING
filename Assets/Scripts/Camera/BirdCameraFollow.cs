using UnityEngine;

/// <summary>
/// Cámara que sigue al pájaro en tercera o en primera persona. Solo coordina: cada vista sabe dónde colocarse y
/// la mirada libre y el campo de visión se aplican encima de la vista que esté activa.
/// </summary>
[RequireComponent(typeof(Camera))]
public class BirdCameraFollow : MonoBehaviour
{
    [Tooltip("Pájaro al que sigue (si se deja vacío, se busca solo).")]
    [SerializeField] private BirdController bird;
    [Tooltip("Empezar en primera persona (vista de cabina).")]
    [SerializeField] private bool firstPersonMode = false;

    [SerializeField] private FirstPersonView firstPerson = new FirstPersonView();
    [SerializeField] private ThirdPersonView thirdPerson = new ThirdPersonView();
    [SerializeField] private CameraFreeLook freeLook = new CameraFreeLook();
    [SerializeField] private SpeedFieldOfView fieldOfView = new SpeedFieldOfView();

    private Camera cam;

    public static BirdCameraFollow Instance { get; private set; }
    public bool IsFirstPersonMode => firstPersonMode;

    private void Awake()
    {
        Instance = this;
        FindReferences();
        if (bird == null) Debug.LogWarning("BirdCameraFollow: no hay ningún pájaro al que seguir.", this);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start() => SnapToTarget();

    private void Update()
    {
        if (!firstPersonMode) thirdPerson.UpdateZoom();
        freeLook.Update();
    }

    private void LateUpdate()
    {
        if (bird == null) return;

        thirdPerson.Follow(bird); // también en primera persona, para que al volver ya esté en su sitio
        cam.fieldOfView = fieldOfView.Next(cam.fieldOfView, bird.NormalizedSpeed);
        Place();
    }

    /// <summary>Se coloca de golpe detrás del pájaro, sin suavizados.</summary>
    [ContextMenu("Snap To Target")]
    public void SnapToTarget()
    {
        FindReferences();
        if (bird == null) return;

        thirdPerson.SnapTo(bird);
        freeLook.Reset();
        cam.fieldOfView = fieldOfView.Base;
        Place();
    }

    public void SetFirstPersonMode(bool enable)
    {
        firstPersonMode = enable;
        Debug.Log($"[BirdCameraFollow] Primera persona: {(enable ? "activada" : "desactivada")}.");
    }

    /// <summary>Vuelve a mirar al frente, detrás del pájaro y a la distancia inicial.</summary>
    [ContextMenu("Recenter Head View")]
    public void RecenterHeadView()
    {
        if (bird == null) return;

        thirdPerson.Recenter(bird);
        freeLook.Reset();
        Debug.Log("[BirdCameraFollow] Vista recentrada.");
    }

    private void FindReferences()
    {
        if (cam == null) cam = GetComponent<Camera>();
        if (bird == null) bird = FindAnyObjectByType<BirdController>();
    }

    private void Place()
    {
        Pose view = firstPersonMode ? firstPerson.PoseOn(bird.transform)
                                    : thirdPerson.PoseBehind(bird.transform, transform.forward);
        transform.SetPositionAndRotation(view.position, view.rotation * freeLook.Rotation);
    }
}
