// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;

namespace Nethermind.EthereumClassic.GenesisFormat;

/// <summary>
/// Translates the <c>config</c> of a genesis file in the Ethereum Classic genesis format into a chainspec of the
/// style of the plugin's <c>classic.json</c> and <c>mordor.json</c>, with the <c>Etchash</c> engine.
/// </summary>
/// <remarks>
/// Each fork key sets the chainspec keys of <see cref="EtcForks.All"/>; a fork the file leaves out sets none of them,
/// and never activates. The rules derived from the fork keys (the difficulty bomb of
/// ECIP-1010 and ECIP-1041, the eras of ECIP-1017, Etchash) follow from the engine keys.
/// </remarks>
internal static class EtcGenesisTranslator
{
    /// <summary>
    /// The chainspec of <paramref name="config"/>: its consensus rules only, with no genesis block and no accounts,
    /// which Nethermind reads from the file as it reads any genesis file.
    /// </summary>
    public static JsonObject ToChainSpec(EtcGenesisConfig config, string name)
    {
        JsonObject engine = new()
        {
            ["difficultyBoundDivisor"] = Hex(0x800),
            ["ecip1017EraRounds"] = Hex(config.Ecip1017EraRounds),
        };

        JsonObject parameters = new()
        {
            ["gasLimitBoundDivisor"] = Hex(0x400),
            ["maximumExtraDataSize"] = Hex(32),
            ["minGasLimit"] = Hex(0x1388),
            ["networkID"] = Hex(config.NetworkId),
            ["chainId"] = Hex(config.ChainId),
            ["maxCodeSize"] = Hex(0x6000),
        };

        foreach ((EtcFork fork, ulong block) in config.Forks)
        {
            foreach (string key in EtcForks.All[(int)fork].Params) parameters[key] = Hex(block);
            foreach (string key in EtcForks.All[(int)fork].Engine) engine[key] = Hex(block);
        }

        return new JsonObject
        {
            ["name"] = name,
            ["engine"] = new JsonObject { ["Etchash"] = new JsonObject { ["params"] = engine } },
            ["params"] = parameters,
        };
    }

    private static string Hex(ulong value) => $"0x{value:x}";
}
