using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

// your own picture as the profile picture (PLAYER PROFILE > UPLOAD PHOTO).
// picking: the gallery on Android (Plugins/Android/PhotoPicker.java), the Windows "Open" window on a PC,
// a file panel in the editor. the photo is cut to the middle square and kept on this device
// (profile-photo.png, 256 px). a small copy (96 px JPEG) goes online so other players see it on the ranks
public static class ProfilePhoto
{
    // GameSettings.ProfileAvatar: -3 = the photo (0-4 = a Beast, -1 = the squad's lead)
    public const int AvatarValue = -3;
    public const int Size = 256;
    public const int SmallSize = 96;

    private static Sprite sprite;
    private static bool loaded;
    private static long version;
    private static string smallBase64 = "";

    public static event Action Changed;

    static string Folder => Application.persistentDataPath;
    static string PhotoFile => Path.Combine(Folder, "profile-photo.png");
    static string SmallFile => Path.Combine(Folder, "profile-photo-small.jpg");

    public static bool Has
    {
        get { Load(); return sprite != null; }
    }

    // is the photo the profile picture right now?
    public static bool InUse => GameSettings.ProfileAvatar == AvatarValue && Has;

    // the round photo (null if there is none)
    public static Sprite Sprite
    {
        get { Load(); return sprite; }
    }

    // a number that changes whenever the photo changes (0 = no photo). other players fetch it again then
    public static long Version
    {
        get { Load(); return InUse ? version : 0; }
    }

    public static string SmallBase64
    {
        get { Load(); return smallBase64; }
    }

    // this device can open a picture picker
    public static bool CanPick
    {
        get
        {
#if UNITY_EDITOR || UNITY_STANDALONE_WIN || UNITY_ANDROID
            return true;
#else
            return false;
#endif
        }
    }

    static void Load()
    {
        if (loaded)
            return;
        loaded = true;
        try
        {
            if (File.Exists(PhotoFile))
                sprite = ToSprite(File.ReadAllBytes(PhotoFile), true);
            if (File.Exists(SmallFile))
            {
                byte[] small = File.ReadAllBytes(SmallFile);
                smallBase64 = Convert.ToBase64String(small);
                version = Hash(small);
            }
        }
        catch (Exception)
        {
            sprite = null;
        }
    }

    // opens the picker. done(true) once a new photo is the profile picture
    public static void Pick(Action<bool> done)
    {
        Runner().StartCoroutine(PickRoutine(done));
    }

    static IEnumerator PickRoutine(Action<bool> done)
    {
        string file = "";
#if UNITY_EDITOR
        file = UnityEditor.EditorUtility.OpenFilePanel("Pick a profile photo", "", "png,jpg,jpeg");
        yield return null;
#elif UNITY_ANDROID
        AndroidJavaClass picker = null;
        try
        {
            picker = new AndroidJavaClass("com.bumperbeasts.game.PhotoPicker");
            picker.CallStatic("pick", UnityEngine.Android.AndroidApplication.currentActivity);
        }
        catch (Exception error)
        {
            Debug.LogWarning("Photo picker: " + error.Message);
            picker = null;
        }
        // wait for the gallery (the game is paused while it's open)
        float giveUp = Time.realtimeSinceStartup + 600f;
        while (picker != null && Time.realtimeSinceStartup < giveUp && picker.GetStatic<int>("state") == 1)
            yield return null;
        if (picker != null && picker.GetStatic<int>("state") == 2)
            file = picker.GetStatic<string>("result");
#elif UNITY_STANDALONE_WIN
        file = WindowsPicker.Open();
        yield return null;
#else
        yield return null;
#endif
        bool ok = false;
        if (!string.IsNullOrEmpty(file) && File.Exists(file))
        {
            try
            {
                ok = Use(File.ReadAllBytes(file));
            }
            catch (Exception error)
            {
                Debug.LogWarning("Photo: couldn't read " + file + " (" + error.Message + ")");
            }
        }
        done?.Invoke(ok);
    }

    // makes this picture (PNG or JPEG bytes) the profile picture
    public static bool Use(byte[] picture)
    {
        if (!Make(picture, out byte[] square, out byte[] small))
            return false;
        try
        {
            File.WriteAllBytes(PhotoFile, square);
            File.WriteAllBytes(SmallFile, small);
        }
        catch (Exception error)
        {
            Debug.LogWarning("Photo: couldn't save it (" + error.Message + ")");
            return false;
        }
        loaded = false;
        sprite = null;
        Load();
        GameSettings.ProfileAvatar = AvatarValue;
        Changed?.Invoke();
        return true;
    }

    // back to a Beast picture (the photo file stays, so UPLOAD can be undone by tapping USE PHOTO)
    public static void StopUsing()
    {
        if (GameSettings.ProfileAvatar == AvatarValue)
            GameSettings.ProfileAvatar = -1;
        Changed?.Invoke();
    }

    public static void UseAgain()
    {
        if (!Has)
            return;
        GameSettings.ProfileAvatar = AvatarValue;
        Changed?.Invoke();
    }

