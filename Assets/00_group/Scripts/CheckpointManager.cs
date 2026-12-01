using UnityEngine;
using TMPro;

public class CheckpointManager : MonoBehaviour
{
    public int currentState = 0;
    public Transform start;
    public Transform checkpointPosition;
    public TextMeshProUGUI timerText;

    public float time = 0f;
    public float bestTime = Mathf.Infinity;
    public bool isFinished = false;

    [SerializeField] private Transform playerTransform;

    public void Start()
    {
        checkpointPosition = start;
    }

    public void Update()
    {
        if (!isFinished)
        {
            UpdateTimer();
        }
    }
    public void UpdateTimer()
    {
        time += Time.deltaTime;
        timerText.text = "Time: " + time.ToString("F2") + "s";
    }

    public void ResetTimer()
    {
        time = 0f;
        timerText.text = "Time: 0.00s";
    }

    public void RespawnPlayer()
    {
        if (checkpointPosition == start)
        {
            ResetTimer();
        }
        playerTransform.position = checkpointPosition.position;
        playerTransform.rotation = checkpointPosition.rotation;
    }

    public void FinishLevel()
    {
        isFinished = true;
        if (time < bestTime)
        {
            bestTime = time;
            timerText.text = "New Best Time: " + bestTime.ToString("F2") + "s";
        }
        else
        {
            timerText.text = "Level Finished! Time: " + time.ToString("F2") + "s";
        }
        checkpointPosition = start;
    }
}