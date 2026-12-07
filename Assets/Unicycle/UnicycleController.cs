using System.Collections;
using UnityEngine;
using UnityEngine.Events;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// QWOP-style unicycle for Frogathon. Keys match the frog's legs on the keyboard:
///   Q = front-left leg    E = front-right leg    (top row = front legs: balance & steer)
///   A = back-left leg     D = back-right leg     (bottom row = back legs: pedal)
///
///   A / D  = hold to charge, release to pedal. Alternate A, D, A, D: each leg tips you
///            slightly to its side, so a steady rhythm keeps you balanced.
///   Q / E  = stick a front leg out to shift your weight that way (Q = left, E = right).
///            Falling right? Press Q. Falling left? Press E.
///   Q + E  = T-pose: much steadier, but slower.
/// Steering: hold E to turn right, Q to turn left (leaning adds a little). Riding faster keeps you
/// more stable. Every lean is recoverable if you react before the Fall Angle.
/// Lean past the fall angle and the frog croaks, then respawns at the last checkpoint.
///
/// Setup: put this on the root object (with a Rigidbody + collider). Make the frog and
/// unicycle model a child object and drag it into "Lean Pivot". Drag the wheel mesh into "Wheel".
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class UnicycleController : MonoBehaviour
{
    [Header("Visuals")]
    [Tooltip("Child holding the frog + unicycle model. Rotated to show the lean.")]
    public Transform leanPivot;
    [Tooltip("Wheel mesh, spun to match speed (spins around its local X axis).")]
    public Transform wheel;
    public float wheelRadius = 0.35f;
    [Tooltip("Optional: front leg bones/objects, rotated outward when Q / E are held.")]
    public Transform frontLegLeft;
    public Transform frontLegRight;
    public float frontLegOutAngle = 80f;

    [Header("Charge (QWOP style)")]
    [Tooltip("Seconds of holding a key to reach full charge.")]
    public float chargeTime = 0.6f;

    [Header("Pedaling (A / D back legs)")]
    [Tooltip("Speed added by a fully charged pedal.")]
    public float pedalPower = 4f;
    [Tooltip("Taps below this charge do nothing.")]
    public float minPedalCharge = 0.15f;
    [Tooltip("Power multiplier when you pedal the same leg twice in a row.")]
    public float samePedalPenalty = 0.3f;
    [Tooltip("Random lean kick from a full-power pedal. Big pushes = more wobble.")]
    public float pedalWobble = 10f;
    public float maxSpeed = 8f;
    [Tooltip("Speed lost per second.")]
    public float rollingDrag = 0.6f;

    [Header("Steering")]
    [Tooltip("Turning from holding Q / E directly (degrees per second). Main steering control.")]
    public float keyTurnRate = 40f;
    [Tooltip("Extra turning from leaning (degrees per second, per degree of lean). Keep small, around 0.5.")]
    public float turnRate = 0.5f;
    [Tooltip("Fastest you can ever turn (degrees per second). Lower = calmer steering.")]
    public float maxTurnSpeed = 50f;
    [Tooltip("How quickly turning ramps up and down. Lower = smoother, higher = snappier.")]
    public float turnSmoothing = 5f;

    [Header("Balance")]
    [Tooltip("How fast a lean grows on its own. Higher = harder.")]
    public float tipStrength = 1.2f;
    [Tooltip("Constant random wobble.")]
    public float randomWobble = 5f;
    [Tooltip("How strongly a front leg pushes your lean. Keep Leg Correction / Tip Strength above Fall Angle so every lean is recoverable.")]
    public float legCorrection = 120f;
    [Tooltip("Seconds for a front leg to fully extend. Lower = snappier balance.")]
    public float frontLegResponseTime = 0.2f;
    [Tooltip("Riding fast keeps you upright, like a real wheel. 0 = off.")]
    public float speedStability = 1.5f;
    [Tooltip("Caps how fast the lean can change (degrees/second), so wobbles never snap you over instantly.")]
    public float maxLeanSpeed = 50f;
    public float leanDamping = 0.8f;
    [Tooltip("Lean (degrees) at which you fall.")]
    public float fallAngle = 35f;

    [Header("T-pose (Q + E)")]
    public float tPoseWobbleMultiplier = 0.3f;
    public float tPoseExtraDamping = 3f;
    public float tPoseExtraDrag = 2f;

    [Header("Falling / respawn")]
    [Tooltip("Set by Checkpoint triggers. If empty, respawns at the start position.")]
    public Transform respawnPoint;
    public float respawnDelay = 1.5f;
    public UnityEvent onCroak;
    public UnityEvent onRespawn;

    CheckpointManager checkpointManager;
    Coroutine respawnCoroutine;

    // ---- Read these from your UI (charge bars, speed, lean meter) ----
    // Charge per KEY, so the HUD bars labelled Q / E / A / D show the key being pressed
    public float QCharge => charge[FL];
    public float ECharge => charge[FR];
    public float ACharge => charge[BL];
    public float DCharge => charge[BR];
    public float Speed => speed;
    public float Lean => lean;               // degrees, + = right
    public bool IsTPose { get; private set; }
    public bool HasFallen => fallen;

    // Legs: back-left, back-right (pedal), front-left, front-right (balance/steer)
    const int BL = 0, BR = 1, FL = 2, FR = 3;
#if ENABLE_INPUT_SYSTEM
    static readonly Key[] keys = { Key.A, Key.D, Key.Q, Key.E };          // BL, BR, FL, FR
#else
    static readonly KeyCode[] keys = { KeyCode.A, KeyCode.D, KeyCode.Q, KeyCode.E }; // BL, BR, FL, FR
#endif

    Rigidbody rb;
    readonly float[] charge = new float[4];
    readonly bool[] wasHeld = new bool[4];
    int lastPedal = -1;
    float speed, lean, leanVelocity, yawVelocity;
    bool fallen;
    float noiseSeed;
    Vector3 startPos;
    Quaternion startRot;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.constraints = RigidbodyConstraints.FreezeRotation; // we fake the lean, physics never tips us
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        noiseSeed = Random.value * 100f;
        startPos = transform.position;
        startRot = transform.rotation;
    }

    public void SetCheckpointManager(CheckpointManager manager)
    {
        checkpointManager = manager;
    }

    public void RegisterCheckpoint(Transform checkpoint)
    {
        if (checkpoint == null)
        {
            Debug.LogError("Cannot register a null unicycle checkpoint.", this);
            return;
        }

        respawnPoint = checkpoint;
        if (checkpointManager != null)
            checkpointManager.SetCheckpoint(checkpoint);
        else if (CheckpointManager.Instance != null)
        {
            checkpointManager = CheckpointManager.Instance;
            checkpointManager.SetCheckpoint(checkpoint);
        }
    }

    public void ResetAt(Vector3 position, Quaternion rotation)
    {
        if (rb == null)
            rb = GetComponent<Rigidbody>();
        if (rb == null)
        {
            Debug.LogError("UnicycleController requires a Rigidbody to respawn.", this);
            return;
        }

        if (respawnCoroutine != null)
        {
            StopCoroutine(respawnCoroutine);
            respawnCoroutine = null;
        }

        rb.position = position;
        rb.rotation = rotation;
        transform.SetPositionAndRotation(position, rotation);
        SetVelocity(Vector3.zero);

        speed = lean = leanVelocity = yawVelocity = 0f;
        lastPedal = -1;
        for (int i = 0; i < 4; i++)
        {
            charge[i] = 0f;
            wasHeld[i] = false;
        }
        if (leanPivot) leanPivot.localRotation = Quaternion.identity;

        fallen = false;
        onRespawn?.Invoke();
    }

    void Update()
    {
        if (fallen) return;
        float dt = Time.deltaTime;

        for (int i = 0; i < 4; i++)
        {
            bool held = IsHeld(i);

            if (i == BL || i == BR)
            {
                // Back legs: charge while held, pedal on release
                if (held) charge[i] = Mathf.Min(1f, charge[i] + dt / chargeTime);
                else if (wasHeld[i]) { Pedal(i, charge[i]); charge[i] = 0f; }
            }
            else
            {
                // Front legs: extend while held, fold back in when released
                float rate = dt / Mathf.Max(0.01f, frontLegResponseTime);
                charge[i] = held ? Mathf.Min(1f, charge[i] + rate)
                                 : Mathf.Max(0f, charge[i] - rate);
            }
            wasHeld[i] = held;
        }

        IsTPose = IsHeld(FL) && IsHeld(FR);
        UpdateVisuals(dt);
    }

    void FixedUpdate()
    {
        if (fallen) return;
        float dt = Time.fixedDeltaTime;

        // Balance: the lean grows by itself, wobble nudges it, front legs push it back
        float wobble = randomWobble * (IsTPose ? tPoseWobbleMultiplier : 1f);
        float noise = (Mathf.PerlinNoise(Time.time * 0.8f, noiseSeed) - 0.5f) * 2f * wobble;

        leanVelocity += tipStrength * lean * dt;
        leanVelocity += noise * dt;
        leanVelocity += (charge[FR] - charge[FL]) * legCorrection * dt;
        leanVelocity -= speedStability * (speed / maxSpeed) * lean * dt; // speed helps you stay up

        float damping = leanDamping + (IsTPose ? tPoseExtraDamping : 0f);
        leanVelocity -= leanVelocity * damping * dt;
        leanVelocity = Mathf.Clamp(leanVelocity, -maxLeanSpeed, maxLeanSpeed);
        lean += leanVelocity * dt;

        if (Mathf.Abs(lean) > fallAngle) { Croak(); return; }

        // Forward motion
        float drag = rollingDrag + (IsTPose ? tPoseExtraDrag : 0f);
        speed = Mathf.Max(0f, speed - drag * dt);

        // Steering: mostly from holding Q / E, plus a little from leaning.
        // Smoothed and capped so turns are calm and predictable. Full steering from half speed up.
        float speedFactor = Mathf.Clamp01(speed / (maxSpeed * 0.5f));
        float targetYaw = ((charge[FR] - charge[FL]) * keyTurnRate + lean * turnRate) * speedFactor;
        targetYaw = Mathf.Clamp(targetYaw, -maxTurnSpeed, maxTurnSpeed);
        yawVelocity = Mathf.Lerp(yawVelocity, targetYaw, 1f - Mathf.Exp(-turnSmoothing * dt));
        if (Mathf.Abs(yawVelocity) > 0.01f)
            rb.rotation = rb.rotation * Quaternion.Euler(0f, yawVelocity * dt, 0f);

        Vector3 v = transform.forward * speed;
        v.y = GetVelocity().y; // keep gravity
        SetVelocity(v);
    }

    void Pedal(int leg, float c)
    {
        if (c < minPedalCharge) return;

        // Predictable wobble: A (left leg) tips you left, D (right leg) tips you right.
        // Alternating A, D, A, D cancels out; pressing the same leg twice tips you to that side.
        float side = leg == BL ? -1f : 1f;
        float power = pedalPower * c;
        float wobble = pedalWobble * c * 0.5f;

        if (leg == lastPedal)
        {
            power *= samePedalPenalty; // weak push...
            wobble *= 3f;              // ...and a big tip to that side
        }

        speed = Mathf.Min(maxSpeed, speed + power);
        leanVelocity += side * wobble;
        lastPedal = leg;
    }

    void UpdateVisuals(float dt)
    {
        if (leanPivot) leanPivot.localRotation = Quaternion.Euler(0f, 0f, -lean);
        if (wheel) wheel.Rotate(Vector3.right, speed / wheelRadius * Mathf.Rad2Deg * dt, Space.Self);
        if (frontLegLeft) frontLegLeft.localRotation = Quaternion.Euler(0f, 0f, charge[FL] * frontLegOutAngle);
        if (frontLegRight) frontLegRight.localRotation = Quaternion.Euler(0f, 0f, -charge[FR] * frontLegOutAngle);
    }

    void Croak()
    {
        fallen = true;
        speed = 0f;
        SetVelocity(new Vector3(0f, GetVelocity().y, 0f));
        if (leanPivot) leanPivot.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Sign(lean) * 90f); // flop over
        onCroak?.Invoke();
        respawnCoroutine = StartCoroutine(RespawnAfterDelay());
    }

    IEnumerator RespawnAfterDelay()
    {
        yield return new WaitForSeconds(respawnDelay);

        respawnCoroutine = null;
        if (checkpointManager != null)
        {
            checkpointManager.RespawnPlayer();
            yield break;
        }

        Vector3 pos = respawnPoint ? respawnPoint.position : startPos;
        Quaternion rot = respawnPoint ? respawnPoint.rotation : startRot;
        ResetAt(pos, rot);
    }

    bool IsHeld(int i)
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current[keys[i]].isPressed;
#else
        return Input.GetKey(keys[i]);
#endif
    }

    // Unity 6 renamed Rigidbody.velocity to linearVelocity
    Vector3 GetVelocity()
    {
#if UNITY_6000_0_OR_NEWER
        return rb.linearVelocity;
#else
        return rb.velocity;
#endif
    }

    void SetVelocity(Vector3 v)
    {
#if UNITY_6000_0_OR_NEWER
        rb.linearVelocity = v;
#else
        rb.velocity = v;
#endif
    }
}