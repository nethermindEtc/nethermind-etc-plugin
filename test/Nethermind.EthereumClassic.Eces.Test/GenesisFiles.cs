// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;

namespace Nethermind.EthereumClassic.Eces.Test;

/// <summary>
/// The genesis files of mainnet and Mordor in the Ethereum Classic genesis format: their genesis fields and fork
/// blocks as written here, and as <c>alloc</c> the accounts of the plugin's preset of the network.
/// </summary>
internal static class GenesisFiles
{
    public static JsonObject Mainnet() => File(
        "classic.json",
        new JsonObject
        {
            ["chainId"] = 61,
            ["networkId"] = 1,
            ["homesteadBlock"] = 1_150_000,
            ["gasRepriceBlock"] = 2_500_000,
            ["dieHardBlock"] = 3_000_000,
            ["gothamBlock"] = 5_000_000,
            ["defuseDifficultyBombBlock"] = 5_900_000,
            ["atlantisBlock"] = 8_772_000,
            ["aghartaBlock"] = 9_573_000,
            ["phoenixBlock"] = 10_500_839,
            ["thanosBlock"] = 11_700_000,
            ["magnetoBlock"] = 13_189_133,
            ["mystiqueBlock"] = 14_525_000,
            ["spiralBlock"] = 19_250_000,
            ["ecip1017EraRounds"] = 5_000_000,
        },
        nonce: "0x42",
        timestamp: "0x0",
        extraData: "0x11bbe8db4e347b4e8c937c1c8370e4b5ed33adb3db69cbdb7a38e1e50b1b82fa",
        gasLimit: "0x1388",
        difficulty: "0x400000000");

    public static JsonObject Mordor() => File(
        "mordor.json",
        new JsonObject
        {
            ["chainId"] = 63,
            ["networkId"] = 7,
            ["homesteadBlock"] = 0,
            ["gasRepriceBlock"] = 0,
            ["dieHardBlock"] = 0,
            ["gothamBlock"] = 0,
            ["defuseDifficultyBombBlock"] = 0,
            ["atlantisBlock"] = 0,
            ["aghartaBlock"] = 301_243,
            ["phoenixBlock"] = 999_983,
            ["thanosBlock"] = 2_520_000,
            ["magnetoBlock"] = 3_985_893,
            ["mystiqueBlock"] = 5_520_000,
            ["spiralBlock"] = 9_957_000,
            ["ecip1017EraRounds"] = 2_000_000,
        },
        nonce: "0x0",
        timestamp: "0x5d9676db",
        extraData: "0x70686f656e697820636869636b656e206162737572642062616e616e61",
        gasLimit: "0x2fefd8",
        difficulty: "0x20000");

    /// <summary>The genesis file of wasp-devnet-0, as the etc-clients devnets repository publishes it.</summary>
    public static JsonObject WaspDevnet0() => new()
    {
        ["config"] = new JsonObject
        {
            ["chainId"] = 655_271_796,
            ["networkId"] = 655_271_796,
            ["homesteadBlock"] = 0,
            ["gasRepriceBlock"] = 0,
            ["dieHardBlock"] = 0,
            ["gothamBlock"] = 0,
            ["defuseDifficultyBombBlock"] = 0,
            ["atlantisBlock"] = 0,
            ["aghartaBlock"] = 0,
            ["phoenixBlock"] = 0,
            ["thanosBlock"] = 0,
            ["magnetoBlock"] = 0,
            ["mystiqueBlock"] = 0,
            ["spiralBlock"] = 0,
            ["waspBlock"] = 100,
            ["ecip1017EraRounds"] = 5_000_000,
        },
        ["nonce"] = "0x0",
        ["timestamp"] = "0x6b25c900",
        ["extraData"] = "0x776173702d6465766e65742d30",
        ["gasLimit"] = "0x7a1200",
        ["difficulty"] = "0x1000000",
        ["mixhash"] = $"0x{new string('0', 64)}",
        ["coinbase"] = $"0x{new string('0', 40)}",
        ["alloc"] = new JsonObject(),
    };

    private static JsonObject File(
        string preset, JsonObject config, string nonce, string timestamp, string extraData, string gasLimit, string difficulty) =>
        new()
        {
            ["config"] = config,
            ["nonce"] = nonce,
            ["timestamp"] = timestamp,
            ["extraData"] = extraData,
            ["gasLimit"] = gasLimit,
            ["difficulty"] = difficulty,
            ["mixhash"] = $"0x{new string('0', 64)}",
            ["coinbase"] = $"0x{new string('0', 40)}",
            ["alloc"] = Alloc(preset),
        };

    /// <summary>The accounts of <paramref name="preset"/> as an EIP-7949 <c>alloc</c>.</summary>
    private static JsonObject Alloc(string preset)
    {
        JsonObject alloc = [];
        JsonNode chainSpec = JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, preset)))!;
        foreach ((string address, JsonNode? account) in chainSpec["accounts"]?.AsObject() ?? [])
        {
            alloc[address.StartsWith("0x", StringComparison.Ordinal) ? address : $"0x{address}"] =
                new JsonObject { ["balance"] = Hex(account!["balance"]!.GetValue<string>()) };
        }

        return alloc;
    }

    private static string Hex(string balance) =>
        balance.StartsWith("0x", StringComparison.Ordinal)
            ? balance
            : $"0x{BigInteger.Parse(balance, CultureInfo.InvariantCulture).ToString("x", CultureInfo.InvariantCulture).TrimStart('0').PadLeft(1, '0')}";
}
