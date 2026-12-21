using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Rf4Hub;
using static Scenarios;
using static System.IO.Path;

internal sealed partial class Offline
{
    // Read the same source inputs as the build, including grouped case labels.
    // Only the checks assembly embeds them. No checkout or Git history is needed at runtime.
    private static IEnumerable<string> SessionRoutes()
    {
        var assembly = typeof(Offline).Assembly;
        foreach (var file in assembly.GetManifestResourceNames().Where(n => n.StartsWith("Routes.", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(file)!);
            var root = CSharpSyntaxTree.ParseText(reader.ReadToEnd()).GetRoot();
            foreach (var route in root.DescendantNodes().OfType<SwitchStatementSyntax>())
            {
                if (route.Expression is not IdentifierNameSyntax { Identifier.ValueText: "action" }) continue;
                foreach (var label in route.Sections.SelectMany(s => s.Labels))
                {
                    if (label is DefaultSwitchLabelSyntax) continue;
                    if (label is not CaseSwitchLabelSyntax { Value: LiteralExpressionSyntax { Token.Value: string name } })
                        throw new InvalidOperationException($"Unsupported command label in {file}: {label}");
                    yield return name;
                }
            }
        }
    }

    private static string[] CheckedSessionRoutes(out string[] expected)
    {
        // 9af1f53 recorded one result per ordinally sorted action. A second column
        // overrides the result for a pre-cancelled request. Check the names before
        // running any commands, so an unreviewed new action is never invoked.
        var names = SessionRoutes().Order(StringComparer.Ordinal).ToArray();
        using var reader = new StreamReader(typeof(Offline).Assembly.GetManifestResourceStream("SessionOutcomes")!);
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', names))));
        var duplicate = names.GroupBy(n => n, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
        if (duplicate != null) throw new InvalidOperationException($"Duplicate HubSession route: {duplicate.Key}");
        if (digest != reader.ReadLine())
            throw new InvalidOperationException($"HubSession routes changed ({names.Length}, {digest}): {string.Join(", ", names)}");
        expected = reader.ReadToEnd().Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        Expect(expected.Length == names.Length, "each HubSession route has a recorded outcome");
        return names;
    }

    private async Task CheckSessionRoutes()
    {
        var names = CheckedSessionRoutes(out var expected);
        var input = JsonSerializer.SerializeToElement(new
        {
            id = "missing", path = "untrusted", page = 1, revision = "missing", themesLoaded = true
        });
        using var requests = new NoRequests();
        using var http = new HttpClient(requests);
        var previous = UnifiedEntry.ComponentRoot;
        int count = 0;
        try
        {
            UnifiedEntry.ComponentRoot = Combine(temp, "empty-components");
            foreach (var cancelled in new[] { false, true })
            {
                using var vault = new Vault(Combine(temp, $"routes-{cancelled}"))
                {
                    FavoriteTestFolder = Combine(temp, $"favorites-{cancelled}"),
                    BundleFolder = UnifiedEntry.ComponentRoot, ServerFeed = http, ModFeed = http, RevisionFeed = http
                };
                vault.State.Preferences = vault.State.Preferences with { LocalResourcesOnly = true };
                var events = new List<string>();
                string Deny(string path) { events.Add("picked=" + path); throw new HubError("picker"); }
                var session = new HubSession(vault, Deny, "test", false, "");
                foreach (var (index, name) in names.Append("unsupported").Append("State").Append(null).Index())
                {
                    events.Clear();
                    var token = new CancellationToken(cancelled);
                    var work = new Work(p => events.Add("progress=" + p.Stage), token, internet: false);
                    var task = session.Execute(name!, input, work);
                    var result = await SessionOutcome(task, token);
                    var actual = string.Join('/', new[] { task.Status.ToString(), result }.Concat(events));
                    var row = index < names.Length ? expected[index] : "Faulted/HubError/此操作不受支持。";
                    var columns = row.Split(" | ");
                    var wanted = cancelled ? columns[^1] : columns[0];
                    if (columns.Length > 2 || actual != wanted)
                        throw new InvalidOperationException($"HubSession {name ?? "<null>"} (cancelled={cancelled}, " +
                            $"case {index + 1}): expected {wanted}, got {actual}");
                    count++;
                }
            }
        }
        finally { UnifiedEntry.ComponentRoot = previous; }
        Expect(requests.Count == 0, $"{count} HubSession outcomes match the baseline without HTTP");
    }

    private static async Task<string> SessionOutcome(Task<object?> task, CancellationToken token)
    {
        object? value;
        try { value = await task; }
        catch (OperationCanceledException e) { return $"{e.GetType().Name}/token={e.CancellationToken == token}"; }
        catch (HubError e) { return $"HubError/{e.Message}"; }
        // Framework messages include localized text and per-run paths.
        catch (Exception e) { return e.GetType().Name; }
        return value switch
        {
            bool flag => flag.ToString(),
            SpaceUse => nameof(SpaceUse),
            Array { Length: 0 } => "empty array",
            null => "null",
            Task => "nested task",
            _ => JsonSerializer.SerializeToElement(value, Disk.Json) is { ValueKind: JsonValueKind.Object } json &&
                json.TryGetProperty("db", out _) && json.TryGetProperty("themeBundles", out _) ? "model" : value.GetType().Name
        };
    }
}
