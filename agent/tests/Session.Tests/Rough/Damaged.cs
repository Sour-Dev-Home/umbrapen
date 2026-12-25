namespace Umbrapen.Session.Tests.Rough;

/// <summary>Packets as a bad network or a stranger would change them.</summary>
internal static class Damaged
{
    /// <summary>A copy that is never the same as the packet: cut, too long, with another content or with flipped bits.</summary>
    public static byte[] Copy(byte[] packet, Random random)
    {
        var bad = packet.ToArray();
        switch (random.Next(5))
        {
            case 0:
                Array.Resize(ref bad, random.Next(bad.Length));
                break;
            case 1:
                Array.Resize(ref bad, bad.Length + random.Next(1, 3_000));
                break;
            case 2:
                bad = new byte[random.Next(1, 1_400)];
                random.NextBytes(bad);
                packet.AsSpan(0, Math.Min(13, bad.Length)).CopyTo(bad);
                break;
            default:
                // Never the same bit twice, which would mend it.
                var bits = new HashSet<int>();
                for (var flips = random.Next(1, 4); bits.Count < flips;)
                    bits.Add(random.Next(bad.Length * 8));
                foreach (var bit in bits)
                    bad[bit / 8] ^= (byte)(1 << (bit % 8));
                break;
        }

        return bad;
    }
}
