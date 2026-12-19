// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using Nethermind.Core;
using Nethermind.Core.Crypto;
using Nethermind.Int256;
using Nethermind.Serialization.FluentRlp;
using Nethermind.Serialization.Rlp;

namespace Nethermind.EthereumClassic;

/// <summary>
/// <see cref="HeaderDecoder"/> that keeps whether a header carries <c>baseFeePerGas</c>: it decodes such a header as
/// an <see cref="EtcBlockHeader"/>, and encodes the field for one even when it is zero.
/// </summary>
public sealed class EtcHeaderDecoder : HeaderDecoder
{
    public static readonly EtcHeaderDecoder Instance = new();

    protected override BlockHeader DecodeSealAndCreateHeader(
        ref RlpReader decoderContext,
        Hash256 parentHash,
        Hash256 unclesHash,
        Address beneficiary,
        in UInt256 difficulty,
        ulong number,
        ulong gasLimit,
        ulong timestamp,
        byte[] extraData)
    {
        Hash256 mixHash = decoderContext.DecodeKeccak();
        ulong nonce = BinaryPrimitives.ReadUInt64BigEndian(decoderContext.ReadBytes(NonceLength));
        BlockHeader header = decoderContext.HasNext
            ? new EtcBlockHeader(parentHash, unclesHash, beneficiary, difficulty, number, gasLimit, timestamp, extraData)
            : new BlockHeader(parentHash, unclesHash, beneficiary, difficulty, number, gasLimit, timestamp, extraData);
        header.MixHash = mixHash;
        header.Nonce = nonce;
        return header;
    }

    public override void Encode(ref RlpWriter writer, BlockHeader? header, RlpBehaviors rlpBehaviors = RlpBehaviors.None) =>
        base.Encode(ref writer, header, WithBaseFee(header, rlpBehaviors));

    public override int GetLength(BlockHeader? item, RlpBehaviors rlpBehaviors) =>
        base.GetLength(item, WithBaseFee(item, rlpBehaviors));

    private static RlpBehaviors WithBaseFee(BlockHeader? header, RlpBehaviors rlpBehaviors) =>
        header is EtcBlockHeader ? rlpBehaviors | RlpBehaviors.Eip1559Header : rlpBehaviors;
}
