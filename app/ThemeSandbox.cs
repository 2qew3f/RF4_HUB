using Microsoft.Web.WebView2.Core;
using System.Text;

namespace Rf4Hub;

internal sealed partial class HubForm
{
    // Never map this origin to a folder. It serves a single, immutable SDK bootstrap.
    // The only WebView2 RPC receiver belongs to the top-level Hub document.
    private const string Guest = "https://rf4-theme.invalid/guest";
    private static void ConfigureThemeSandbox(CoreWebView2 core)
    {
        const string headers = "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\n" +
            "Referrer-Policy: no-referrer\r\nX-DNS-Prefetch-Control: off\r\nX-Content-Type-Options: nosniff\r\n" +
            "Permissions-Policy: camera=(), microphone=(), geolocation=(), display-capture=(), usb=(), " +
            "clipboard-read=(), clipboard-write=(), fullscreen=(), payment=(), serial=(), hid=()\r\n" +
            "Content-Security-Policy: default-src 'none'; sandbox allow-scripts; script-src 'unsafe-inline'; " +
            "style-src 'unsafe-inline'; img-src data: blob:; font-src data:; media-src data: blob:; " +
            "frame-src 'none'; worker-src 'none'; base-uri 'none'; form-action 'none'; connect-src 'none'; " +
            "frame-ancestors " + Origin;
        core.FrameNavigationStarting += (_, args) => args.Cancel = args.Uri != Guest;
        core.LaunchingExternalUriScheme += (_, args) => args.Cancel = true;
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        core.WebResourceRequested += (_, e) =>
        {
            if (e.Request.Uri.StartsWith(Origin + "/", StringComparison.Ordinal)) return;
            if (e.Request.Uri == Guest && e.Request.Method == "GET" && e.ResourceContext == CoreWebView2WebResourceContext.Document)
            {
                var path = Path.Combine(AppContext.BaseDirectory, "web", "guest.js");
                try
                {
                    var code = File.ReadAllText(path);
                    var html = "<!doctype html><meta charset=utf-8><body><script>" + code + "</script></body>";
                    e.Response = core.Environment.CreateWebResourceResponse(
                        new MemoryStream(Encoding.UTF8.GetBytes(html)), 200, "OK", headers);
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            e.Response = core.Environment.CreateWebResourceResponse(null, 403, "Blocked", "Cache-Control: no-store");
        };
    }
}
