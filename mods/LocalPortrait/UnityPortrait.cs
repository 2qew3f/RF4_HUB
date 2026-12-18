using System.Reflection;

namespace Rf4.Ofcm.LocalPortrait;

// Use the public managed Unity bindings supplied by the local OFCM environment.
// No game assembly, engine assembly or native dependency is packaged with the mod.
internal sealed class UnityPortrait : IDisposable
{
    private readonly Type _application, _object, _textureType, _conversion;

    internal UnityPortrait() : this(name => Type.GetType("UnityEngine." + name + ", UnityEngine." +
        (name == "ImageConversion" ? "ImageConversionModule" : "CoreModule"), true)!) { }

    internal UnityPortrait(Func<string, Type> unity)
    {
        _application = unity("Application");
        _object = unity("Object");
        _textureType = unity("Texture2D");
        _conversion = unity("ImageConversion");
    }
    private readonly Dictionary<int, (object Widget, object? Original)> _originals = new();
    private object? _texture;
    private object? _callback;
    private int _textureId;

    public void Start(byte[] png, Action refresh)
    {
        var load = _conversion
            .GetMethods().Single(m => m.Name == "LoadImage" && m.GetParameters().Length == 3);
        var array = load.GetParameters()[1].ParameterType;
        var bytes = array == typeof(byte[]) ? png : Activator.CreateInstance(array, new object[] { png });
        _texture = Activator.CreateInstance(_textureType, new object[] { 2, 2 })!;
        if (load.Invoke(null, new[] { _texture, bytes, true }) is not true) throw new InvalidDataException("Invalid PNG");
        _textureId = Id(_texture);
        var add = _application.GetMethod("add_onBeforeRender")!;
        var action = add.GetParameters()[0].ParameterType;
        _callback = action.GetMethod("op_Implicit", new[] { typeof(Action) })?.Invoke(null, new object[] { refresh })
            ?? Delegate.CreateDelegate(action, refresh.Target, refresh.Method);
        add.Invoke(null, new[] { _callback });
    }

    private static PropertyInfo Property(object target, string name) =>
        target.GetType().GetProperty(name) ?? throw new MissingMemberException(target.GetType().Name, name);
    private static int Id(object obj) => (int)obj.GetType().GetMethod("GetInstanceID", Type.EmptyTypes)!.Invoke(obj, null)!;
    private bool Alive(object? obj) => obj != null && _object.GetMethod("op_Implicit", new[] { _object })!
        .Invoke(null, new[] { obj }) is true;

    public void Show(object? label, object? avatar, string nickname, HashSet<int> seen)
    {
        if (!Alive(label) || !Alive(avatar)) return;
        var name = Property(label!, "text").GetValue(label) as string;
        if (!string.Equals(name?.Trim(), nickname.Trim(), StringComparison.Ordinal)) return;
        var widget = Property(avatar!, "widget").GetValue(avatar);
        if (!Alive(widget)) return;
        var id = Id(widget!);
        seen.Add(id);
        var image = Property(widget!, "mainTexture");
        var current = image.GetValue(widget);
        if (Alive(current) && Id(current!) == _textureId) return;
        // Remember a late game refresh too. Never restore over a newer texture.
        _originals[id] = (widget!, current);
        image.SetValue(widget, _texture);
    }

    public void RestoreExcept(HashSet<int> seen)
    {
        foreach (var id in _originals.Keys.Where(id => !seen.Contains(id)).ToArray())
        {
            var (widget, original) = _originals[id];
            _originals.Remove(id);
            if (!Alive(widget)) continue;
            var property = Property(widget, "mainTexture");
            var current = property.GetValue(widget);
            if (Alive(current) && Id(current!) == _textureId)
                property.SetValue(widget, Alive(original) ? original : null);
        }
    }

    public void Dispose()
    {
        try
        {
            if (_callback != null) _application.GetMethod("remove_onBeforeRender")!.Invoke(null, new[] { _callback });
        }
        finally
        {
            try { RestoreExcept(new HashSet<int>()); }
            finally
            {
                if (Alive(_texture)) _object.GetMethod("Destroy", new[] { _object })!.Invoke(null, new[] { _texture });
                _texture = _callback = null;
            }
        }
    }
}
