using System.Collections;
using UnityEngine;

/// <summary>
/// Optional: implement this on your frog's movement script so it can pause
/// its own input/velocity code while the log has it, and apply the launch
/// velocity itself (needed if you use a CharacterController).
/// </summary>
public interface ILogObstacleReceiver
{
    void OnGrabbedByLog();
    void OnThrownByLog(Vector3 launchVelocity);
}

/// <summary>
/// Floating log obstacle. When the player touches it, the player sticks to the log,
/// the log rolls around its long (horizontal) axis carrying the player with it,
/// and then the player is flung back toward the side it came from.
/// </summary>
[RequireComponent(typeof(Collider))]
public class LogObstacle : MonoBehaviour
{
    [Header("Detection")]
    [SerializeField] private string playerTag = "Player";

    [Header("Spin")]
    [Tooltip("The log's long axis in LOCAL space. A default Unity Cylinder rotated to lie on its side uses (0, 1, 0).")]
    [SerializeField] private Vector3 localSpinAxis = Vector3.up;
    [Tooltip("Total degrees the log rolls. 360 brings the player back to where they grabbed on.")]
    [SerializeField] private float spinAngle = 360f;
    [SerializeField] private float spinDuration = 0.8f;
    [SerializeField] private AnimationCurve spinCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [Tooltip("Short pause after grabbing, before the roll starts.")]
    [SerializeField] private float grabPause = 0.1f;

    [Header("Throw")]
    [SerializeField] private float throwSpeed = 12f;
    [SerializeField] private float upwardSpeed = 5f;
    [Tooltip("How long player and log ignore each other after the throw, so the player doesn't get grabbed again instantly.")]
    [SerializeField] private float ignoreCollisionTime = 0.5f;
    [SerializeField] private float cooldown = 1f;

    private bool busy;
    private Collider[] logColliders;

    private void Awake()
    {
        logColliders = GetComponentsInChildren<Collider>();
    }

    // Solid collider + Rigidbody player
    private void OnCollisionEnter(Collision collision) => TryGrab(collision.collider);

    // Trigger collider (use this for CharacterController players)
    private void OnTriggerEnter(Collider other) => TryGrab(other);

    private void TryGrab(Collider other)
    {
        if (busy) return;

        // Ragdoll players (like the frog): any limb that touches the log grabs the
        // whole rig, and the receiver handles freezing/launching its own bodies.
        var receiver = other.GetComponentInParent<ILogObstacleReceiver>();
        Transform player;
        Rigidbody rb = null;

        if (receiver != null)
        {
            player = ((Component)receiver).transform;
        }
        else
        {
            rb = other.attachedRigidbody;
            player = rb != null ? rb.transform : other.transform.root;
            if (!player.CompareTag(playerTag)) return;
        }

        StartCoroutine(GrabSpinThrow(player, rb, receiver, other.bounds.center));
    }

    private IEnumerator GrabSpinThrow(Transform player, Rigidbody rb,
        ILogObstacleReceiver receiver, Vector3 contactPoint)
    {
        busy = true;

        Vector3 axisWorld = transform.TransformDirection(localSpinAxis).normalized;

        // Direction pointing back to where the player came from:
        // from the log toward the part that touched it, ignoring the log's length and height.
        Vector3 back = contactPoint - transform.position;
        back -= Vector3.Project(back, axisWorld);
        back.y = 0f;
        if (back.sqrMagnitude < 0.0001f && rb != null)
        {
            back = -rb.linearVelocity;
            back.y = 0f;
        }
        if (back.sqrMagnitude < 0.0001f) back = -player.forward;
        back.Normalize();

        // Stop player physics/control while attached
        receiver?.OnGrabbedByLog();

        var cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;

        bool wasKinematic = false;
        if (rb != null)
        {
            wasKinematic = rb.isKinematic;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;
        }

        Collider[] playerColliders = player.GetComponentsInChildren<Collider>();
        SetIgnore(playerColliders, true);

        // Remember where the player sits relative to the log (no parenting,
        // so a scaled log mesh can't stretch the frog)
        Quaternion startLogRot = transform.rotation;
        Quaternion startPlayerRot = player.rotation;
        Vector3 localOffset = Quaternion.Inverse(startLogRot) * (player.position - transform.position);
        Quaternion localRot = Quaternion.Inverse(startLogRot) * player.rotation;

        if (grabPause > 0f) yield return new WaitForSeconds(grabPause);

        // Roll the log, carrying the player around with it
        float t = 0f;
        while (t < spinDuration)
        {
            t += Time.deltaTime;
            float k = spinCurve.Evaluate(Mathf.Clamp01(t / spinDuration));
            Quaternion rot = Quaternion.AngleAxis(spinAngle * k, axisWorld) * startLogRot;

            transform.rotation = rot;
            player.position = transform.position + rot * localOffset;
            player.rotation = rot * localRot;
            yield return null;
        }

        // Release: upright the player and fling it backwards
        Quaternion endRot = Quaternion.AngleAxis(spinAngle, axisWorld) * startLogRot;
        transform.rotation = endRot;
        player.position = transform.position + endRot * localOffset;
        player.rotation = startPlayerRot;

        Vector3 launch = back * throwSpeed + Vector3.up * upwardSpeed;

        if (rb != null)
        {
            rb.isKinematic = wasKinematic;
            if (!rb.isKinematic) rb.linearVelocity = launch;
        }
        if (cc != null) cc.enabled = true;

        receiver?.OnThrownByLog(launch);

        yield return new WaitForSeconds(ignoreCollisionTime);
        SetIgnore(playerColliders, false);

        yield return new WaitForSeconds(Mathf.Max(0f, cooldown - ignoreCollisionTime));
        busy = false;
    }

    private void SetIgnore(Collider[] playerColliders, bool ignore)
    {
        foreach (var pc in playerColliders)
        {
            if (pc == null) continue;
            foreach (var lc in logColliders)
            {
                if (lc != null && !lc.isTrigger) Physics.IgnoreCollision(pc, lc, ignore);
            }
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Vector3 axis = transform.TransformDirection(localSpinAxis).normalized;
        Gizmos.DrawLine(transform.position - axis * 2f, transform.position + axis * 2f);
    }
}
