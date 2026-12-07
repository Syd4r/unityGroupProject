using System;
using System.Collections.Generic;
using UnityEngine;

public class WaterVolume : MonoBehaviour
{
    [Tooltip("Buoyancy acceleration relative to gravity when fully submerged.")]
    [SerializeField] private float buoyancy = 0.6f;
    [Tooltip("How quickly water slows linear motion.")]
    [SerializeField] private float waterDrag = 0.2f;
    [Tooltip("How quickly water slows rotation.")]
    [SerializeField] private float angularDrag = 0.25f;

    private Collider waterCollider;
    private readonly Dictionary<Rigidbody, HashSet<Collider>> bodyColliders =
        new Dictionary<Rigidbody, HashSet<Collider>>();
    private readonly Dictionary<Collider, Rigidbody> bodyByCollider =
        new Dictionary<Collider, Rigidbody>();
    private readonly Dictionary<FrogController, HashSet<Collider>> frogColliders =
        new Dictionary<FrogController, HashSet<Collider>>();
    private readonly Dictionary<Collider, FrogController> frogByCollider =
        new Dictionary<Collider, FrogController>();

    public ParticleSystem ripple;
<<<<<<< HEAD
    public float stillInterval = 1.5f;
=======
    public float stillInterval = 1.0f;
>>>>>>> parent of fc5dd78 (Revert "Particle")
    public float moveInterval = .3f;
    public float minSpeed = .6f;
    public float yOffset = .01f;
    Dictionary<Collider, float> nextTime = new Dictionary<Collider, float>();
    Dictionary<Collider, Vector3> lastPos = new Dictionary<Collider, Vector3>();
    List<Collider> keys = new List<Collider>();

    private void Awake()
    {
        waterCollider = GetComponent<Collider>();
        if (waterCollider == null || !waterCollider.isTrigger)
            FailInitialization("WaterVolume requires a trigger collider.");

        if (buoyancy < 0f || waterDrag < 0f || angularDrag < 0f)
            FailInitialization("Water physics values must be non-negative.");
    }

    void Spawn(Collider other, float scaleMult)
    {
        float y = transform.position.y;
        Bounds b = other.bounds;
        Vector3 pos = new Vector3(b.center.x, y + yOffset, b.center.z);
        ParticleSystem ps = Instantiate(ripple, pos, Quaternion.identity);
        float size = Mathf.Max(b.size.x, b.size.z) * scaleMult;
        ps.transform.localScale = Vector3.one * size;
    }

    private void OnTriggerEnter(Collider other)
    {
        if(other.gameObject.tag != "Player")
        {
            nextTime[other] = Time.time + moveInterval;
            lastPos[other] = other.bounds.center;
        }

        Rigidbody body = other.attachedRigidbody;
        if (body != null && !body.isKinematic)
        {
            if (!bodyColliders.TryGetValue(body, out HashSet<Collider> colliders))
            {
                colliders = new HashSet<Collider>();
                bodyColliders.Add(body, colliders);
            }

            colliders.Add(other);
            bodyByCollider[other] = body;
        }

        FrogController frog = other.GetComponentInParent<FrogController>();
        if (frog == null)
            return;

        if (!frogColliders.TryGetValue(frog, out HashSet<Collider> frogParts))
        {
            frogParts = new HashSet<Collider>();
            frogColliders.Add(frog, frogParts);
            frog.EnterWater(this);
        }

        frogParts.Add(other);
        frogByCollider[other] = frog;
    }

    private void OnTriggerExit(Collider other)
    {
        if (bodyByCollider.TryGetValue(other, out Rigidbody body))
        {
            bodyByCollider.Remove(other);
            HashSet<Collider> colliders = bodyColliders[body];
            colliders.Remove(other);
            if (colliders.Count == 0)
                bodyColliders.Remove(body);
        }

        if (!frogByCollider.TryGetValue(other, out FrogController frog))
            return;

        frogByCollider.Remove(other);
        HashSet<Collider> frogParts = frogColliders[frog];
        frogParts.Remove(other);
        if (frogParts.Count == 0)
        {
            frogColliders.Remove(frog);
            if (frog != null)
                frog.ExitWater(this);
        }
        nextTime.Remove(other);
        lastPos.Remove(other);
    }

    private void FixedUpdate()
    {
        keys.Clear();
        keys.AddRange(nextTime.Keys);
        foreach(Collider c in keys)
        {
            if (c == null)
            {
                nextTime.Remove(c);
                lastPos.Remove(c);
                continue;
            }
            float speed = Vector3.Magnitude(c.attachedRigidbody.linearVelocity);
            if (speed > minSpeed && nextTime[c] > Time.time + moveInterval)
            {
                nextTime[c] = Time.time + moveInterval;
                Spawn(c, 1f);
            }
            if (Time.time < nextTime[c]) continue;
            bool moving = speed >= minSpeed;
            Spawn(c, 1f);
            nextTime[c] = Time.time + (moving ? moveInterval : stillInterval) * UnityEngine.Random.Range(.8f, 1.2f) ;
            Debug.Log($"Pulse: {c.name}, moving={moving}, next in {(moving ? moveInterval : stillInterval)}", c);
        }

        if (waterCollider == null)
            return;

        float waterSurface = waterCollider.bounds.max.y;
        foreach (KeyValuePair<Rigidbody, HashSet<Collider>> entry in bodyColliders)
        {
            Rigidbody body = entry.Key;
            if (body == null || body.isKinematic)
                continue;

            float submersion = GetSubmersion(entry.Value, waterSurface);
            if (submersion <= 0f)
                continue;

            body.AddForce(-Physics.gravity * (buoyancy * submersion), ForceMode.Acceleration);
            body.AddForce(-body.linearVelocity * (waterDrag * submersion), ForceMode.Acceleration);
            body.AddTorque(-body.angularVelocity * (angularDrag * submersion), ForceMode.Acceleration);
        }
    }

    private static float GetSubmersion(HashSet<Collider> colliders, float waterSurface)
    {
        float totalSubmersion = 0f;
        int colliderCount = 0;
        foreach (Collider collider in colliders)
        {
            if (collider == null)
                continue;

            Bounds bounds = collider.bounds;
            if (bounds.size.y <= 0.001f)
                continue;

            totalSubmersion += Mathf.Clamp01(
                (waterSurface - bounds.min.y) / bounds.size.y);
            colliderCount++;
        }

        return colliderCount == 0 ? 0f : totalSubmersion / colliderCount;
    }

    private void OnDisable()
    {
        foreach (FrogController frog in frogColliders.Keys)
        {
            if (frog != null)
                frog.ExitWater(this);
        }

        frogColliders.Clear();
        frogByCollider.Clear();
        bodyColliders.Clear();
        bodyByCollider.Clear();
    }

    private void FailInitialization(string message)
    {
        enabled = false;
        throw new InvalidOperationException(message);
    }
}
