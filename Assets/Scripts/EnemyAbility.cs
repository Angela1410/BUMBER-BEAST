using System.Collections;
using UnityEngine;

// one small move for each normal enemy, so every kind plays a bit differently (not too much):
// Thorn Pup   POUNCE      a quick leap forward
// Dust Scout  SKITTER     when it's hit and lives, it scurries off fast
// Burrower    BURROW      digs under for a moment (shots go over it) and comes up further on
// Rollstone   ROCK CHARGE charges forward in a cloud of dust
// Spark Mite  BLINK       zaps a step to the side (aim again!)
// Volt Beetle CHARGE SHELL at half health its shell charges up and blocks one hit
// Drip Slime  SPLASH HEAL when it's beaten it splashes the enemies near it back 1 health
// Shell Crab  SHELL UP    stops and hides in its shell, blocking one hit
// Ember Imp   FLAME DASH  a burst of fire and a quick dash
// Magma Brute HEAT UP     at half health it glows and walks faster for good
// Steam Wisp  MIST FADE   turns into mist for a moment (shots go through it)
// the kind comes from the enemy's picture (the same names as the walking frames).
// the waits are in GameTuning (Enemy abilities). EnemyLife adds this to every normal enemy
public class EnemyAbility : MonoBehaviour
{
    public enum Kind { None, ThornPup, DustScout, Burrower, Rollstone, SparkMite, VoltBeetle, DripSlime, ShellCrab, EmberImp, MagmaBrute, SteamWisp }

    private static readonly Color HealGreen = new Color(0.55f, 1f, 0.6f, 1f);
    private static readonly Color HeatOrange = new Color(1f, 0.55f, 0.15f, 1f);
    private static readonly Color VoltYellow = new Color(1f, 0.92f, 0.3f, 1f);
    private static readonly Color ShellTeal = new Color(0.5f, 0.9f, 0.9f, 1f);

    // how many moves were used this session (the smoke test reads it)
    public static int UsedCount { get; private set; }

    private Enemy enemy;
    private SpriteRenderer body;
    private Collider2D hitBox;
    private StageManager stage;
    private Kind kind = Kind.None;
    private float nextMove;
    private int lastHealth;
    private bool onceUsed;
    private bool hidden;
    private bool deathHandled;
    private SpriteFlipbookFx loopFx;
    private float shellUntil = -1f;

    public Kind CurrentKind => kind;

    // the kind is read right away, before the walking frames start changing the picture
    public static void Attach(Enemy target)
    {
        if (target == null || target.isBoss || target.GetComponent<EnemyAbility>() != null)
            return;
        SpriteRenderer picture = target.GetComponent<SpriteRenderer>();
        EnemyAbility ability = target.gameObject.AddComponent<EnemyAbility>();
        ability.kind = KindOf(picture != null ? picture.sprite : null);
    }

    public static Kind KindOf(Sprite sprite)
    {
        if (sprite == null)
            return Kind.None;
        // (a walking frame is called <picture>_walkN)
        string name = sprite.name;
        int walk = name.IndexOf("_walk", System.StringComparison.Ordinal);
        if (walk > 0)
            name = name.Substring(0, walk);
        switch (name)
        {
            case "BumperBeast-removebg-preview_12": return Kind.ThornPup;
            case "Ch2_Enemies_Sheet_00": case "Ch2_Enemies_Sheet_03": return Kind.DustScout;
            case "Ch2_Enemies_Sheet_01": case "Ch2_Enemies_Sheet_04": return Kind.Burrower;
            case "Ch2_Enemies_Sheet_02": case "Ch2_Enemies_Sheet_05": return Kind.Rollstone;
            case "Enemy_SparkMite": return Kind.SparkMite;
            case "Enemy_VoltBeetle": return Kind.VoltBeetle;
            case "Enemy_DripSlime": return Kind.DripSlime;
            case "Enemy_ShellCrab": return Kind.ShellCrab;
            case "Enemy_EmberImp": return Kind.EmberImp;
            case "Enemy_MagmaBrute": return Kind.MagmaBrute;
            case "Enemy_SteamWisp": return Kind.SteamWisp;
            default: return Kind.None;
        }
    }

    void Start()
    {
        enemy = GetComponent<Enemy>();
        body = GetComponent<SpriteRenderer>();
        hitBox = GetComponent<Collider2D>();
        stage = Object.FindAnyObjectByType<StageManager>();
        if (enemy == null || enemy.isBoss)
            kind = Kind.None;
        lastHealth = enemy != null ? enemy.CurrentHealth : 0;
        // not all at once: every enemy starts its clock at a different spot
        nextMove = Time.time + Random.Range(2f, 4.5f) * Wait();
    }

    // EASY waits longer between moves, HELL less (GameTuning: Enemy abilities)
    static float Wait()
    {
        return Mathf.Max(0.2f, GameTuning.Pick(GameTuning.Get.enemyAbilityWait, (int)Difficulty.Current, 1f));
    }

