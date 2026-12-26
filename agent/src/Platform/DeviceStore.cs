using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Platform;

/// <summary>
/// The paired devices, in memory and in one file that only this Windows user can read. Safe to use from several
/// threads. Only one store can have the file open, because a second one would write removed devices back.
/// </summary>
public sealed class DeviceStore : IDeviceKeys, IDisposable
{
    // Taken first, and held while the disk is written.
    private readonly Lock _writing = new();

    // Held only for moments, so that looking up a key never waits for the disk.
    private readonly Lock _reading = new();
    private readonly string _path;
    private readonly TimeProvider _time;
    private readonly FileStream _onlyCopy;
    private IReadOnlyList<StoredDevice> _devices = [];

    private DeviceStore(string path, TimeProvider time, FileStream onlyCopy) =>
        (_path, _time, _onlyCopy) = (path, time, onlyCopy);

    /// <summary>
    /// Whether the file couldn't be decrypted or understood. It is kept beside the new one until a device is removed, and
    /// the user has to pair again.
    /// </summary>
    public bool WasUnreadable { get; private set; }

    /// <summary>
    /// Whether the last removal was saved, but a list that once couldn't be read is still there, perhaps with the
    /// removed device's key. The next removal tries again.
    /// </summary>
    public bool IsOldListLeft { get; private set; }

    /// <summary>The devices now, oldest first.</summary>
    public IReadOnlyList<PairedDevice> Devices
    {
        get
        {
            lock (_reading)
                return [.. _devices.Select(d => new PairedDevice(d.KeyId, d.Name, d.PairedAt))];
        }
    }

    /// <summary>Reads the file, if there is one.</summary>
    /// <exception cref="IOException">
    /// Another copy of the app has the store open, or the file is there but can't be opened or set aside.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException">Windows doesn't allow it.</exception>
    public static DeviceStore Open(string path, TimeProvider time)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        // Windows removes it when the process ends, however that happens.
        var onlyCopy = new FileStream(
            path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
        try
        {
            var store = new DeviceStore(path, time, onlyCopy);
            store.Load();
            return store;
        }
        catch
        {
            onlyCopy.Dispose();
            throw;
        }
    }

    bool IDeviceKeys.TryGetKey(ReadOnlySpan<byte> keyId, [NotNullWhen(true)] out byte[]? key)
    {
        lock (_reading)
            key = Find(keyId)?.Key.ToArray();
        return key is not null;
    }

    bool IDeviceKeys.TryAdd(byte[] keyId, byte[] key, string deviceName)
    {
        if (keyId.Length != StoredDevice.KeyIdBytes || key.Length != StoredDevice.KeyBytes)
            return false;
        lock (_writing)
        {
            if (Find(keyId) is not null)
                return false;
            var added = new StoredDevice([.. keyId], [.. key], deviceName, _time.GetUtcNow());
            StoredDevice[] next = [.. _devices, added];
            if (!DeviceFile.TryWrite(_path, next))
                return false;
            lock (_reading)
                _devices = next;
            return true;
        }
    }

    /// <summary>
    /// Forgets a device at once. False when the file couldn't be changed: the device would be back after a restart, so
    /// the user must be told. Calling it again tries again. End the device's session afterwards. Once it is saved, a list
    /// that couldn't be read is deleted too, because the device's key can still be in it: see
    /// <see cref="IsOldListLeft"/>.
    /// </summary>
    public bool Remove(ReadOnlySpan<byte> keyId)
    {
        lock (_writing)
        {
            lock (_reading)
            {
                if (Find(keyId) is { } device)
                {
                    _devices = [.. _devices.Where(d => d != device)];
                    CryptographicOperations.ZeroMemory(device.Key);
                }
            }

            IsOldListLeft = false;
            if (!DeviceFile.TryWrite(_path, _devices))
                return false;
            // Only once the new list is safe: this can't be undone.
            IsOldListLeft = !TryDeleteOldList();
            return true;
        }
    }

    /// <summary>Lets another copy of the app open the file. Nothing may use the store afterwards.</summary>
    public void Dispose() => _onlyCopy.Dispose();

    private void Load()
    {
        byte[] file;
        try
        {
            file = File.ReadAllBytes(_path);
        }
        catch (FileNotFoundException)
        {
            return;
        }

        if (DeviceFile.TryRead(file, out var devices))
        {
            _devices = devices;
            return;
        }

        // Kept until a device is removed, because the reason may be Windows and not the file. It still holds its keys,
        // encrypted.
        File.Move(_path, OldList, overwrite: true);
        WasUnreadable = true;
    }

    private string OldList => _path + ".unreadable";

    /// <summary>True also when there is none.</summary>
    private bool TryDeleteOldList()
    {
        try
        {
            File.Delete(OldList);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private StoredDevice? Find(ReadOnlySpan<byte> keyId)
    {
        foreach (var device in _devices)
        {
            if (keyId.SequenceEqual(device.KeyId))
                return device;
        }

        return null;
    }
}
