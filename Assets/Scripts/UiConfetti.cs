using UnityEngine;
using UnityEngine.UI;

// a burst of colorful confetti over the screen when you clear a stage (ResultStars starts it).
// UI pieces in unscaled time, because the stage is frozen behind the result card
public class UiConfetti : MonoBehaviour
{
    private const int PieceCount = 70;
    private const float Seconds = 3.4f;

    private static readonly Color32[] Colors =
    {
        new Color32(255, 196, 64, 255), new Color32(120, 210, 90, 255), new Color32(90, 180, 255, 255),
        new Color32(255, 110, 90, 255), new Color32(200, 120, 255, 255), new Color32(255, 240, 200, 255)
    };

    private RectTransform[] pieces;
    private Image[] images;
    private Vector2[] velocities;
    private float[] spins;
    private float[] flips;
    private float age;

    // over everything on this canvas (the card included), never in the way of a tap
    public static void Burst(Canvas canvas)
    {
        if (canvas == null)
            return;
        Canvas root = canvas.rootCanvas;
        GameObject go = new GameObject("Confetti", typeof(RectTransform));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(root.transform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        rect.SetAsLastSibling();
        go.AddComponent<UiConfetti>().Build(rect);
    }

    void Build(RectTransform rect)
    {
        pieces = new RectTransform[PieceCount];
        images = new Image[PieceCount];
        velocities = new Vector2[PieceCount];
        spins = new float[PieceCount];
        flips = new float[PieceCount];
        Vector2 size = rect.rect.size;
        for (int i = 0; i < PieceCount; i++)
        {
            GameObject go = new GameObject("Piece", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(rect, false);
            Image image = go.GetComponent<Image>();
            image.raycastTarget = false;
            image.color = Colors[i % Colors.Length];
            images[i] = image;
            RectTransform piece = image.rectTransform;
            piece.sizeDelta = new Vector2(Random.Range(14f, 24f), Random.Range(24f, 38f));
            // two bursts from the bottom corners, shooting up and inward
            bool left = i % 2 == 0;
            piece.anchoredPosition = new Vector2((left ? -0.5f : 0.5f) * size.x, -0.45f * size.y);
            velocities[i] = new Vector2((left ? 1f : -1f) * Random.Range(250f, 700f), Random.Range(1300f, 2100f));
            spins[i] = Random.Range(-540f, 540f);
            flips[i] = Random.Range(4f, 10f);
            pieces[i] = piece;
        }
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        age += dt;
        if (age >= Seconds)
        {
            Destroy(gameObject);
            return;
        }
        float fade = Mathf.Clamp01((Seconds - age) / 0.8f);
        for (int i = 0; i < pieces.Length; i++)
        {
            // gravity, air drag and a little flutter
            velocities[i].y -= 2200f * dt;
            velocities[i] *= 1f - 1.6f * dt;
            velocities[i].y = Mathf.Max(velocities[i].y, -260f);
            Vector2 position = pieces[i].anchoredPosition + velocities[i] * dt;
            position.x += Mathf.Sin(age * 5f + i) * 40f * dt;
            pieces[i].anchoredPosition = position;
            pieces[i].localRotation = Quaternion.Euler(0f, 0f, spins[i] * age);
            pieces[i].localScale = new Vector3(Mathf.Cos(age * flips[i] + i), 1f, 1f);
            Color color = images[i].color;
            color.a = fade;
            images[i].color = color;
        }
    }
}
