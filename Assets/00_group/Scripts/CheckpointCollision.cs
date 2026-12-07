using UnityEngine;

public class CheckPointCollision : MonoBehaviour
{
    public CheckpointManager checkpointManager;
    public bool isFinishLine = false;

    private void OnTriggerEnter(Collider other)
    {
        CheckpointManager manager = checkpointManager != null
            ? checkpointManager
            : CheckpointManager.Instance;
        if (manager == null)
        {
            Debug.LogError("A CheckpointManager is required for frog checkpoints.", this);
            return;
        }

        if (!manager.IsActiveRider(other.transform))
            return;

        if (isFinishLine)
            manager.FinishLevel();
        else
            manager.SetCheckpoint(transform);
    }
}