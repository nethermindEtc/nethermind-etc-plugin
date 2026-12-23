// SPDX-FileCopyrightText: 2025 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Threading.Tasks;

namespace Nethermind.EthereumClassic;

/// <summary>
/// The full dataset of an epoch, computed once from its cache, so a hash reads its 128 items instead of computing
/// each from 256 cache items.
/// </summary>
internal sealed class EthashDataSet : IEthashDataSet
{
    private readonly uint[] _data;

    public EthashDataSet(ulong dataSize, IEthashDataSet cache, int threads)
    {
        long items = (long)(dataSize / EthashBase.HashBytes);
        _data = Allocate(dataSize);
        Parallel.For(0, items, new ParallelOptions { MaxDegreeOfParallelism = threads },
            i => cache.CalcDataSetItem((uint)i, Item(i)));
    }

    /// <summary>A dataset computed before, which <paramref name="read"/> writes into the array it is given.</summary>
    public EthashDataSet(ulong dataSize, Action<uint[]> read)
    {
        _data = Allocate(dataSize);
        read(_data);
    }

    public ReadOnlySpan<uint> Data => _data;

    public void CalcDataSetItem(uint i, Span<uint> item) => Item(i).CopyTo(item);

    private static uint[] Allocate(ulong dataSize) =>
        GC.AllocateUninitializedArray<uint>(checked((int)(dataSize / EthashBase.WordBytes)));

    private Span<uint> Item(long i) => _data.AsSpan((int)(i * EthashBase.WordsInHash), EthashBase.WordsInHash);

    public void Dispose() { }
}
