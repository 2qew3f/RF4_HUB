namespace Rf4Hub;

internal readonly struct RequestArguments(JsonElement args)
{
    public string Text(string key, string def = "") =>
        args.TryGetProperty(key, out var value) ? value.GetString() ?? def : def;

    public bool Flag(string key) =>
        args.TryGetProperty(key, out var value) && value.GetBoolean();

    public int Int32(string key) => args.GetProperty(key).GetInt32();

    public T Read<T>(string key) =>
        args.GetProperty(key).Deserialize<T>(Disk.Json) ?? throw new HubError("请求信息不完整。");
}
