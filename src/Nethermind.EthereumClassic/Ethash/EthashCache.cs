// SPDX-FileCopyrightText: 2022 Demerzel Solutions Limited
// SPDX-FileCopyrightText: 2025 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

// This file is a standalone copy of the EthashCache from Nethermind.Consensus.Ethash
// to enable the ETC plugin to be distributed independently without requiring InternalsVisibleTo.

using System;
using System.Buffers;
using System.Runtime.InteropServices;
using Nethermind.Crypto;

namespace Nethermind.EthereumClassic;

internal class EthashCache : IEthashDataSet
{
    private struct Bucket
    {
        public uint Item0;
        private uint Item1;
        private uint Item2;
        private uint Item3;
        private uint Item4;
        private uint Item5;
        private uint Item6;
        private uint Item7;
        private uint Item8;
        private uint Item9;
        private uint Item10;
        private uint Item11;
        private uint Item12;
        private uint Item13;
        private uint Item14;
        private uint Item15;

        public Span<uint> AsUInts()
        {
            return MemoryMarshal.Cast<Bucket, uint>(MemoryMarshal.CreateSpan(ref this, 1));
        }

        public static Bucket Xor(Bucket a, Bucket b)
        {
            Bucket result = new();
            result.Item0 = a.Item0 ^ b.Item0;
            result.Item1 = a.Item1 ^ b.Item1;
            result.Item2 = a.Item2 ^ b.Item2;
            result.Item3 = a.Item3 ^ b.Item3;
            result.Item4 = a.Item4 ^ b.Item4;
            result.Item5 = a.Item5 ^ b.Item5;
            result.Item6 = a.Item6 ^ b.Item6;
            result.Item7 = a.Item7 ^ b.Item7;
            result.Item8 = a.Item8 ^ b.Item8;
            result.Item9 = a.Item9 ^ b.Item9;
            result.Item10 = a.Item10 ^ b.Item10;
            result.Item11 = a.Item11 ^ b.Item11;
            result.Item12 = a.Item12 ^ b.Item12;
            result.Item13 = a.Item13 ^ b.Item13;
            result.Item14 = a.Item14 ^ b.Item14;
            result.Item15 = a.Item15 ^ b.Item15;
            return result;
        }
    }

    private readonly ArrayPool<Bucket> _arrayPool = ArrayPool<Bucket>.Create(1024 * 1024 * 2, 50);

    private Bucket[]? Data { get; set; }

    public uint Size { get; set; }

    public EthashCache(uint cacheSize, ReadOnlySpan<byte> seed)
    {
        uint cachePageCount = cacheSize / EthashBase.HashBytes;
        Size = cachePageCount * EthashBase.HashBytes;

        Data = _arrayPool.Rent((int)cachePageCount);
        Data[0] = MemoryMarshal.Cast<uint, Bucket>(Keccak512.ComputeToUInts(seed))[0];

        for (uint i = 1; i < cachePageCount; i++)
        {
            Keccak512.ComputeUIntsToUInts(Data[i - 1].AsUInts(), Data[i].AsUInts());
        }

        // http://www.hashcash.org/papers/memohash.pdf
        // RandMemoHash
        for (int _ = 0; _ < EthashBase.CacheRounds; _++)
        {
            for (int i = 0; i < cachePageCount; i++)
            {
                uint v = Data[i].Item0 % cachePageCount;
                long page = (i - 1 + cachePageCount) % cachePageCount;
                Data[i] = Bucket.Xor(Data[page], Data[v]);
                Span<uint> bucketAsUInts = Data[i].AsUInts();
                Keccak512.ComputeUIntsToUInts(bucketAsUInts, bucketAsUInts);
            }
        }
    }

    public void CalcDataSetItem(uint i, Span<uint> item)
    {
        uint n = Size / EthashBase.HashBytes;
        int r = EthashBase.HashBytes / EthashBase.WordBytes;

        Data![i % n].AsUInts().CopyTo(item);

        item[0] = i ^ item[0];
        Keccak512.ComputeUIntsToUInts(item, item);

        for (uint j = 0; j < EthashBase.DataSetParents; j++)
        {
            ulong cacheIndex = EthashBase.Fnv(i ^ j, item[(int)(j % r)]);
            EthashBase.Fnv(item, MemoryMarshal.Cast<Bucket, uint>(MemoryMarshal.CreateSpan(ref Data[cacheIndex % n], 1)));
        }

        Keccak512.ComputeUIntsToUInts(item, item);
    }

    private bool _isDisposed;

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;

        var data = Data;
        Data = null;
        if (data is not null)
        {
            _arrayPool.Return(data);
        }
    }
}
