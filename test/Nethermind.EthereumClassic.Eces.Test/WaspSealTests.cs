// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using Nethermind.Core;
using Nethermind.Core.Crypto;
using Nethermind.Int256;
using Nethermind.Logging;
using Nethermind.Serialization.Rlp;
using NUnit.Framework;

namespace Nethermind.EthereumClassic.Eces.Test;

[TestFixture]
public class WaspSealTests
{
    // The seal covers the fields before mixHash and nonce and, from Wasp on, baseFeePerGas, which is 0.
    [Test]
    public void Seals_the_base_fee_of_zero_of_a_Wasp_header()
    {
        EtcBlockHeader header = new(Keccak.Zero, Keccak.OfAnEmptySequenceRlp, Address.Zero, UInt256.One, 100, 8_000_000, 1_797_639_700, [])
        {
            StateRoot = Keccak.EmptyTreeHash,
            TxRoot = Keccak.EmptyTreeHash,
            ReceiptsRoot = Keccak.EmptyTreeHash,
            Bloom = Bloom.Empty,
            BaseFeePerGas = UInt256.Zero,
            Nonce = 7,
        };
        // As London encodes it: the 15 fields of the seal and the base fee, even at zero.
        Hash256 sealHash = Keccak.Compute(new HeaderDecoder().Encode(header, RlpBehaviors.ForSealing | RlpBehaviors.Eip1559Header));
        using EthashCache cache = new(EthashBase.GetCacheSize(0), EthashBase.GetSeedHash(0).Bytes);
        (byte[]? mixHash, _, _) = EthashBase.Hashimoto(EthashBase.GetDataSize(0), cache, sealHash, null, header.Nonce);
        header.MixHash = new Hash256(mixHash!);

        Assert.That(new Etchash(LimboLogs.Instance, ecip1099Transition: 0).Validate(header), Is.True);
    }
}