    // the middle square of a picture: 256 px PNG to keep, 96 px JPEG to share. false if it isn't a picture
    public static bool Make(byte[] picture, out byte[] square, out byte[] small)
    {
        square = null;
        small = null;
        if (picture == null || picture.Length < 8)
            return false;
        Texture2D source = new Texture2D(2, 2, TextureFormat.RGBA32, true);
        if (!source.LoadImage(picture) || source.width < 8 || source.height < 8)
        {
            UnityEngine.Object.Destroy(source);
            return false;
        }
        source.filterMode = FilterMode.Trilinear;
        Texture2D big = Square(source, Size);
        Texture2D tiny = Square(source, SmallSize);
        square = big.EncodeToPNG();
        small = tiny.EncodeToJPG(82);
        UnityEngine.Object.Destroy(source);
        UnityEngine.Object.Destroy(big);
        UnityEngine.Object.Destroy(tiny);
        return square != null && small != null;
    }

    // cuts the middle square and scales it on the graphics card (the mipmaps keep it smooth)
    static Texture2D Square(Texture source, int size)
    {
        float width = source.width, height = source.height, side = Mathf.Min(width, height);
        Vector2 scale = new Vector2(side / width, side / height);
        Vector2 offset = new Vector2((1f - scale.x) * 0.5f, (1f - scale.y) * 0.5f);
        RenderTexture target = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(source, target, scale, offset);
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = target;
        Texture2D result = new Texture2D(size, size, TextureFormat.RGB24, false);
        result.ReadPixels(new Rect(0f, 0f, size, size), 0, 0);
        result.Apply();
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(target);
        return result;
    }

    // picture bytes -> a sprite, round (soft edge) if asked
    public static Sprite ToSprite(byte[] picture, bool round)
    {
        if (picture == null || picture.Length == 0)
            return null;
        Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!texture.LoadImage(picture))
        {
            UnityEngine.Object.Destroy(texture);
            return null;
        }
        if (round)
        {
            Color32[] pixels = texture.GetPixels32();
            int w = texture.width, h = texture.height;
            float radius = Mathf.Min(w, h) * 0.5f;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = x + 0.5f - w * 0.5f, dy = y + 0.5f - h * 0.5f;
                    float edge = Mathf.Clamp01(radius - Mathf.Sqrt(dx * dx + dy * dy));
                    int i = y * w + x;
                    pixels[i].a = (byte)(pixels[i].a * edge);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply();
        }
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        Sprite made = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f),
            texture.width, 0, SpriteMeshType.FullRect);
        made.name = "Profile Photo";
        return made;
    }

    // other players' photos, kept while the game runs (player id + version -> picture)
    private static readonly Dictionary<string, Sprite> Others = new Dictionary<string, Sprite>();

    public static Sprite Cached(string playerId, long photoVersion)
    {
        return Others.TryGetValue(playerId + "#" + photoVersion, out Sprite found) ? found : null;
    }

    public static Sprite Remember(string playerId, long photoVersion, string base64)
    {
        Sprite made = null;
        try
        {
            made = ToSprite(Convert.FromBase64String(base64 ?? ""), true);
        }
        catch (Exception)
        {
            made = null;
        }
        Others[playerId + "#" + photoVersion] = made;
        return made;
    }

    public static long Hash(byte[] bytes)
    {
        // FNV-1a, kept to 9 digits so it's a safe number in JSON
        unchecked
        {
            uint hash = 2166136261;
            foreach (byte b in bytes)
                hash = (hash ^ b) * 16777619;
            return (hash % 999999937L) + 1;
        }
    }

    // a small hidden object for the picker's waiting
    private class PhotoRunner : MonoBehaviour { }
    private static PhotoRunner runner;

    static MonoBehaviour Runner()
    {
        if (runner == null)
        {
            GameObject root = new GameObject("ProfilePhoto");
            UnityEngine.Object.DontDestroyOnLoad(root);
            runner = root.AddComponent<PhotoRunner>();
        }
        return runner;
    }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
    // the Windows "Open" window (comdlg32), for the PC version
    static class WindowsPicker
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private class OpenFileName
        {
            public int structSize = Marshal.SizeOf(typeof(OpenFileName));
            public IntPtr owner = IntPtr.Zero;
            public IntPtr instance = IntPtr.Zero;
            public string filter;
            public string customFilter;
            public int maxCustomFilter;
            public int filterIndex;
            public string file;
            public int maxFile;
            public string fileTitle;
            public int maxFileTitle;
            public string initialDir;
            public string title;
            public int flags;
            public short fileOffset;
            public short fileExtension;
            public string defaultExtension;
            public IntPtr customData = IntPtr.Zero;
            public IntPtr hook = IntPtr.Zero;
            public string templateName;
            public IntPtr reserved = IntPtr.Zero;
            public int reservedNumber;
            public int flagsMore;
        }

        [DllImport("comdlg32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool GetOpenFileName([In, Out] OpenFileName dialog);

        [DllImport("user32.dll")]
        private static extern IntPtr GetActiveWindow();

        public static string Open()
        {
            OpenFileName dialog = new OpenFileName();
            dialog.owner = GetActiveWindow();
            dialog.filter = "Pictures (PNG, JPEG)\0*.png;*.jpg;*.jpeg\0\0";
            dialog.file = new string('\0', 1024);
            dialog.maxFile = dialog.file.Length;
            dialog.fileTitle = new string('\0', 256);
            dialog.maxFileTitle = dialog.fileTitle.Length;
            dialog.initialDir = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            dialog.title = "Pick a profile photo";
            // explorer look, the file must exist, don't change the game's folder
            dialog.flags = 0x00080000 | 0x00001000 | 0x00000800 | 0x00000008;
            try
            {
                return GetOpenFileName(dialog) ? dialog.file.TrimEnd('\0') : "";
            }
            catch (Exception error)
            {
                Debug.LogWarning("Photo picker: " + error.Message);
                return "";
            }
        }
    }
#endif
}
