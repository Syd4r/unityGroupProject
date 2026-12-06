using System.Collections;
using UnityEngine;
using UnityEngine.Events;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// QWOP-style unicycle for Frogathon. Keys match the frog's legs on the keyboard:
///   Q = back-left leg     E = back-right leg     (top row = back legs)
///   A = front-left leg    D = front-right leg    (bottom row = front legs)
///
///   Q / E  = hold to charge, release to pedal. Alternate Q, E, Q, E: each leg tips you
///            slightly to its side, so a steady rhythm keeps you balanced.
///   A / D  = stick a front leg out to shift your weight that way (A = left, D = right).
///            Falling right? Press A. Falling left? Press D.
///   A + D  = T-pose: much steadier, but slower.
/// Leaning steers like a real unicycle: lean right to turn right. Riding faster keeps you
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
    [Tooltip("Optional: front leg bones/objects, rotated outward when A / D are held.")]
    public Transform frontLegLeft;
    public Transform frontLegRight;
    public float frontLegOutAngle = 80f;

    [Header("Charge (QWOP style)")]
    [Tooltip("Seconds of holding a key to reach full charge.")]
    public float chargeTime = 0.6f;

    [Header("Pedaling (Q / E back legs)")]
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

    [Header("Steering (lean to turn)")]
    [Tooltip("Degrees per second of turning for each degree of lean, at full speed. 0 = no steering.")]
    public float turnRate = 3f;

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

    [Header("T-pose (A + D)")]
    public float tPoseWobbleMultiplier = 0.3f;
    public float tPoseExtraDamping = 3f;
    public float tPoseExtraDrag = 2f;

    [Header("Falling / respawn")]
    [Tooltip("Set by Checkpoint triggers. If empty, respawns at the start position.")]
    public Transform respawnPoint;
    public float respawnDelay = 1.5f;
    public UnityEvent onCroak;
    public UnityEvent onRespawn;

    // ---- Read these from your UI (charge bars, speed, lean meter) ----
    public float QCharge => charge[Q];
    public float ECharge => charge[E];
    public float ACharge => charge[A];
    public float DCharge => charge[D];
    public float Speed => speed;
    public float Lean => lean;               // degrees, + = right
    public bool IsTPose { get; private set; }
    public bool HasFallen => fallen;

    const int Q = 0, E = 1, A = 2, D = 3;
#if ENABLE_INPUT_SYSTEM
    static readonly Key[] keys = { Key.Q, Key.E, Key.A, Key.D };
#else
    static readonly KeyCode[] keys = { KeyCode.Q, KeyCode.E, KeyCode.A, KeyCode.D };
#endif

    Rigidbody rb;
    readonly float[] charge = new float[4];
    readonly bool[] wasHeld = new bool[4];
    int lastPedal = -1;
    float speed, lean, leanVelocity;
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

    void Update()
    {
        if (fallen) return;
        float dt = Time.deltaTime;

        for (int i = 0; i < 4; i++)
        {
            bool held = IsHeld(i);

            if (i == Q || i == E)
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

        IsTPose = IsHeld(A) && IsHeld(D);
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
        leanVelocity += (charge[D] - charge[A]) * legCorrection * dt;
        leanVelocity -= speedStability * (speed / maxSpeed) * lean * dt; // speed helps you stay up

        float damping = leanDamping + (IsTPose ? tPoseExtraDamping : 0f);
        leanVelocity -= leanVelocity * damping * dt;
        leanVelocity = Mathf.Clamp(leanVelocity, -maxLeanSpeed, maxLeanSpeed);
        lean += leanVelocity * dt;

        if (Mathf.Abs(lean) > fallAngle) { Croak(); return; }

        // Forward motion
        float drag = rollingDrag + (IsTPose ? tPoseExtraDrag : 0f);
        speed = Mathf.Max(0f, speed - drag * dt);

        // Steering: leaning turns you that way, more so the faster you go (like a real unicycle)
        if (turnRate != 0f && speed > 0.01f)
        {
            float yaw = lean * turnRate * (speed / maxSpeed) * dt;
            rb.rotation = rb.rotation * Quaternion.Euler(0f, yaw, 0f);
        }

        Vector3 v = transform.forward * speed;
        v.y = GetVelocity().y; // keep gravity
        SetVelocity(v);
    }

    void Pedal(int leg, float c)
    {
        if (c < minPedalCharge) return;

        // Predictable wobble: Q (left leg) tips you left, E (right leg) tips you right.
        // Alternating Q, E, Q, E cancels out; pressing the same leg twice tips you to that side.
        float side = leg == Q ? -1f : 1f;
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
        if (frontLegLeft) frontLegLeft.localRotation = Quaternion.Euler(0f, 0f, charge[A] * frontLegOutAngle);
        if (frontLegRight) frontLegRight.localRotation = Quaternion.Euler(0f, 0f, -charge[D] * frontLegOutAngle);
    }

    void Croak()
    {
        fallen = true;
        speed = 0f;
        SetVelocity(new Vector3(0f, GetVelocity().y, 0f));
        if (leanPivot) leanPivot.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Sign(lean) * 90f); // flop over
        onCroak?.Invoke();
        StartCoroutine(RespawnAfterDelay());
    }

    IEnumerator RespawnAfterDelay()
    {
        yield return new WaitForSeconds(respawnDelay);

        Vector3 pos = respawnPoint ? respawnPoint.position : startPos;
        Quaternion rot = respawnPoint ? respawnPoint.rotation : startRot;
        rb.position = pos;
        rb.rotation = rot;
        transform.SetPositionAndRotation(pos, rot);
        SetVelocity(Vector3.zero);

        speed = lean = leanVelocity = 0f;
        lastPedal = -1;
        for (int i = 0; i < 4; i++) { charge[i] = 0f; wasHeld[i] = false; }
        if (leanPivot) leanPivot.localRotation = Quaternion.identity;

        fallen = false;
        onRespawn?.Invoke();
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