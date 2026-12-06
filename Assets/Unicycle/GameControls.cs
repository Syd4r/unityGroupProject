using UnityEngine;
using UnityEngine.Events;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// One place for the game-wide on/off switches (GitHub issues #10, #11, #12):
///   PauseGame / ResumeGame / TogglePause
///   EnableFrogMovement / DisableFrogMovement
///   EnableCameraMovement / DisableCameraMovement
///
/// Put this on "scriptManager". Drag the scripts that move the frog (the QWOP frog
/// controller AND UnicycleController) into "Frog Movement Scripts", and the camera
/// follow/look script(s) into "Camera Movement Scripts".
///
/// From code:    GameControls.Instance.PauseGame();
/// From a UI Button's OnClick: drag in scriptManager, pick GameControls > ResumeGame.
/// Use "On Paused" / "On Resumed" to show and hide the pause menu panel.
/// </summary>
public class GameControls : MonoBehaviour
{
    public static GameControls Instance { get; private set; }

    [Header("What to switch off")]
    [Tooltip("Every script that moves the frog: the walking frog controller and UnicycleController.")]
    public Behaviour[] frogMovementScripts;
    [Tooltip("Camera follow / mouse-look scripts.")]
    public Behaviour[] cameraMovementScripts;

    [Header("Pause")]
    [Tooltip("Press this key to pause / resume. Set to None to only pause from buttons.")]
#if ENABLE_INPUT_SYSTEM
    public Key pauseKey = Key.Escape;
#else
    public KeyCode pauseKey = KeyCode.Escape;
#endif
    [Tooltip("Show and unlock the mouse cursor while paused (for clicking menu buttons).")]
    public bool showCursorWhenPaused = true;
    [Tooltip("Pause all game audio while paused.")]
    public bool pauseAudio = true;

    [Header("Events (hook up the pause menu here)")]
    public UnityEvent onPaused;
    public UnityEvent onResumed;

    public bool IsPaused { get; private set; }
    public bool FrogMovementEnabled { get; private set; } = true;
    public bool CameraMovementEnabled { get; private set; } = true;

    CursorLockMode savedLockMode;
    bool savedCursorVisible;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("Two GameControls in the scene. Only keep the one on scriptManager.", this);
            Destroy(this);
            return;
        }
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
            Time.timeScale = 1f;   // never leave the game frozen when changing scenes
            AudioListener.pause = false;
        }
    }

    void Update()
    {
#if ENABLE_INPUT_SYSTEM
        if (pauseKey != Key.None && Keyboard.current != null && Keyboard.current[pauseKey].wasPressedThisFrame)
            TogglePause();
#else
        if (pauseKey != KeyCode.None && Input.GetKeyDown(pauseKey))
            TogglePause();
#endif
    }

    // ---------------- Pause (#10) ----------------

    public void PauseGame()
    {
        if (IsPaused) return;
        IsPaused = true;

        Time.timeScale = 0f;
        if (pauseAudio) AudioListener.pause = true;
        SetEnabled(frogMovementScripts, false);   // stops key presses doing anything while paused
        SetEnabled(cameraMovementScripts, false);

        if (showCursorWhenPaused)
        {
            savedLockMode = Cursor.lockState;
            savedCursorVisible = Cursor.visible;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        onPaused?.Invoke();
    }

    public void ResumeGame()
    {
        if (!IsPaused) return;
        IsPaused = false;

        Time.timeScale = 1f;
        AudioListener.pause = false;
        // Only turn back on what wasn't separately switched off
        SetEnabled(frogMovementScripts, FrogMovementEnabled);
        SetEnabled(cameraMovementScripts, CameraMovementEnabled);

        if (showCursorWhenPaused)
        {
            Cursor.lockState = savedLockMode;
            Cursor.visible = savedCursorVisible;
        }

        onResumed?.Invoke();
    }

    public void TogglePause()
    {
        if (IsPaused) ResumeGame();
        else PauseGame();
    }

    // ---------------- Frog movement (#11) ----------------

    public void EnableFrogMovement()
    {
        FrogMovementEnabled = true;
        if (!IsPaused) SetEnabled(frogMovementScripts, true);
    }

    public void DisableFrogMovement()
    {
        FrogMovementEnabled = false;
        SetEnabled(frogMovementScripts, false);
    }

    // ---------------- Camera movement (#12) ----------------

    public void EnableCameraMovement()
    {
        CameraMovementEnabled = true;
        if (!IsPaused) SetEnabled(cameraMovementScripts, true);
    }

    public void DisableCameraMovement()
    {
        CameraMovementEnabled = false;
        SetEnabled(cameraMovementScripts, false);
    }

    // ---------------- Helpers ----------------

    static void SetEnabled(Behaviour[] scripts, bool on)
    {
        if (scripts == null) return;
        foreach (var s in scripts)
            if (s != null) s.enabled = on;
    }
}
