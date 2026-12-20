global using System.Text.Json;
global using System.Text.Json.Serialization;
global using System.Text;
global using System.Security.Cryptography;
global using static System.IO.Path;
global using static Rf4Hub.Guard;
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Hub.Checks")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("RF4Hub")]
namespace Rf4Hub;

public sealed class HubError(string message) : Exception(message);
public static class Guard
{
    public static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition)
            throw new HubError(message);
    }
    public static string NewId() => Guid.NewGuid().ToString("N");
    public static string Now() => DateTimeOffset.UtcNow.ToString("O");
    public static readonly StringComparer CI = StringComparer.OrdinalIgnoreCase;
}
