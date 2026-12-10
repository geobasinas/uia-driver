using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

namespace UiaDriver.Security;

/// <summary>
/// Token auth for the pipe. The daemon runs elevated; an unauthenticated pipe would be a
/// privilege-escalation primitive for any local process. The token lives in a file readable
/// only by the owning user, and clients must present it in the hello handshake.
/// </summary>
public static class Auth
{
    public static string ConfigDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "uia-driver");

    public static string TokenPath => Path.Combine(ConfigDir, "token");

    /// <summary>Load the token, generating a fresh one with user-only ACLs if missing.</summary>
    public static string LoadOrCreateToken()
    {
        Directory.CreateDirectory(ConfigDir);
        HardenDirectoryAcl(ConfigDir);

        if (File.Exists(TokenPath))
        {
            var existing = File.ReadAllText(TokenPath).Trim();
            if (existing.Length >= 32)
                return existing;
        }

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        WriteUserOnlyFile(TokenPath, token);
        return token;
    }

    public static bool Validate(string? presented, string expected)
    {
        if (presented == null)
            return false;
        // fixed-time comparison — the pipe is local but cheap insurance is cheap
        var a = System.Text.Encoding.UTF8.GetBytes(presented);
        var b = System.Text.Encoding.UTF8.GetBytes(expected);
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }

    public static void WriteUserOnlyFile(string path, string contents)
    {
        var user = WindowsIdentity.GetCurrent().User!;
        var fileSecurity = new FileSecurity();
        fileSecurity.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        fileSecurity.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl, AccessControlType.Allow));

        using var fs = FileSystemAclExtensions.Create(
            new FileInfo(path),
            FileMode.Create,
            FileSystemRights.Write | FileSystemRights.Read,
            FileShare.None,
            bufferSize: 4096,
            FileOptions.None,
            fileSecurity);
        using var writer = new StreamWriter(fs, new System.Text.UTF8Encoding(false));
        writer.Write(contents);
    }

    private static void HardenDirectoryAcl(string dir)
    {
        try
        {
            var di = new DirectoryInfo(dir);
            var acl = di.GetAccessControl();
            acl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            foreach (FileSystemAccessRule rule in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToList())
                acl.RemoveAccessRule(rule);
            var user = WindowsIdentity.GetCurrent().User!;
            acl.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            di.SetAccessControl(acl);
        }
        catch
        {
            // ACL hardening is best-effort on the directory; the file ACL is the enforcement point
        }
    }

    /// <summary>Pipe ACL: only the current user's SID may connect. Even system/admins are denied lateral movement through us.</summary>
    public static PipeSecurity BuildPipeSecurity()
    {
        var user = WindowsIdentity.GetCurrent().User!;
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, AccessControlType.Allow));
        return security;
    }
}
