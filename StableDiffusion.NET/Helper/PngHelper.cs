using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace StableDiffusion.NET;

internal static class PngHelper
{
    // Signature and header, the header always has to be the first chunk
    private const int HEADER_SIZE = 33;

    private static ReadOnlySpan<byte> Signature => [0x89, (byte)'P', (byte)'N', (byte)'G', (byte)'\r', (byte)'\n', 0x1A, (byte)'\n'];

    public static byte[] AddText(ReadOnlySpan<byte> png, string keyword, string text)
    {
        if ((png.Length < HEADER_SIZE) || !png.StartsWith(Signature)) throw new ArgumentException("The data is not a PNG-file.", nameof(png));
        if (text.Length == 0) return png.ToArray();

        byte[] chunk = CreateTextChunk(keyword, text);

        using MemoryStream stream = new(png.Length + chunk.Length);
        stream.Write(png[..HEADER_SIZE]);
        stream.Write(chunk);
        stream.Write(png[HEADER_SIZE..]);

        return stream.ToArray();
    }

    private static byte[] CreateTextChunk(string keyword, string text)
    {
        // The zeros are the end of the keyword, no compression (2 bytes), no language and no translated keyword
        byte[] data = Encoding.UTF8.GetBytes($"iTXt{keyword}\0\0\0\0\0{text}");

        byte[] chunk = new byte[data.Length + 8];
        BinaryPrimitives.WriteInt32BigEndian(chunk, data.Length - 4);
        data.CopyTo(chunk, 4);
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(data.Length + 4), CalculateCrc(data));

        return chunk;
    }

    private static uint CalculateCrc(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte value in data)
        {
            crc ^= value;
            for (int i = 0; i < 8; i++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
        }

        return ~crc;
    }
}