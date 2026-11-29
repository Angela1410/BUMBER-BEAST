using UnityEngine;

// small touches that make the enemies feel alive: a corruption rift opens on the ground where one
// comes in, it bursts into a puff of purple smoke and stars when it's beaten, and a boss roars when
// it arrives. EnemyCorruption adds this to every enemy
public class EnemyLife : MonoBehaviour
{
    private Enemy enemy;
    private SpriteRenderer body;

    public static void Attach(Enemy target)
    {
        if (target != null && target.GetComponent<EnemyLife>() == null)
            target.gameObject.AddComponent<EnemyLife>();
    }

    void Start()
    {
        enemy = GetComponent<Enemy>();
        body = GetComponent<SpriteRenderer>();
        bool boss = enemy != null && enemy.isBoss;
        float size = FxArt.SizeOf(body, 1f);

        // the rift under its feet (Fx/Portal), just behind the enemy
        Vector3 feet = transform.position + Vector3.down * size * 0.3f;
        int behind = body != null ? body.sortingOrder - 1 : 4;
        FxArt.Play("Portal", feet, boss ? Mathf.Max(3f, size * 1.3f) : Mathf.Max(1.4f, size * 1.4f), 14f, behind, Color.white);
        GameAudio.Play(Sfx.Spawn, boss ? 1f : 0.35f);

        // a normal enemy gets its small move and its walking frames (the move first: it reads the
        // picture before the walk starts changing it)
        if (!boss)
        {
            EnemyAbility.Attach(enemy);
            EnemyWalkFrames.Attach(enemy);
        }

        if (boss)
        {
            // its armor gets a look in its element (thorns, stone, lightning, water, magma), it walks
            // with its own frames, and it roars with its own voice
            BossArmorLook.Attach(enemy);
            EnemyWalkFrames.Attach(enemy);
            GameAudio.PlayBossRoar(enemy.bossName);
            ScreenFlash.Show(new Color(0.55f, 0.12f, 0.85f, 1f), 0.28f, 0.6f);
            CameraShake.Shake(true);
        }
    }

    // a weak hit (the enemy's element beats the Beast's) shows a grey RESIST over the damage.
    // Enemy works out the damage, this only shows the sign
    void OnCollisionEnter2D(Collision2D collision)
    {
        if (enemy == null || enemy.IsDead || enemy.ShieldHits > 0)
            return;
        BeastElement attacker = collision.gameObject.GetComponent<BeastElement>();
        if (attacker != null && ElementResist.IsResisted(attacker.element, enemy.element))
            ElementResist.ShowSign(transform.position);
    }

    void OnDestroy()
    {
        // only when it was beaten, not when the stage closes
        if (enemy == null || !enemy.IsDead || !gameObject.scene.isLoaded)
            return;
        float size = FxArt.SizeOf(body, 1f);
        FxArt.Play("EnemyPoof", transform.position, Mathf.Max(1.3f, size * 1.25f), 18f, FxArt.SkillOrder + 2, Color.white);
    }
}
