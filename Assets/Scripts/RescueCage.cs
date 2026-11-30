using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// v1.9: every chapter's rescue cage is its own, built from painted pieces in Resources/Cages/<Kind>/
// (layout.json says where each piece sits around the Beast). each one strains and breaks its own way:
// Vines (Thistle, Wildroot Thicket)   the thorny vines shake, the purple buds glow, then they snap and leaves fly
// Stone (Mossback, Stone Hollow)      cracks spread and the runes glow, then the pillars shatter into rocks and dust
// Storm (Voltis, Stormcrest Peaks)    lightning jumps between the bars, then it overloads and the bars blast away
// Tide  (Ripple, Tidewater Ruins)     the water bubble swirls and wobbles, then pops into droplets and bubbles
// the rescue scene (ThistleRescueSequence) breaks it, the opening film just shows it
public class RescueCage
{
    public enum Kind { Vines, Stone, Storm, Tide }

    sealed class Piece
    {
        public string name, kind, layer;
        public RectTransform rect;
        public Image image;
        public Vector2 home, velocity;
        public float spin, baseAlpha = 1f;
    }

    sealed class Bit
    {
        public RectTransform rect;
        public Image image;
        public Vector2 velocity;
        public float spin, life, maxLife, gravity, grow;
    }

    public RectTransform Back { get; private set; }
    public RectTransform Front { get; private set; }
    public bool Broken { get; private set; }
    public Kind Type { get; private set; }

    private readonly List<Piece> pieces = new List<Piece>();
    private readonly List<Bit> bits = new List<Bit>();
    private readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
    private Image flash;
    private float brokenAt = -1f;
    private float clock;
    private float strain;
    private int arcFrame;
    private float nextArc;

    public static Kind For(BeastId beast)
    {
        switch (beast)
        {
            case BeastId.Mossback: return Kind.Stone;
            case BeastId.Voltis: return Kind.Storm;
            case BeastId.Ripple: return Kind.Tide;
            default: return Kind.Vines;
        }
    }

    // builds the cage: the back half goes under backParent (behind the Beast), the rest under frontParent
    public static RescueCage Build(Kind kind, RectTransform backParent, RectTransform frontParent, Vector2 center, float scale)
    {
        RescueCage cage = new RescueCage { Type = kind };
        cage.Back = Holder(backParent, "CageBack", center, scale);
        cage.Front = Holder(frontParent, "CageFront", center, scale);
        TextAsset layout = Resources.Load<TextAsset>("Cages/" + kind + "/layout");
        List<object> list = layout != null ? MiniJson.Object(MiniJson.Parse(layout.text)) is Dictionary<string, object> data &&
            data.TryGetValue("pieces", out object value) ? value as List<object> : null : null;
        if (list == null)
        {
            Debug.LogWarning("RescueCage: no layout for " + kind);
            return cage;
        }
        foreach (object entry in list)
        {
            Dictionary<string, object> item = MiniJson.Object(entry);
            if (item == null)
                continue;
            string name = MiniJson.Text(item, "name");
            string pieceKind = MiniJson.Text(item, "kind");
            string layer = MiniJson.Text(item, "layer");
            Sprite sprite = cage.SpriteOf(name);
            if (sprite == null)
                continue;
            if (layer == "fx")
                continue; // bits for the break, made when needed
            RectTransform parent = layer == "back" ? cage.Back : cage.Front;
            Image image = NewImage(parent, name, sprite);
            Vector2 home = new Vector2((float)Party.Num(item, "x"), (float)Party.Num(item, "y"));
            image.rectTransform.anchoredPosition = home;
            image.rectTransform.sizeDelta = new Vector2((float)Party.Num(item, "w"), (float)Party.Num(item, "h"));
            Piece piece = new Piece { name = name, kind = pieceKind, layer = layer, rect = image.rectTransform, image = image, home = home };
            // glows and lightning start hidden (they come with the strain)
            if (pieceKind == "glow")
                piece.baseAlpha = name == "swirl" ? 1f : 0f;
            if (name.StartsWith("arc") || name == "cracks")
                SetAlpha(image, 0f);
            if (name == "glow")
                SetAlpha(image, 0.35f);
            cage.pieces.Add(piece);
        }
        cage.flash = NewImage(cage.Front, "Flash", HudVisualUtility.GlowSprite());
        cage.flash.rectTransform.sizeDelta = new Vector2(900f, 900f);
        cage.flash.color = new Color(1f, 1f, 1f, 0f);
        return cage;
    }

