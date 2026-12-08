// Goes back to the main menu the way the phone's Back To Menu ends (PhoneMenu.qan in build 27195833):
// SceneManager.LoadScene with the main menu's scene, "MainMenu".
using System.Text;
using UnityEngine.SceneManagement;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        SceneManager.LoadScene("MainMenu");
        o.AppendLine("loading MainMenu");
    }
}
