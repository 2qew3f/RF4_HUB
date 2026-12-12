#if DEBUG
using Microsoft.Web.WebView2.Core;
using System.Text.Json;
namespace Rf4Hub;

internal sealed partial class HubForm
{
    private static bool TestMode => Environment.GetEnvironmentVariable("RF4HUB_UI_CHECK") == "1";
    private string CaptureFolder => Path.Combine(vault.Root, "reports", "ui");
    private void SaveFailure(Exception e)
    {
        Directory.CreateDirectory(CaptureFolder);
        File.WriteAllText(Path.Combine(CaptureFolder, "failed.txt"), e.ToString());
        Environment.ExitCode = 10;
    }
    private async Task Smoke()
    {
        Directory.CreateDirectory(CaptureFolder);
        File.Delete(Path.Combine(CaptureFolder, "failed.txt"));
        File.Delete(Path.Combine(CaptureFolder, "success.txt"));
        var core = view.CoreWebView2;
        async Task<string> Js(string expr) => await core.ExecuteScriptAsync(expr);
        async Task Until(string expr)
        {
            for (var i = 0; i < 110; i++)
            {
                if (await Js("!!(" + expr + ")") == "true")
                    return;
                await Task.Delay(100);
            }
            throw new Exception(expr + ": " + await Js("document.body.innerText.slice(0,500)"));
        }
        var log = new List<string>();
        async Task Capture(string name)
        {
            await Task.Delay(110);
            await using var output = File.Create(Path.Combine(CaptureFolder, name + ".png"));
            await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
            log.Add(name + " " + await Js("JSON.stringify([innerWidth,innerHeight,document.documentElement.scrollWidth,document.querySelectorAll('button:not([aria-label])').length])"));
            if (await Js("document.documentElement.scrollWidth>innerWidth+2") == "true")
                throw new Exception("Overflow: " + name);
        }
        async Task Click(string action, string value = "")
        {
            var suffix = value == "" ? "" : "[data-value=\"" + value + "\"]";
            string find = $"document.querySelector('button[data-action=\"{action}\"]{suffix}')";
            await Until(find);
            await Js(find + ".click()");
            await Task.Delay(65);
        }
        await Until("document.querySelector('#main header')");
        await Capture("home");
        if (vault.State.Bases.Count == 0 && vault.State.Worlds.Count == 0)
        {
            foreach (var (lang, title) in new[] { ("en","Home"), ("fr","Accueil"), ("ru","Главная"), ("zh","首页") })
            {
                await Js($"$('language').value='{lang}';$('language').dispatchEvent(new Event('change',{{ bubbles:true }}))");
                await Until($"!savingPreferences && language()==='{lang}' && main.querySelector('h2').textContent==='{title}'");
                if (vault.State.Preferences.Language != lang) throw new Exception("Language not saved: " + lang);
                await Capture("language-" + lang);
            }
            using var fixture = new StreamReader(typeof(HubForm).Assembly.GetManifestResourceStream("GuidedSetup.js")!);
            var result = await Js(await fixture.ReadToEndAsync());
            if (result != "\"ok\"")
                throw new Exception("Guided setup checks failed: " + result);
            log.Add("Guided setup passed");
            await Click("nav", "prefs");
            var originalTheme = vault.State.Preferences.Theme;
            foreach (var key in new[] { "blossom", "bay", "cabin", "lake", "pine", "dusk", "morning", originalTheme })
            {
                await Click("palette", key);
                await Until($"!savingPreferences && db.preferences.theme==='{key}' && document.body.classList.contains('{key}')");
                if (key == "morning") await Capture("daylight");
                if (vault.State.Preferences.Theme != key)
                    throw new Exception("Theme persistence: " + key);
            }
            await Click("prefsTab", "storage");
            await Until("document.querySelector('#keep')");
            await Click("prefsTab", "help");
            await Capture("help");
        }
        await AdminWindow.CheckIsolation(this);
        await Js("window.addEventListener('error',e=>window.lastScriptError=e.message);true");
        foreach (var page in new[] { "worlds", "mods", "saves", "library", "history", "prefs" })
        {
            await Click("nav", page);
            await Capture(page);
            if (page=="mods" && vault.BundledMods().Count>0 && vault.State.Packages.Count==0)
                await Until("document.querySelectorAll('#modList button[data-action=reserveSample]').length===3");
        }
        await Click("nav", "library");
        foreach (var key in new[] { "servers", "framework", "external", "space" })
        {
            await Click("lib", key);
            if (key == "space")
                await Until("!job && !!spaceSnapshot");
            await Capture("lib-" + key);
        }
        await Click("measure");
        await Until("!job && dlg.open && dlg.innerText.includes('移除全部闲置项可释放')");
        await Capture("space-result");
        await Click("close");
        await Click("lib", "base");
        await Click("nav", "home");
        await Click("welcome");
        await Capture("welcome");
        await Click("close");
        if (vault.State.Worlds.Count > 0)
        {
            await Click("world");
            foreach (var key in new[] { "overview", "config", "save", "diagnose" })
            {
                await Click("worldTab", key);
                await Capture("detail-" + key);
            }
            await Click("nav", "worlds");
            await Click("new");
            await Capture("create");
            await Click("previewDraft");
            await Until("document.querySelector('[data-action=commitDraft]')");
            await Capture("preview");
            if (Environment.GetEnvironmentVariable("RF4HUB_CHECK_COMMIT") == "1" &&
                Path.GetFileName(vault.Root).StartsWith("hub-check-", StringComparison.Ordinal))
            {
                int initial = vault.State.Worlds.Count;
                await Click("commitDraft");
                await Until($"!job&&ui.page==='world'&&db.worlds.length==={initial + 1}");
                await Capture("after-create");
                await Click("worldTab", "config");
                await Click("config");
                await Js("$('level').value='debug'");
                await Click("previewDraft");
                await Click("commitDraft");
                await Until("!job&&world().setup.logLevel==='debug'");
                await Click("worldTab", "diagnose");
                await Click("undoAsk");
                await Click("accept");
                await Until("!job&&world().setup.logLevel==='info'");
                await Capture("after-undo");
                var client = vault.State.Worlds.First(w => w.Setup.HasClient && w.Setup.Mods.Count > 0);
                await Click("nav", "worlds");
                await Click("world", client.Id);
                await Click("worldTab", "config");
                await Click("toggle");
                await Click("commitDraft");
                await Until("!job&&world().setup.mods.some(x=>!x.enabled)");
                await Click("worldTab", "config");
                await Click("toggle");
                await Click("commitDraft");
                await Until("!job&&world().setup.mods.every(x=>x.enabled)");
                await Capture("after-mod-switch");
            }
            else
                await Click("close");
            await Click("nav", "mods");
            if (await Js("!!document.querySelector('[data-action=modInfo]')") == "true")
            {
                await Click("modInfo");
                await Capture("modInfo");
                await Click("close");
            }
            await Click("modTab", "community");
            await Capture("community");
            await Click("nav", "worlds");
            if (vault.State.Worlds.Count > 1)
            {
                await Click("compare");
                await Capture("compare");
                await Click("close");
            }
        }
        foreach (var width in new[] { LogicalToDeviceUnits(1320), 1280, 852, 710 })
        {
            ClientSize = new Size(width, width > 1280 ? LogicalToDeviceUnits(810) : width == 1280 ? 720 : 590);
            foreach (var page in new[] { "home", "library", "worlds", "mods", "saves", "prefs" })
            {
                await Click("nav", page);
                await Capture(page + width);
            }
        }
        if (await Js("window.lastScriptError||null") != "null")
            throw new Exception(await Js("window.lastScriptError"));
        File.WriteAllLines(Path.Combine(CaptureFolder, "success.txt"), log);
        Close();
    }
}

internal sealed partial class AdminWindow
{
    private bool fixture;
    internal static async Task CheckIsolation(Form owner)
    {
        var demo = new World(Guid.NewGuid().ToString("N"), "Preview", 0, new("", "", "", "", "", []), "");
        using var form = new AdminWindow(demo)
        {
            fixture = true,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-5000, 0),
            ShowInTaskbar = false
        };
        form.Show(owner);
        for (int i = 0; i < 100; i++)
        {
            await Task.Delay(100);
            if (form.browser.CoreWebView2 is not { } web || !LocalPage(web.Source))
                continue;
            if (await web.ExecuteScriptAsync("document.querySelector('#draft')?.value==='unchanged'") != "true")
                continue;
            if (web.Settings.IsWebMessageEnabled || web.Settings.AreHostObjectsAllowed || !web.Profile.IsInPrivateModeEnabled)
                throw new Exception("Unexpected admin privileges");
            if (await web.ExecuteScriptAsync("!!document.getElementById('rf4-hub-skin')") != "false")
                throw new Exception("Unexpected custom admin theme");
            return;
        }
        throw new Exception("Admin preview failed: " + form.status.Text);
    }
}
#endif
