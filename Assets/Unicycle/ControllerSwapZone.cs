using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Transition zone (T1 / T2). When the active rider enters this trigger, it is switched
/// off and the next rider is switched on at the start point.
///   T1: From Rider = walking frog,  To Rider = unicycle frog
///   T2: From Rider = unicycle frog, To Rider = walking frog (with a start point further down the course)
/// Use "On Swap" to retarget the camera and swap which charge bar script is enabled.
/// </summary>
[RequireComponent(typeof(Collider))]
public class ControllerSwapZone : MonoBehaviour
{
    [Tooltip("Root object of the rider that enters this zone (gets turned off).")]
    public GameObject fromRider;
    [Tooltip("Root object of the rider to turn on (should start disabled in the scene).")]
    public GameObject toRider;
    [Tooltip("Where the new rider appears, facing along its blue arrow. Empty = this zone's position.")]
    public Transform startPoint;
    [Tooltip("Small delay before the swap, e.g. for a splash or puff effect.")]
    public float swapDelay = 0f;

    [Tooltip("Runs right after the swap. Retarget the camera, enable/disable UI scripts, play a sound.")]
    public UnityEvent onSwap;

    bool used;

    void Reset()
    {
        GetComponent<Collider>().isTrigger = true;
    }

    void OnTriggerEnter(Collider other)
    {
        if (used || fromRider == null || toRider == null) return;
        if (!fromRider.activeInHierarchy) return;
        // Any part of the rider (a leg, the body) counts
        if (!other.transform.IsChildOf(fromRider.transform)) return;

        used = true;
        if (swapDelay > 0f) Invoke(nameof(Swap), swapDelay);
        else Swap();
    }

    void Swap()
    {
        Transform p = startPoint ? startPoint : transform;

        fromRider.SetActive(false);
        toRider.transform.SetPositionAndRotation(p.position, p.rotation);
        toRider.SetActive(true);

        // Clear any leftover motion on every rigidbody in the new rider (handles the jointed frog too)
        foreach (var rb in toRider.GetComponentsInChildren<Rigidbody>())
        {
#if UNITY_6000_0_OR_NEWER
            rb.linearVelocity = Vector3.zero;
#else
            rb.velocity = Vector3.zero;
#endif
            rb.angularVelocity = Vector3.zero;
        }

        onSwap?.Invoke();
    }

    /// <summary>Call this (e.g. from a restart button) to let the zone trigger again.</summary>
    public void ResetZone() => used = false;
}
