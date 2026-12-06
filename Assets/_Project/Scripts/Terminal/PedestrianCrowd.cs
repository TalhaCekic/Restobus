using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Restobus.Terminal
{
    /// <summary>
    /// Spawns a pooled crowd that wanders between points of interest (bays, desks, cafe, seats, doors).
    /// One Update drives every walker: pick a target, walk, linger, repeat.
    /// Until the characters are rigged, a small step bob stands in for a walk cycle.
    /// </summary>
    public class PedestrianCrowd : MonoBehaviour
    {
        [System.Serializable]
        private struct Character
        {
            public GameObject prefab;
            [Tooltip("Optional: Speed-driven Idle/Walk controller for a rigged prefab. Without it the body bobs.")]
            public RuntimeAnimatorController controller;
        }

        [SerializeField] private List<Character> characters = new();
        [Tooltip("Ground speed (m/s) at which the walk clip plays at 1x, so feet do not slide.")]
        [SerializeField] private float walkClipSpeed = 1.2f;
        [SerializeField] private List<Transform> pointsOfInterest = new();
        [SerializeField] private int count = 40;
        [SerializeField] private Vector2 walkSpeed = new(1.1f, 1.6f);
        [SerializeField] private Vector2 linger = new(3f, 20f);
        [SerializeField] private float targetJitter = 1.8f;
        [SerializeField] private float bobHeight = 0.035f;
        [SerializeField] private float stepLength = 0.7f;
        [SerializeField] private float sampleRadius = 4f;

        private sealed class Walker
        {
            public NavMeshAgent Agent;
            public Transform Body;
            public float LingerUntil;
            public float Phase;
            public bool Walking;
            public Animator Animator;
        }

        private static readonly int SpeedId = Animator.StringToHash("Speed");
        private readonly List<Walker> walkers = new();

        private void Start()
        {
            if (characters.Count == 0 || pointsOfInterest.Count == 0) return;
            for (int i = 0; i < count; i++)
            {
                if (!TryRandomPoint(out var pos)) continue;
                var root = new GameObject("Walker_" + i);
                root.transform.SetParent(transform);
                root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                var kind = characters[i % characters.Count];
                var body = Instantiate(kind.prefab, root.transform);
                body.transform.localPosition = Vector3.zero;
                Animator animator = null;
                if (kind.controller != null)
                {
                    animator = body.GetComponent<Animator>();
                    if (animator == null) animator = body.AddComponent<Animator>();
                    animator.runtimeAnimatorController = kind.controller;
                    animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                }
                var agent = root.AddComponent<NavMeshAgent>();
                agent.speed = Random.Range(walkSpeed.x, walkSpeed.y);
                agent.radius = 0.3f;
                agent.height = 1.75f;
                agent.angularSpeed = 360f;
                agent.acceleration = 4f;
                agent.autoBraking = true;
                agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
                agent.avoidancePriority = Random.Range(30, 70);
                walkers.Add(new Walker { Agent = agent, Body = body.transform, LingerUntil = Time.time + Random.Range(0f, linger.y), Phase = Random.value * 10f, Animator = animator });
            }
        }

        private void Update()
        {
            float now = Time.time;
            foreach (var w in walkers)
            {
                var a = w.Agent;
                if (!a.isOnNavMesh) continue;
                bool arrived = !a.pathPending && a.remainingDistance <= a.stoppingDistance + 0.2f;
                if (w.Walking && arrived)
                {
                    w.Walking = false;
                    w.LingerUntil = now + Random.Range(linger.x, linger.y);
                }
                else if (!w.Walking && now >= w.LingerUntil && TryRandomPoint(out var dest))
                {
                    a.SetDestination(dest);
                    w.Walking = true;
                }

                float speed = a.velocity.magnitude;
                if (w.Animator != null)
                {
                    w.Animator.SetFloat(SpeedId, speed);
                    w.Animator.speed = speed > 0.2f ? speed / walkClipSpeed : 1f;
                    continue;
                }

                // Step bob: phase advances with distance walked, so it stops when the walker stops.
                w.Phase += speed * Time.deltaTime / stepLength * Mathf.PI;
                w.Body.localPosition = new Vector3(0f, Mathf.Abs(Mathf.Sin(w.Phase)) * bobHeight * Mathf.Clamp01(speed), 0f);
            }
        }

        private bool TryRandomPoint(out Vector3 point)
        {
            var poi = pointsOfInterest[Random.Range(0, pointsOfInterest.Count)].position;
            var jitter = Random.insideUnitCircle * targetJitter;
            if (NavMesh.SamplePosition(poi + new Vector3(jitter.x, 0f, jitter.y), out var hit, sampleRadius, NavMesh.AllAreas))
            {
                point = hit.position;
                return true;
            }
            point = default;
            return false;
        }
    }
}
