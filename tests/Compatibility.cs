using System.Text.Json;
using Rf4Hub;
using static Scenarios;
using static System.IO.Path;

internal sealed partial class Offline
{
    private void CheckCompatibility()
    {
        const string game = "4.0.25034";
        var host = new HostContract("1", game, new string('a', 40), ["request-hooks", "session-events", "future"]);
        var range = new CompatibilityRange(">=1 <2", game, ["request-hooks", "session-events"]);
        Expect(range.Matches(host) && range.Matches(host with { Commit=new string('b', 40) }), "different compatible commits and added capabilities");
        Expect(!range.Matches(host with { HostApi="2" }) && !range.Matches(host with { GameVersion="4.0.12345" }) &&
            !range.Matches(host with { Capabilities=["request-hooks"] }), "incompatible Host API, game and missing capabilities");
        foreach (var bad in new[] { "", "01", ">=1<2", "=>1", ">=2 <2", "1 2", "1000000", "1 ", "1  <2", "+1", "1.x" })
            Expect(!(range with { Rf4ssHostApi=bad }).Matches(host), "malformed Host API range is rejected");
        foreach (var valid in new[] { "1", "=1", ">=1 <2", "<=1" })
            Expect((range with { Rf4ssHostApi=valid }).Matches(host), "exact and bounded Host API requirements");
        Expect(range == range with { Capabilities=["session-events","request-hooks"] } &&
            !(range with { Capabilities=["request-hooks","request-hooks"] }).Valid, "capability set equality and duplicate rejection");
    }
}
