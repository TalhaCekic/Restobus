using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Restobus.Terminal
{
    /// <summary>
    /// Bus timetable for the yard: parked buses dwell, reverse out onto the lane and leave;
    /// after a pause the same bus comes back along the lane and pulls nose-first into a free bay.
    /// Bus roots have their pivot at the nose and transform.forward pointing to the tail
    /// (Blender export), so heading = -transform.forward.
    /// </summary>
    public class BusTraffic : MonoBehaviour
    {
        [Header("Scene")]
        [SerializeField] private List<Transform> buses = new();
        [Tooltip("Parked poses (nose pivot). Buses starting in a bay must sit on one of these.")]
        [SerializeField] private List<Transform> bays = new();

        [Header("Lanes (run along X; yard road markings: z 14 drives -X, z 6 drives +X)")]
        [SerializeField] private float arriveLaneZ = 14f;
        [SerializeField] private float departLaneZ = 6f;
        [SerializeField] private float entryX = 78f;
        [SerializeField] private float exitX = 78f;

        [Header("Motion")]
        [SerializeField] private float driveSpeed = 7f;
        [SerializeField] private float bayInSpeed = 3f;
        [SerializeField] private float reverseSpeed = 2.2f;
        [SerializeField] private float bayCurveLength = 12f;

        [Header("Timetable (seconds)")]
        [SerializeField] private Vector2 dwell = new(60f, 180f);
        [SerializeField] private Vector2 awayTime = new(10f, 30f);
        [SerializeField] private float firstDepartureSpread = 150f;

        private readonly Dictionary<Transform, Transform> occupant = new(); // bay -> bus
        private bool laneBusy; // ponytail: one manoeuvre on the lane at a time; per-segment reservations if traffic grows

        private void Start()
        {
            foreach (var bay in bays) occupant[bay] = null;
            foreach (var bus in buses)
            {
                var bay = NearestBay(bus.position);
                if (bay != null && occupant[bay] == null && (bay.position - bus.position).sqrMagnitude < 4f) occupant[bay] = bus;
                StartCoroutine(Life(bus, occupant.ContainsValue(bus) ? bay : null));
            }
        }

        private IEnumerator Life(Transform bus, Transform bay)
        {
            float firstWait = Random.Range(0f, firstDepartureSpread);
            if (bay == null) { bus.gameObject.SetActive(false); yield return new WaitForSeconds(firstWait); }
            else yield return new WaitForSeconds(Random.Range(dwell.x, dwell.y) * 0.5f + firstWait);

            while (true)
            {
                if (bay != null)
                {
                    yield return Depart(bus, bay);
                    occupant[bay] = null;
                    bay = null;
                    bus.gameObject.SetActive(false);
                    yield return new WaitForSeconds(Random.Range(awayTime.x, awayTime.y));
                }

                Transform target;
                while ((target = RandomFreeBay()) == null) yield return new WaitForSeconds(2f);
                occupant[target] = bus; // reserve before driving so two buses never pick the same bay
                yield return Arrive(bus, target);
                bay = target;
                yield return new WaitForSeconds(Random.Range(dwell.x, dwell.y));
            }
        }

        private IEnumerator Arrive(Transform bus, Transform bay)
        {
            yield return AcquireLane();
            Vector3 park = bay.position, h = Heading(bay);
            var a = new Vector3(Mathf.Min(park.x + bayCurveLength, entryX), park.y, arriveLaneZ);
            var start = new Vector3(entryX, park.y, arriveLaneZ);
            bus.gameObject.SetActive(true);
            yield return Follow(bus, start, start + Vector3.left, a + Vector3.right, a, driveSpeed, false, false);
            yield return Follow(bus, a, a + Vector3.left * bayCurveLength, park - h * bayCurveLength, park, bayInSpeed, false, true);
            bus.SetPositionAndRotation(park, bay.rotation);
            laneBusy = false;
        }

        private IEnumerator Depart(Transform bus, Transform bay)
        {
            yield return AcquireLane();
            Vector3 park = bay.position, h = Heading(bay);
            var q = new Vector3(park.x + 6f, park.y, departLaneZ);
            // Reverse: tail leads back along -h and swings toward -X, so the bus ends facing +X on the depart lane.
            yield return Follow(bus, park, park - h * bayCurveLength * 0.7f, q + Vector3.right * 8f, q, reverseSpeed, true, true);
            var end = new Vector3(exitX, park.y, departLaneZ);
            yield return Follow(bus, q, q + Vector3.right, end + Vector3.left, end, driveSpeed, false, false);
            laneBusy = false;
        }

        private IEnumerator AcquireLane()
        {
            while (laneBusy) yield return null;
            laneBusy = true;
        }

        /// <summary>Moves the nose pivot along a cubic Bezier at constant-ish speed; ease-in/out when stopping.</summary>
        private IEnumerator Follow(Transform bus, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float speed, bool reverse, bool ease)
        {
            float length = Vector3.Distance(p0, p1) + Vector3.Distance(p1, p2) + Vector3.Distance(p2, p3);
            float duration = Mathf.Max(length / speed, 0.01f), t = 0f;
            while (t < 1f)
            {
                t = Mathf.Min(1f, t + Time.deltaTime / duration);
                float s = ease ? Mathf.SmoothStep(0f, 1f, t) : t;
                var pos = Bezier(p0, p1, p2, p3, s);
                var tan = BezierTangent(p0, p1, p2, p3, Mathf.Clamp(s, 0.001f, 0.999f));
                tan.y = 0f;
                var heading = reverse ? -tan : tan;
                bus.position = pos;
                if (heading.sqrMagnitude > 1e-6f) bus.rotation = Quaternion.LookRotation(-heading.normalized, Vector3.up);
                yield return null;
            }
        }

        private static Vector3 Heading(Transform bay) => -bay.forward;

        private static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            float u = 1f - t;
            return u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
        }

        private static Vector3 BezierTangent(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            float u = 1f - t;
            return 3f * u * u * (b - a) + 6f * u * t * (c - b) + 3f * t * t * (d - c);
        }

        private Transform NearestBay(Vector3 p)
        {
            Transform best = null;
            float bestD = float.MaxValue;
            foreach (var b in bays)
            {
                float d = (b.position - p).sqrMagnitude;
                if (d < bestD) { bestD = d; best = b; }
            }
            return best;
        }

        private Transform RandomFreeBay()
        {
            var free = new List<Transform>();
            foreach (var kv in occupant) if (kv.Value == null) free.Add(kv.Key);
            return free.Count == 0 ? null : free[Random.Range(0, free.Count)];
        }
    }
}
