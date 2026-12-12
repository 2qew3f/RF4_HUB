namespace Rf4Hub;

internal sealed partial class HubForm
{
    // Headless package check: exercise the same WebView and local catalog as
    // an interactive session. Neither a debug port nor an HTTP server is used.
    private async Task CheckStartup()
    {
        var core = view.CoreWebView2;
        const string ready = """
            document.readyState==='complete' && !!document.querySelector('main .hero button') &&
            getComputedStyle(document.querySelector('.hero')).backgroundImage!=='none' &&
            document.querySelectorAll('nav button').length===7
            """;
        for (int i = 0; i < 400; i++)
        {
            if (await core.ExecuteScriptAsync(ready) == "true")
            {
                var ms = Program.Startup.ElapsedMilliseconds;
                string[] required ={"web/translations.js","web/i18n.js","web/migration.js","web/themes.css","web/themes.js","web/art/harbor.svg",
                    "web/scenes/morning.svg","web/scenes/cabin.svg","web/scenes/bay.svg","web/scenes/blossom.svg",
                    "web/scenes/shore.svg","web/scenes/pack.svg","web/scenes/case.svg","web/scenes/book.svg",
                    "web/lake0.webp","web/lake1.webp","web/lake2.webp",
                    "catalog/servers/stable.json","catalog/clients/steam-win64/depot-lock.json"};
                foreach (var file in required)
                    Guard.Require(File.Exists(Path.Combine(AppContext.BaseDirectory, file)), file);
                Disk.Write(Path.Combine(vault.Root, "reports", "startup.json"), new
                {
                    milliseconds = ms,
                    checkpoints,
                    at = Guard.Now(),
                    worlds = vault.State.Worlds.Count,
                    bundledSamples = vault.BundledMods().Count,
                    releaseCount = vault.State.Releases.Count,
                    engine = core.Environment.BrowserVersionString
                });
                return;
            }
            await Task.Delay(40);
        }
        throw new InvalidOperationException("RF4 Hub 首页未能在限制时间内就绪。");
    }
}
