using System.Text;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Platform.Tests;

public sealed class DeviceStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"umbrapen-test-{Guid.NewGuid():N}");
    private readonly string _path;
    private DeviceStore? _store;

    public DeviceStoreTests() => _path = Path.Combine(_folder, "settings", "devices.dat");

    public void Dispose()
    {
        _store?.Dispose();
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void Without_a_file_there_are_no_devices()
    {
        var store = Restart();

        Assert.Empty(store.Devices);
        Assert.False(store.WasUnreadable);
        Assert.Null(KeyOf(store, 1));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Devices_are_still_there_after_a_restart(bool restarts)
    {
        var store = Restart();
        Assert.True(Add(store, 1, "iPad"));
        Assert.True(Add(store, 2, "Zoë 平板"));

        if (restarts)
            store = Restart();

        Assert.Equal(["iPad", "Zoë 平板"], store.Devices.Select(d => d.Name));
        Assert.Equal(Id(2), store.Devices[1].KeyId.ToArray());
        Assert.InRange(DateTimeOffset.UtcNow - store.Devices[1].PairedAt, TimeSpan.Zero, TimeSpan.FromMinutes(1));
        Assert.Equal(Key(1), KeyOf(store, 1));
        Assert.Equal(Key(2), KeyOf(store, 2));
        Assert.Null(KeyOf(store, 3));
    }

    [Fact]
    public void A_second_copy_of_the_app_cannot_open_the_store()
    {
        var store = Restart();

        Assert.ThrowsAny<IOException>(() => DeviceStore.Open(_path, TimeProvider.System).Dispose());

        Assert.True(Add(store, 1, "iPad"));
        Assert.Single(Restart().Devices);
    }

    [Fact]
    public void Erasing_a_key_that_was_given_or_received_changes_nothing()
    {
        var store = Restart();
        var given = Key(1);
        Assert.True(((IDeviceKeys)store).TryAdd(Id(1), given, "iPad"));

        Array.Clear(given);
        var received = KeyOf(store, 1);
        Assert.Equal(Key(1), received);
        Array.Clear(received!);

        Assert.Equal(Key(1), KeyOf(store, 1));
    }

    [Fact]
    public void The_file_shows_neither_names_nor_keys()
    {
        Assert.True(Add(Restart(), 1, "My iPad"));

        var file = File.ReadAllBytes(_path);

        Assert.Equal(-1, file.AsSpan().IndexOf(Encoding.UTF8.GetBytes("My iPad")));
        Assert.Equal(-1, file.AsSpan().IndexOf(Key(1)));
        Assert.Equal(-1, file.AsSpan().IndexOf(Encoding.ASCII.GetBytes(Convert.ToBase64String(Key(1)))));
    }

    [Theory]
    [InlineData(15, 32)]
    [InlineData(16, 31)]
    [InlineData(16, 33)]
    public void Ids_and_keys_of_another_length_are_refused(int idBytes, int keyBytes)
    {
        var store = Restart();

        Assert.False(((IDeviceKeys)store).TryAdd(new byte[idBytes], new byte[keyBytes], "iPad"));

        Assert.Empty(store.Devices);
    }

    [Fact]
    public void A_known_id_is_refused_and_keeps_its_key()
    {
        var store = Restart();
        Assert.True(Add(store, 1, "first"));

        Assert.False(((IDeviceKeys)store).TryAdd(Id(1), Key(9), "second"));

        Assert.Equal(Key(1), KeyOf(store, 1));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_removed_device_is_gone_for_good(bool restarts)
    {
        var store = Restart();
        Assert.True(Add(store, 1, "first"));
        Assert.True(Add(store, 2, "second"));

        Assert.True(store.Remove(Id(1)));

        if (restarts)
            store = Restart();
        Assert.Null(KeyOf(store, 1));
        Assert.Equal(Key(2), KeyOf(store, 2));
    }

    [Fact]
    public void A_device_that_cannot_be_saved_is_not_added()
    {
        var store = Restart();
        Assert.True(Add(store, 1, "first"));

        using (Lock())
            Assert.False(Add(store, 2, "second"));

        Assert.Null(KeyOf(store, 2));
        store = Restart();
        Assert.Single(store.Devices);
        Assert.True(Add(store, 2, "second"));
        Assert.Equal(2, Restart().Devices.Count);
    }

    [Fact]
    public void A_removed_device_is_refused_even_when_the_file_cannot_be_changed()
    {
        var store = Restart();
        Assert.True(Add(store, 1, "first"));

        using (Lock())
            Assert.False(store.Remove(Id(1)));
        Assert.Null(KeyOf(store, 1));

        // Trying again changes the file, although memory no longer has the device.
        Assert.True(store.Remove(Id(1)));
        Assert.Empty(Restart().Devices);
    }

    [Theory]
    [InlineData("damaged")]
    [InlineData("cut short")]
    [InlineData("empty")]
    [InlineData("text")]
    public void An_unreadable_file_is_kept_aside(string kind)
    {
        Assert.True(Add(Restart(), 1, "iPad"));
        var file = File.ReadAllBytes(_path);
        switch (kind)
        {
            case "damaged":
                file[^20] ^= 1;
                break;
            case "cut short":
                file = file[..^10];
                break;
            case "empty":
                file = [];
                break;
            default:
                file = Encoding.UTF8.GetBytes("""{"schema":1,"devices":[]}""");
                break;
        }

        File.WriteAllBytes(_path, file);

        var store = Restart();

        Assert.True(store.WasUnreadable);
        Assert.Empty(store.Devices);
        Assert.Equal(file, File.ReadAllBytes(_path + ".unreadable"));
        Assert.True(Add(store, 2, "again"));
        Assert.False(Restart().WasUnreadable);
    }

    [Fact]
    public void Only_a_removal_deletes_the_old_list()
    {
        var store = WithOldList();
        Assert.True(Add(store, 1, "first"));
        Assert.True(Add(store, 2, "second"));
        store = Restart();
        Assert.True(File.Exists(OldList));

        Assert.True(store.Remove(Id(1)));

        Assert.False(store.IsOldListLeft);
        Assert.False(File.Exists(OldList));
        Assert.Equal("second", Assert.Single(Restart().Devices).Name);
    }

    [Fact]
    public void The_old_list_stays_until_the_new_one_is_saved()
    {
        var store = WithOldList();
        Assert.True(Add(store, 1, "iPad"));

        using (Lock())
            Assert.False(store.Remove(Id(1)));
        Assert.True(File.Exists(OldList));
        Assert.False(store.IsOldListLeft);

        Assert.True(store.Remove(Id(1)));
        Assert.False(File.Exists(OldList));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_device_is_removed_even_when_the_old_list_cannot_be_deleted(bool isReadOnly)
    {
        var store = WithOldList();
        Assert.True(Add(store, 1, "first"));
        Assert.True(Add(store, 2, "second"));

        using (isReadOnly ? null : new FileStream(OldList, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            File.SetAttributes(OldList, isReadOnly ? FileAttributes.ReadOnly : FileAttributes.Normal);
            Assert.True(store.Remove(Id(1)));
        }

        Assert.True(store.IsOldListLeft);
        Assert.Null(KeyOf(store, 1));
        store = Restart();
        Assert.Equal("second", Assert.Single(store.Devices).Name);

        // The next removal tries again.
        File.SetAttributes(OldList, FileAttributes.Normal);
        Assert.True(store.Remove(Id(2)));
        Assert.False(store.IsOldListLeft);
        Assert.False(File.Exists(OldList));
    }

    [Theory]
    [InlineData("""{"schema":2,"devices":[]}""")]
    [InlineData("""{"schema":1}""")]
    [InlineData("""{"schema":1,"devices":[null]}""")]
    [InlineData("""{"schema":1,"devices":[{"keyId":"AAAA","key":"AAAA","name":"x","pairedAt":"2026-12-21T00:00:00+00:00"}]}""")]
    [InlineData("""{"schema":1,"devices":[{}]}""")]
    [InlineData("null")]
    [InlineData("[")]
    public void Protected_content_that_makes_no_sense_is_unreadable_too(string json)
    {
        WriteProtected(json);

        Assert.True(Restart().WasUnreadable);
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(1, true)]
    public void A_file_with_the_same_id_twice_is_unreadable(byte secondId, bool isUnreadable)
    {
        string Device(byte id) =>
            $$"""{"keyId":"{{Convert.ToBase64String(Id(id))}}","key":"{{Convert.ToBase64String(Key(id))}}","name":"x","pairedAt":"2026-12-21T00:00:00+00:00"}""";
        WriteProtected($$"""{"schema":1,"devices":[{{Device(1)}},{{Device(secondId)}}]}""");

        Assert.Equal(isUnreadable, Restart().WasUnreadable);
    }

    [Fact]
    public void A_file_that_cannot_be_opened_is_not_taken_for_a_damaged_one()
    {
        Assert.True(Add(Restart(), 1, "iPad"));

        using (Lock())
            Assert.ThrowsAny<IOException>(Restart);

        Assert.Single(Restart().Devices);
    }

    private string OldList => _path + ".unreadable";

    /// <summary>A store that found a list it couldn't read.</summary>
    private DeviceStore WithOldList()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, "damaged");
        var store = Restart();
        Assert.True(File.Exists(OldList));
        return store;
    }

    /// <summary>Closes the store, if it is open, and opens it again.</summary>
    private DeviceStore Restart()
    {
        _store?.Dispose();
        _store = null;
        return _store = DeviceStore.Open(_path, TimeProvider.System);
    }

    /// <summary>Keeps others from reading or replacing the file.</summary>
    private FileStream Lock() => new(_path, FileMode.Open, FileAccess.Read, FileShare.None);

    private void WriteProtected(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllBytes(_path, DeviceFile.Protect(Encoding.UTF8.GetBytes(json)));
    }

    private static bool Add(DeviceStore store, byte number, string name) =>
        ((IDeviceKeys)store).TryAdd(Id(number), Key(number), name);

    private static byte[]? KeyOf(DeviceStore store, byte number) =>
        ((IDeviceKeys)store).TryGetKey(Id(number), out var key) ? key : null;

    private static byte[] Id(byte number) => [.. Enumerable.Repeat(number, 16)];

    private static byte[] Key(byte number) => [.. Enumerable.Range(0, 32).Select(i => (byte)(number + i))];
}
