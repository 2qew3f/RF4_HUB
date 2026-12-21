using System.Text.Json;
using Rf4Hub;
using static Scenarios;

internal sealed partial class Offline
{
    private void CheckRequestArguments()
    {
        using var vault = new Vault(Path.Combine(temp, "request-args"));
        var session = new HubSession(vault, p => p, "test", false, "");
        object? Call(string action, string json) =>
            session.Execute(action, JsonElement.Parse(json), new(internet: false)).GetAwaiter().GetResult();

        static void Reject<T>(Action call, string? message = null) where T : Exception
        {
            try { call(); }
            catch (T e) when (message == null || e.Message == message) { return; }
            throw new Exception($"Expected {typeof(T).Name}");
        }

        var args = new RequestArguments(JsonElement.Parse("""{"name":null,"empty":"","ID":"other","off":false}"""));
        Expect(args.Text("id") == "" && args.Text("missing", "default") == "default" &&
            args.Text("name", "default") == "default" && args.Text("empty", "default") == "",
            "text keys are case-sensitive and only missing or null text uses the fallback");
        Expect(!args.Flag("off"), "explicit false flag");
        Reject<JsonException>(() => args.Read<int>("name"));

        JsonElement State(string json) => JsonSerializer.SerializeToElement(Call("state", json), Disk.Json);
        Expect(State("{}").GetProperty("themeBundles").ValueKind == JsonValueKind.Array, "missing flag is false");
        Expect(State("""{"id":null,"themesLoaded":true}""").GetProperty("themeBundles").ValueKind == JsonValueKind.Null,
            "null text falls back and true flag skips themes");
        Reject<InvalidOperationException>(() => Call("state", """{"id":42}"""));
        Reject<InvalidOperationException>(() => Call("unknown", """{"id":42}"""));
        Reject<KeyNotFoundException>(() => Call("revisions", "{}"));
        Reject<InvalidOperationException>(() => Call("revisions", """{"page":"1"}"""));
        Reject<FormatException>(() => Call("revisions", """{"page":1.5}"""));
        Reject<InvalidOperationException>(() => Call("state", """{"themesLoaded":null}"""));
        Reject<InvalidOperationException>(() => Call("state", """{"themesLoaded":"false"}"""));
        Reject<KeyNotFoundException>(() => Call("settings", "{}"));
        Reject<HubError>(() => Call("settings", """{"prefs":null}"""), "请求信息不完整。");
        Reject<JsonException>(() => Call("settings", """{"prefs":[]}"""));
        Reject<JsonException>(() => Call("settings", """{"prefs":{"compact":true,"compact":false}}"""));
        Call("settings", """{"prefs":{"KEEPBACKUPS":"5"}}""");
        Expect(vault.State.Preferences.KeepBackups == 5, "request uses Disk.Json web defaults");
    }
}
