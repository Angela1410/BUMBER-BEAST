using UnityEngine;

// the 5 elements in the game
public enum ElementType
{
    Fire,
    Water,
    Earth,
    Grass,
    Electric
}

// put this on a Beast so the enemy knows which element hit it
public class BeastElement : MonoBehaviour
{
    public ElementType element = ElementType.Fire;
}

// the element chart: which element beats which
public static class ElementChart
{
    // true if the attacker's element beats the defender's (that means double damage)
    // the circle goes: Fire > Grass > Earth > Electric > Water > Fire
    public static bool IsSuperEffective(ElementType attacker, ElementType defender)
    {
        return (attacker == ElementType.Fire && defender == ElementType.Grass) ||
            (attacker == ElementType.Grass && defender == ElementType.Earth) ||
            (attacker == ElementType.Earth && defender == ElementType.Electric) ||
            (attacker == ElementType.Electric && defender == ElementType.Water) ||
            (attacker == ElementType.Water && defender == ElementType.Fire);
    }
}

// the other way round: the enemy's element beats the Beast's, so the hit is weak.
// a weak hit always does just 1 damage (bouncing and skills add nothing) and shows a grey RESIST
public static class ElementResist
{
    public static readonly Color SignColor = new Color(0.72f, 0.75f, 0.8f, 1f);

    public static bool IsResisted(ElementType attacker, ElementType defender)
    {
        return ElementChart.IsSuperEffective(defender, attacker);
    }

    public static void ShowSign(Vector3 enemyPosition)
    {
        DamagePopup.ShowText(enemyPosition + Vector3.up * 0.55f, "RESIST", SignColor);
    }
}
