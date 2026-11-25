using UnityEngine;

// a quick colored flash over the whole field: skills, lightning in the storm chapter, boss roars.
// it sits above the stage and the Beasts but under the HUD, and fades out by itself
public class ScreenFlash : MonoBehaviour
{
    private const int SortingOrder = 29;
    private static Sprite white;

    private SpriteRenderer sr;
    private Color color;
    private float peak;
    private float seconds;
    private float age;

    public static void Show(Color color, float alpha, float seconds)
    {
        if (alpha <= 0f || seconds <= 0f || Camera.main == null)
            return;
        GameObject flash = new GameObject("ScreenFlash");
        ScreenFlash fx = flash.AddComponent<ScreenFlash>();
        fx.sr = flash.AddComponent<SpriteRenderer>();
        fx.sr.sprite = WhiteSprite();
        fx.sr.sortingOrder = SortingOrder;
        fx.color = color;
        fx.peak = Mathf.Clamp01(alpha);
        fx.seconds = seconds;
        fx.Follow();
        fx.Apply();
    }

    static Sprite WhiteSprite()
    {
        if (white == null)
            white = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
        return white;
    }

    void LateUpdate()
    {
        age += Time.unscaledDeltaTime;
        if (age >= seconds)
        {
            Destroy(gameObject);
            return;
        }
        Follow();
        Apply();
    }

    // covers what the camera sees, wherever it is (screen shake moves it)
    void Follow()
    {
        Camera camera = Camera.main;
        if (camera == null)
            return;
        Vector3 position = camera.transform.position;
        transform.position = new Vector3(position.x, position.y, 0f);
        float height = camera.orthographicSize * 2f + 1f;
        transform.localScale = new Vector3(height * camera.aspect + 1f, height, 1f);
    }

    void Apply()
    {
        // up fast, down slower
        float t = Mathf.Clamp01(age / seconds);
        float shape = t < 0.12f ? t / 0.12f : 1f - (t - 0.12f) / 0.88f;
        Color c = color;
        c.a = peak * shape * shape;
        sr.color = c;
    }
}
