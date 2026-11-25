using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// makes every stage feel alive with things moving in it, different for each chapter:
// 1 Wildroot Thicket: falling leaves, fireflies and sun rays
// 2 Stone Hollow: drifting dust, a pebble falling now and then, low dust haze
// 3 Stormcrest Peaks: rain, sparks, and lightning that flashes the sky (with thunder)
// 4 Tidewater Ruins: rising bubbles, light rays through the water, mist
// 5 Emberfall Caldera: rising embers, falling ash, a glowing heat haze
// plus a dark vignette around the background so the middle of the field stands out.
// it's added by itself to every stage (anything with a StageManager), and uses the pictures in
// Assets/Resources/Fx/Amb* (made by the effect painter). nothing here touches the gameplay
public class StageAmbience : MonoBehaviour
{
    // just in front of the painted background (-10) and its decorations (-9), behind everything else
    private const int BackOrder = -8;
    // over the field but under the skill effects (34) and the HUD
    private const int FrontOrder = 28;
    // light rays go over the vignette (-7) so they stay bright
    private const int RayOrder = -6;

    private enum Motion { Fall, Rise, Wander, Streak, Ray, Fog }

    private sealed class Kind
    {
        public string fx;
        public int count;
        public int order = BackOrder;
        public Color color = Color.white;
        public Vector2 alpha = new Vector2(0.8f, 1f);
        public Vector2 size = new Vector2(0.3f, 0.5f);
        public Motion motion;
        public Vector2 speed = new Vector2(0.3f, 0.6f);
        public float sway;
        public float spin;
        public float flicker;
        public bool animate;
        public Vector2 life = new Vector2(3f, 6f);
        public Vector2 wait;
        public float angle;
        // where fog sits, from the bottom (0) to the top (1) of the screen
        public float band = 0.2f;
    }

    private sealed class Bit
    {
        public Kind kind;
        public Transform transform;
        public SpriteRenderer renderer;
        public Sprite[] frames;
        public Vector2 pos;
        public float speed, size, alpha, phase, age, life, wait, rotation, spin;
    }

