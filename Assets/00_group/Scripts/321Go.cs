using System.Collections;
using UnityEngine;
using TMPro;

public class StartCountdown : MonoBehaviour
{
    public GameControls gamecont;
    public TextMeshProUGUI countdownText;
    public float stepDuration = 1f;
    public GameObject pausepanel;

    private void Start()
    {
        StartCoroutine(RunCountdown());
        gamecont.PauseGame();
        pausepanel.SetActive(false);
    }

    private IEnumerator RunCountdown()
    {
        countdownText.gameObject.SetActive(true);

        string[] steps = { "3", "2", "1", "GO!" };
        foreach (string step in steps)
        {
            countdownText.text = step;
            yield return new WaitForSecondsRealtime(stepDuration);
        }

        countdownText.gameObject.SetActive(false);
        gamecont.ResumeGame();
    }
}
