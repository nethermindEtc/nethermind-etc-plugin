// SPDX-FileCopyrightText: 2025 Demerzel Solutions Limited
// SPDX-License-Identifier: LGPL-3.0-only

using Nethermind.Core;
using Nethermind.Int256;
using Nethermind.JsonRpc;
using Nethermind.JsonRpc.Modules;

namespace Nethermind.EthereumClassic.Mining;

/// <summary>
/// RPC methods on the node's mining, registered whenever <c>EtcMining.Mode</c> is not None. <c>eth_coinbase</c>
/// replaces the one of Nethermind's eth module, which always returns the zero address.
/// </summary>
[RpcModule(ModuleType.Eth)]
public interface IEtcMiningRpcModule : IRpcModule
{
    /// <summary>
    /// Returns the hashrate of the node's miners: the local miner's in Local and Manual modes, the combined hashrate
    /// external miners most recently reported in Remote mode.
    /// </summary>
    /// <returns>The hashrate in hashes per second.</returns>
    [JsonRpcMethod(
        IsImplemented = true,
        Description = "Returns the hashrate of the node's local miner or of the external miners that report to it.",
        ExampleResponse = "0x38a")]
    ResultWrapper<UInt256> eth_hashrate();

    /// <summary>
    /// Returns whether the node is mining: searching for nonces itself in Local mode, or producing work for external
    /// miners in Remote mode.
    /// </summary>
    /// <returns>True in Local and Remote modes.</returns>
    [JsonRpcMethod(
        IsImplemented = true,
        Description = "Returns whether the node is mining.",
        ExampleResponse = "true")]
    ResultWrapper<bool> eth_mining();

    /// <summary>
    /// Returns the address that receives the rewards of the blocks the node mines, <c>EtcMining.Coinbase</c>.
    /// </summary>
    /// <returns>The coinbase address.</returns>
    [JsonRpcMethod(
        IsImplemented = true,
        Description = "Returns the address that receives the rewards of the blocks the node mines.",
        ExampleResponse = "0x00000000000000000000000000000000000000aa")]
    ResultWrapper<Address> eth_coinbase();
}
