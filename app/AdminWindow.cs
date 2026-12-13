using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Rf4Hub;

// An unprivileged, private browser. Never reuse the Hub origin, message
// receiver or profile here: the page belongs to the installed simulator.
internal sealed partial class AdminWindow : Form
{
    private const string Address = "http://127.0.0.1:9500/admin/";
    private readonly WebView2 browser = new() { Dock = DockStyle.Fill, AllowExternalDrop = false };
    private readonly ToolStripLabel status = new("正在打开社区后台…");
    internal string WorldId
    {
        get;
    }

    private readonly Action? openControlCenter;
    private readonly string? certificate;
    internal bool IsMod => certificate != null;
    internal AdminWindow(World world, Action? focus = null, string? pin = null)
    {
        certificate = pin;
        if (IsMod) status.Text = "正在打开 MOD 后台…";
        openControlCenter = focus;
        WorldId = world.Id;
        Text = world.Name + (IsMod ? "   ·   MOD 管理" : "   ·   服务端管理") + "   /   RF4 Hub";
        StartPosition = FormStartPosition.CenterParent;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        MinimumSize = new Size(760, 530);
        Size = new Size(LogicalToDeviceUnits(1440), LogicalToDeviceUnits(930));
        BackColor = Color.FromArgb(22, 42, 51);
        var bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(8, 4, 8, 4) };
        bar.Items.Add("刷新", null, (_, _) => browser.CoreWebView2?.Reload());
        bar.Items.Add("控制中心", null, (_, _) => OpenPanel());
        bar.Items.Add(status);
        Controls.Add(browser);
        Controls.Add(bar);
    }

    private void OpenPanel()
    {
        try { openControlCenter?.Invoke(); }
        catch (Exception) { status.Text = "控制中心暂时无法打开。"; }
    }

    private static bool LocalPage(string uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var url) &&
        url.GetLeftPart(UriPartial.Path) == Address;

    private static bool ModRequest(string address, bool navigation = false) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.Host == "127.0.0.1" &&
        uri.IsDefaultPort && uri.UserInfo.Length == 0 && (uri.AbsolutePath == "/ofcm/admin" ||
            !navigation && uri.AbsolutePath.StartsWith("/ofcm/v1/admin/", StringComparison.Ordinal));

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try
        {
            var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Program.Profile, "AdminViews"));
            if (IsDisposed)
                return;
            var options = env.CreateCoreWebView2ControllerOptions();
            options.IsInPrivateModeEnabled = true;
            options.ProfileName = (IsMod ? "mods-" + certificate![..12] + "-" : "world-") + WorldId;
            await browser.EnsureCoreWebView2Async(env, options);
            if (IsDisposed)
                return;
            var web = browser.CoreWebView2;
            if (IsMod)
            {
                web.ServerCertificateErrorDetected += (_, args) =>
                {
                    args.Action = CoreWebView2ServerCertificateErrorAction.Cancel;
                    if (!ModRequest(args.RequestUri)) return;
                    try
                    {
                        using var leaf = X509Certificate2.CreateFromPem(args.ServerCertificate.ToPemEncoding());
                        if (leaf.GetCertHashString(HashAlgorithmName.SHA256) == certificate)
                            args.Action = CoreWebView2ServerCertificateErrorAction.AlwaysAllow;
                    }
                    catch (CryptographicException) { }
                };
            }
            web.Settings.IsWebMessageEnabled = false;
            web.Settings.AreHostObjectsAllowed = false;
            web.Settings.IsPasswordAutosaveEnabled = false;
            web.Settings.IsGeneralAutofillEnabled = false;
            web.Settings.AreDevToolsEnabled = false;
            web.NewWindowRequested += (_, args) => args.Handled = true;
            web.NavigationStarting += (_, args) =>
            {
                args.Cancel = IsMod ? !ModRequest(args.Uri, true) : !LocalPage(args.Uri);
                if (args.IsUserInitiated && args.Uri == "http://127.0.0.1:9500/")
                {
                    OpenPanel();
                }
            };
            web.FrameNavigationStarting += (_, args) => args.Cancel = true;
            web.PermissionRequested += (_, args) => args.State = CoreWebView2PermissionState.Deny;
            web.NavigationCompleted += (_, args) =>
                status.Text = args.IsSuccess ? (IsMod ? "MOD 管理 · 修改后请停服并在 Hub 核对搭配" : "社区管理后台") : "后台连接失败，请检查服务状态。";
            web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
            web.WebResourceRequested += (_, args) =>
            {
                if (Uri.TryCreate(args.Request.Uri, UriKind.Absolute, out var uri) &&
                    (uri.Scheme is "data" or "blob" || (IsMod ? ModRequest(args.Request.Uri) : new Uri(Address).IsBaseOf(uri))))
                    return;
                args.Response = env.CreateWebResourceResponse(null, 403, "Local admin only", "");
            };
#if DEBUG
            if (fixture)
                web.WebResourceRequested += (_, request) =>
                {
                    var data = System.Text.Encoding.UTF8.GetBytes("<div id=app><input id=draft value=unchanged></div>");
                    request.Response = env.CreateWebResourceResponse(new MemoryStream(data), 200, "OK", "Content-Type: text/html");
                };
#endif
            web.Navigate(IsMod ? Vault.ModAdminPage : Address);
        }
        catch (Exception)
        {
            if (!IsDisposed)
                status.Text = "独立窗口启动失败，请从 Hub 打开原版控制中心。";
        }
    }

}
