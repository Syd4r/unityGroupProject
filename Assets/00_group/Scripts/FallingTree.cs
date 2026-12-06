using UnityEngine;

/// <summary>
/// Land obstacle: when the frog comes within range, the tree wobbles briefly,
/// then falls toward the side where the frog was standing. If the trunk hits the frog,
/// the frog is squashed and stunned. After lying on the ground for a moment the tree
/// rises back to its original position (popping the frog back to normal), then waits
/// for a cooldown before it can fall again.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class FallingTree : MonoBehaviour
{
    private enum State { Idle, Wobbling, Falling, Lying, Rising, Cooldown }

    [Header("Detection")]
    [Tooltip("How close the frog must get before the tree starts to fall.")]
    [SerializeField] private float triggerRadius = 6f;
    [SerializeField] private LayerMask playerLayers = ~0;

    [Header("Pivot")]
    [Tooltip("Optional. Point the tree rotates around (base of the trunk). If empty, the bottom center of the tree's renderer is used.")]
    [SerializeField] private Transform pivot;

    [Header("Warning Wobble")]
    [SerializeField] private float wobbleDuration = 0.6f;
    [SerializeField] private float wobbleAngle = 3f;
    [SerializeField] private float wobbleFrequency = 6f;

    [Header("Fall")]
    [Tooltip("Final tilt in degrees. 90 = flat on level ground.")]
    [SerializeField] private float fallAngle = 88f;
    [Tooltip("How quickly the fall speeds up. Higher = faster, heavier feeling fall.")]
    [SerializeField] private float fallAcceleration = 400f;
    [Tooltip("Initial push so the tree doesn't start at zero speed.")]
    [SerializeField] private float startAngularSpeed = 15f;
    [Tooltip("0 = no bounce when it hits the ground, 0.3 = small bounce.")]
    [Range(0f, 0.8f)]
    [SerializeField] private float bounce = 0.25f;

    [Header("Squash")]
    [Tooltip("Frog height while squashed (0.2 = 20% of normal).")]
    [Range(0.05f, 1f)]
    [SerializeField] private float flattenAmount = 0.2f;
    [Tooltip("How much the frog spreads out sideways while squashed.")]
    [SerializeField] private float spreadAmount = 1.4f;
    [Tooltip("Extra seconds without control after the frog pops back up.")]
    [SerializeField] private float stunRecoveryLock = 0.5f;

    [Header("Reset")]
    [Tooltip("Seconds the tree lies on the ground before rising.")]
    [SerializeField] private float lyingDuration = 2f;
    [SerializeField] private float riseDuration = 1.5f;
    [Tooltip("Rise progress (0 to 1) at which a squashed frog pops back up.")]
    [Range(0f, 1f)]
    [SerializeField] private float unsquashAtRiseProgress = 0.3f;
    [Tooltip("Seconds after the tree is back upright before it can fall again.")]
    [SerializeField] private float cooldown = 30f;

    private State state = State.Idle;
    private Rigidbody body;
    private readonly Collider[] overlapHits = new Collider[16];

    private Vector3 pivotPoint;
    private Vector3 fallAxis;
    private Vector3 startPosition;
    private Quaternion startRotation;

    private float stateTime;
    private float angle;
    private float angularSpeed;
    private float riseStartAngle;

    private FrogController squashedFrog;
    private Collider[] treeColliders;
    private Collider[] ignoredFrogColliders;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.interpolation = RigidbodyInterpolation.Interpolate;

        startPosition = body.position;
        startRotation = body.rotation;
        treeColliders = GetComponentsInChildren<Collider>();
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;

        switch (state)
        {
            case State.Idle:
                if (TryFindFrog(out Vector3 frogPoint))
                    BeginFall(frogPoint);
                break;

            case State.Wobbling:
                stateTime += dt;
                float wobble = Mathf.Sin(stateTime * wobbleFrequency * Mathf.PI * 2f) * wobbleAngle;
                ApplyAngle(wobble);
                if (stateTime >= wobbleDuration)
                {
                    angle = Mathf.Max(wobble, 1f);
                    angularSpeed = startAngularSpeed;
                    state = State.Falling;
                }
                break;

            case State.Falling:
                // Falls like a real tree: slow at first, faster as it tips over
                angularSpeed += fallAcceleration * Mathf.Sin(angle * Mathf.Deg2Rad) * dt;
                angle += angularSpeed * dt;

                if (angle >= fallAngle)
                {
                    angle = fallAngle;
                    angularSpeed = -angularSpeed * bounce;
                    if (Mathf.Abs(angularSpeed) < 10f)
                    {
                        angularSpeed = 0f;
                        stateTime = 0f;
                        state = State.Lying;
                    }
                }
                ApplyAngle(angle);
                break;

            case State.Lying:
                stateTime += dt;
                if (stateTime >= lyingDuration)
                    BeginRise();
                break;

            case State.Rising:
                stateTime += dt;
                float progress = riseDuration > 0f ? Mathf.Clamp01(stateTime / riseDuration) : 1f;
                ApplyAngle(Mathf.Lerp(riseStartAngle, 0f, Mathf.SmoothStep(0f, 1f, progress)));

                // Re-apply every step: the squashed frog's colliders are off and come back
                // on partway through the rise, and turning a collider on clears ignore pairs.
                SetFrogCollisionIgnored(true);

                if (squashedFrog != null && progress >= unsquashAtRiseProgress)
                {
                    squashedFrog.Unsquash(stunRecoveryLock);
                    squashedFrog = null;
                }

                if (progress >= 1f)
                {
                    body.MovePosition(startPosition);
                    body.MoveRotation(startRotation);
                    SetFrogCollisionIgnored(false);
                    stateTime = 0f;
                    state = State.Cooldown;
                }
                break;

            case State.Cooldown:
                stateTime += dt;
                if (stateTime >= cooldown)
                    state = State.Idle;
                break;
        }
    }

    // The tree is kinematic, so it receives collision callbacks when it hits the frog's dynamic bodies
    private void OnCollisionEnter(Collision collision) => TrySquash(collision.collider);
    private void OnCollisionStay(Collision collision) => TrySquash(collision.collider);

    private void TrySquash(Collider other)
    {
        if (state != State.Falling || squashedFrog != null)
            return;

        FrogController frog = other.GetComponentInParent<FrogController>();
        if (frog == null || frog.IsStunned)
            return;

        squashedFrog = frog;
        frog.Squash(flattenAmount, spreadAmount);
    }

    private bool TryFindFrog(out Vector3 frogPoint)
    {
        frogPoint = Vector3.zero;
        int count = Physics.OverlapSphereNonAlloc(
            transform.position, triggerRadius, overlapHits, playerLayers, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Collider hit = overlapHits[i];
            // Use the collider's own position: the frog's root object may stay at its spawn
            // point while the ragdoll bodies move around.
            if (hit != null && hit.GetComponentInParent<FrogController>() != null)
            {
                frogPoint = hit.bounds.center;
                return true;
            }
        }
        return false;
    }

    private void BeginFall(Vector3 frogPoint)
    {
        pivotPoint = pivot != null ? pivot.position : GetTrunkBase();

        Vector3 toFrog = frogPoint - pivotPoint;
        toFrog.y = 0f;
        if (toFrog.sqrMagnitude < 0.0001f) toFrog = transform.forward;
        toFrog.Normalize();

        fallAxis = Vector3.Cross(Vector3.up, toFrog).normalized;
        // Make sure a positive angle tips the top toward the frog
        if (Vector3.Dot(Quaternion.AngleAxis(10f, fallAxis) * Vector3.up, toFrog) < 0f)
            fallAxis = -fallAxis;

        stateTime = 0f;
        state = wobbleDuration > 0f ? State.Wobbling : State.Falling;
        if (state == State.Falling)
        {
            angle = 1f;
            angularSpeed = startAngularSpeed;
        }
    }

    private void BeginRise()
    {
        riseStartAngle = angle;
        stateTime = 0f;
        // Don't let the rising trunk scoop up or launch the frog
        SetFrogCollisionIgnored(true);
        state = State.Rising;
    }

    private void SetFrogCollisionIgnored(bool ignore)
    {
        if (ignore && ignoredFrogColliders == null)
        {
            FrogController frog = squashedFrog != null
                ? squashedFrog
                : FindFirstObjectByType<FrogController>();
            if (frog == null)
                return;
            ignoredFrogColliders = frog.GetComponentsInChildren<Collider>();
        }

        if (ignoredFrogColliders == null)
            return;

        foreach (Collider frogCollider in ignoredFrogColliders)
        {
            // IgnoreCollision only works on active, enabled colliders
            if (frogCollider == null || !frogCollider.enabled ||
                !frogCollider.gameObject.activeInHierarchy) continue;
            foreach (Collider treeCollider in treeColliders)
            {
                if (treeCollider != null && treeCollider.enabled &&
                    treeCollider.gameObject.activeInHierarchy)
                    Physics.IgnoreCollision(frogCollider, treeCollider, ignore);
            }
        }

        if (!ignore)
            ignoredFrogColliders = null;
    }

    private void ApplyAngle(float degrees)
    {
        Quaternion tilt = Quaternion.AngleAxis(degrees, fallAxis);
        body.MovePosition(pivotPoint + tilt * (startPosition - pivotPoint));
        body.MoveRotation(tilt * startRotation);
    }

    private Vector3 GetTrunkBase()
    {
        Renderer r = GetComponentInChildren<Renderer>();
        if (r == null) return transform.position;
        Bounds b = r.bounds;
        return new Vector3(b.center.x, b.min.y, b.center.z);
    }

    private void OnDisable()
    {
        // Don't leave the frog squashed if the tree is removed mid-sequence
        if (squashedFrog != null)
        {
            squashedFrog.Unsquash(stunRecoveryLock);
            squashedFrog = null;
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.5f, 0f, 0.6f);
        Gizmos.DrawWireSphere(transform.position, triggerRadius);
        Gizmos.color = Color.red;
        Gizmos.DrawSphere(pivot != null ? pivot.position : GetTrunkBase(), 0.15f);
    }
}