    void Update()
    {
        if (enemy == null || kind == Kind.None)
            return;

        if (enemy.IsDead)
        {
            if (!deathHandled)
                OnDefeated();
            return;
        }

        bool wasHit = enemy.CurrentHealth < lastHealth;
        lastHealth = enemy.CurrentHealth;

        // the Shell Crab's shell only lasts while it hides
        if (shellUntil > 0f && Time.time >= shellUntil)
        {
            shellUntil = -1f;
            if (enemy.ShieldHits > 0)
                enemy.ClearShield();
        }
        // the Volt Beetle's charge goes when its one block is used
        if (kind == Kind.VoltBeetle && onceUsed && loopFx != null && enemy.ShieldHits == 0)
        {
            loopFx.Stop();
            loopFx = null;
            FxArt.Play("ZapImpact", transform.position, Size() * 1.1f, 20f, FxArt.SkillOrder);
        }

        if (!GameTuning.Get.enemyAbilities || enemy.HasReachedBarrier || hidden)
            return;

        switch (kind)
        {
            case Kind.DustScout:
                if (wasHit && Time.time >= nextMove)
                    Use(Skitter, 3f);
                return;
            case Kind.VoltBeetle:
                if (!onceUsed && enemy.HealthRatio <= 0.5f)
                    ChargeShell();
                return;
            case Kind.MagmaBrute:
                if (!onceUsed && enemy.HealthRatio <= 0.5f)
                    HeatUp();
                return;
            case Kind.DripSlime:
                return; // its move happens when it's beaten
        }

        if (Time.time < nextMove)
            return;
        switch (kind)
        {
            case Kind.ThornPup: Use(Pounce, Random.Range(5f, 7f)); break;
            case Kind.Burrower: if (FarFromBarrier(2.2f)) Use(() => StartCoroutine(Burrow()), Random.Range(7f, 9f)); break;
            case Kind.Rollstone: Use(RockCharge, Random.Range(7f, 9f)); break;
            case Kind.SparkMite: Use(Blink, Random.Range(4f, 6f)); break;
            case Kind.ShellCrab: Use(() => StartCoroutine(ShellUp()), Random.Range(8f, 10f)); break;
            case Kind.EmberImp: Use(FlameDash, Random.Range(5f, 7f)); break;
            case Kind.SteamWisp: if (FarFromBarrier(1.8f)) Use(() => StartCoroutine(MistFade()), Random.Range(6f, 8f)); break;
        }
    }

    // the smoke test uses this to try a move right away
    public void UseNow()
    {
        nextMove = 0f;
        if (kind == Kind.VoltBeetle && !onceUsed) ChargeShell();
        else if (kind == Kind.MagmaBrute && !onceUsed) HeatUp();
        else if (kind == Kind.DustScout) Use(Skitter, 3f);
        else if (kind == Kind.DripSlime) { }
        else Update();
    }

    void Use(System.Action move, float wait)
    {
        nextMove = Time.time + wait * Wait();
        UsedCount++;
        move();
    }

    float Size()
    {
        return FxArt.SizeOf(body, 0.8f);
    }

    Vector3 Feet()
    {
        return transform.position + Vector3.down * Size() * 0.35f;
    }

    bool FarFromBarrier(float distance)
    {
        float barrierY = stage != null ? stage.barrierY : -3.5f;
        return transform.position.y > barrierY + distance;
    }

    // --- the moves ---

    void Pounce()
    {
        FxArt.Play("DustBurst", Feet(), Size() * 0.9f, 22f, body.sortingOrder - 1);
        enemy.Haste(3f, 0.35f);
        GameAudio.PlayPitched(Sfx.Bounce, 0.35f, 1.3f);
    }

    void Skitter()
    {
        FxArt.Play("DustBurst", Feet(), Size() * 0.8f, 22f, body.sortingOrder - 1);
        enemy.Haste(2f, 0.7f);
    }

    void RockCharge()
    {
        StartCoroutine(DustTrail(0.9f, 0.18f));
        enemy.Haste(2.2f, 0.9f);
        GameAudio.Play(Sfx.Rumble, 0.35f);
    }

    void FlameDash()
    {
        FxArt.Play("FlameBurst", transform.position, Size() * 1.2f, 22f, body.sortingOrder + 1);
        enemy.Haste(2.4f, 0.5f);
        GameAudio.Play(Sfx.SkillFire, 0.3f);
    }

    // zigzags around its lane so it never wanders off the path
    private float sideStep;
    void Blink()
    {
        float step = sideStep > 0.01f ? -0.6f : 0.6f;
        sideStep += step;
        FxArt.Play("ZapImpact", transform.position, Size() * 1.1f, 22f, FxArt.SkillOrder);
        enemy.ShiftLane(step);
        FxArt.Play("ZapImpact", transform.position, Size() * 1.1f, 22f, FxArt.SkillOrder);
        GameAudio.Play(Sfx.SkillElectric, 0.25f);
    }

