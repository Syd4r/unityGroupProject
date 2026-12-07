using UnityEngine;

/// <summary>
/// Put on an object with a trigger collider (e.g. an invisible box across the track).
/// When the unicycle frog rides through it, this becomes its respawn point.
/// The object's forward (blue arrow) is the direction the frog faces after respawning.
/// </summary>
[RequireComponent(typeof(Collider))]
public class Checkpoint : MonoBehaviour
{
    void Reset()
    {
        GetComponent<Collider>().isTrigger = true;
    }

    void OnTriggerEnter(Collider other)
    {
        var unicycle = other.GetComponentInParent<UnicycleController>();
        if (unicycle != null)
            unicycle.RegisterCheckpoint(transform);
    }
}
