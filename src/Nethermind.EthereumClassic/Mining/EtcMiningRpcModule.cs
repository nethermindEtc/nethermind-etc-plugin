// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using Nethermind.Core;
using Nethermind.EthereumClassic.Config;
using Nethermind.Int256;
using Nethermind.JsonRpc;

namespace Nethermind.EthereumClassic.Mining;

internal sealed class EtcMiningRpcModule(
    EtcMiningMode mode,
    Address coinbase,
    MiningHashrateTracker hashrates,
    ITimestamper timestamper) : IEtcMiningRpcModule
{
    public ResultWrapper<UInt256> eth_hashrate() =>
        ResultWrapper<UInt256>.Success(hashrates.GetTotal(timestamper.UnixTime.MillisecondsLong));

    // Manual mode seals only on evm_mine, so the node is not mining between calls.
    public ResultWrapper<bool> eth_mining() =>
        ResultWrapper<bool>.Success(mode is EtcMiningMode.Local or EtcMiningMode.Remote);

    public ResultWrapper<Address> eth_coinbase() => ResultWrapper<Address>.Success(coinbase);
}
