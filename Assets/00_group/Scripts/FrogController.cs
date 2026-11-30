using System;
using UnityEngine;

public class FrogController : MonoBehaviour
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
    private const float ChargeBarWidth = 34f;
    private const float ChargeBarHeight = 110f;
    private const float ChargeBarGap = 10f;
    private const float ChargeUiMargin = 20f;
    private static readonly float[] ReferenceKickProfile = { 0.95f, -1.15f, 0.5f };
    private static readonly Color ChargeBarColor = new Color(0.25f, 0.85f, 0.45f);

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
        public float kickProgress;

        public LimbState(JointState[] joints, Collider footCollider, bool isFrontLeg)
        {
            this.joints = joints;
            this.footCollider = footCollider;
            this.isFrontLeg = isFrontLeg;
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
    [Tooltip("Velocity change along each planted leg's extension direction per fully charged kick.")]
    public float groundedKickSpeedChange = 0.85f;
    [Tooltip("Additional upward velocity change per fully charged, planted hind-leg kick.")]
    public float groundedHindKickUpSpeedChange = 1.25f;

    private LimbState[] limbStates;
    private Rigidbody torsoBody;
    private Rigidbody[] frogBodies;
    private readonly RaycastHit[] groundProbeHits = new RaycastHit[16];

    private void Awake()
    {
        if (limbs == null || limbs.Length == 0)
            FailInitialization("FrogController requires at least one limb assignment.");

        if (maxChargeTime <= 0f ||
            groundedKickSpeedChange < 0f ||
            groundedHindKickUpSpeedChange < 0f)
            FailInitialization("Charge time must be positive and kick propulsion values non-negative.");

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
            if (limb == null)
                FailInitialization($"Limb assignment {i} is empty.");

            if (limb.upperJoint == null ||
                limb.lowerJoint == null ||
                limb.footJoint == null)
                FailInitialization($"Limb assignment {i} requires upper, lower, and foot joints.");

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
            float[] movementWeights = ReferenceKickProfile;
            Collider footCollider = limb.footJoint.GetComponent<Collider>();
            if (footCollider == null)
                FailInitialization($"Foot joint '{limb.footJoint.name}' requires a collider.");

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
                if (body == null || body.isKinematic || joint.connectedBody == null)
                    FailInitialization($"Joint '{joint.name}' requires dynamic, connected rigidbodies.");

                ConfigureJoint(joint);
                JointState jointState = new JointState(
                    joint,
                    lengths[j],
                    averageLength,
                    movementWeights[j]);
                jointStates[j] = jointState;
            }

            limbStates[i] = new LimbState(jointStates, footCollider, isFrontLeg);
        }

        if (torsoBody != null)
        {
            torsoBody.interpolation = RigidbodyInterpolation.Interpolate;
        }
        else
            FailInitialization("No torso rigidbody is connected to the limbs.");
    }

    private void FailInitialization(string message)
    {
        enabled = false;
        throw new InvalidOperationException(message);
    }

    private void Update()
    {
        if (limbStates == null)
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
        if (limbStates == null)
            return;

        bool hindKickInProgress = false;
        foreach (LimbState state in limbStates)
        {
            if (state != null && !state.isFrontLeg && state.kicking)
            {
                hindKickInProgress = true;
                break;
            }
        }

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
                ApplyGroundedKickAssist(state, kickProgressDelta);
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
        Vector3 propulsionDirection = Vector3.ProjectOnPlane(
            groundHit.point - hipPosition,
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
