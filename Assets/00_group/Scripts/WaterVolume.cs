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

    private void Awake()
    {
        waterCollider = GetComponent<Collider>();
        if (waterCollider == null || !waterCollider.isTrigger)
            FailInitialization("WaterVolume requires a trigger collider.");

        if (buoyancy < 0f || waterDrag < 0f || angularDrag < 0f)
            FailInitialization("Water physics values must be non-negative.");
    }

    private void OnTriggerEnter(Collider other)
    {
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
    }

    private void FixedUpdate()
    {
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
