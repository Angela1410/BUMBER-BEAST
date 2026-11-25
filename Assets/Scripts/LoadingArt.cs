using UnityEngine;

// the painted pictures the loading card shows: the cover art when the game starts, each chapter's
// art on the way back to the World Map, and every stage's own background on the way into a stage.
// they live in Assets/Resources/LoadingArt.asset, which the editor fills by itself (LoadingArtAsset),
// so the loading card never has to draw a made-up landscape
public class LoadingArt : ScriptableObject
{
    public Sprite cover;
    // one per chapter (the same art as the World Map's chapter cards)
    public Sprite[] chapters = new Sprite[5];
    // one per stage, stage 1 first
    public Sprite[] stages = new Sprite[20];

    // the editor saves the file again when this changes (LoadingArtAsset)
    [HideInInspector] public int fileVersion;

    private static LoadingArt loaded;
    private static bool tried;

    public static LoadingArt Get
    {
        get
        {
            if (!tried)
            {
                tried = true;
                loaded = Resources.Load<LoadingArt>("LoadingArt");
            }
            return loaded;
        }
    }

    // the picture for loading into a stage (stage 1-20), or null if there is none
    public static Sprite ForStage(int stage)
    {
        LoadingArt art = Get;
        int index = stage - 1;
        if (art == null || art.stages == null || index < 0 || index >= art.stages.Length)
            return null;
        return art.stages[index] != null ? art.stages[index] : ForChapter(ChapterData.ChapterOfStage(stage));
    }

    public static Sprite ForChapter(int chapter)
    {
        LoadingArt art = Get;
        if (art == null || art.chapters == null || chapter < 0 || chapter >= art.chapters.Length)
            return null;
        return art.chapters[chapter];
    }

    public static Sprite Cover()
    {
        LoadingArt art = Get;
        return art != null ? art.cover : null;
    }
}
