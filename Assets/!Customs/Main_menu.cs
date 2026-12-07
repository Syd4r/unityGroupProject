using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class Main_menu : MonoBehaviour
{
    public Texture2D frog;
    public Vector2 hotspot = Vector2.zero;
    public GameObject instnext;
    public GameObject instprev;
    public GameObject[] instpages;
    public GameObject howtopanel;
    public int pagenum = 0;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        Cursor.SetCursor(frog, hotspot, CursorMode.Auto);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        instpages = GameObject.FindGameObjectsWithTag("inst");
        Array.Sort(instpages, (a, b) => string.Compare(a.name, b.name, StringComparison.Ordinal));
        foreach(GameObject page in instpages)
        {
            if (page.name != "Instpage00")
            {
                page.SetActive(false);
            }            
        }
        howtopanel.SetActive(false);
    }

    // Update is called once per frame
    void Update()
    {
        
    }
    public void nextPage()
    {
        if (pagenum == 0)
        {
            instprev.SetActive(true);
        }
        instpages[pagenum].SetActive(false);
        pagenum++;
        instpages[pagenum].SetActive(true);
        
        if (pagenum == 14)
        {
            instnext.SetActive(false);
        }
    }
    public void prevPage()
    {
        if (pagenum == 14)
        {
            instnext.SetActive(false);
        }
        instpages[pagenum].SetActive(false);
        pagenum--;
        instpages[pagenum].SetActive(true);
        if (pagenum == 0)
        {
            instprev.SetActive(false);
        }
        else if (pagenum == 13)
        {
            instnext.SetActive(true);
        }
    }
    public void resetPages()
    {
        if (pagenum != 0)
        {
            instpages[pagenum].SetActive(false);
            instpages[0].SetActive(true);
            pagenum = 0;
            instprev.SetActive(false);
            instnext.SetActive(true);
        }
    }
    public void startGame()
    {
        Cursor.SetCursor(null, hotspot, CursorMode.Auto);
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        SceneManager.LoadScene("SampleScene");
    }
    public void quitGame()
    {
        #if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
        #else
            Application.Quit();
        #endif
    }
}
