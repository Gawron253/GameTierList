using System.Security.Cryptography;

namespace GameTierList.Core;

public sealed record GameDetails(uint AppId, string? Title, Cover? Cover);

// Only normalized RGB pixels cross the storage boundary. No file paths,
// source metadata or encoded images need to be interpreted on reopen.
public sealed class Cover : IEquatable<Cover>
{
    public const int Width = 200;
    public const int Height = 300;
    public const int ByteCount = Width * Height * 3;
    public const int MaxPerCollection = 800;
    private readonly byte[] pixels;
    private readonly byte[] checksum;

    public long? SteamGridId { get; }

    public Cover(ReadOnlySpan<byte> rgb, long? steamGridId = null)
    {
        if (rgb.Length != ByteCount || steamGridId is <= 0) throw new InvalidDataException();
        SteamGridId = steamGridId;
        pixels = rgb.ToArray();
        checksum = SHA256.HashData(pixels);
    }

    public ReadOnlySpan<byte> Pixels => pixels;
    public ReadOnlySpan<byte> Checksum => checksum;
    public bool Equals(Cover? other) => other != null && (ReferenceEquals(this, other) ||
        (SteamGridId == other.SteamGridId && Checksum.SequenceEqual(other.Checksum)));
    public override bool Equals(object? obj) => Equals(obj as Cover);
    public override int GetHashCode() => HashCode.Combine(SteamGridId, BitConverter.ToInt32(checksum));
}
