using UnityEngine;
using UnityEngine.SceneManagement;

public class MainMenuController : MonoBehaviour
{
    [SerializeField] private string nextSceneName = "LevelSelect";

    [Header("Music")]
    [SerializeField] private PlayThenLoop menuMusic;

    private void Awake()
    {
        menuMusic?.Begin();
    }

    public void OnNewGamePressed()
    {
        GameProgressData.ClearAll();
        Debug.Log("[MainMenuController] New game started — save data cleared.");

        Screen.fullScreen = true;
        SceneManager.LoadScene(nextSceneName);
    }

    public void OnLoadGamePressed()
    {
        // Back into the level the boat is in, when the save knows it and it can be loaded.
        string boatScene = GameProgressData.GetBoatScene();
        string scene     = !string.IsNullOrEmpty(boatScene) && Application.CanStreamedLevelBeLoaded(boatScene)
            ? boatScene : nextSceneName;
        Debug.Log($"[MainMenuController] Loading existing save data — into '{scene}'.");

        Screen.fullScreen = true;
        SceneManager.LoadScene(scene);
    }
}