    static RectTransform Holder(RectTransform parent, string name, Vector2 center, float scale)
    {
        GameObject holder = new GameObject(name, typeof(RectTransform));
        holder.transform.SetParent(parent, false);
        RectTransform rect = holder.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = Vector2.zero;
        rect.anchoredPosition = center;
        rect.localScale = Vector3.one * scale;
        return rect;
    }

    static Image NewImage(Transform parent, string name, Sprite sprite)
    {
        GameObject child = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        child.transform.SetParent(parent, false);
        Image image = child.GetComponent<Image>();
        image.sprite = sprite;
        image.raycastTarget = false;
        RectTransform rect = image.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        return image;
    }

    static void SetAlpha(Image image, float alpha)
    {
        Color color = image.color;
        color.a = alpha;
        image.color = color;
    }

    Sprite SpriteOf(string name)
    {
        if (sprites.TryGetValue(name, out Sprite sprite))
            return sprite;
        sprite = Resources.Load<Sprite>("Cages/" + Type + "/" + name);
        sprites[name] = sprite;
        return sprite;
    }

    // --- every frame (unscaled time) ---

    // strain 0..1: how close it is to breaking (0 = just sitting there)
    public void Tick(float dt, float strainNow)
    {
        clock += dt;
        if (!Broken)
            strain = Mathf.Clamp01(strainNow);
        foreach (Piece piece in pieces)
            AnimatePiece(piece, dt);
        UpdateBits(dt);
        if (flash != null)
        {
            float since = Broken ? clock - brokenAt : 99f;
            SetAlpha(flash, since < 0.45f ? (1f - since / 0.45f) * 0.9f : 0f);
            flash.rectTransform.localScale = Vector3.one * (0.6f + since * 1.4f);
            flash.color = new Color(FlashColor.r, FlashColor.g, FlashColor.b, flash.color.a);
        }
    }

    Color FlashColor
    {
        get
        {
            switch (Type)
            {
                case Kind.Stone: return new Color(1f, 0.78f, 0.45f);
                case Kind.Storm: return new Color(0.85f, 0.97f, 1f);
                case Kind.Tide: return new Color(0.7f, 0.95f, 1f);
                default: return new Color(0.75f, 1f, 0.6f);
            }
        }
    }

    void AnimatePiece(Piece piece, float dt)
    {
        if (Broken && (piece.kind == "bar" || piece.name == "top" || piece.name == "base" || piece.name == "back" || piece.layer == "front"))
        {
            float since = clock - brokenAt;
            if (piece.kind == "glow")
            {
                float fade = Mathf.Clamp01(1f - since / 0.3f);
                SetAlpha(piece.image, (piece.name == "swirl" ? 1f : piece.image.color.a > 0f ? 1f : 0f) * fade);
                if (Type == Kind.Tide)
                    piece.rect.localScale = Vector3.one * (1f + since * 0.8f);
                return;
            }
            if (Type == Kind.Tide && (piece.name == "back" || piece.name == "front"))
            {
                // the bubble pops: it swells for a moment and is gone
                piece.rect.localScale = Vector3.one * (1f + since * 0.9f);
                SetAlpha(piece.image, Mathf.Clamp01(1f - since / 0.22f));
                return;
            }
            if (Type == Kind.Stone && (piece.kind == "bar" || piece.name == "top"))
            {
                // the stone burst into rocks (the bits), the solid piece is gone
                SetAlpha(piece.image, 0f);
                return;
            }
            piece.velocity += new Vector2(0f, -1900f) * dt;
            piece.rect.anchoredPosition += piece.velocity * dt;
            piece.rect.localRotation *= Quaternion.Euler(0f, 0f, piece.spin * dt);
            SetAlpha(piece.image, Mathf.Clamp01(1f - (since - 0.15f) / 0.5f));
            return;
        }

        // before the break: each kind strains its own way
        float shake = strain * strain;
        Vector2 jitter = Vector2.zero;
        switch (Type)
        {
            case Kind.Vines:
                if (piece.kind == "bar" || piece.name == "top")
                {
                    piece.rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(clock * 34f + piece.home.x * 0.05f) * 3.2f * shake);
                    piece.rect.localScale = new Vector3(1f - 0.03f * shake * (0.5f + 0.5f * Mathf.Sin(clock * 9f)), 1f, 1f);
                    float pulse = 0.5f + 0.5f * Mathf.Sin(clock * (4f + strain * 14f));
                    piece.image.color = Color.Lerp(Color.white, new Color(1f, 0.82f, 1f), pulse * strain * 0.6f);
                }
                break;
            case Kind.Stone:
                if (piece.kind == "bar" || piece.name == "top")
                    jitter = new Vector2(Mathf.PerlinNoise(clock * 30f, piece.home.x) - 0.5f, Mathf.PerlinNoise(piece.home.x, clock * 30f) - 0.5f) * 14f * shake;
                if (piece.name == "cracks")
                    SetAlpha(piece.image, Mathf.Clamp01((strain - 0.2f) / 0.6f));
                if (piece.name == "glow")
                    SetAlpha(piece.image, 0.3f + 0.7f * strain * (0.6f + 0.4f * Mathf.Sin(clock * 12f)));
                break;
            case Kind.Storm:
                if (piece.kind == "bar")
                    jitter = new Vector2(Mathf.PerlinNoise(clock * 40f, piece.home.x) - 0.5f, 0f) * 8f * shake;
                if (piece.name.StartsWith("arc"))
                {
                    int frame = piece.name[3] - '0';
                    float strength = 0.25f + strain * 0.75f;
                    SetAlpha(piece.image, frame == arcFrame ? strength : 0f);
                }
                if (piece.name == "top")
                    piece.image.color = Color.Lerp(Color.white, new Color(0.8f, 0.95f, 1f), 0.5f + 0.5f * Mathf.Sin(clock * 20f));
                break;
            case Kind.Tide:
                if (piece.name == "back" || piece.name == "front" || piece.name == "swirl")
                {
                    float wobble = Mathf.Sin(clock * (3f + strain * 9f)) * (0.015f + 0.06f * shake);
                    piece.rect.localScale = new Vector3(1f + wobble, 1f - wobble, 1f);
                }
                if (piece.name == "swirl")
                    piece.rect.localRotation = Quaternion.Euler(0f, 0f, -clock * (25f + strain * 160f));
                break;
        }
        piece.rect.anchoredPosition = piece.home + jitter;

