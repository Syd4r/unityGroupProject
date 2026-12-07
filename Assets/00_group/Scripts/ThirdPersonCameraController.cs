using UnityEngine;

public class ThirdPersonCameraController : MonoBehaviour
{
    [SerializeField] private Transform target;
    [SerializeField] private float distance = 6.5f;
    [SerializeField] private float targetHeight = 0.35f;
    [SerializeField] private float mouseSensitivity = 3f;
    [SerializeField] private float startingPitch = 18f;
    [SerializeField] private float minPitch = -15f;
    [SerializeField] private float maxPitch = 65f;
    [SerializeField] private float followSmoothTime = 0.1f;

    private float yaw;
    private float pitch;
    private Vector3 positionVelocity;

    private void Awake()
    {
        yaw = transform.eulerAngles.y;
        pitch = Mathf.Clamp(startingPitch, minPitch, maxPitch);
    }

    public void SetTarget(Transform newTarget)
    {
        if (newTarget == null)
        {
            Debug.LogError("ThirdPersonCameraController cannot follow a null target.", this);
            return;
        }

        target = newTarget;
        positionVelocity = Vector3.zero;
    }

    private void Update()
    {
        if (!Input.GetMouseButton(0))
            return;

        yaw += Input.GetAxis("Mouse X") * mouseSensitivity;
        pitch -= Input.GetAxis("Mouse Y") * mouseSensitivity;
        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
    }

    private void LateUpdate()
    {
        if (target == null)
        {
            Debug.LogError("ThirdPersonCameraController requires a target transform.", this);
            enabled = false;
            return;
        }

        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 focusPoint = target.position + Vector3.up * targetHeight;
        Vector3 desiredPosition = focusPoint - rotation * Vector3.forward * distance;

        transform.rotation = rotation;
        transform.position = Vector3.SmoothDamp(
            transform.position,
            desiredPosition,
            ref positionVelocity,
            followSmoothTime);
    }

}