    private readonly List<Bit> bits = new List<Bit>(96);
    private int chapter;
    private Camera view;
    private SpriteRenderer vignette;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Hook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        StageManager stage = FindAnyObjectByType<StageManager>();
        if (stage == null || FindAnyObjectByType<StageAmbience>() != null)
            return;
        GameObject root = new GameObject("StageAmbience");
        SceneManager.MoveGameObjectToScene(root, stage.gameObject.scene);
        root.AddComponent<StageAmbience>().chapter = ChapterData.ChapterOfStage(stage.stageNumber);
    }

    void Start()
    {
        view = Camera.main;
        foreach (Kind kind in KindsFor(chapter))
        {
            Sprite[] frames = FxArt.Frames(kind.fx);
            if (frames == null)
                continue;
            for (int i = 0; i < kind.count; i++)
                bits.Add(MakeBit(kind, frames, true));
        }
        MakeVignette();
        if (chapter == 2)
            StartCoroutine(Lightning());
    }

    // --- what each chapter has ---

    static IEnumerable<Kind> KindsFor(int chapter)
    {
        switch (chapter)
        {
            case 0: // Wildroot Thicket
                yield return new Kind { fx = "AmbRay", count = 3, order = RayOrder, motion = Motion.Ray, color = new Color(1f, 0.95f, 0.72f), alpha = new Vector2(0.28f, 0.42f), size = new Vector2(10f, 12f), angle = -18f };
                yield return new Kind { fx = "AmbLeaf", count = 9, motion = Motion.Fall, size = new Vector2(0.45f, 0.7f), speed = new Vector2(0.35f, 0.65f), sway = 0.7f, spin = 70f, alpha = new Vector2(0.85f, 1f) };
                yield return new Kind { fx = "AmbFirefly", count = 10, order = FrontOrder, motion = Motion.Wander, size = new Vector2(0.65f, 0.95f), speed = new Vector2(0.15f, 0.3f), flicker = 3f, animate = true, alpha = new Vector2(0.7f, 0.95f), life = new Vector2(4f, 8f) };
                break;
            case 1: // Stone Hollow
                yield return new Kind { fx = "AmbFog", count = 2, motion = Motion.Fog, color = new Color(0.88f, 0.72f, 0.5f), alpha = new Vector2(0.26f, 0.36f), size = new Vector2(9f, 11f), speed = new Vector2(0.08f, 0.16f), band = 0.18f };
                yield return new Kind { fx = "AmbPebble", count = 3, motion = Motion.Fall, size = new Vector2(0.2f, 0.32f), speed = new Vector2(1.4f, 2.2f), spin = 200f, wait = new Vector2(2f, 6f) };
                yield return new Kind { fx = "AmbMote", count = 16, order = FrontOrder, motion = Motion.Rise, color = new Color(0.95f, 0.82f, 0.6f), alpha = new Vector2(0.45f, 0.7f), size = new Vector2(0.22f, 0.38f), speed = new Vector2(0.08f, 0.18f), sway = 0.3f };
                break;
            case 2: // Stormcrest Peaks
                yield return new Kind { fx = "AmbSpark", count = 6, motion = Motion.Wander, size = new Vector2(0.55f, 0.8f), speed = new Vector2(0.05f, 0.12f), flicker = 14f, animate = true, life = new Vector2(0.5f, 1.3f), alpha = new Vector2(0.7f, 0.9f) };
                yield return new Kind { fx = "AmbMote", count = 10, order = FrontOrder, motion = Motion.Rise, color = new Color(0.85f, 0.55f, 1f), alpha = new Vector2(0.4f, 0.6f), size = new Vector2(0.22f, 0.36f), speed = new Vector2(0.1f, 0.2f), sway = 0.25f };
                yield return new Kind { fx = "AmbRain", count = 60, order = FrontOrder, motion = Motion.Streak, color = new Color(0.85f, 0.9f, 1f), alpha = new Vector2(0.32f, 0.55f), size = new Vector2(1.2f, 1.8f), speed = new Vector2(9f, 12f), angle = 12f };
                break;
            case 3: // Tidewater Ruins
                yield return new Kind { fx = "AmbRay", count = 3, order = RayOrder, motion = Motion.Ray, color = new Color(0.6f, 0.92f, 1f), alpha = new Vector2(0.24f, 0.38f), size = new Vector2(10f, 12f), angle = 10f };
                yield return new Kind { fx = "AmbFog", count = 2, motion = Motion.Fog, color = new Color(0.6f, 0.85f, 1f), alpha = new Vector2(0.26f, 0.36f), size = new Vector2(9f, 11f), speed = new Vector2(0.1f, 0.18f), band = 0.16f };
                yield return new Kind { fx = "AmbBubble", count = 14, motion = Motion.Rise, size = new Vector2(0.22f, 0.48f), speed = new Vector2(0.4f, 0.8f), sway = 0.35f, alpha = new Vector2(0.5f, 0.75f) };
                yield return new Kind { fx = "AmbMote", count = 8, order = FrontOrder, motion = Motion.Wander, color = new Color(0.6f, 0.95f, 1f), alpha = new Vector2(0.45f, 0.65f), size = new Vector2(0.25f, 0.4f), speed = new Vector2(0.1f, 0.2f), life = new Vector2(4f, 7f) };
                break;
            default: // Emberfall Caldera
                yield return new Kind { fx = "AmbFog", count = 2, motion = Motion.Fog, color = new Color(1f, 0.45f, 0.15f), alpha = new Vector2(0.28f, 0.38f), size = new Vector2(9f, 11f), speed = new Vector2(0.06f, 0.12f), band = 0.12f };
                yield return new Kind { fx = "AmbAsh", count = 12, motion = Motion.Fall, size = new Vector2(0.14f, 0.24f), speed = new Vector2(0.25f, 0.45f), sway = 0.5f, spin = 90f, alpha = new Vector2(0.55f, 0.8f) };
                yield return new Kind { fx = "AmbEmber", count = 22, order = FrontOrder, motion = Motion.Rise, size = new Vector2(0.32f, 0.55f), speed = new Vector2(0.6f, 1.3f), sway = 0.5f, flicker = 6f, animate = true, alpha = new Vector2(0.75f, 1f) };
                break;
        }
    }

    static Color VignetteColor(int chapter)
    {
        switch (chapter)
        {
            case 0: return new Color(0.04f, 0.14f, 0.04f, 0.62f);
            case 1: return new Color(0.16f, 0.08f, 0.02f, 0.66f);
            case 2: return new Color(0.1f, 0.02f, 0.16f, 0.7f);
            case 3: return new Color(0f, 0.05f, 0.16f, 0.66f);
            default: return new Color(0.16f, 0.03f, 0f, 0.66f);
        }
    }

    // --- the moving bits ---

    Bit MakeBit(Kind kind, Sprite[] frames, bool anywhere)
    {
        GameObject go = new GameObject("Amb_" + kind.fx);
        go.transform.SetParent(transform, false);
        SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
        renderer.sortingOrder = kind.order;
        Bit bit = new Bit { kind = kind, transform = go.transform, renderer = renderer, frames = frames };
        Respawn(bit, anywhere);
        return bit;
    }

    void Respawn(Bit bit, bool anywhere)
    {
        Kind kind = bit.kind;
        GetView(out Vector2 center, out Vector2 half);
        bit.size = Random.Range(kind.size.x, kind.size.y);
        bit.speed = Random.Range(kind.speed.x, kind.speed.y);
        bit.alpha = Random.Range(kind.alpha.x, kind.alpha.y);
        bit.phase = Random.value * 10f;
        bit.age = 0f;
        bit.life = Random.Range(kind.life.x, kind.life.y);
        bit.wait = anywhere ? 0f : Random.Range(kind.wait.x, kind.wait.y);
        bit.rotation = Random.value * 360f;
        bit.spin = kind.spin * (Random.value > 0.5f ? 1f : -1f) * Random.Range(0.6f, 1.2f);
        bit.renderer.sprite = bit.frames[Random.Range(0, bit.frames.Length)];

        float x = center.x + Random.Range(-half.x, half.x);
        float margin = bit.size;
        switch (kind.motion)
        {
            case Motion.Fall:
                bit.pos = new Vector2(x, anywhere ? center.y + Random.Range(-half.y, half.y) : center.y + half.y + margin);
                break;
            case Motion.Rise:
                bit.pos = new Vector2(x, anywhere ? center.y + Random.Range(-half.y, half.y) : center.y - half.y - margin);
                break;
            case Motion.Streak:
                bit.pos = new Vector2(x + half.x * 0.3f, anywhere ? center.y + Random.Range(-half.y, half.y) : center.y + half.y + margin);
                break;
            case Motion.Ray:
                // rays hang from the top edge, spread across the width
                bit.pos = new Vector2(center.x + Random.Range(-0.8f, 0.8f) * half.x, center.y + half.y + 0.5f);
                bit.rotation = kind.angle + Random.Range(-6f, 6f);
                bit.age = Random.value * 20f;
                break;
            case Motion.Fog:
                bit.pos = new Vector2(center.x + Random.Range(-half.x, half.x),
                    center.y - half.y + half.y * 2f * kind.band + Random.Range(-0.5f, 0.5f));
                break;
            default:
                bit.pos = new Vector2(x, center.y + Random.Range(-half.y * 0.85f, half.y * 0.85f));
                bit.age = anywhere ? Random.value * bit.life : 0f;
                break;
        }
        Place(bit, 0f);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f)
            return;
        GetView(out Vector2 center, out Vector2 half);

        for (int i = 0; i < bits.Count; i++)
        {
            Bit bit = bits[i];
            Kind kind = bit.kind;
            if (bit.wait > 0f)
            {
                bit.wait -= dt;
                bit.renderer.enabled = bit.wait <= 0f;
                continue;
            }
            bit.age += dt;
            float sway = Mathf.Sin(bit.age * 1.3f + bit.phase) * kind.sway;

            switch (kind.motion)
            {
                case Motion.Fall:
                    bit.pos += new Vector2(sway, -bit.speed) * dt;
                    if (bit.pos.y < center.y - half.y - bit.size)
                        Respawn(bit, false);
                    break;
                case Motion.Rise:
                    bit.pos += new Vector2(sway, bit.speed) * dt;
                    if (bit.pos.y > center.y + half.y + bit.size)
                        Respawn(bit, false);
                    break;
                case Motion.Streak:
                    {
                        float radians = kind.angle * Mathf.Deg2Rad;
                        bit.pos += new Vector2(-Mathf.Sin(radians), -Mathf.Cos(radians)) * bit.speed * dt;
                        if (bit.pos.y < center.y - half.y - bit.size)
                            Respawn(bit, false);
                    }
                    break;
                case Motion.Fog:
                    bit.pos.x += bit.speed * dt;
                    if (bit.pos.x - bit.size * 0.5f > center.x + half.x)
                        bit.pos.x = center.x - half.x - bit.size * 0.5f;
                    break;
                case Motion.Wander:
                    bit.pos += new Vector2(Mathf.Sin(bit.age * 0.7f + bit.phase), Mathf.Cos(bit.age * 0.5f + bit.phase * 1.3f)) * bit.speed * dt;
                    if (bit.age >= bit.life)
                        Respawn(bit, false);
                    break;
            }
            Place(bit, dt);
        }

        FitVignette();
    }

    void Place(Bit bit, float dt)
    {
        Kind kind = bit.kind;
        bit.rotation += bit.spin * dt;
        float alpha = bit.alpha;
        switch (kind.motion)
        {
            case Motion.Wander:
                alpha *= Mathf.Sin(Mathf.PI * Mathf.Clamp01(bit.age / Mathf.Max(0.01f, bit.life)));
                break;
            case Motion.Ray:
                alpha *= 0.6f + 0.4f * Mathf.Sin(bit.age * 0.6f + bit.phase);
                break;
            case Motion.Fog:
                alpha *= 0.8f + 0.2f * Mathf.Sin(bit.age * 0.4f + bit.phase);
                break;
        }
        if (kind.flicker > 0f)
        {
            float wave = Mathf.Sin(bit.age * kind.flicker + bit.phase);
            alpha *= 0.6f + 0.4f * Mathf.Abs(wave);
            if (kind.animate && bit.frames.Length > 1)
                bit.renderer.sprite = bit.frames[wave > 0f ? 0 : 1];
        }

        Sprite sprite = bit.renderer.sprite;
        Vector2 spriteSize = sprite != null ? (Vector2)sprite.bounds.size : Vector2.one;
        switch (kind.motion)
        {
            case Motion.Streak:
            case Motion.Ray:
                // tall pictures: the size is their length
                {
                    float scale = bit.size / Mathf.Max(0.01f, spriteSize.y);
                    bit.transform.localScale = new Vector3(scale * (kind.motion == Motion.Ray ? 1.6f : 1f), scale, 1f);
                    bit.transform.localRotation = Quaternion.Euler(0f, 0f, kind.motion == Motion.Ray
                        ? bit.rotation + Mathf.Sin(bit.age * 0.3f + bit.phase) * 3f : -kind.angle);
                    // a ray hangs from its top end
                    Vector2 offset = kind.motion == Motion.Ray ? (Vector2)(bit.transform.localRotation * Vector3.down) * bit.size * 0.5f : Vector2.zero;
                    bit.transform.position = new Vector3(bit.pos.x + offset.x, bit.pos.y + offset.y, 0f);
                }
                break;
            case Motion.Fog:
                {
                    float scale = bit.size / Mathf.Max(0.01f, spriteSize.x);
                    bit.transform.localScale = new Vector3(scale, scale * 1.2f, 1f);
                    bit.transform.position = new Vector3(bit.pos.x, bit.pos.y, 0f);
                }
                break;
            default:
                {
                    float scale = bit.size / Mathf.Max(0.01f, Mathf.Max(spriteSize.x, spriteSize.y));
                    bit.transform.localScale = Vector3.one * scale;
                    bit.transform.localRotation = Quaternion.Euler(0f, 0f, bit.rotation);
                    bit.transform.position = new Vector3(bit.pos.x, bit.pos.y, 0f);
                }
                break;
        }
        Color color = kind.color;
        color.a = alpha;
        bit.renderer.color = color;
    }

    void GetView(out Vector2 center, out Vector2 half)
    {
        if (view == null)
            view = Camera.main;
        if (view == null)
        {
            center = Vector2.zero;
            half = new Vector2(5f, 9f);
            return;
        }
        center = view.transform.position;
        half = new Vector2(view.orthographicSize * view.aspect, view.orthographicSize);
    }

    // --- the vignette and the storm's lightning ---

    void MakeVignette()
    {
        Sprite[] frames = FxArt.Frames("AmbVignette");
        if (frames == null)
            return;
        GameObject go = new GameObject("Amb_Vignette");
        go.transform.SetParent(transform, false);
        vignette = go.AddComponent<SpriteRenderer>();
        vignette.sprite = frames[0];
        vignette.sortingOrder = BackOrder + 1;
        vignette.color = VignetteColor(chapter);
        FitVignette();
    }

    void FitVignette()
    {
        if (vignette == null)
            return;
        GetView(out Vector2 center, out Vector2 half);
        Vector2 size = vignette.sprite.bounds.size;
        vignette.transform.position = new Vector3(center.x, center.y, 0f);
        vignette.transform.localScale = new Vector3(half.x * 2.05f / size.x, half.y * 2.05f / size.y, 1f);
    }

    IEnumerator Lightning()
    {
        Sprite[] strike = FxArt.Frames("LightningStrike");
        while (true)
        {
            yield return new WaitForSeconds(Random.Range(6f, 13f));
            GetView(out Vector2 center, out Vector2 half);

            // a bolt far away in the sky (behind the field), the screen flashes twice, then thunder
            if (strike != null && strike.Length > 1)
            {
                GameObject bolt = new GameObject("Amb_SkyBolt");
                bolt.transform.SetParent(transform, false);
                SpriteRenderer renderer = bolt.AddComponent<SpriteRenderer>();
                renderer.sprite = strike[1];
                renderer.sortingOrder = BackOrder;
                renderer.color = new Color(1f, 1f, 1f, 0.75f);
                float height = half.y * 1.1f;
                float scale = height / Mathf.Max(0.01f, renderer.sprite.bounds.size.y);
                bolt.transform.localScale = Vector3.one * scale;
                bolt.transform.position = new Vector3(center.x + Random.Range(-0.7f, 0.7f) * half.x, center.y + half.y - height * 0.45f, 0f);
                Destroy(bolt, 0.22f);
            }
            ScreenFlash.Show(new Color(0.92f, 0.88f, 1f, 1f), 0.32f, 0.18f);
            yield return new WaitForSeconds(0.12f);
            ScreenFlash.Show(new Color(0.92f, 0.88f, 1f, 1f), 0.2f, 0.25f);
            yield return new WaitForSeconds(Random.Range(0.15f, 0.5f));
            GameAudio.Play(Sfx.Thunder, 0.6f);
        }
    }
}