        if (Type == Kind.Storm && clock >= nextArc)
        {
            arcFrame = Random.Range(0, 4);
            nextArc = clock + Mathf.Lerp(0.14f, 0.04f, strain);
        }
        // tiny bubbles keep rising inside the tide cage
        if (Type == Kind.Tide && piece.name == "back" && Random.value < dt * (2f + strain * 10f))
            SpawnBit("bubble", new Vector2(Random.Range(-260f, 260f), -220f), new Vector2(Random.Range(-15f, 15f), Random.Range(90f, 160f)),
                0f, Random.Range(18f, 34f), 1.8f, 0f, 0f, Back);
    }

    // --- the break ---

    public void Break()
    {
        if (Broken)
            return;
        Broken = true;
        brokenAt = clock;
        switch (Type)
        {
            case Kind.Stone: GameAudio.Play(Sfx.CageStone); break;
            case Kind.Storm: GameAudio.Play(Sfx.CageStorm); break;
            case Kind.Tide: GameAudio.Play(Sfx.CageTide); break;
            default: GameAudio.Play(Sfx.CageVines); break;
        }
        foreach (Piece piece in pieces)
        {
            Vector2 away = piece.home.sqrMagnitude > 1f ? piece.home.normalized : new Vector2(Random.Range(-0.3f, 0.3f), 1f);
            float speed = Type == Kind.Storm ? Random.Range(900f, 1300f) : Random.Range(520f, 820f);
            if (piece.name == "base")
                piece.velocity = new Vector2(0f, -120f);
            else if (piece.name == "top")
                piece.velocity = new Vector2(Random.Range(-120f, 120f), Type == Kind.Storm ? 1100f : 760f);
            else
                piece.velocity = new Vector2(away.x * speed, Mathf.Abs(away.y) * speed * 0.4f + Random.Range(250f, 520f));
            piece.spin = (piece.home.x >= 0f ? -1f : 1f) * Random.Range(160f, 420f) * (Type == Kind.Storm ? 1.6f : 1f);
            if (Type == Kind.Stone && (piece.kind == "bar" || piece.name == "top"))
                Shatter(piece);
        }
        switch (Type)
        {
            case Kind.Vines:
                for (int i = 0; i < 18; i++)
                    Burst(i % 6 == 5 ? "thorn" : "leaf" + (i % 3), Random.Range(34f, 58f), Random.Range(420f, 900f), 1.4f, 900f);
                break;
            case Kind.Storm:
                for (int i = 0; i < 20; i++)
                    Burst("spark", Random.Range(22f, 46f), Random.Range(600f, 1300f), 0.7f, 300f);
                break;
            case Kind.Tide:
                for (int i = 0; i < 22; i++)
                {
                    Bit drop = Burst("drop", Random.Range(22f, 40f), Random.Range(450f, 950f), 1.1f, 1500f);
                    if (drop != null)
                        drop.spin = 0f;
                }
                for (int i = 0; i < 12; i++)
                    SpawnBit("bubble", new Vector2(Random.Range(-240f, 240f), Random.Range(-150f, 150f)),
                        new Vector2(Random.Range(-60f, 60f), Random.Range(160f, 320f)), 0f, Random.Range(22f, 44f), 1.6f, 0f, 0.3f, Front);
                break;
        }
    }

    // a stone pillar turns into rocks and dust
    void Shatter(Piece piece)
    {
        Vector2 size = piece.rect.sizeDelta;
        int count = piece.name == "top" ? 9 : 6;
        for (int i = 0; i < count; i++)
        {
            Vector2 at = piece.home + new Vector2(Random.Range(-size.x * 0.4f, size.x * 0.4f), Random.Range(-size.y * 0.42f, size.y * 0.42f));
            Vector2 away = (at.sqrMagnitude > 1f ? at.normalized : Vector2.up) * Random.Range(300f, 700f) + new Vector2(0f, Random.Range(150f, 450f));
            SpawnBit("chunk" + Random.Range(0, 6), at, away, Random.Range(-360f, 360f), Random.Range(34f, 70f), 1.3f, 1800f, 0f, Front);
        }
        for (int i = 0; i < 3; i++)
        {
            Vector2 at = piece.home + new Vector2(0f, Random.Range(-size.y * 0.4f, size.y * 0.4f));
            Bit dust = SpawnBit(null, at, new Vector2(Random.Range(-60f, 60f), Random.Range(20f, 90f)), Random.Range(-40f, 40f), Random.Range(90f, 150f), 1.2f, 0f, 1.4f, Front);
            if (dust != null)
                dust.image.color = new Color(0.78f, 0.7f, 0.6f, 0.75f);
        }
    }

    Bit Burst(string sprite, float size, float speed, float life, float gravity)
    {
        float angle = Random.Range(0f, Mathf.PI * 2f);
        Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        return SpawnBit(sprite, direction * Random.Range(20f, 120f), direction * speed + new Vector2(0f, 200f),
            Random.Range(-540f, 540f), size, life, gravity, 0f, Front);
    }

    // sprite null = a puff of dust
    Bit SpawnBit(string sprite, Vector2 at, Vector2 velocity, float spin, float size, float life, float gravity, float grow, RectTransform parent)
    {
        Sprite art = sprite != null ? SpriteOf(sprite) : HudVisualUtility.SmokeSprite();
        if (art == null)
            return null;
        Image image = NewImage(parent, sprite ?? "Dust", art);
        image.preserveAspect = true;
        image.rectTransform.sizeDelta = new Vector2(size, size);
        image.rectTransform.anchoredPosition = at;
        image.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
        if (sprite == "drop")
            image.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg - 90f);
        Bit bit = new Bit { rect = image.rectTransform, image = image, velocity = velocity, spin = spin, life = life, maxLife = life, gravity = gravity, grow = grow };
        bits.Add(bit);
        return bit;
    }

    void UpdateBits(float dt)
    {
        for (int i = bits.Count - 1; i >= 0; i--)
        {
            Bit bit = bits[i];
            bit.life -= dt;
            if (bit.life <= 0f || bit.rect == null)
            {
                if (bit.rect != null)
                    Object.Destroy(bit.rect.gameObject);
                bits.RemoveAt(i);
                continue;
            }
            bit.velocity += new Vector2(0f, -bit.gravity) * dt;
            bit.rect.anchoredPosition += bit.velocity * dt;
            bit.rect.localRotation *= Quaternion.Euler(0f, 0f, bit.spin * dt);
            if (bit.grow > 0f)
                bit.rect.localScale = Vector3.one * (1f + (1f - bit.life / bit.maxLife) * bit.grow);
            float fade = Mathf.Clamp01(bit.life / (bit.maxLife * 0.45f));
            Color color = bit.image.color;
            color.a = Mathf.Min(color.a, fade);
            bit.image.color = color;
        }
    }
}
