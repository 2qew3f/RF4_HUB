using Rf4.Ofcm.LocalPortrait;
using Rf4Hub;
using static Scenarios;
using static System.IO.Path;

internal sealed partial class Offline
{
    private class UiObject
    {
        private static int next;
        private readonly int id = ++next;
        public bool Dead;
        public int GetInstanceID() => id;
        public static implicit operator bool(UiObject value) => !value.Dead;
        public static void Destroy(UiObject value) => value.Dead = true;
    }
    private sealed class TestTexture : UiObject
    {
        public TestTexture(int width, int height) { }
        public static bool LoadImage(TestTexture texture, byte[] png, bool release) => png.Length != 0 && release;
    }
    private sealed class Label : UiObject { public string text { get; set; } = "Alice"; }
    private sealed class Avatar : UiObject { public Widget widget { get; } = new(); }
    private sealed class Widget : UiObject { public UiObject? mainTexture { get; set; } }
    private static class TestFrames
    {
        public static event Action? onBeforeRender;
        public static void Frame() => onBeforeRender?.Invoke();
    }
    private void PortraitChecks()
    {
        var folder = Combine(temp, "portrait");
        Directory.CreateDirectory(folder);
        byte[] header = [137,80,78,71,13,10,26,10,0,0,0,13,73,72,68,82,0,0,1,0,0,0,1,0];
        var key = PortraitFile.Digest(header);
        var file = Combine(folder, key + ".png");
        File.WriteAllBytes(file, header);
        Expect(PortraitFile.Read(key, folder)!.SequenceEqual(header) && PortraitFile.Read("../image", folder) == null,
            "portrait cache only accepts content digests");
        File.WriteAllBytes(file, [1,2,3]);
        Expect(PortraitFile.Read(key, folder) == null, "portrait cache rejects tampering");
        var label = new Label();
        var avatar = new Avatar();
        var original = new UiObject();
        avatar.widget.mainTexture = original;
        var view = new UnityPortrait(name => name switch
        {
            "Application" => typeof(TestFrames), "Object" => typeof(UiObject), _ => typeof(TestTexture)
        });
        int frames = 0;
        view.Start(header, () =>
        {
            frames++;
            var seen = new HashSet<int>();
            view.Show(label, avatar, "Alice", seen);
            view.RestoreExcept(seen);
        });
        TestFrames.Frame();
        var custom = avatar.widget.mainTexture!;
        Expect(custom is TestTexture, "portrait applies to the matching player");
        label.text = "Bob";
        TestFrames.Frame();
        Expect(avatar.widget.mainTexture == original, "portrait restored when a panel is reused");
        label.text = "Alice";
        TestFrames.Frame();
        var late = new UiObject();
        avatar.widget.mainTexture = late;
        TestFrames.Frame();
        view.Dispose();
        TestFrames.Frame();
        Expect(avatar.widget.mainTexture == late && frames == 4 && custom.Dead,
            "portrait restores the latest game texture and unsubscribes");
        using var vault = new Vault(Combine(folder, "library"));
        if (vault.BundledMods().TryGetValue(Vault.PortraitId, out var asset))
        {
            var mod = vault.AcquireMod(Vault.PortraitId, asset, new()).GetAwaiter().GetResult().Mod!;
            Expect(mod.Client && !mod.Server && !mod.NativePatch && mod.Settings["portrait"] == "" &&
                mod.EntryFiles.Contains("Rf4.Ofcm.LocalPortrait.dll"), "offline portrait MOD import from embedded ZIP");
        }
    }
}
