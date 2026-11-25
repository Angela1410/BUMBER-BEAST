using UnityEngine;
using UnityEngine.UI;

// little glowing motes and fireflies that float up over the World Map's background (behind the
// cards), so the map never looks frozen. UI images in unscaled time, made by GameHubController
public class UiAmbience : MonoBehaviour
{
    private const int MoteCount = 16;
    private const int FireflyCount = 5;

    private RectTransform area;
    private Image[] images;
    private Vector2[] positions;
    private float[] speeds;
    private float[] phases;
    private float[] sizes;
    private float[] alphas;
    private bool[] fireflies;
    private Sprite[] fireflyFrames;

    public static UiAmbience Attach(RectTransform parent)
    {
        Sprite[] mote = FxArt.Frames("AmbMote");
        if (parent == null || mote == null)
            return null;
        GameObject go = new GameObject("Ambience", typeof(RectTransform));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        UiAmbience ambience = go.AddComponent<UiAmbience>();
        ambience.Build(rect, mote[0], FxArt.Frames("AmbFirefly"));
        return ambience;
    }

    void Build(RectTransform rect, Sprite mote, Sprite[] firefly)
    {
        area = rect;
        fireflyFrames = firefly;
        int count = MoteCount + (firefly != null ? FireflyCount : 0);
        images = new Image[count];
        positions = new Vector2[count];
        speeds = new float[count];
        phases = new float[count];
        sizes = new float[count];
        alphas = new float[count];
        fireflies = new bool[count];
        for (int i = 0; i < count; i++)
        {
            fireflies[i] = i >= MoteCount;
            GameObject go = new GameObject(fireflies[i] ? "Firefly" : "Mote", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(rect, false);
            Image image = go.GetComponent<Image>();
            image.sprite = fireflies[i] ? firefly[0] : mote;
            image.raycastTarget = false;
            images[i] = image;
            Respawn(i, true);
        }
    }

    void Respawn(int i, bool anywhere)
    {
        Vector2 size = area.rect.size;
        positions[i] = new Vector2(Random.Range(-0.5f, 0.5f) * size.x,
            anywhere ? Random.Range(-0.5f, 0.5f) * size.y : -0.5f * size.y - 40f);
        speeds[i] = fireflies[i] ? Random.Range(10f, 22f) : Random.Range(18f, 42f);
        phases[i] = Random.value * 10f;
        sizes[i] = fireflies[i] ? Random.Range(46f, 70f) : Random.Range(18f, 40f);
        alphas[i] = fireflies[i] ? Random.Range(0.6f, 0.9f) : Random.Range(0.25f, 0.5f);
        images[i].rectTransform.sizeDelta = new Vector2(sizes[i], sizes[i]);
        images[i].color = fireflies[i] ? Color.white : new Color(1f, 0.93f, 0.72f, 0f);
    }

    void Update()
    {
        if (area == null)
            return;
        float dt = Time.unscaledDeltaTime;
        float time = Time.unscaledTime;
        float top = area.rect.height * 0.5f + 40f;
        for (int i = 0; i < images.Length; i++)
        {
            positions[i] += new Vector2(Mathf.Sin(time * 0.8f + phases[i]) * 14f, speeds[i]) * dt;
            if (positions[i].y > top)
                Respawn(i, false);
            images[i].rectTransform.anchoredPosition = positions[i];
            float wave = Mathf.Sin(time * (fireflies[i] ? 3f : 1.2f) + phases[i]);
            Color color = images[i].color;
            color.a = alphas[i] * (0.55f + 0.45f * Mathf.Abs(wave));
            images[i].color = color;
            if (fireflies[i] && fireflyFrames != null && fireflyFrames.Length > 1)
                images[i].sprite = fireflyFrames[wave > 0f ? 0 : 1];
        }
    }
}
