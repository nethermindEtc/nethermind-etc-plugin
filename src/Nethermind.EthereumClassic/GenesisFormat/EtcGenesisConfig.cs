// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

namespace Nethermind.EthereumClassic.GenesisFormat;

/// <summary>The <c>config</c> of a genesis file in the Ethereum Classic genesis format.</summary>
/// <param name="Forks">The activation block of each fork the file sets.</param>
internal sealed record EtcGenesisConfig(
    ulong ChainId,
    ulong NetworkId,
    ulong Ecip1017EraRounds,
    IReadOnlyDictionary<EtcFork, ulong> Forks)
{
    public const ulong DefaultEcip1017EraRounds = 5_000_000;

    public ulong? ActivationOf(EtcFork fork) => Forks.TryGetValue(fork, out ulong block) ? block : null;
}
