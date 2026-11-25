using UnityEngine;

// shows a boss's armor while it's blocking hits (ARMORED at 60% health, Maelith's Tide Shield).
// the look matches the boss's element: Thornmaw gets a cage of thorny vines, Terrathorn stone plates
// with amber cracks, Voltrex an electric dome, Maelith a water bubble and Pyrax a shell of magma.
// every blocked hit knocks bits off it and makes it fainter, and the last one breaks it apart.
// EnemyLife adds this to every boss
public class BossArmorLook : MonoBehaviour
{
    private const float PopInSeconds = 0.25f;
    private const float PunchSeconds = 0.18f;

    private Enemy boss;
    private SpriteRenderer body;
    private SpriteFlipbookFx shell;
    private int lastHits;
    private float shellSize;
    private float shellBaseScale = 1f;
    private float shownAt;
    private float punchAt = -10f;

    public static void Attach(Enemy enemy)
    {
        if (enemy != null && enemy.GetComponent<BossArmorLook>() == null)
            enemy.gameObject.AddComponent<BossArmorLook>();
    }

    void Awake()
    {
        boss = GetComponent<Enemy>();
        body = GetComponent<SpriteRenderer>();
    }

    void Update()
    {
        if (boss == null)
            return;
        int hits = boss.IsDead ? 0 : boss.ShieldHits;

        if (hits > 0 && shell == null)
            ShowShell();
        else if (hits <= 0 && shell != null)
            BreakShell();
        else if (hits > 0 && hits < lastHits)
            ChipShell();
        lastHits = hits;

        if (shell == null)
            return;

        // it pops in, and bumps a little on every blocked hit
        float grow = Mathf.Clamp01((Time.time - shownAt) / PopInSeconds);
        float scale = Mathf.LerpUnclamped(0.6f, 1f, EaseOutBack(grow));
        float punch = Time.time - punchAt;
        if (punch < PunchSeconds)
            scale *= 1f + 0.12f * Mathf.Sin(punch / PunchSeconds * Mathf.PI);
        shell.transform.localScale = Vector3.one * shellBaseScale * scale;

        // fainter the fewer hits it has left
        Color color = Color.white;
        color.a = hits >= 3 ? 1f : hits == 2 ? 0.8f : 0.55f;
        shell.SetColor(color);
    }

    void ShowShell()
    {
        shellSize = FxArt.SizeOf(body, 2f) * 1.2f;
        int order = (body != null ? body.sortingOrder : 5) + 5;
        shell = FxArt.Loop(ShellName(), transform, shellSize, 8f, order, Color.white);
        if (shell == null)
            return;
        shownAt = Time.time;
        // the size FxArt picked, so the pop-in can scale around it
        shellBaseScale = shell.transform.localScale.x;
    }

    void ChipShell()
    {
        punchAt = Time.time;
        FxArt.Play("ShellShards", transform.position, shellSize * 0.8f, 22f, FxArt.SkillOrder, ShardColor());
    }

    void BreakShell()
    {
        shell.Stop();
        shell = null;
        if (boss == null || boss.IsDead)
            return;
        // it bursts apart: shards in its color, plus a splash of its element
        Vector3 at = transform.position;
        FxArt.Play("ShellShards", at, shellSize * 1.3f, 18f, FxArt.SkillOrder, ShardColor());
        FxArt.Play(BurstName(), at, shellSize * 1.1f, 18f, FxArt.SkillOrder);
        BumperExplosionRing.Spawn(at, shellSize * 0.9f, ShardColor(), 45);
        GameAudio.Play(Sfx.Pop);
        CameraShake.Shake(true);
    }

    string ShellName()
    {
        switch (boss.element)
        {
            case ElementType.Grass: return "ArmorThorn";
            case ElementType.Earth: return "ArmorStone";
            case ElementType.Electric: return "ArmorVolt";
            case ElementType.Fire: return "ArmorMagma";
            default: return "Bubble";
        }
    }

    string BurstName()
    {
        switch (boss.element)
        {
            case ElementType.Grass: return "ThornSprout";
            case ElementType.Earth: return "DustBurst";
            case ElementType.Electric: return "ZapImpact";
            case ElementType.Fire: return "FlameBurst";
            default: return "SplashWave";
        }
    }

    Color ShardColor()
    {
        switch (boss.element)
        {
            case ElementType.Grass: return new Color(0.55f, 0.85f, 0.35f, 1f);
            case ElementType.Earth: return new Color(0.78f, 0.64f, 0.45f, 1f);
            case ElementType.Electric: return new Color(1f, 0.92f, 0.35f, 1f);
            case ElementType.Fire: return new Color(1f, 0.55f, 0.2f, 1f);
            default: return new Color(0.6f, 0.85f, 1f, 1f);
        }
    }

    static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        float u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    void OnDestroy()
    {
        if (shell != null)
            shell.Stop();
    }
}
