using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Transition zone (T1 / T2). When the active rider enters this trigger, it is switched
/// off and the next rider is switched on at the start point.
///   T1: walking frog to unicycle frog
///   T2: unicycle frog to walking frog (leave To Rider empty to spawn a fresh frog)
/// Use "On Swap" to retarget the camera and swap which charge bar script is enabled.
/// </summary>
[RequireComponent(typeof(Collider))]
public class ControllerSwapZone : MonoBehaviour
{
    [Tooltip("Rider to activate. Leave empty to spawn a fresh walking frog.")]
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
        if (used) return;
        CheckpointManager manager = CheckpointManager.Instance;
        if (manager == null)
        {
            Debug.LogError("ControllerSwapZone requires a CheckpointManager.", this);
            return;
        }
        if (!manager.IsActiveRider(other.transform)) return;

        used = true;
        if (swapDelay > 0f) Invoke(nameof(Swap), swapDelay);
        else Swap();
    }

    void Swap()
    {
        Transform p = startPoint ? startPoint : transform;
        CheckpointManager.Instance.SwitchRider(toRider, p);

        onSwap?.Invoke();
    }

    /// <summary>Call this (e.g. from a restart button) to let the zone trigger again.</summary>
    public void ResetZone() => used = false;
}
