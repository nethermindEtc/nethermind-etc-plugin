// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using Nethermind.Core;
using Nethermind.Core.Crypto;
using Nethermind.Crypto;
using Nethermind.Int256;
using Nethermind.Serialization.Rlp;

namespace Nethermind.EthereumClassic;

/// <summary>
/// A header that carries <c>baseFeePerGas</c>, as every header does from ECIP-1131 on, where it is zero.
/// </summary>
/// <remarks>
/// <see cref="BlockHeader"/> does not record whether the field is present, and Nethermind leaves a zero base fee out
/// of the encoding and of the hash. This type keeps it in both, through <see cref="EtcHeaderDecoder"/>.
/// </remarks>
public sealed class EtcBlockHeader : BlockHeader, IHashResolver
{
    public EtcBlockHeader(
        Hash256 parentHash,
        Hash256 unclesHash,
        Address beneficiary,
        in UInt256 difficulty,
        ulong number,
        ulong gasLimit,
        ulong timestamp,
        byte[] extraData)
        : base(parentHash, unclesHash, beneficiary, difficulty, number, gasLimit, timestamp, extraData)
    {
    }

    /// <summary>A copy of <paramref name="header"/>, which has none of the fields ETC does not adopt.</summary>
    public static EtcBlockHeader From(BlockHeader header) =>
        new(header.ParentHash!, header.UnclesHash!, header.Beneficiary!, header.Difficulty, header.Number,
            header.GasLimit, header.Timestamp, header.ExtraData)
        {
            Author = header.Author,
            StateRoot = header.StateRoot,
            TxRoot = header.TxRoot,
            ReceiptsRoot = header.ReceiptsRoot,
            Bloom = header.Bloom,
            GasUsed = header.GasUsed,
            MixHash = header.MixHash,
            Nonce = header.Nonce,
            BaseFeePerGas = header.BaseFeePerGas,
            TotalDifficulty = header.TotalDifficulty,
            Hash = header.Hash,
        };

    public override BlockHeader CloneForProcessing()
    {
        EtcBlockHeader clone = new(ParentHash!, UnclesHash!, Beneficiary!, Difficulty, Number, GasLimit, Timestamp, ExtraData);
        CopyProcessingFields(clone);
        return clone;
    }

    public ValueHash256 CalculateHash(RlpBehaviors behaviors = RlpBehaviors.None) =>
        EtcHeaderDecoder.Instance.ComputeValueHash(this, behaviors);
}
