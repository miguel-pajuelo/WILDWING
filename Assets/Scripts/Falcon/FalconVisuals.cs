using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Wildwing.Falcon
{
    /// <summary>
    /// Todo lo que se ve del halcón: lo coloca y lo inclina en las curvas, y anima las alas.
    /// Hay tres posturas: aletear (el clip), planear (un fotograma del clip con las alas horizontales)
    /// y picar (la de planeo con las alas y la cola plegadas girando huesos). Se pasa de una a otra poco a poco.
    /// </summary>
    [RequireComponent(typeof(FalconController))]
    public class FalconVisuals : MonoBehaviour
    {
        /// <summary>Giro de un hueso y de su simétrico: X lo sube hacia la espalda, Y lo lleva hacia la cola, Z levanta la punta.</summary>
        [Serializable]
        private struct BoneTurn
        {
            public string bone;
            public Vector3 angles;
            public BoneTurn(string bone, float x, float y, float z) { this.bone = bone; angles = new Vector3(x, y, z); }
        }

        /// <summary>Un hueso que se retoca y el giro que le dio la animación, sin el retoque.</summary>
        private class Joint
        {
            public Transform bone;
            public Vector3 angles;
            public Quaternion animated;
        }

        [Header("Modelo")]
        [SerializeField] private Animator animator;
        [SerializeField] private AnimationClip flyClip;
        [Tooltip("Momento del clip (0..1) con las alas extendidas y horizontales, para planear.")]
        [SerializeField, Range(0f, 1f)] private float glidePose = 0.19f;
        [Tooltip("Cuánto se siguen moviendo las alas al planear, para que no parezca congelado.")]
        [SerializeField, Range(0f, 0.3f)] private float glideSway = 0.07f;

        [Header("Alas y cola plegadas (del cuerpo a la punta)")]
        [SerializeField] private BoneTurn[] foldedWings =
        {
            new BoneTurn("Wing", 0f, 70f, -8f), new BoneTurn("Wing.001", 0f, 9f, -8f), new BoneTurn("Wing.002", 0f, -8f, 2f),
            // Las plumas giran al revés que el ala: así quedan apuntando a la cola y no cruzadas sobre la espalda.
            new BoneTurn("w_feather.004", 0f, -76f, 0f), new BoneTurn("w_feather.003", 0f, -75f, 0f),
            new BoneTurn("w_feather.001", 0f, -62f, 0f), new BoneTurn("w_feather.002", 0f, -36f, 0f),
            new BoneTurn("t_feather", 0f, 12f, 0f)
        };

        [Header("Patas recogidas bajo la cola")]
        [SerializeField] private BoneTurn[] tuckedLegs = { new BoneTurn("thigh", 50f, 0f, 0f), new BoneTurn("shin", -66f, 0f, 0f) };

        [Header("Inclinación en las curvas")]
        [Tooltip("1 = la inclinación que pide la física; menos, más suave.")]
        [SerializeField, Range(0f, 1f)] private float bankStrength = 0.4f;
        [SerializeField] private float maxBank = 58f;

        [Header("Estelas en el picado")]
        [SerializeField] private TrailRenderer[] trails;

        private FalconController falcon;
        private PlayableGraph graph;
        private AnimationMixerPlayable mixer;
        private AnimationClipPlayable flap;
        private readonly List<Joint> wings = new List<Joint>();
        private readonly List<Joint> legs = new List<Joint>();

        private Quaternion heading = Quaternion.identity; // hacia dónde vuela, sin la inclinación de las curvas
        private float bank, bankVelocity;
        private float glide, glideVelocity;               // 0 aletea, 1 planea
        private float fold, foldVelocity;                 // 0 alas abiertas, 1 plegadas
        private float flapSpeed = 1f;
        private bool descending;
        private float tuckedUntil;

        private void Awake()
        {
            falcon = GetComponent<FalconController>();
            foreach (BoneTurn turn in foldedWings) AddPair(wings, turn);
            foreach (BoneTurn turn in tuckedLegs) AddPair(legs, turn);

            // Los huesos se retocan en cada fotograma, así que la animación tiene que evaluarse aunque no se vea.
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            graph = PlayableGraph.Create("Halcón");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual); // se evalúa en Animate, justo antes de retocar los huesos
            mixer = AnimationMixerPlayable.Create(graph, 2);
            flap = AnimationClipPlayable.Create(graph, flyClip);
            AnimationClipPlayable glider = AnimationClipPlayable.Create(graph, flyClip);
            glider.SetTime(glidePose * flyClip.length);
            glider.SetSpeed(0d);
            graph.Connect(flap, 0, mixer, 0);
            graph.Connect(glider, 0, mixer, 1);
            AnimationPlayableOutput.Create(graph, "Vuelo", animator).SetSourcePlayable(mixer);
            graph.Play();
        }

        private void OnEnable()
        {
            falcon.Teleported += Restart;
            if (falcon.ViewDirection != Vector3.zero) Restart(); // pudo cambiar de sitio mientras estaba desactivado
        }

        private void OnDisable() => falcon.Teleported -= Restart;

        /// <summary>Cada halcón deja la estela de su color, el mismo que en la interfaz: se sabe quién ataca.</summary>
        private void Start()
        {
            foreach (TrailRenderer trail in trails)
            {
                Color color = falcon.Tactic.Color;
                color.a = trail.startColor.a;
                trail.startColor = color;
            }
        }

        private void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
        }

        private void Update()
        {
            if (falcon.ViewDirection == Vector3.zero) return; // todavía no ha empezado la partida
            Move();
            ChoosePose();
            Animate();
            foreach (TrailRenderer trail in trails) trail.emitting = falcon.IsStooping && fold > 0.5f;
        }

        /// <summary>Ha aparecido en otro sitio: se coloca de golpe, sin arrastrar el giro ni las estelas.</summary>
        private void Restart()
        {
            heading = Quaternion.LookRotation(falcon.ViewDirection);
            bank = bankVelocity = 0f;
            glide = glideVelocity = 0f;
            fold = foldVelocity = 0f;
            tuckedUntil = 0f;
            Move();
            Animate();
            foreach (TrailRenderer trail in trails)
            {
                trail.emitting = false;
                trail.Clear();
            }
        }

        // ------------------------------------------------------------------ posición e inclinación

        private void Move()
        {
            Vector3 direction = falcon.ViewDirection;

            // Gira lo justo para mirar hacia donde vuela, conservando su propio "arriba": así no da
            // volteretas al pasar por la vertical. Luego se endereza poco a poco (en vertical, nada).
            heading = Quaternion.LookRotation(direction, heading * Vector3.up);
            float horizontal = 1f - direction.y * direction.y;
            Quaternion level = Quaternion.LookRotation(direction, Vector3.up);
            heading = Quaternion.Slerp(heading, level, 1f - Mathf.Exp(-5f * horizontal * Time.deltaTime));

            // Se inclina hacia el interior de la curva (a la derecha baja el ala derecha), más cuanto más rápido va:
            // en una curva, tan(inclinación) = velocidad · giro / gravedad.
            float turnRate = Vector3.Dot(falcon.Flight.TurnRate, heading * Vector3.up) * Mathf.Deg2Rad;
            float load = falcon.Flight.Speed * turnRate / 9.81f;
            float targetBank = Mathf.Clamp(-Mathf.Atan(load * bankStrength) * Mathf.Rad2Deg, -maxBank, maxBank);
            bank = Mathf.SmoothDamp(bank, targetBank, ref bankVelocity, 0.22f);

            transform.SetPositionAndRotation(falcon.ViewPosition, heading * Quaternion.Euler(0f, 0f, bank));
        }

        // ------------------------------------------------------------------ alas

        private void ChoosePose()
        {
            float slope = falcon.Flight.Direction.y;

            // Con margen entre empezar y terminar, para que no tiemble cuando el vuelo duda.
            if (falcon.IsTucked) tuckedUntil = Time.time + 0.25f;
            bool tucked = Time.time < tuckedUntil;
            descending = slope < (descending ? -0.08f : -0.18f);

            // Cuanto más empinada es la caída, más se cierran las alas.
            float targetFold = tucked ? Mathf.Lerp(0.45f, 1f, Mathf.InverseLerp(-0.1f, -0.4f, slope)) : 0f;
            fold = Mathf.SmoothDamp(fold, targetFold, ref foldVelocity, tucked ? 0.16f : 0.24f);
            glide = Mathf.SmoothDamp(glide, tucked || descending ? 1f : 0f, ref glideVelocity, tucked ? 0.1f : 0.2f);

            float effort = 1.2f + 0.9f * Mathf.Clamp01(slope * 2f) + (falcon.IsHunting ? 0.6f : 0f);
            if (tucked || descending) effort = 0.6f;
            flapSpeed = Mathf.MoveTowards(flapSpeed, effort, 3f * Time.deltaTime);
        }

        private void Animate()
        {
            float weight = glide * (1f - glideSway * (1f - fold));
            mixer.SetInputWeight(0, 1f - weight);
            mixer.SetInputWeight(1, weight);

            // Unity no reescribe los huesos que no cambian en el clip: hay que deshacer el retoque
            // del fotograma anterior o se iría sumando y las alas darían vueltas.
            RestoreAnimated(wings);
            RestoreAnimated(legs);
            graph.Evaluate(Time.deltaTime * flapSpeed);
            Bend(wings, fold);
            Bend(legs, 1f);
        }

        private void AddPair(List<Joint> joints, BoneTurn turn)
        {
            foreach (Transform bone in animator.GetComponentsInChildren<Transform>())
            {
                if (bone.name == turn.bone + ".R") joints.Add(new Joint { bone = bone, angles = turn.angles, animated = bone.localRotation });
                if (bone.name == turn.bone + ".L") joints.Add(new Joint { bone = bone, angles = Vector3.Scale(turn.angles, new Vector3(1f, -1f, -1f)), animated = bone.localRotation });
            }
        }

        private static void RestoreAnimated(List<Joint> joints)
        {
            foreach (Joint joint in joints) joint.bone.localRotation = joint.animated;
        }

        /// <summary>Gira los huesos según los ejes del halcón (no los de cada hueso), del cuerpo a la punta.</summary>
        private void Bend(List<Joint> joints, float amount)
        {
            Quaternion body = transform.rotation;
            foreach (Joint joint in joints)
            {
                joint.animated = joint.bone.localRotation;
                joint.bone.rotation = body * Quaternion.Euler(joint.angles * amount) * Quaternion.Inverse(body) * joint.bone.rotation;
            }
        }
    }
}