    void ChargeShell()
    {
        onceUsed = true;
        UsedCount++;
        enemy.AddShield(1);
        Color aura = VoltYellow;
        aura.a = 0.8f;
        loopFx = FxArt.Loop("ElectricAura", transform, Size() * 1.4f, 10f, body.sortingOrder + 2, aura);
        DamagePopup.ShowText(transform.position + Vector3.up * 0.5f, "CHARGED!", VoltYellow);
        GameAudio.Play(Sfx.SkillElectric, 0.35f);
    }

    void HeatUp()
    {
        onceUsed = true;
        UsedCount++;
        enemy.Haste(1.35f, 100000f);
        FxArt.Play("FlameBurst", transform.position, Size() * 1.6f, 20f, body.sortingOrder + 1);
        Color aura = HeatOrange;
        aura.a = 0.55f;
        loopFx = FxArt.Loop("RageAura", transform, Size() * 1.5f, 10f, body.sortingOrder - 1, aura);
        DamagePopup.ShowText(transform.position + Vector3.up * 0.5f, "HEAT UP!", HeatOrange);
        GameAudio.Play(Sfx.Rumble, 0.45f);
    }

    IEnumerator ShellUp()
    {
        // stands still for a moment and blocks the next hit while it hides
        const float seconds = 1.4f;
        enemy.KnockBack(Vector2.down, 0f, seconds);
        enemy.AddShield(1);
        shellUntil = Time.time + seconds;
        DamagePopup.ShowText(transform.position + Vector3.up * 0.5f, "SHELL UP", ShellTeal);
        FxArt.Play("SplashWave", Feet(), Size() * 0.9f, 22f, body.sortingOrder - 1);
        GameAudio.Play(Sfx.Block, 0.3f);
        yield break;
    }

    IEnumerator Burrow()
    {
        // under the ground: no picture, no hits, just a moving cloud of dirt, and a bit faster
        FxArt.Play("DustBurst", Feet(), Size() * 1.2f, 20f, body.sortingOrder + 1);
        GameAudio.Play(Sfx.Rumble, 0.3f);
        yield return Hide("DustBurst", 1.2f, Color.white, 1.35f);
        FxArt.Play("DustBurst", Feet(), Size() * 1.3f, 20f, body.sortingOrder + 1);
    }

    IEnumerator MistFade()
    {
        // a little steam cloud drifts on while it's gone, then it puffs back
        FxArt.Play("SplashWave", transform.position, Size() * 1f, 22f, body.sortingOrder + 1);
        GameAudio.Play(Sfx.Pop, 0.3f);
        yield return Hide("AmbFog", 1.1f, new Color(0.85f, 0.95f, 1f, 0.85f), 1f);
        FxArt.Play("SplashWave", transform.position, Size() * 1.1f, 22f, body.sortingOrder + 1);
    }

    IEnumerator Hide(string standIn, float seconds, Color color, float haste)
    {
        hidden = true;
        body.enabled = false;
        if (hitBox != null)
            hitBox.enabled = false;
        if (haste > 1f)
            enemy.Haste(haste, seconds);
        loopFx = FxArt.Loop(standIn, transform, Size() * 1.3f, 12f, body.sortingOrder, color);
        float until = Time.time + seconds;
        while (Time.time < until && enemy != null && !enemy.IsDead && !enemy.HasReachedBarrier)
            yield return null;
        Unhide();
    }

    void Unhide()
    {
        if (!hidden)
            return;
        hidden = false;
        if (body != null)
            body.enabled = true;
        if (hitBox != null)
            hitBox.enabled = true;
        if (loopFx != null)
        {
            loopFx.Stop();
            loopFx = null;
        }
    }

    IEnumerator DustTrail(float seconds, float every)
    {
        float until = Time.time + seconds;
        while (Time.time < until && enemy != null && !enemy.IsDead)
        {
            FxArt.Play("DustBurst", Feet(), Size() * 0.7f, 24f, body.sortingOrder - 1);
            yield return new WaitForSeconds(every);
        }
    }

    void OnDefeated()
    {
        deathHandled = true;
        Unhide();
        if (loopFx != null)
        {
            loopFx.Stop();
            loopFx = null;
        }
        if (kind != Kind.DripSlime || !GameTuning.Get.enemyAbilities)
            return;

        // Splash Heal: the enemies close by get 1 health back
        UsedCount++;
        Vector3 at = transform.position;
        FxArt.Play("SplashWave", at, 1.8f * 2f, 20f, FxArt.SkillOrder);
        GameAudio.Play(Sfx.Heal, 0.4f);
        foreach (Enemy other in Enemy.ActiveEnemies)
        {
            if (other == null || other == enemy || other.IsDead)
                continue;
            if (((Vector2)(other.transform.position - at)).sqrMagnitude > 1.8f * 1.8f)
                continue;
            if (other.Heal(1) > 0)
            {
                FxArt.Play("HealLeaf", other.transform.position, 0.7f, 18f, FxArt.SkillOrder);
                DamagePopup.ShowText(other.transform.position + Vector3.up * 0.4f, "+1", HealGreen);
            }
        }
    }

    void OnDisable()
    {
        Unhide();
    }
}
