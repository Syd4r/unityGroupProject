using System;
using System.Collections.Generic;
using UnityEngine;

public class FrogController : MonoBehaviour, ILogObstacleReceiver
{
    private const float KickDuration = 0.3f;
    private const float RecoveryDuration = 0.4f;
    private const float MaxKickAngle = 55f;
    private const float FrogGravityScale = 0.5f;
    private const float JointSpring = 400f;
    private const float JointDamper = 35f;
    private const float JointMaxForce = 1200f;
    private const float MaxJointSwingAngle = 125f;
    private const float GroundProbeDistance = 0.08f;
    private const float FrontLegContribution = 0.35f;
    private const float DefaultSurfaceFriction = 0.6f;
    private const float SwimPropulsionMultiplier = 1.5f;
    private const float SwimSteeringVelocityChange = 1f;
    private const float SwimPivotForwardScale = 0.1f;
    private const float SwimPivotTurnMultiplier = 1.5f;
    private const float SwimKickPoseMultiplier = 1.25f;
    private const float WaterUprightStrength = 24f;
    private const float WaterUprightDamping = 8f;
    private const float ChargeBarWidth = 34f;
    private const float ChargeBarHeight = 110f;
    private const float ChargeBarGap = 10f;
    private const float ChargeUiMargin = 20f;
    private static readonly float[] ReferenceKickProfile = { 0.95f, -1.15f, 0.5f };
    private static readonly Color ChargeBarColor = new Color(0.25f, 0.85f, 0.45f);

    [Header("Log Obstacle")]
    [Tooltip("Seconds after being thrown by a log before the player can kick again.")]
    public float logControlLockAfterThrow = 0.4f;

    [Header("Squash")]
    [Tooltip("Upward pop velocity when the frog recovers from being squashed.")]
    public float unsquashPopSpeed = 2f;
    public float squashTime = 0.08f;
    public float unsquashTime = 0.25f;

    private bool controlLocked;   // blocks key input
    private bool rigFrozen;       // pauses physics code while an obstacle controls the frog
    private bool[] savedKinematic;
    private RigidbodyInterpolation[] savedInterpolation;

    public bool isInWater = false;

    private Transform squashPivot;
    private Transform originalParent;
    private Vector3 originalLocalScale;
    private Coroutine squashRoutine;
    private Collider[] squashDisabledColliders;

    public bool IsStunned { get; private set; }

    // ---------- Log obstacle ----------

    // Called by LogObstacle. Freezes the whole ragdoll so the log can carry it
    // by moving this root transform.
    public void OnGrabbedByLog()
    {
        isInWater = true;
        if (IsStunned)
            return;
        FreezeRig();
    }

    // Called by LogObstacle. Unfreezes the ragdoll and launches every body together.
    public void OnThrownByLog(Vector3 launchVelocity)
    {
        isInWater = false;
        if (IsStunned)
            return;
        ReleaseRig(launchVelocity, logControlLockAfterThrow);
    }

    // ---------- Squash and stun (FallingTree) ----------

    /// <summary>Freezes the frog and flattens it against the ground.</summary>
    public void Squash(float flatten, float spread)
    {
        if (IsStunned)
            return;

        IsStunned = true;
        FreezeRig();

        // Scale around a point on the ground under the frog. The root object may sit
        // far from the ragdoll, so a temporary pivot is used instead of the root.
        Bounds bounds = GetRigBounds();
        squashPivot = new GameObject("FrogSquashPivot").transform;
        squashPivot.SetPositionAndRotation(
            new Vector3(bounds.center.x, bounds.min.y, bounds.center.z),
            Quaternion.identity);

        // Turn colliders off while squashed. Otherwise Unity rebuilds every convex
        // Mesh Collider at the squashed (and skewed) scale each frame, which is slow
        // and fails on flat meshes. The frog is frozen, so it needs no collisions here.
        SetSquashCollidersEnabled(false);

        originalParent = transform.parent;
        originalLocalScale = transform.localScale;
        transform.SetParent(squashPivot, true);

        if (squashRoutine != null)
            StopCoroutine(squashRoutine);
        squashRoutine = StartCoroutine(
            ScalePivot(new Vector3(spread, flatten, spread), squashTime));
    }

