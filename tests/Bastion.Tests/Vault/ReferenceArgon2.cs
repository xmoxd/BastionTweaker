using System.Buffers.Binary;
using System.Numerics;

namespace Bastion.Tests.Vault;

/// <summary>
/// A plain, independent Argon2 (RFC 9106, version 0x13) and BLAKE2b (RFC 7693), written
/// from the RFCs for the tests only. It supports what libsodium does not (several lanes, a
/// secret and associated data, any salt length), so it can be checked against the RFC's
/// own test vector, and libsodium can then be checked against it for the settings the
/// vault uses. It is slow and never used outside the tests.
/// </summary>
public static class ReferenceArgon2
{
    #region Constants
    private const int BlockWords = 128;
    private const int SyncPoints = 4;
    #endregion

    #region Static Fields
    private static readonly ulong[] iv = [0x6a09e667f3bcc908, 0xbb67ae8584caa73b, 0x3c6ef372fe94f82b, 0xa54ff53a5f1d36f1, 0x510e527fade682d1, 0x9b05688c2b3e6c1f, 0x1f83d9abfb41bd6b, 0x5be0cd19137e2179];

    private static readonly byte[][] sigma =
    [
        [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15],
        [14, 10, 4, 8, 9, 15, 13, 6, 1, 12, 0, 2, 11, 7, 5, 3],
        [11, 8, 12, 0, 5, 2, 15, 13, 10, 14, 3, 6, 7, 1, 9, 4],
        [7, 9, 3, 1, 13, 12, 11, 14, 2, 6, 5, 10, 4, 0, 15, 8],
        [9, 0, 5, 7, 2, 4, 10, 15, 14, 1, 11, 12, 6, 8, 3, 13],
        [2, 12, 6, 10, 0, 11, 8, 3, 4, 13, 7, 5, 15, 14, 1, 9],
        [12, 5, 1, 15, 14, 13, 4, 10, 0, 7, 6, 3, 9, 2, 8, 11],
        [13, 11, 7, 14, 12, 1, 3, 9, 5, 0, 15, 4, 8, 6, 2, 10],
        [6, 15, 14, 9, 11, 3, 0, 8, 12, 2, 13, 7, 1, 4, 10, 5],
        [10, 2, 8, 4, 7, 6, 1, 5, 15, 11, 9, 14, 3, 12, 13, 0]
    ];
    #endregion

    #region Static Methods
    /// <summary>
    /// BLAKE2b with an output of <paramref name="outputLength"/> bytes (1 to 64), unkeyed.
    /// </summary>
    public static byte[] Blake2b(ReadOnlySpan<byte> data, int outputLength)
    {
        ulong[] h = [.. iv];
        h[0] ^= 0x01010000UL ^ (ulong)outputLength;
        ulong[] m = new ulong[16];
        int blocks = Math.Max(1, (data.Length + 127) / 128);
        byte[] block = new byte[128];

        for (int index = 0; index < blocks; index++)
        {
            bool last = index == blocks - 1;
            Array.Clear(block);
            int offset = index * 128;
            int take = Math.Min(128, data.Length - offset);

            if (take > 0)
                data.Slice(offset, take).CopyTo(block);

            for (int word = 0; word < 16; word++)
                m[word] = BinaryPrimitives.ReadUInt64LittleEndian(block.AsSpan(word * 8));

            ulong counter = last ? (ulong)data.Length : (ulong)(offset + 128);
            Compress(h, m, counter, last);
        }

        byte[] output = new byte[64];

        for (int word = 0; word < 8; word++)
            BinaryPrimitives.WriteUInt64LittleEndian(output.AsSpan(word * 8), h[word]);

        return output[..outputLength];
    }

    public static byte[] Argon2id(ReadOnlySpan<byte> password, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> secret, ReadOnlySpan<byte> associated, int lanes, int memoryKiB, int passes, int tagLength)
    {
        const int type = 2;
        const int version = 0x13;
        List<byte> h0Input = [];
        AddInt(h0Input, lanes);
        AddInt(h0Input, tagLength);
        AddInt(h0Input, memoryKiB);
        AddInt(h0Input, passes);
        AddInt(h0Input, version);
        AddInt(h0Input, type);
        AddBlock(h0Input, password);
        AddBlock(h0Input, salt);
        AddBlock(h0Input, secret);
        AddBlock(h0Input, associated);
        byte[] h0 = Blake2b(h0Input.ToArray(), 64);

        int blockCount = 4 * lanes * (memoryKiB / (4 * lanes));
        int laneLength = blockCount / lanes;
        int segmentLength = laneLength / SyncPoints;
        ulong[] memory = new ulong[blockCount * BlockWords];

        for (int lane = 0; lane < lanes; lane++)
        {
            for (int first = 0; first < 2; first++)
            {
                byte[] seed = [.. h0, .. Int(first), .. Int(lane)];
                byte[] block = VariableHash(seed, 1024);

                for (int word = 0; word < BlockWords; word++)
                    memory[(lane * laneLength + first) * BlockWords + word] = BinaryPrimitives.ReadUInt64LittleEndian(block.AsSpan(word * 8));
            }
        }

        for (int pass = 0; pass < passes; pass++)
        {
            for (int slice = 0; slice < SyncPoints; slice++)
            {
                for (int lane = 0; lane < lanes; lane++)
                    FillSegment(memory, pass, lane, slice, lanes, laneLength, segmentLength, blockCount, passes, type);
            }
        }

        ulong[] final = new ulong[BlockWords];

        for (int lane = 0; lane < lanes; lane++)
        {
            int last = lane * laneLength + laneLength - 1;

            for (int word = 0; word < BlockWords; word++)
                final[word] ^= memory[last * BlockWords + word];
        }

        byte[] finalBytes = new byte[1024];

        for (int word = 0; word < BlockWords; word++)
            BinaryPrimitives.WriteUInt64LittleEndian(finalBytes.AsSpan(word * 8), final[word]);

        return VariableHash(finalBytes, tagLength);
    }

