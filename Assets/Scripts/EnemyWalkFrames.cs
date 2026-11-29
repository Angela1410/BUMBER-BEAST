using System.Collections.Generic;
using UnityEngine;

// plays a normal enemy's walking frames while it walks (legs stepping, slimes hopping, imps and
// wisps floating). the frames are in Assets/Resources/EnemyFrames/<sprite name>/<sprite name>_NN.png,
// one folder for each enemy picture, so a cracked "damaged" picture has its own walk too.
// each frame is the picture with empty space around it (PadPart on every side), so this makes the
// sprites with the same size on screen and the same pivot as the picture they came from.
// an enemy with no frames folder just keeps its picture. EnemyLife adds this to every enemy, bosses
// too (Thornmaw_0, Boss_Terrathorn, Boss_Voltrex, Boss_Maelith, Boss_Pyrax have frames)
public class EnemyWalkFrames : MonoBehaviour
{
    // keep this the same as PAD in the frame maker (scratchpad v16/walk/walk.js)
    private const float PadPart = 0.12f;
    private const float FramesPerSecond = 9f;

    private static readonly Dictionary<Sprite, Sprite[]> Cache = new Dictionary<Sprite, Sprite[]>();

    private Enemy enemy;
    private SpriteRenderer body;
    private Sprite picture;
    private Sprite[] frames;
    private Sprite shownFrame;
    private Vector3 lastPosition;
    private float clock;
    private float smoothSpeed;
    private bool calmedHitFeedback;

    public static void Attach(Enemy target)
    {
        if (target != null && target.GetComponent<EnemyWalkFrames>() == null)
            target.gameObject.AddComponent<EnemyWalkFrames>();
    }

    // true if "shown" is one of the walking frames made from "picture" (they're called <picture>_walkN),
    // so a boss script that keeps putting its art back can leave the walk alone
    public static bool IsFrameOf(Sprite shown, Sprite picture)
    {
        return shown != null && picture != null && shown.name.StartsWith(picture.name + "_walk", System.StringComparison.Ordinal);
    }

    void Start()
    {
        enemy = GetComponent<Enemy>();
        body = GetComponent<SpriteRenderer>();
        lastPosition = transform.position;
        clock = Random.value;
    }

    void Update()
    {
        if (enemy == null || body == null)
            return;

        // something else changed the picture (the damaged picture, a sprite override): use its frames
        Sprite current = body.sprite;
        if (current != shownFrame && current != picture)
        {
            picture = current;
            frames = FramesFor(picture);
            if (frames != null && !calmedHitFeedback)
                CalmHitFeedback();
        }

        Vector3 position = transform.position;
        // enemies move in FixedUpdate, so some frames have no step: smooth the speed out
        float speed = Time.deltaTime > 0f ? (position - lastPosition).magnitude / Time.deltaTime : 0f;
        lastPosition = position;
        smoothSpeed = Mathf.Lerp(smoothSpeed, speed, Mathf.Clamp01(Time.deltaTime * 8f));
        speed = smoothSpeed;
        if (frames == null)
            return;

        bool walking = !enemy.IsDead && !enemy.HasReachedBarrier && speed > 0.05f;
        Sprite next = picture;
        if (walking)
        {
            // faster walkers step faster
            clock += Time.deltaTime * FramesPerSecond * Mathf.Clamp(speed / 0.6f, 0.7f, 1.8f);
            next = frames[Mathf.FloorToInt(clock) % frames.Length];
        }
        if (body.sprite != next)
        {
            body.sprite = next;
            shownFrame = next == picture ? null : next;
        }
    }

    // the frames already bob and sway, so the old walk wobble gets smaller
    void CalmHitFeedback()
    {
        calmedHitFeedback = true;
        EnemyHitFeedback feedback = GetComponent<EnemyHitFeedback>();
        if (feedback == null)
            return;
        feedback.walkBobAmount *= 0.35f;
        feedback.walkTiltAngle *= 0.35f;
    }

    static Sprite[] FramesFor(Sprite source)
    {
        if (source == null)
            return null;
        if (Cache.TryGetValue(source, out Sprite[] cached))
            return cached;

        Texture2D[] textures = Resources.LoadAll<Texture2D>("EnemyFrames/" + source.name);
        Sprite[] made = null;
        if (textures != null && textures.Length > 0)
        {
            System.Array.Sort(textures, (a, b) => string.CompareOrdinal(a.name, b.name));
            made = new Sprite[textures.Length];
            Rect rect = source.rect;
            Vector2 pivot = new Vector2(source.pivot.x / rect.width, source.pivot.y / rect.height);
            // the picture sits in the middle of the frame, with PadPart of empty space on each side
            Vector2 framePivot = new Vector2((pivot.x + PadPart) / (1f + 2f * PadPart), (pivot.y + PadPart) / (1f + 2f * PadPart));
            for (int i = 0; i < textures.Length; i++)
            {
                Texture2D texture = textures[i];
                // how much bigger or smaller the frame was saved than the picture
                float scale = texture.width / (rect.width * (1f + 2f * PadPart));
                made[i] = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), framePivot,
                    source.pixelsPerUnit * scale, 0, SpriteMeshType.FullRect);
                made[i].name = source.name + "_walk" + i;
            }
        }
        Cache[source] = made;
        return made;
    }
}
