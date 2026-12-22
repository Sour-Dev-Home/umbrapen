using Umbrapen.Session.Pairing;

namespace Umbrapen.Session.Tests.Pairing;

public sealed class PairingCodeTests : IDisposable
{
    private const long Second = 1_000_000;
    private const long Now = 500 * Second;
    private const long LastMoment = Now + (120 * Second);

    private readonly PairingCode _code = new(Now);

    public void Dispose() => _code.Dispose();

    [Fact]
    public void Every_code_is_random()
    {
        using var other = new PairingCode(Now);

        Assert.NotEqual(_code.KeyId.ToArray(), other.KeyId.ToArray());
        Assert.NotEqual(_code.Secret.ToArray(), other.Secret.ToArray());
        Assert.NotEqual(new byte[32], _code.Secret.ToArray());
    }

    [Fact]
    public void A_code_is_valid_for_2_minutes()
    {
        Assert.Equal(PairingCodeState.Valid, _code.StateOf(_code.KeyId, LastMoment));
        Assert.Equal(PairingCodeState.None, _code.StateOf(_code.KeyId, LastMoment + 1));
        Assert.False(_code.TrySpend(LastMoment + 1));
        Assert.True(_code.TrySpend(LastMoment));
    }

    [Fact]
    public void Another_key_id_means_nothing()
    {
        var other = _code.KeyId.ToArray();
        other[15] ^= 1;

        Assert.Equal(PairingCodeState.None, _code.StateOf(other, Now));
        Assert.Equal(PairingCodeState.None, _code.StateOf([], Now));
    }

    [Fact]
    public void A_code_works_once_and_its_secret_is_erased()
    {
        Assert.True(_code.TrySpend(Now));

        Assert.False(_code.TrySpend(Now));
        Assert.Equal(new byte[32], _code.Secret.ToArray());
        Assert.Equal(PairingCodeState.Used, _code.StateOf(_code.KeyId, LastMoment));
        Assert.Equal(PairingCodeState.None, _code.StateOf(_code.KeyId, LastMoment + 1));
    }

    [Fact]
    public void A_code_that_was_taken_off_the_screen_is_unusable()
    {
        _code.Dispose();

        Assert.Equal(new byte[32], _code.Secret.ToArray());
        Assert.Equal(PairingCodeState.None, _code.StateOf(_code.KeyId, Now));
        Assert.False(_code.TrySpend(Now));
    }
}
