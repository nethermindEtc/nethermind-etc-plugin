// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Nethermind.Logging;

namespace Nethermind.EthereumClassic;

/// <summary>
/// Keeps the mining datasets on disk, so a restart does not build them again. The files have the names and the
/// format of go-ethereum's and core-geth's <c>--ethash.dagdir</c>. A failure to read or write one is only logged:
/// the miner can always build the dataset in memory.
/// </summary>
internal sealed class EthashDataSetStore(string directory, ILogger logger)
{
    private const string Prefix = "full-R23-"; // The revision of the Ethash algorithm.
    private const int CheckedItems = 64;
    private static readonly uint[] Magic = [0xbaddcafe, 0xfee1dead];

    public string PathOf(EtchashCacheEpoch epoch)
    {
        string seed = Convert.ToHexStringLower(EthashBase.GetSeedHash(epoch.SeedEpoch).Bytes[..8]);
        return Path.Combine(directory, $"{Prefix}{epoch.DagEpoch}-{seed}{(BitConverter.IsLittleEndian ? "" : ".be")}");
    }

    /// <summary>
    /// The dataset of the epoch, or null when there is no file or it is not that dataset: its size, its header and
    /// a sample of its items, computed from <paramref name="cache"/>, are checked.
    /// </summary>
    public EthashDataSet? TryLoad(EtchashCacheEpoch epoch, ulong dataSize, IEthashDataSet cache)
    {
        string path = PathOf(epoch);
        try
        {
            if (!File.Exists(path)) return null;

            using SafeFileHandle file = File.OpenHandle(path, options: FileOptions.SequentialScan);
            uint[] magic = new uint[Magic.Length];
            if (RandomAccess.GetLength(file) == HeaderBytes + (long)dataSize)
            {
                ReadExactly(file, magic, 0);
                if (magic.AsSpan().SequenceEqual(Magic))
                {
                    EthashDataSet dataSet = new(dataSize, data => ReadExactly(file, data, HeaderBytes));
                    if (HasItemsOf(cache, dataSet, dataSize)) return dataSet;
                }
            }

            if (logger.IsWarn) logger.Warn($"{path} is not the Etchash dataset of epoch {epoch.DagEpoch}, building it again");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (logger.IsWarn) logger.Warn($"Could not read the Etchash dataset {path}: {e.Message}");
        }

        return null;
    }

    /// <summary>
    /// Writes the dataset under a temporary name first, so an interrupted write leaves no dataset, and then deletes
    /// those of the epochs before the previous one.
    /// </summary>
    public void Save(EtchashCacheEpoch epoch, EthashDataSet dataSet)
    {
        string path = PathOf(epoch);
        string temporary = path + ".tmp";
        try
        {
            Directory.CreateDirectory(directory);
            SafeFileHandle file = File.OpenHandle(temporary, FileMode.Create, FileAccess.Write, FileShare.None);
            try
            {
                using (file)
                {
                    Write(file, Magic, 0);
                    Write(file, dataSet.Data, HeaderBytes);
                    RandomAccess.FlushToDisk(file);
                }

                File.Move(temporary, path, overwrite: true);
            }
            catch
            {
                File.Delete(temporary); // On a full disk it would hold the space the node's database needs.
                throw;
            }

            if (logger.IsInfo) logger.Info($"Saved the Etchash dataset of epoch {epoch.DagEpoch} to {path}");
            DeleteBefore(epoch.DagEpoch);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (logger.IsWarn) logger.Warn($"Could not save the Etchash dataset {path}, a restart will build it again: {e.Message}");
        }
    }

    private void DeleteBefore(uint dagEpoch)
    {
        foreach (string file in Directory.EnumerateFiles(directory, Prefix + "*"))
        {
            string[] parts = Path.GetFileName(file)[Prefix.Length..].Split('-');
            if (parts.Length == 2
                && uint.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out uint epoch)
                && epoch + 1 < dagEpoch)
            {
                File.Delete(file);
            }
        }
    }

    private static bool HasItemsOf(IEthashDataSet cache, EthashDataSet dataSet, ulong dataSize)
    {
        uint items = (uint)(dataSize / EthashBase.HashBytes);
        Span<uint> expected = stackalloc uint[EthashBase.WordsInHash];
        Span<uint> actual = stackalloc uint[EthashBase.WordsInHash];
        for (int i = 0; i < CheckedItems; i++)
        {
            uint item = i == 0 ? items - 1 : (uint)Random.Shared.NextInt64(items);
            cache.CalcDataSetItem(item, expected);
            dataSet.CalcDataSetItem(item, actual);
            if (!actual.SequenceEqual(expected)) return false;
        }

        return true;
    }

    private static long HeaderBytes => Magic.Length * sizeof(uint);

    // In chunks: a span holds at most 2 GiB of bytes, which the datasets outgrow.
    private const int ChunkWords = 1 << 24;

    private static void Write(SafeFileHandle file, ReadOnlySpan<uint> words, long offset)
    {
        for (; !words.IsEmpty; words = words[Math.Min(ChunkWords, words.Length)..])
        {
            ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(words[..Math.Min(ChunkWords, words.Length)]);
            RandomAccess.Write(file, bytes, offset);
            offset += bytes.Length;
        }
    }

    private static void ReadExactly(SafeFileHandle file, Span<uint> words, long offset)
    {
        for (; !words.IsEmpty; words = words[Math.Min(ChunkWords, words.Length)..])
        {
            Span<byte> bytes = MemoryMarshal.AsBytes(words[..Math.Min(ChunkWords, words.Length)]);
            while (!bytes.IsEmpty)
            {
                int read = RandomAccess.Read(file, bytes, offset);
                if (read == 0) throw new EndOfStreamException("the file is truncated");
                bytes = bytes[read..];
                offset += read;
            }
        }
    }
}
