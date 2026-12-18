using Rf4.Ofcm.Api;

namespace Rf4.Ofcm.LocalPortrait;

public sealed class PortraitMod : Rf4ModBase
{
    private const string Panel = "RF4.Client.UI.Explorer.RUIUserInfoWidget";
    private IModContext _context = null!;
    private UnityPortrait? _view;
    private long _next;
    private string? _player;
    private bool _failed;

    public override void OnLoad(IModContext context) => _context = context;

    public override void OnSessionStarted(ISessionContext session)
    {
        Stop();
        if (!session.IsPrivateServer || string.IsNullOrWhiteSpace(session.PlayerId) ||
            !_context.Settings.TryGetValue("portrait", out var key) || string.IsNullOrEmpty(key)) return;
        try
        {
            var bytes = PortraitFile.Read(key);
            if (bytes == null || !_context.Interop.IsAvailable)
            {
                _context.Logger.Warn("Local Portrait: image or UI unavailable. Choose a PNG in RF4 Hub.");
                return;
            }
            _player = session.PlayerId;
            _failed = false;
            _next = 0;
            _view = new UnityPortrait();
            _view.Start(bytes, Refresh);
        }
        catch (Exception ex)
        {
            Stop();
            _context.Logger.Warn("Local Portrait unavailable. Keeping the original avatar.", ex);
        }
    }

    // Unity dispatches this callback on the game thread. No worker touches UI.
    private void Refresh()
    {
        var view = _view;
        if (view == null || _failed || Environment.TickCount64 < _next) return;
        _next = Environment.TickCount64 + 400;
        try
        {
            var seen = new HashSet<int>();
            if (_context.Game.TryGetPlayerProfile(out var profile) && profile != null &&
                string.Equals(profile.PlayerGuid, _player, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(profile.Nickname))
            {
                foreach (var panel in _context.Interop.FindObjects(Panel))
                {
                    if (!_context.Interop.TryGetMember(panel, "m_name", out var label) ||
                        !_context.Interop.TryGetMember(panel, "m_avatar", out var avatar)) continue;
                    view.Show(label, avatar, profile.Nickname, seen);
                }
            }
            view.RestoreExcept(seen);
        }
        catch (Exception ex)
        {
            _failed = true;
            _context.Logger.Warn("Local Portrait: unsupported character panel. Restoring the original.", ex);
            Stop();
        }
    }

    public override void OnSessionEnded(ISessionContext session) => Stop();
    public override void OnShutdown() => Stop();

    private void Stop()
    {
        var view = _view;
        _view = null;
        _player = null;
        if (view == null) return;
        try { view.Dispose(); }
        catch (Exception ex) { _context.Logger.Warn("Local Portrait cleanup failed.", ex); }
    }
}
