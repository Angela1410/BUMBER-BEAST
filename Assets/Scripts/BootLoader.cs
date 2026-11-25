using UnityEngine;

// the first scene of the game (Assets/Scenes/Boot.unity). right after the splash screen it shows the
// cover art with a loading bar while the World Map loads, so tapping the app icon never leaves the
// player looking at a black screen
public class BootLoader : MonoBehaviour
{
    void Start()
    {
        if (!LoadingScreen.LoadFromBoot(LoadingScreen.HubScene))
            Debug.LogError("The Boot scene could not load the World Map (" + LoadingScreen.HubScene + ").");
    }
}
