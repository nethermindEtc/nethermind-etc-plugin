// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

namespace Nethermind.EthereumClassic.GenesisFormat;

/// <summary>The forks of the Ethereum Classic genesis format after Frontier, in activation order.</summary>
internal enum EtcFork
{
    Homestead,
    GasReprice,
    DieHard,
    Gotham,
    DefuseDifficultyBomb,
    Atlantis,
    Agharta,
    Phoenix,
    Thanos,
    Magneto,
    Mystique,
    Spiral,
    Wasp,
}

/// <summary>
/// A fork's key in <c>config</c>, and the keys its block sets in <c>params</c> and in the <c>Etchash</c> engine of
/// a chainspec like <c>classic.json</c>.
/// </summary>
internal sealed record EtcForkKeys(EtcFork Fork, string ConfigKey, string[] Params, string[] Engine);

internal static class EtcForks
{
    /// <summary>The keys of each fork, in the order of <see cref="EtcFork"/>.</summary>
    public static readonly IReadOnlyList<EtcForkKeys> All =
    [
        new(EtcFork.Homestead, "homesteadBlock", [], ["homesteadTransition"]),
        new(EtcFork.GasReprice, "gasRepriceBlock", ["eip150Transition"], []),
        new(EtcFork.DieHard, "dieHardBlock", ["eip155Transition", "eip160Transition"], ["dieHardTransition"]),
        new(EtcFork.Gotham, "gothamBlock", [], ["gothamTransition"]),
        new(EtcFork.DefuseDifficultyBomb, "defuseDifficultyBombBlock", [], ["ecip1041Transition"]),
        new(EtcFork.Atlantis, "atlantisBlock",
        [
            "eip161abcTransition", "eip161dTransition", "maxCodeSizeTransition", "eip140Transition", "eip211Transition",
            "eip214Transition", "eip658Transition",
        ], ["eip100bTransition"]),
        new(EtcFork.Agharta, "aghartaBlock", ["eip145Transition", "eip1014Transition", "eip1052Transition"], []),
        new(EtcFork.Phoenix, "phoenixBlock",
        [
            "eip152Transition", "eip1108Transition", "eip1344Transition", "eip1884Transition", "eip2028Transition",
            "eip2200Transition",
        ], []),
        new(EtcFork.Thanos, "thanosBlock", [], ["ecip1099Transition"]),
        new(EtcFork.Magneto, "magnetoBlock", ["eip2565Transition", "eip2929Transition", "eip2930Transition"], []),
        new(EtcFork.Mystique, "mystiqueBlock", ["eip3529Transition", "eip3541Transition"], []),
        new(EtcFork.Spiral, "spiralBlock", ["eip3651Transition", "eip3855Transition", "eip3860Transition"], []),
        new(EtcFork.Wasp, "waspBlock", ["eip1153Transition", "eip5656Transition", "eip6780Transition", "eip7702Transition"], ["ecip1131Transition"]),
    ];
}
