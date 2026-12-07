using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Shows the frog's current speed, e.g. "Speed: 4.2 m/s".
/// Works for both legs: it measures whichever target is currently active
/// (walking frog's Torso, or the UnicycleFrog root), so it keeps working after the swap.
///
/// Setup: duplicate your timer text, move it under the timer, put this script on it,
/// and drag the frog's Torso and UnicycleFrog into "Targets".
/// </summary>
public class SpeedDisplay : MonoBehaviour
{
    [Tooltip("Objects to measure. The first one that is active in the scene is used.")]
    public Transform[] targets;

    [Header("Text (fill one)")]
    public TMP_Text tmpText;
    public Text legacyText;

    [Header("Format")]
    public string label = "Speed: ";
    public bool useKmh = false;
    [Tooltip("Ignore falling/jumping and only count forward movement.")]
    public bool horizontalOnly = true;
    [Tooltip("Higher = number reacts faster, lower = smoother.")]
    public float smoothing = 8f;

    public float CurrentSpeed { get; private set; } // metres per second

    Transform current;
    Vector3 lastPos;

    void Reset()
    {
        tmpText = GetComponent<TMP_Text>();
        legacyText = GetComponent<Text>();
    }

    void Update()
    {
        Transform t = ActiveTarget();
        if (t == null) { Show(0f); return; }

        // Target changed (e.g. swapped to the unicycle): start measuring fresh
        if (t != current)
        {
            current = t;
            lastPos = t.position;
            return;
        }

        float dt = Time.deltaTime;
        if (dt <= 0f) return; // paused: keep showing the last value

        Vector3 delta = t.position - lastPos;
        lastPos = t.position;
        if (horizontalOnly) delta.y = 0f;

        float measured = delta.magnitude / dt;
        CurrentSpeed = Mathf.Lerp(CurrentSpeed, measured, 1f - Mathf.Exp(-smoothing * dt));
        Show(CurrentSpeed);
    }

    Transform ActiveTarget()
    {
        if (targets == null) return null;
        foreach (var t in targets)
            if (t != null && t.gameObject.activeInHierarchy) return t;
        return null;
    }

    void Show(float metresPerSecond)
    {
        string s = useKmh
            ? $"{label}{metresPerSecond * 3.6f:0} km/h"
            : $"{label}{metresPerSecond:0.0} m/s";
        if (tmpText) tmpText.text = s;
        if (legacyText) legacyText.text = s;
    }
}
