using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Smm2ChallengeTracker.App.Services;

internal interface IObsPasswordStore
{
    string? Read(string target);
    void Save(string target, string password);
    void Delete(string target);
}

internal sealed class WindowsObsPasswords : IObsPasswordStore
{
    private const uint Generic = 1;
    private const uint PersistOnThisComputer = 2;
    private const int NotFound = 1168;

    internal static string? Target(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var server) ||
            server.Scheme is not ("ws" or "wss") || server.UserInfo.Length != 0 ||
            server.Query.Length != 0 || server.Fragment.Length != 0)
            return null;

        // Windows compares target names without case. Preserve case-sensitive proxy paths.
        var target = "SMM2-Tracker/OBS/" + server.GetLeftPart(UriPartial.Authority);
        if (server.AbsolutePath == "/") return target;
        var pathHash = SHA256.HashData(Encoding.UTF8.GetBytes(server.AbsolutePath));
        return target + "/" + Convert.ToHexString(pathHash);
    }

    public string? Read(string target)
    {
        if (!CredReadW(target, Generic, 0, out var handle))
        {
            var error = Marshal.GetLastPInvokeError();
            if (error == NotFound) return null;
            throw new Win32Exception(error);
        }
        try
        {
            var entry = Marshal.PtrToStructure<Credential>(handle);
            if (entry.Blob == 0 || entry.Size == 0 || entry.Size > 2560 || entry.Size % 2 != 0)
                throw new InvalidOperationException("저장한 암호를 읽지 못했습니다.");
            return Marshal.PtrToStringUni(entry.Blob, (int)entry.Size / 2);
        }
        finally { CredFree(handle); }
    }

    public void Save(string target, string password)
    {
        if (password.Length is 0 or > 1280 || password.Contains('\0'))
            throw new ArgumentException("저장할 수 없는 형식의 암호입니다.");

        var entry = new Credential
        {
            Type = Generic,
            Target = target,
            User = "OBS WebSocket",
            Persist = PersistOnThisComputer,
            Size = (uint)password.Length * 2,
            Blob = Marshal.StringToCoTaskMemUni(password)
        };
        try
        {
            if (!CredWriteW(ref entry, 0)) throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
        finally { Marshal.ZeroFreeCoTaskMemUnicode(entry.Blob); }
    }

    public void Delete(string target)
    {
        if (CredDeleteW(target, Generic, 0)) return;
        var error = Marshal.GetLastPInvokeError();
        if (error != NotFound) throw new Win32Exception(error);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Credential
    {
        public uint Flags;
        public uint Type;
        public string Target;
        public nint Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint Size;
        public nint Blob;
        public uint Persist;
        public uint AttributeCount;
        public nint Attributes;
        public nint Alias;
        public string User;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool CredReadW(string target, uint type, uint flags, out nint credential);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool CredWriteW(ref Credential entry, uint flags);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool CredDeleteW(string target, uint type, uint flags);

    [DllImport("advapi32.dll", ExactSpelling = true)]
    private static extern void CredFree(nint buffer);
}
