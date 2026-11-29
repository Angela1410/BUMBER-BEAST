using System.Collections;
using UnityEngine;

public class EnemyHitFeedback : MonoBehaviour
{
    [Header("Hit Effect")]
    public Color flashColor = new Color(1f, 0.55f, 0.45f);
    public float flashDuration = 0.1f;

    [Header("Hit Punch")]
    public float punchScale = 1.15f;
    public float hitRecoilAngle = 9f;

    [Header("Walk Motion")]
    [Range(0f, 0.05f)] public float walkBobAmount = 0.025f;
    public float walkTiltAngle = 2.5f;
    public float walkCyclesPerSecond = 2.2f;

    [Header("Optional Spark")]
    public ParticleSystem hitEffect; // you can reuse BumperHitEffect

    private Coroutine running;
    private Vector3 baseScale;
    private Quaternion baseRotation;
    private bool isWalking;
    private float walkPhase;

    void Awake()
    {
        SetBasePose(transform.localScale, transform.localRotation);
    }

    void LateUpdate()
    {
        if (running != null)
            return;

        if (!isWalking)
        {
            Restore();
            return;
        }

        walkPhase += Time.deltaTime * walkCyclesPerSecond * Mathf.PI * 2f;
        float step = Mathf.Sin(walkPhase);
        float squash = Mathf.Abs(step) * walkBobAmount;
        transform.localScale = new Vector3(
            baseScale.x * (1f + step * walkBobAmount),
            baseScale.y * (1f - squash),
            baseScale.z);
        transform.localRotation = baseRotation *
            Quaternion.Euler(0f, 0f, step * walkTiltAngle);
    }

    public void SetWalking(bool walking)
    {
        isWalking = walking;
        if (!walking && running == null)
            Restore();
    }

    public void SetBasePose(Vector3 scale, Quaternion rotation)
    {
        baseScale = scale;
        baseRotation = rotation;
        if (running == null)
            Restore();
    }

    // Enemy.TakeDamage calls this, so bumps and skill hits show the same effect:
    // the enemy flashes white, squashes flat, bounces back up with a wobble and tips away from the hit,
    // with a burst of sparks. bosses do the same, a bit heavier
    public void PlayHit(Vector2 point)
    {
        if (hitEffect != null)
        {
            ParticleSystem fx = Instantiate(hitEffect, point, Quaternion.identity);
            ParticleSystem.MainModule main = fx.main;
            main.startColor = flashColor;
            fx.Play();
            Destroy(fx.gameObject, 1f);
        }

        // sparks where it got hit (a little above the middle, so they're not hidden by the feet)
        SpriteRenderer body = GetComponent<SpriteRenderer>();
        float size = FxArt.SizeOf(body, 0.8f);
        Vector2 sparkAt = (Vector2)transform.position + new Vector2(Random.Range(-0.15f, 0.15f) * size, size * 0.15f);
        FxArt.Play("ImpactSpark", sparkAt, Mathf.Clamp(size * 0.7f, 0.6f, 1.6f), 26f, FxArt.SkillOrder);

        // if a punch animation is already running, put its scale back before starting again
        if (running != null)
        {
            StopCoroutine(running);
            Restore();
        }

        running = StartCoroutine(PunchRoutine(point.x < transform.position.x ? 1f : -1f));
    }

    IEnumerator PunchRoutine(float recoilDirection)
    {
        Enemy enemy = GetComponent<Enemy>();
        bool boss = enemy != null && enemy.isBoss;
        // big bosses move less, but for a bit longer
        float strength = boss ? 0.6f : 1f;
        float duration = boss ? 0.32f : 0.26f;
        float elapsed = 0f;
        ShowFlash(0.9f);
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float progress = Mathf.Clamp01(elapsed / duration);
            // squash flat fast, then spring back with a wobble that dies out
            float squash = progress < 0.2f
                ? Mathf.Sin(progress / 0.2f * Mathf.PI * 0.5f)
                : Mathf.Cos((progress - 0.2f) / 0.8f * Mathf.PI * 2.5f) * (1f - progress) * 1.1f;
            transform.localScale = new Vector3(
                baseScale.x * (1f + 0.22f * strength * squash),
                baseScale.y * (1f - 0.2f * strength * squash),
                baseScale.z);
            float tip = Mathf.Sin(Mathf.Min(1f, progress * 1.6f) * Mathf.PI) * (1f - progress * 0.5f);
            transform.localRotation = baseRotation *
                Quaternion.Euler(0f, 0f, recoilDirection * hitRecoilAngle * strength * tip);
            ShowFlash(progress < 0.45f ? 0.9f * (1f - progress / 0.45f) : 0f);
            yield return null;
        }

        ShowFlash(0f);
        Restore();
        running = null;
    }

    // a white copy of the enemy's shape on top of it, for the hit flash (made on the first hit)
    private SpriteRenderer flash;
    private bool flashTried;

    void ShowFlash(float alpha)
    {
        if (alpha <= 0f)
        {
            if (flash != null)
                flash.enabled = false;
            return;
        }
        SpriteRenderer body = GetComponent<SpriteRenderer>();
        if (body == null)
            return;
        if (flash == null && !flashTried)
        {
            flashTried = true;
            Material silhouette = GameArt.SilhouetteGlow();
            if (silhouette != null)
                flash = GameArt.AddLayer(transform, "HitFlash", body.sprite, silhouette, body, 2);
        }
        if (flash == null)
            return;
        flash.enabled = true;
        flash.sprite = body.sprite;
        flash.flipX = body.flipX;
        flash.color = new Color(1f, 1f, 1f, alpha);
    }

    void Restore()
    {
        transform.localScale = baseScale;
        transform.localRotation = baseRotation;
    }
}
