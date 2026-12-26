using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text.Json;

namespace Umbrapen.Platform;

/// <summary>
/// The devices as bytes that only this Windows user can read, and that can't be changed unnoticed
/// (raw-sources/windows-clock-timer-dpapi.md). Another program of the same user can read them, which the threat model
/// leaves out of scope.
/// </summary>
internal static class DeviceFile
{
    private const int Schema = 1;
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static byte[] Protect(byte[] content) => ProtectedData.Protect(content, null, DataProtectionScope.CurrentUser);

    /// <summary>
    /// Writes a new file and then puts it in the old one's place, so that a failure leaves the old one. A power cut
    /// right after it returns may still bring the old one back. A failure can leave the new file behind, which nothing
    /// reads.
    /// </summary>
    public static bool TryWrite(string path, IReadOnlyList<StoredDevice> devices, Action<int>? wait = null)
    {
        var content = JsonSerializer.SerializeToUtf8Bytes(new Content(Schema, devices), Json);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            var next = path + ".new";
            using (var file = new FileStream(next, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(Protect(content));
                // On the disk before the old file goes, or a power cut could leave neither.
                file.Flush(flushToDisk: true);
            }

            BusyFiles.Replace(next, path, wait);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return false;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(content);
        }
    }

    /// <summary>False when the bytes aren't a file that this user's agent wrote.</summary>
    public static bool TryRead(byte[] file, [NotNullWhen(true)] out IReadOnlyList<StoredDevice>? devices)
    {
        devices = null;
        byte[] content = [];
        try
        {
            content = ProtectedData.Unprotect(file, null, DataProtectionScope.CurrentUser);
            if (JsonSerializer.Deserialize<Content>(content, Json) is not { Schema: Schema, Devices: { } read }
                || !read.All(IsComplete)
                || read.DistinctBy(d => Convert.ToHexString(d.KeyId)).Count() != read.Count)
            {
                return false;
            }

            devices = read;
            return true;
        }
        catch (Exception e) when (e is CryptographicException or JsonException)
        {
            return false;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(content);
        }
    }

    // The file can lack any of these, whatever the types say.
    private static bool IsComplete(StoredDevice? device) => device is
    {
        KeyId.Length: StoredDevice.KeyIdBytes, Key.Length: StoredDevice.KeyBytes, Name: not null
    };

    private sealed record Content(int Schema, IReadOnlyList<StoredDevice>? Devices);
}
