// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;

namespace Nethermind.EthereumClassic.GenesisFormat;

/// <summary>Recognises and reads a genesis file in the Ethereum Classic genesis format.</summary>
internal static class EtcGenesisFormat
{
    /// <summary>
    /// The <c>config</c> of <paramref name="json"/> when it is in this format, an object whose <c>config</c> has a fork
    /// key only this format has (<c>homesteadBlock</c> is also a key of the go-ethereum format) with a JSON integer;
    /// otherwise, and when it is not JSON, <see langword="null"/>. The keys it does not know are ignored, and those of
    /// a file in another format are not read.
    /// </summary>
    /// <exception cref="InvalidDataException">
    /// The file is in this format and has no <c>chainId</c>, or a key it knows has a value the format does not allow.
    /// </exception>
    public static EtcGenesisConfig? Read(ReadOnlySpan<byte> json)
    {
        JsonDocument document;
        try
        {
            // The options with which Nethermind tells a genesis file from a chainspec.
            Utf8JsonReader reader = new(json, new JsonReaderOptions { AllowTrailingCommas = true, MaxDepth = 4096 });
            document = JsonDocument.ParseValue(ref reader);
        }
        catch (JsonException)
        {
            return null;
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("config", out JsonElement config)
                || config.ValueKind != JsonValueKind.Object
                || !EtcForks.All.Any(f => f.Fork != EtcFork.Homestead
                    && config.TryGetProperty(f.ConfigKey, out JsonElement block) && block.ValueKind == JsonValueKind.Number))
            {
                return null;
            }

            Dictionary<EtcFork, ulong> forks = [];
            foreach (EtcForkKeys fork in EtcForks.All)
            {
                if (Integer(config, fork.ConfigKey, minimum: 0) is { } block) forks[fork.Fork] = block;
            }

            ulong chainId = Integer(config, "chainId", minimum: 1)
                ?? throw new InvalidDataException("A genesis file in the Ethereum Classic genesis format needs config.chainId.");
            return new EtcGenesisConfig(
                chainId,
                Integer(config, "networkId", minimum: 0) ?? chainId,
                Integer(config, "ecip1017EraRounds", minimum: 1) ?? EtcGenesisConfig.DefaultEcip1017EraRounds,
                forks);
        }
    }

    /// <summary>The JSON integer <paramref name="key"/> of <paramref name="config"/>, or <see langword="null"/> when absent.</summary>
    private static ulong? Integer(JsonElement config, string key, ulong minimum)
    {
        if (!config.TryGetProperty(key, out JsonElement value)) return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetUInt64(out ulong number) && number >= minimum) return number;

        throw new InvalidDataException(
            $"config.{key} of a genesis file in the Ethereum Classic genesis format is not an integer from {minimum} to {ulong.MaxValue}: {value.GetRawText()}");
    }
}
