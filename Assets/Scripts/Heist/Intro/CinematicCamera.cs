using UnityEngine;

namespace Wildwing.Heist
{
    /// <summary>
    /// Se lleva la cámara del juego a los planos de la presentación y la devuelve poco a poco. No sustituye a
    /// <see cref="BirdCameraFollow"/>: deja que coloque la cámara y después la mueve, así que al soltarla no hay salto.
    /// </summary>
    [DefaultExecutionOrder(50)] // después de BirdCameraFollow y antes que la vegetación, que se dibuja según la cámara
    [RequireComponent(typeof(BirdCameraFollow))]
    public sealed class CinematicCamera : MonoBehaviour
    {
        private IntroShot shot;
        private float weight;
        private float releaseSpeed;

        /// <summary>Segundos que lleva el plano actual.</summary>
        public float ShotTime { get; private set; }

        public void Show(IntroShot newShot)
        {
            shot = newShot;
            ShotTime = 0f;
            weight = 1f;
            releaseSpeed = 0f;
        }

        /// <summary>Vuelve a la cámara del juego sin cortes, en esos segundos.</summary>
        public void Release(float seconds) => releaseSpeed = 1f / seconds;

        /// <summary>Vuelve a la cámara del juego de golpe.</summary>
        public void Cut() => shot = null;

        private void LateUpdate()
        {
            if (shot == null) return;

            const float longestStep = 0.05f; // si el juego da un tirón al cargar, el plano no se lo salta
            float deltaTime = Mathf.Min(Time.deltaTime, longestStep);
            ShotTime += deltaTime;
            weight -= releaseSpeed * deltaTime;
            if (weight <= 0f)
            {
                shot = null;
                return;
            }

            Pose pose = shot.PoseAt(ShotTime);
            float blend = Mathf.SmoothStep(0f, 1f, weight);
            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, pose.position, blend),
                                             Quaternion.Slerp(transform.rotation, pose.rotation, blend));
        }
    }
}
