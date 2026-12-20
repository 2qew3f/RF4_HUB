using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Security.AccessControl;

namespace Rf4Hub;

internal static class SharedAssets
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLink(string name, string existing, IntPtr security);
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static FileSystemRights Denied => FileSystemRights.WriteData | FileSystemRights.AppendData;

    public static bool Eligible(string rel, long bytes) => bytes >= 1024 * 1024 &&
        rel.StartsWith("rf4_x64_Data/", StringComparison.OrdinalIgnoreCase) &&
        ((rel.StartsWith("rf4_x64_Data/Data/", StringComparison.OrdinalIgnoreCase) && !HasExtension(rel)) ||
         rel.EndsWith(".resS", StringComparison.OrdinalIgnoreCase) ||
         rel.EndsWith(".resource", StringComparison.OrdinalIgnoreCase) ||
         rel.EndsWith(".assets", StringComparison.OrdinalIgnoreCase) ||
         rel.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase));

    public static bool Protect(string path)
    {
        if (!OperatingSystem.IsWindows())
            return false;
        try
        {
            if (new DriveInfo(GetPathRoot(path)!).DriveFormat != "NTFS")
                return false;
            var info = new FileInfo(path);
            var acl = info.GetAccessControl(AccessControlSections.Access);
            acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), Denied, AccessControlType.Deny));
            info.SetAccessControl(acl);
            return Protected(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { return false; }
    }
    public static bool Protected(string path)
    {
        if (!OperatingSystem.IsWindows())
            return false;
        var acl = new FileInfo(path).GetAccessControl(AccessControlSections.Access);
        foreach (FileSystemAccessRule rule in acl.GetAccessRules(true, false, typeof(SecurityIdentifier)))
        {
            if (rule.AccessControlType == AccessControlType.Deny && (rule.FileSystemRights & Denied) == Denied &&
               ((SecurityIdentifier)rule.IdentityReference).IsWellKnown(WellKnownSidType.WorldSid))
                return true;
        }
        return false;
    }
    internal static int LinkExternal(string source, string target)
    {
        if (!OperatingSystem.IsWindows()) return 50; // ERROR_NOT_SUPPORTED
        return CreateHardLink(target, source, IntPtr.Zero) ? 0 : Marshal.GetLastPInvokeError();
    }

    public static bool Link(string source, string target)
    {
        if (!OperatingSystem.IsWindows() || !Protected(source))
            return false;
        Directory.CreateDirectory(GetDirectoryName(target)!);
        return CreateHardLink(target, source, IntPtr.Zero);
    }
}