    private static void FillSegment(ulong[] memory, int pass, int lane, int slice, int lanes, int laneLength, int segmentLength, int blockCount, int passes, int type)
    {
        bool independent = pass == 0 && slice < SyncPoints / 2;
        ulong[] zero = new ulong[BlockWords];
        ulong[] input = new ulong[BlockWords];
        ulong[] address = new ulong[BlockWords];

        if (independent)
        {
            input[0] = (ulong)pass;
            input[1] = (ulong)lane;
            input[2] = (ulong)slice;
            input[3] = (ulong)blockCount;
            input[4] = (ulong)passes;
            input[5] = (ulong)type;
        }

        int start = 0;

        if (pass == 0 && slice == 0)
        {
            start = 2;

            if (independent)
                NextAddresses(address, input, zero);
        }

        int current = lane * laneLength + slice * segmentLength + start;
        int previous = current % laneLength == 0 ? current + laneLength - 1 : current - 1;

        for (int index = start; index < segmentLength; index++, current++, previous++)
        {
            if (current % laneLength == 1)
                previous = current - 1;

            ulong pseudoRandom;

            if (independent)
            {
                if (index % BlockWords == 0)
                    NextAddresses(address, input, zero);

                pseudoRandom = address[index % BlockWords];
            }
            else
            {
                pseudoRandom = memory[previous * BlockWords];
            }

            int referenceLane = (int)((pseudoRandom >> 32) % (ulong)lanes);

            if (pass == 0 && slice == 0)
                referenceLane = lane;

            ulong referenceIndex = IndexAlpha(pass, slice, index, pseudoRandom & 0xFFFFFFFF, referenceLane == lane, laneLength, segmentLength);
            int reference = referenceLane * laneLength + (int)referenceIndex;
            FillBlock(memory, previous, reference, current, pass > 0);
        }
    }

    private static ulong IndexAlpha(int pass, int slice, int index, ulong pseudoRandom, bool sameLane, int laneLength, int segmentLength)
    {
        long area;

        if (pass == 0)
        {
            if (slice == 0)
                area = index - 1;
            else if (sameLane)
                area = (long)slice * segmentLength + index - 1;
            else
                area = (long)slice * segmentLength + (index == 0 ? -1 : 0);
        }
        else
        {
            area = sameLane ? laneLength - segmentLength + index - 1 : laneLength - segmentLength + (index == 0 ? -1 : 0);
        }

        ulong relative = pseudoRandom;
        relative = relative * relative >> 32;
        relative = (ulong)area - 1 - ((ulong)area * relative >> 32);
        ulong startPosition = pass != 0 && slice != SyncPoints - 1 ? (ulong)((slice + 1) * segmentLength) : 0;
        return (startPosition + relative) % (ulong)laneLength;
    }

    private static void NextAddresses(ulong[] address, ulong[] input, ulong[] zero)
    {
        input[6]++;
        ulong[] first = Compress(zero, input);
        ulong[] second = Compress(zero, first);
        Array.Copy(second, address, BlockWords);
    }

    private static void FillBlock(ulong[] memory, int previous, int reference, int current, bool withXor)
    {
        ulong[] x = new ulong[BlockWords];
        ulong[] y = new ulong[BlockWords];
        Array.Copy(memory, previous * BlockWords, x, 0, BlockWords);
        Array.Copy(memory, reference * BlockWords, y, 0, BlockWords);
        ulong[] result = Compress(x, y);

        for (int word = 0; word < BlockWords; word++)
            memory[current * BlockWords + word] = withXor ? memory[current * BlockWords + word] ^ result[word] : result[word];
    }