    /// <summary>Pops the frog back to normal and gives control back after controlLockTime.</summary>
    public void Unsquash(float controlLockTime)
    {
        if (!IsStunned || squashPivot == null)
            return;

        if (squashRoutine != null)
            StopCoroutine(squashRoutine);
        squashRoutine = StartCoroutine(UnsquashRoutine(controlLockTime));
    }

    private System.Collections.IEnumerator UnsquashRoutine(float controlLockTime)
    {
        // Spring back with a little overshoot
        yield return ScalePivot(new Vector3(0.85f, 1.25f, 0.85f), unsquashTime * 0.5f);
        yield return ScalePivot(Vector3.one, unsquashTime * 0.5f);

        transform.SetParent(originalParent, true);
        transform.localScale = originalLocalScale;
        Destroy(squashPivot.gameObject);
        squashPivot = null;
        squashRoutine = null;

        // Back at normal scale, so it's safe to turn collisions on again
        SetSquashCollidersEnabled(true);

        IsStunned = false;
        ReleaseRig(Vector3.up * unsquashPopSpeed, controlLockTime);
    }

    private System.Collections.IEnumerator ScalePivot(Vector3 target, float duration)
    {
        Vector3 start = squashPivot.localScale;
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            squashPivot.localScale = Vector3.Lerp(start, target, Mathf.Clamp01(t / duration));
            yield return null;
        }
        squashPivot.localScale = target;
    }

    private Bounds GetRigBounds()
    {
        Bounds bounds = new Bounds(torsoBody != null ? torsoBody.worldCenterOfMass : transform.position, Vector3.zero);
        foreach (Collider c in GetComponentsInChildren<Collider>())
        {
            if (c != null && c.enabled && !c.isTrigger)
                bounds.Encapsulate(c.bounds);
        }
        return bounds;
    }

    private void OnDisable()
    {
        // Never leave the frog stuck under a temporary pivot
        if (squashPivot != null)
        {
            transform.SetParent(originalParent, true);
            transform.localScale = originalLocalScale;
            Destroy(squashPivot.gameObject);
            squashPivot = null;
            SetSquashCollidersEnabled(true);
            IsStunned = false;
        }
    }

    private void SetSquashCollidersEnabled(bool enable)
    {
        if (!enable)
        {
            var disabled = new List<Collider>();
            foreach (Collider c in GetComponentsInChildren<Collider>())
            {
                // Leave triggers alone so water detection keeps working
                if (c != null && c.enabled && !c.isTrigger)
                {
                    c.enabled = false;
                    disabled.Add(c);
                }
            }
            squashDisabledColliders = disabled.ToArray();
            return;
        }

        if (squashDisabledColliders == null)
            return;
        foreach (Collider c in squashDisabledColliders)
        {
            if (c != null)
                c.enabled = true;
        }
        squashDisabledColliders = null;
    }

    // ---------- Shared freeze / release ----------

    private void FreezeRig()
    {
        controlLocked = true;
        CancelInvoke(nameof(Unlock));
        ResetLimbStates();

        if (rigFrozen)
            return;
        rigFrozen = true;

        savedKinematic = new bool[frogBodies.Length];
        savedInterpolation = new RigidbodyInterpolation[frogBodies.Length];
        for (int i = 0; i < frogBodies.Length; i++)
        {
            Rigidbody body = frogBodies[i];
            if (body == null)
                continue;

            savedKinematic[i] = body.isKinematic;
            savedInterpolation[i] = body.interpolation;

            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }

            // Interpolation would fight obstacles moving the transforms directly
            body.interpolation = RigidbodyInterpolation.None;
            body.isKinematic = true;
        }
    }

    private void ReleaseRig(Vector3 launchVelocity, float controlLockTime)
    {
        if (!rigFrozen)
            return;

        for (int i = 0; i < frogBodies.Length; i++)
        {
            Rigidbody body = frogBodies[i];
            if (body == null)
                continue;

            body.isKinematic = savedKinematic != null && savedKinematic[i];
            if (savedInterpolation != null)
                body.interpolation = savedInterpolation[i];

            if (!body.isKinematic)
            {
                body.linearVelocity = launchVelocity;
                body.angularVelocity = Vector3.zero;
                body.WakeUp();
            }
        }

        rigFrozen = false;
        Invoke(nameof(Unlock), controlLockTime);
    }

    private void Unlock() => controlLocked = false;

    private void ResetLimbStates()
    {
        if (limbStates == null)
            return;

        foreach (LimbState state in limbStates)
        {
            if (state == null)
                continue;

            state.charging = false;
            state.kicking = false;
            state.charge = 0f;
            state.kickProgress = 0f;
        }
    }

    [Serializable]
    public class Limb
    {
        public ConfigurableJoint upperJoint;
        public ConfigurableJoint lowerJoint;
        public ConfigurableJoint footJoint;
        public KeyCode key;
    }

    private sealed class LimbState
    {
        public readonly JointState[] joints;
        public float charge;
        public float kickPower;
        public float kickElapsed;
        public bool charging;
        public bool kicking;
        public readonly Collider footCollider;
        public readonly bool isFrontLeg;
        public readonly bool isLeftLeg;
        public float kickProgress;

        public LimbState(
            JointState[] joints,
            Collider footCollider,
            bool isFrontLeg,
            bool isLeftLeg)
        {
            this.joints = joints;
            this.footCollider = footCollider;
            this.isFrontLeg = isFrontLeg;
            this.isLeftLeg = isLeftLeg;
        }
    }

    private sealed class JointState
    {
        public readonly ConfigurableJoint joint;
        public readonly float leverage;
        public readonly float movementWeight;

        public JointState(
            ConfigurableJoint joint,
            float length,
            float averageLength,
            float movementWeight)
        {
            this.joint = joint;
            this.leverage = Mathf.Clamp(averageLength / length, 0.65f, 1.5f);
            this.movementWeight = movementWeight;
        }
    }

    [Header("Legs")]
    public Limb[] limbs;

    [Header("Kick")]
    public float maxChargeTime = 0.8f;
    [Tooltip("Forward velocity change per fully charged planted kick or swimming stroke.")]
    public float groundedKickSpeedChange = 0.85f;
    [Tooltip("Additional upward velocity change per fully charged, planted hind-leg kick.")]
    public float groundedHindKickUpSpeedChange = 1.25f;

    private LimbState[] limbStates;
    private Rigidbody torsoBody;
    private Rigidbody[] frogBodies;
    private readonly HashSet<WaterVolume> waterVolumes = new HashSet<WaterVolume>();
    private readonly RaycastHit[] groundProbeHits = new RaycastHit[16];

    private void Awake()
    {
        limbStates = new LimbState[limbs.Length];
        frogBodies = GetComponentsInChildren<Rigidbody>();
        foreach (Rigidbody body in frogBodies)
        {
            if (body == null || body.isKinematic)
                continue;

            body.solverIterations = 12;
            body.solverVelocityIterations = 4;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        }

        for (int i = 0; i < limbs.Length; i++)
        {
            Limb limb = limbs[i];

            ConfigurableJoint[] joints =
            {
                limb.upperJoint,
                limb.lowerJoint,
                limb.footJoint
            };
            if (torsoBody == null)
                torsoBody = limb.upperJoint.connectedBody;

            // Front hips are on +Z; rear legs extend by driving each segment together.
            Vector3 hipPosition = transform.InverseTransformPoint(
                limb.upperJoint.transform.position);
            bool isFrontLeg = hipPosition.z > 0f;
            bool isLeftLeg = hipPosition.x < 0f;
            float[] movementWeights = ReferenceKickProfile;
            Collider footCollider = limb.footJoint.GetComponent<Collider>();

            JointState[] jointStates = new JointState[joints.Length];
            float totalLength = 0f;
            float[] lengths = new float[joints.Length];

            for (int j = 0; j < joints.Length; j++)
            {
                lengths[j] = GetSegmentLength(joints[j]);
                totalLength += lengths[j];
            }

            float averageLength = totalLength / joints.Length;
            for (int j = 0; j < joints.Length; j++)
            {
                ConfigurableJoint joint = joints[j];
                Rigidbody body = joint.GetComponent<Rigidbody>();
                ConfigureJoint(joint);
                JointState jointState = new JointState(
                    joint,
                    lengths[j],
                    averageLength,
                    movementWeights[j]);
                jointStates[j] = jointState;
            }

            limbStates[i] = new LimbState(
                jointStates,
                footCollider,
                isFrontLeg,
                isLeftLeg);
        }

        if (torsoBody != null)
        {
            torsoBody.interpolation = RigidbodyInterpolation.Interpolate;
        }
    }

    public void EnterWater(WaterVolume waterVolume)
    {
        if (waterVolume == null || waterVolumes.Contains(waterVolume))
            return;

        bool wasInWater = waterVolumes.Count > 0;
        waterVolumes.Add(waterVolume);
        isInWater = true;
        if (wasInWater)
            return;

        ResetLimbStates();
    }

    public void ExitWater(WaterVolume waterVolume)
    {
        if (waterVolume != null)
            waterVolumes.Remove(waterVolume);
        if (waterVolumes.Count == 0)
            isInWater = false;
    }

    private void Update()
    {
        if (limbStates == null || controlLocked)
            return;

        for (int i = 0; i < limbs.Length; i++)
        {
            Limb limb = limbs[i];
            LimbState state = limbStates[i];
            if (limb == null || state == null)
                continue;

            bool keyHeld = Input.GetKey(limb.key);
            if (keyHeld && !state.charging)
            {
                state.charge = 0f;
                state.charging = true;
                state.kicking = false;
                state.kickProgress = 0f;
                WakeLimb(state);
            }

            if (state.charging && keyHeld)
            {
                state.charge = Mathf.Clamp01(
                    state.charge + Time.deltaTime / maxChargeTime);
            }

            if (state.charging && !keyHeld)
            {
                state.kickPower = Mathf.Max(state.charge, 0.2f);
                state.kickElapsed = 0f;
                state.charging = false;
                state.kicking = true;
                state.kickProgress = 0f;
                WakeLimb(state);
            }
        }
    }

    private void FixedUpdate()
    {
        // While the log holds the frog, all bodies are kinematic and the log drives them
        if (limbStates == null || rigFrozen)
            return;

        bool hindKickInProgress = false;
        bool frontLeftSwimKick = false;
        bool frontRightSwimKick = false;
        bool backLeftSwimKick = false;
        bool backRightSwimKick = false;
        foreach (LimbState state in limbStates)
        {
            if (state == null)
                continue;

            if (!state.isFrontLeg && state.kicking)
                hindKickInProgress = true;

            if (waterVolumes.Count == 0 || !state.kicking ||
                state.kickElapsed >= KickDuration)
                continue;

            if (state.isFrontLeg && state.isLeftLeg)
                frontLeftSwimKick = true;
            else if (state.isFrontLeg)
                frontRightSwimKick = true;
            else if (state.isLeftLeg)
                backLeftSwimKick = true;
            else
                backRightSwimKick = true;
        }

        bool diagonalPivot =
            (frontLeftSwimKick && backRightSwimKick) !=
            (frontRightSwimKick && backLeftSwimKick);

        for (int i = 0; i < limbStates.Length; i++)
        {
            LimbState state = limbStates[i];
            if (state == null)
                continue;
            float pose = 0f;
            float kickProgressDelta = 0f;
            if (state.charging)
            {
                pose = -0.25f * state.charge;
            }
            else if (state.kicking)
            {
                state.kickElapsed += Time.fixedDeltaTime;

                if (state.kickElapsed < KickDuration)
                {
                    float normalizedTime = Mathf.Clamp01(
                        state.kickElapsed / KickDuration);
                    float progress = 1f - Mathf.Pow(1f - normalizedTime, 3f);
                    kickProgressDelta = Mathf.Max(0f, progress - state.kickProgress);
                    state.kickProgress = progress;
                    pose = Mathf.Lerp(-0.25f, 1f, progress) * state.kickPower;
                }
                else
                {
                    float recoveryTime = state.kickElapsed - KickDuration;
                    if (recoveryTime >= RecoveryDuration)
                    {
                        state.kicking = false;
                        state.kickProgress = 0f;
                        state.charge = 0f;
                    }
                    else
                    {
                        float progress = Mathf.SmoothStep(
                            0f,
                            1f,
                            recoveryTime / RecoveryDuration);
                        pose = (1f - progress) * state.kickPower;
                    }
                }
            }

            if (waterVolumes.Count > 0 && state.kicking)
                pose *= SwimKickPoseMultiplier;

            if (hindKickInProgress &&
                state.isFrontLeg &&
                !state.charging &&
                !state.kicking)
            {
                // Fold idle front legs so their feet do not anchor the hind-leg launch.
                pose = -0.25f;
            }

            ApplyPose(pose, state);
            if (state.kicking && state.kickElapsed < KickDuration)
            {
                if (waterVolumes.Count > 0)
                    ApplySwimKickAssist(state, kickProgressDelta, diagonalPivot);
                else
                    ApplyGroundedKickAssist(state, kickProgressDelta);
            }
        }

        if (!Mathf.Approximately(FrogGravityScale, 1f))
        {
            Vector3 gravityAdjustment =
                Physics.gravity * (FrogGravityScale - 1f);
            foreach (Rigidbody body in frogBodies)
            {
                if (body != null && !body.isKinematic)
                    body.AddForce(gravityAdjustment, ForceMode.Acceleration);
            }
        }

        if (waterVolumes.Count > 0)
            ApplyWaterUprightAssist();
    }

    private void ApplySwimKickAssist(
        LimbState state,
        float progressDelta,
        bool diagonalPivot)
    {
        if (waterVolumes.Count == 0 || progressDelta <= 0f || torsoBody == null)
            return;

        Vector3 up = Physics.gravity.sqrMagnitude > 0.0001f
            ? -Physics.gravity.normalized
            : Vector3.up;
        Vector3 swimDirection = Vector3.ProjectOnPlane(torsoBody.transform.forward, up);
        if (swimDirection.sqrMagnitude < 0.0001f)
            return;

        float limbContribution = state.isFrontLeg ? FrontLegContribution : 1f;
        Vector3 velocityChange =
            swimDirection.normalized *
            groundedKickSpeedChange *
            SwimPropulsionMultiplier *
            state.kickPower *
            progressDelta *
            limbContribution *
            (diagonalPivot ? SwimPivotForwardScale : 1f);

        float turnDirection = diagonalPivot
            ? (state.isFrontLeg == state.isLeftLeg ? 1f : -1f)
            : (state.isLeftLeg ? -1f : 1f);
        float turnMultiplier = diagonalPivot ? SwimPivotTurnMultiplier : 1f;
        Vector3 steeringChange =
            up * turnDirection * SwimSteeringVelocityChange * turnMultiplier *
            state.kickPower * progressDelta;

        foreach (Rigidbody body in frogBodies)
        {
            if (body != null && !body.isKinematic)
                body.AddForce(velocityChange, ForceMode.VelocityChange);
        }

        ApplyRigRotation(steeringChange);
    }

    private void ApplyWaterUprightAssist()
    {
        if (torsoBody == null)
            return;

        Vector3 up = Physics.gravity.sqrMagnitude > 0.0001f
            ? -Physics.gravity.normalized
            : Vector3.up;
        Quaternion toUpright = Quaternion.FromToRotation(torsoBody.transform.up, up);
        toUpright.ToAngleAxis(out float angle, out Vector3 axis);
        if (angle > 180f)
            angle -= 360f;

        Vector3 uprightError = axis * (angle * Mathf.Deg2Rad);
        Vector3 tiltVelocity = Vector3.ProjectOnPlane(torsoBody.angularVelocity, up);
        Vector3 angularAcceleration =
            uprightError * WaterUprightStrength -
            tiltVelocity * WaterUprightDamping;
        ApplyRigRotation(angularAcceleration * Time.fixedDeltaTime);
    }

    private void ApplyRigRotation(Vector3 angularVelocityChange)
    {
        Vector3 centerOfMass = torsoBody.worldCenterOfMass;
        foreach (Rigidbody body in frogBodies)
        {
            if (body == null || body.isKinematic)
                continue;

            Vector3 offset = body.worldCenterOfMass - centerOfMass;
            body.angularVelocity += angularVelocityChange;
            body.linearVelocity += Vector3.Cross(angularVelocityChange, offset);
        }
    }

    private void OnGUI()
    {
        if (limbStates == null)
            return;

        int barCount = Mathf.Min(limbStates.Length, 4);
        float gridWidth = ChargeBarWidth * 2f + ChargeBarGap;
        float rowHeight = ChargeBarHeight + 24f;
        float left = Screen.width - ChargeUiMargin - gridWidth;
        float top = Screen.height - ChargeUiMargin - rowHeight * 2f - ChargeBarGap;

        for (int i = 0; i < barCount; i++)
        {
            float x = left + (i % 2) * (ChargeBarWidth + ChargeBarGap);
            float y = top + (i / 2) * (rowHeight + ChargeBarGap);
            DrawChargeBar(x, y, limbs[i].key, limbStates[i].charge);
        }
    }

    private static void DrawChargeBar(float x, float y, KeyCode key, float charge)
    {
        Rect bar = new Rect(x, y, ChargeBarWidth, ChargeBarHeight);
        GUI.Box(bar, GUIContent.none);

        float inset = 3f;
        float fillHeight = (bar.height - inset * 2f) * Mathf.Clamp01(charge);
        Rect fill = new Rect(
            bar.x + inset,
            bar.yMax - inset - fillHeight,
            bar.width - inset * 2f,
            fillHeight);

        Color previousColor = GUI.color;
        GUI.color = ChargeBarColor;
        GUI.DrawTexture(fill, Texture2D.whiteTexture);
        GUI.color = previousColor;

        GUI.Box(new Rect(x, bar.yMax + 2f, ChargeBarWidth, 22f), key.ToString());
    }

    private void ApplyPose(float intensity, LimbState state)
    {
        foreach (JointState jointState in state.joints)
        {
            float angle = MaxKickAngle * intensity *
                          jointState.leverage *
                          jointState.movementWeight;

            jointState.joint.targetRotation =
                Quaternion.AngleAxis(-angle, Vector3.right);
        }
    }

    private void ApplyGroundedKickAssist(LimbState state, float progressDelta)
    {
        if (!TryGetGroundContact(state.footCollider, out RaycastHit groundHit) ||
            torsoBody == null ||
            progressDelta <= 0f ||
            (groundedKickSpeedChange <= 0f &&
             groundedHindKickUpSpeedChange <= 0f))
        {
            return;
        }

        ConfigurableJoint upperJoint = state.joints[0].joint;
        Vector3 hipPosition = upperJoint.connectedBody.transform.TransformPoint(
            upperJoint.connectedAnchor);
        Vector3 initDirection = groundHit.point - hipPosition;
        Vector3 frogDirection = torsoBody.transform.forward;
        Vector3 mirroredDirection = Vector3.Reflect(initDirection, Vector3.Cross(frogDirection, Vector3.up));
        Vector3 propulsionDirection = Vector3.ProjectOnPlane(
            mirroredDirection,
            groundHit.normal);
        if (propulsionDirection.sqrMagnitude < 0.0001f)
            return;

        PhysicsMaterial surfaceMaterial = groundHit.collider.sharedMaterial;
        float surfaceFriction = surfaceMaterial != null
            ? Mathf.Max(surfaceMaterial.staticFriction, surfaceMaterial.dynamicFriction)
            : DefaultSurfaceFriction;
        float surfaceGrip = Mathf.Clamp(
            surfaceFriction / DefaultSurfaceFriction,
            0f,
            1.5f);
        float limbContribution = state.isFrontLeg ? FrontLegContribution : 1f;
        Vector3 speedChange =
            (propulsionDirection.normalized * groundedKickSpeedChange +
             groundHit.normal * groundedHindKickUpSpeedChange) *
            state.kickPower *
            progressDelta *
            limbContribution *
            surfaceGrip;

        foreach (Rigidbody body in frogBodies)
        {
            if (body != null && !body.isKinematic)
                body.AddForce(speedChange, ForceMode.VelocityChange);
        }
    }

    private bool TryGetGroundContact(Collider footCollider, out RaycastHit groundHit)
    {
        groundHit = new RaycastHit();
        if (footCollider == null ||
            !footCollider.enabled ||
            !footCollider.gameObject.activeInHierarchy)
        {
            return false;
        }

        Bounds bounds = footCollider.bounds;
        float rayDistance = bounds.extents.y + GroundProbeDistance;
        int hitCount = Physics.RaycastNonAlloc(
            bounds.center,
            Vector3.down,
            groundProbeHits,
            rayDistance,
            ~0,
            QueryTriggerInteraction.Ignore);

        float closestDistance = float.PositiveInfinity;
        bool foundGround = false;
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = groundProbeHits[i];
            if (hit.collider == null ||
                IsFrogCollider(hit.collider) ||
                Vector3.Dot(hit.normal, Vector3.up) < 0.5f ||
                hit.distance >= closestDistance)
            {
                continue;
            }

            groundHit = hit;
            closestDistance = hit.distance;
            foundGround = true;
        }

        return foundGround;
    }

    private bool IsFrogCollider(Collider candidate)
    {
        Transform candidateTransform = candidate.transform;
        if (candidateTransform == transform || candidateTransform.IsChildOf(transform))
            return true;

        Rigidbody attachedBody = candidate.attachedRigidbody;
        if (attachedBody == null)
            return false;

        foreach (Rigidbody body in frogBodies)
        {
            if (body == attachedBody)
                return true;
        }

        return false;
    }

    private static void WakeLimb(LimbState state)
    {
        foreach (JointState jointState in state.joints)
        {
            Rigidbody body = jointState.joint.GetComponent<Rigidbody>();
            if (body != null)
                body.WakeUp();

            if (jointState.joint.connectedBody != null)
                jointState.joint.connectedBody.WakeUp();
        }
    }

    private void ConfigureJoint(ConfigurableJoint joint)
    {
        joint.axis = joint.transform.InverseTransformDirection(transform.right).normalized;
        joint.secondaryAxis =
            joint.transform.InverseTransformDirection(transform.up).normalized;
        joint.angularXMotion = ConfigurableJointMotion.Limited;
        joint.angularYMotion = ConfigurableJointMotion.Locked;
        joint.angularZMotion = ConfigurableJointMotion.Locked;
        joint.configuredInWorldSpace = false;
        joint.projectionMode = JointProjectionMode.PositionAndRotation;
        joint.projectionDistance = 0.05f;
        joint.projectionAngle = 180f;

        SoftJointLimit lowAngularXLimit = joint.lowAngularXLimit;
        lowAngularXLimit.limit = -MaxJointSwingAngle;
        joint.lowAngularXLimit = lowAngularXLimit;

        SoftJointLimit highAngularXLimit = joint.highAngularXLimit;
        highAngularXLimit.limit = MaxJointSwingAngle;
        joint.highAngularXLimit = highAngularXLimit;

        JointDrive drive = new JointDrive
        {
            positionSpring = JointSpring,
            positionDamper = JointDamper,
            maximumForce = JointMaxForce
        };

        joint.rotationDriveMode = RotationDriveMode.XYAndZ;
        joint.angularXDrive = drive;
        joint.angularYZDrive = drive;
    }

    private static float GetSegmentLength(ConfigurableJoint joint)
    {
        Vector3 scale = joint.transform.localScale;
        float longestScale = Mathf.Max(
            Mathf.Abs(scale.x),
            Mathf.Abs(scale.y),
            Mathf.Abs(scale.z));
        return Mathf.Max(longestScale * 2f, 0.001f);
    }
}