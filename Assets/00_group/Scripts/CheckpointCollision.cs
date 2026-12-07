using UnityEngine;

public class CheckPointCollision : MonoBehaviour
{
    public CheckpointManager checkpointManager;
    public bool isFinishLine = false;
    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            if (isFinishLine)
            {
                checkpointManager.FinishLevel();
            }
            else
            {
                checkpointManager.checkpointPosition = transform;
            }
        }
        Debug.Log("Checkpoint reached: " + transform.name);
    }
}