    /// <summary>
    /// The compression function G of RFC 9106 section 3.5: R = X xor Y, the permutation P
    /// on rows then columns gives Z, and the result is Z xor R.
    /// </summary>
    private static ulong[] Compress(ulong[] x, ulong[] y)
    {
        ulong[] r = new ulong[BlockWords];

        for (int word = 0; word < BlockWords; word++)
            r[word] = x[word] ^ y[word];

        ulong[] z = [.. r];
        ulong[] v = new ulong[16];

        for (int row = 0; row < 8; row++)
        {
            Array.Copy(z, row * 16, v, 0, 16);
            Permute(v);
            Array.Copy(v, 0, z, row * 16, 16);
        }

        for (int column = 0; column < 8; column++)
        {
            for (int row = 0; row < 8; row++)
            {
                v[2 * row] = z[row * 16 + 2 * column];
                v[2 * row + 1] = z[row * 16 + 2 * column + 1];
            }

            Permute(v);

            for (int row = 0; row < 8; row++)
            {
                z[row * 16 + 2 * column] = v[2 * row];
                z[row * 16 + 2 * column + 1] = v[2 * row + 1];
            }
        }

        for (int word = 0; word < BlockWords; word++)
            z[word] ^= r[word];

        return z;
    }

    private static void Permute(ulong[] v)
    {
        Mix(v, 0, 4, 8, 12);
        Mix(v, 1, 5, 9, 13);
        Mix(v, 2, 6, 10, 14);
        Mix(v, 3, 7, 11, 15);
        Mix(v, 0, 5, 10, 15);
        Mix(v, 1, 6, 11, 12);
        Mix(v, 2, 7, 8, 13);
        Mix(v, 3, 4, 9, 14);
    }

    private static void Mix(ulong[] v, int a, int b, int c, int d)
    {
        v[a] = v[a] + v[b] + 2 * (v[a] & 0xFFFFFFFF) * (v[b] & 0xFFFFFFFF);
        v[d] = BitOperations.RotateRight(v[d] ^ v[a], 32);
        v[c] = v[c] + v[d] + 2 * (v[c] & 0xFFFFFFFF) * (v[d] & 0xFFFFFFFF);
        v[b] = BitOperations.RotateRight(v[b] ^ v[c], 24);
        v[a] = v[a] + v[b] + 2 * (v[a] & 0xFFFFFFFF) * (v[b] & 0xFFFFFFFF);
        v[d] = BitOperations.RotateRight(v[d] ^ v[a], 16);
        v[c] = v[c] + v[d] + 2 * (v[c] & 0xFFFFFFFF) * (v[d] & 0xFFFFFFFF);
        v[b] = BitOperations.RotateRight(v[b] ^ v[c], 63);
    }

    /// <summary>
    /// H' of RFC 9106 section 3.3, the variable-length hash.
    /// </summary>
    private static byte[] VariableHash(ReadOnlySpan<byte> input, int length)
    {
        byte[] prefixed = [.. Int(length), .. input];

        if (length <= 64)
            return Blake2b(prefixed, length);

        int rounds = (length + 31) / 32 - 2;
        List<byte> output = [];
        byte[] value = Blake2b(prefixed, 64);
        output.AddRange(value[..32]);

        for (int round = 1; round < rounds; round++)
        {
            value = Blake2b(value, 64);
            output.AddRange(value[..32]);
        }

        output.AddRange(Blake2b(value, length - 32 * rounds));
        return [.. output];
    }

    private static void Compress(ulong[] h, ulong[] m, ulong counter, bool last)
    {
        ulong[] v = new ulong[16];
        Array.Copy(h, v, 8);
        Array.Copy(iv, 0, v, 8, 8);
        v[12] ^= counter;

        if (last)
            v[14] = ~v[14];

        for (int round = 0; round < 12; round++)
        {
            byte[] s = sigma[round % 10];
            Blake(v, 0, 4, 8, 12, m[s[0]], m[s[1]]);
            Blake(v, 1, 5, 9, 13, m[s[2]], m[s[3]]);
            Blake(v, 2, 6, 10, 14, m[s[4]], m[s[5]]);
            Blake(v, 3, 7, 11, 15, m[s[6]], m[s[7]]);
            Blake(v, 0, 5, 10, 15, m[s[8]], m[s[9]]);
            Blake(v, 1, 6, 11, 12, m[s[10]], m[s[11]]);
            Blake(v, 2, 7, 8, 13, m[s[12]], m[s[13]]);
            Blake(v, 3, 4, 9, 14, m[s[14]], m[s[15]]);
        }

        for (int word = 0; word < 8; word++)
            h[word] ^= v[word] ^ v[word + 8];
    }

    private static void Blake(ulong[] v, int a, int b, int c, int d, ulong x, ulong y)
    {
        v[a] = v[a] + v[b] + x;
        v[d] = BitOperations.RotateRight(v[d] ^ v[a], 32);
        v[c] = v[c] + v[d];
        v[b] = BitOperations.RotateRight(v[b] ^ v[c], 24);
        v[a] = v[a] + v[b] + y;
        v[d] = BitOperations.RotateRight(v[d] ^ v[a], 16);
        v[c] = v[c] + v[d];
        v[b] = BitOperations.RotateRight(v[b] ^ v[c], 63);
    }

    private static byte[] Int(int value)
    {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static void AddInt(List<byte> target, int value)
    {
        target.AddRange(Int(value));
    }

    private static void AddBlock(List<byte> target, ReadOnlySpan<byte> value)
    {
        AddInt(target, value.Length);
        target.AddRange(value.ToArray());
    }
    #endregion
}
