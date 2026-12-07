using UnityEngine;
using TMPro;

public class CheckpointManager : MonoBehaviour
{
    public static CheckpointManager Instance { get; private set; }

    public int currentState = 0;
    public Transform start;
    public Transform checkpointPosition;
    public TextMeshProUGUI timerText;

    public float time = 0f;
    public float bestTime = Mathf.Infinity;
    public bool isFinished = false;

    [SerializeField] private GameObject frogPrefab;
    [SerializeField] private Transform playerTransform;

    private GameObject activeRider;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogError("Only one CheckpointManager can be active in a scene.", this);
            enabled = false;
            return;
        }

        Instance = this;
    }

    private void Start()
    {
        if (start == null)
        {
            Debug.LogError("CheckpointManager requires a start transform.", this);
            return;
        }
        if (frogPrefab == null)
        {
            Debug.LogError("CheckpointManager requires the walking frog prefab.", this);
            return;
        }

        checkpointPosition = start;
        if (playerTransform != null)
        {
            playerTransform.gameObject.SetActive(false);
            Destroy(playerTransform.gameObject);
        }

        SpawnWalkingFrog(start.position, GetUprightRotation(start));
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public void Update()
    {
        if (!isFinished)
        {
            UpdateTimer();
        }

        if (Input.GetKeyDown(KeyCode.R))
        {
            RespawnPlayer();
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
        if (checkpointPosition == null)
        {
            Debug.LogError("Cannot respawn because no checkpoint is set.", this);
            return;
        }

        Vector3 respawnPosition = GetCheckpointCenter(checkpointPosition);
        Quaternion respawnRotation = GetUprightRotation(checkpointPosition);
        if (activeRider == null)
        {
            SpawnWalkingFrog(respawnPosition, respawnRotation);
        }
        else if (activeRider.TryGetComponent(out UnicycleController unicycle))
        {
            unicycle.ResetAt(respawnPosition, respawnRotation);
        }
        else
        {
            SpawnWalkingFrog(respawnPosition, respawnRotation);
        }

        if (checkpointPosition == start)
            ResetTimer();
    }

    private Vector3 GetCheckpointCenter(Transform checkpoint)
    {
        if (checkpoint == start)
            return checkpoint.position;

        Collider checkpointCollider = checkpoint.GetComponent<Collider>();
        if (checkpointCollider == null)
            checkpointCollider = checkpoint.GetComponentInChildren<Collider>();

        return checkpointCollider != null
            ? checkpointCollider.bounds.center
            : checkpoint.position;
    }

    private Quaternion GetUprightRotation(Transform checkpoint)
    {
        Vector3 forward = Vector3.ProjectOnPlane(checkpoint.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.0001f)
            forward = Quaternion.Euler(0f, checkpoint.eulerAngles.y, 0f) * Vector3.forward;

        return Quaternion.LookRotation(forward.normalized, Vector3.up);
    }

    public void SetCheckpoint(Transform newCheckpoint)
    {
        if (newCheckpoint == null)
        {
            Debug.LogError("Cannot set a null checkpoint.", this);
            return;
        }

        checkpointPosition = newCheckpoint;
    }

    public bool IsActiveRider(Transform candidate)
    {
        return activeRider != null &&
               (candidate == activeRider.transform || candidate.IsChildOf(activeRider.transform));
    }

    public void SwitchRider(GameObject newRider, Transform spawnPoint)
    {
        if (spawnPoint == null)
        {
            Debug.LogError("Rider swaps require a spawn point.", this);
            return;
        }

        if (newRider == null)
        {
            SpawnWalkingFrog(spawnPoint.position, GetUprightRotation(spawnPoint));
            SetCheckpoint(spawnPoint);
            return;
        }

        if (activeRider != null && activeRider != newRider)
        {
            activeRider.SetActive(false);
            if (activeRider.TryGetComponent<FrogController>(out _))
                Destroy(activeRider);
        }

        Quaternion spawnRotation = GetUprightRotation(spawnPoint);
        newRider.transform.SetPositionAndRotation(spawnPoint.position, spawnRotation);
        activeRider = newRider;
        SetCheckpoint(spawnPoint);
        activeRider.SetActive(true);

        if (activeRider.TryGetComponent(out UnicycleController unicycle))
        {
            unicycle.SetCheckpointManager(this);
            unicycle.ResetAt(spawnPoint.position, spawnRotation);
        }

        UpdateCameraTarget();
    }

    private void SpawnWalkingFrog(Vector3 position, Quaternion rotation)
    {
        if (activeRider != null && activeRider.TryGetComponent(out UnicycleController _))
            activeRider.SetActive(false);
        else if (activeRider != null)
        {
            activeRider.SetActive(false);
            Destroy(activeRider);
        }

        activeRider = Instantiate(frogPrefab, position, rotation);
        playerTransform = activeRider.transform;
        UpdateCameraTarget();
    }

    private void UpdateCameraTarget()
    {
        ThirdPersonCameraController cameraController =
            FindFirstObjectByType<ThirdPersonCameraController>(FindObjectsInactive.Include);
        if (cameraController == null)
            return;

        Transform target = activeRider.transform;
        if (activeRider.TryGetComponent<FrogController>(out _) &&
            activeRider.transform.Find("Torso") is Transform torso)
        {
            target = torso;
        }

        cameraController.gameObject.SetActive(true);
        cameraController.SetTarget(target);
    }

    public void FinishLevel()
    {
        if (isFinished)
            return;

        bool wasOnBike =
            activeRider != null &&
            activeRider.TryGetComponent<UnicycleController>(out _);
        Vector3 finishPosition = activeRider != null
            ? activeRider.transform.position
            : Vector3.zero;
        Quaternion finishRotation = activeRider != null
            ? GetUprightRotation(activeRider.transform)
            : Quaternion.identity;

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

        if (wasOnBike)
            SpawnWalkingFrog(finishPosition, finishRotation);
    }
}