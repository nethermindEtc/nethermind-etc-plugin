// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Nethermind.Logging;
using Nethermind.Serialization.Json;
using Nethermind.Specs.ChainSpecStyle;

namespace Nethermind.EthereumClassic.Eces.Test;

/// <summary>
/// The chain specifications of the networks the ECES fixtures name, derived from the plugin's mainnet chainspec.
/// </summary>
/// <remarks>
/// A fork network, such as <c>Atlantis</c>, runs mainnet's rules of that fork from genesis: every activation up to
/// the fork's moves to block 0 and every later one out of reach. A transition network, such as
/// <c>AtlantisToAghartaAt5</c>, moves the second fork's activations to block 5. The ECES fixtures name the forks
/// after their mainnet activation blocks, read here from the chainspec keys that activate them.
/// </remarks>
public static partial class EtcNetworks
{
    /// <summary>The block at which a transition network activates its second fork.</summary>
    private const ulong TransitionBlock = 5;

    /// <summary>
    /// Where a later fork's activations move, past any block a fixture reaches.
    /// </summary>
    private const ulong Never = 1UL << 48;

    /// <summary>The forks of Ethereum Classic mainnet in activation order, with the chainspec key activating each.</summary>
    public static readonly (string Name, string ActivationKey)[] Forks =
    [
        ("Frontier", ""),
        ("Homestead", "homesteadTransition"),
        ("GasReprice", "eip150Transition"),
        ("DieHard", "eip160Transition"),
        ("Gotham", "gothamTransition"),
        ("DefuseDifficultyBomb", "ecip1041Transition"),
        ("Atlantis", "eip161abcTransition"),
        ("Agharta", "eip145Transition"),
        ("Phoenix", "eip2200Transition"),
        ("Thanos", "ecip1099Transition"),
        ("Magneto", "eip2929Transition"),
        ("Mystique", "eip3529Transition"),
        ("Spiral", "eip3855Transition"),
        ("Wasp", "ecip1131Transition"),
    ];

    private static readonly Lazy<string> MainnetJson = new(() => WithWasp(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "classic.json"))));

    private static readonly ConcurrentDictionary<string, string> RebasedJson = new();

    /// <summary>The chain specification of Ethereum Classic mainnet.</summary>
    public static ChainSpec Mainnet() => Load(MainnetJson.Value);

    /// <summary>The fork active at <paramref name="block"/> on mainnet.</summary>
    public static string MainnetForkAt(ulong block)
    {
        JsonObject mainnet = JsonNode.Parse(MainnetJson.Value)!.AsObject();
        int fork = Forks.Length - 1;
        while (Activation(mainnet, fork) > block) fork--;
        return Forks[fork].Name;
    }

    /// <summary>The chain specification of the fixture network <paramref name="network"/>.</summary>
    /// <exception cref="ArgumentException">The network is neither a fork nor a transition between consecutive forks.</exception>
    public static ChainSpec ForNetwork(string network) => Load(RebasedJson.GetOrAdd(network, Rebase));

    private static string Rebase(string network)
    {
        JsonObject mainnet = JsonNode.Parse(MainnetJson.Value)!.AsObject();
        (ulong from, ulong to) = ActivationRange(network, mainnet);

        JsonObject rebased = mainnet.DeepClone().AsObject();
        // The fixtures carry their own genesis and accounts, and run no network.
        rebased["accounts"] = new JsonObject();
        rebased["nodes"] = new JsonArray();

        RebaseTransitions(rebased["params"]!.AsObject(), from, to);
        JsonObject engineParams = EngineParams(rebased);
        RebaseTransitions(engineParams, from, to);
        if (engineParams["difficultyBombDelays"] is JsonObject delays)
        {
            engineParams["difficultyBombDelays"] = RebaseKeys(delays, from, to);
        }

        return rebased.ToJsonString();
    }

    /// <summary>The mainnet activation blocks of the first and second fork of <paramref name="network"/>.</summary>
    private static (ulong From, ulong To) ActivationRange(string network, JsonObject mainnet)
    {
        Match transition = TransitionName().Match(network);
        if (!transition.Success)
        {
            ulong activation = Activation(mainnet, ForkIndex(network, network));
            return (activation, activation);
        }

        if (transition.Groups["block"].Value != TransitionBlock.ToString())
        {
            throw new ArgumentException($"{network} activates its second fork at another block than {TransitionBlock}", nameof(network));
        }

        int first = ForkIndex(transition.Groups["from"].Value, network);
        ulong from = Activation(mainnet, first);
        int second = ForkIndex(transition.Groups["to"].Value, network);
        if (second != first + 1)
        {
            throw new ArgumentException($"{network} is not a transition between consecutive forks", nameof(network));
        }

        return (from, Activation(mainnet, second));
    }

    [GeneratedRegex("^(?<from>[A-Za-z]+?)To(?<to>[A-Za-z]+)At(?<block>[0-9]+)$")]
    private static partial Regex TransitionName();

    private static int ForkIndex(string fork, string network)
    {
        int index = Array.FindIndex(Forks, f => f.Name == fork);
        return index >= 0 ? index : throw new ArgumentException($"Unknown fork {fork} in network {network}", nameof(network));
    }

    private static ulong Activation(JsonObject mainnet, int fork)
    {
        string key = Forks[fork].ActivationKey;
        if (key.Length == 0)
        {
            return 0;
        }

        JsonNode? value = mainnet["params"]![key] ?? EngineParams(mainnet)[key];
        return value is null
            ? throw new InvalidOperationException($"The mainnet chainspec has no {key}, which activates {Forks[fork].Name}")
            : ParseBlock(value);
    }

    /// <summary>
    /// Mainnet has not scheduled Wasp (ECIP-1132): its activations are added out of reach, where the fixture networks
    /// that run it move them from.
    /// </summary>
    private static string WithWasp(string mainnetJson)
    {
        JsonObject mainnet = JsonNode.Parse(mainnetJson)!.AsObject();
        JsonObject parameters = mainnet["params"]!.AsObject();
        foreach (string key in (string[])["eip1153Transition", "eip5656Transition", "eip6780Transition", "eip7702Transition"])
        {
            parameters[key] = ToHex(Never);
        }

        EngineParams(mainnet)["ecip1131Transition"] = ToHex(Never);
        return mainnet.ToJsonString();
    }

    private static JsonObject EngineParams(JsonObject chainSpec) =>
        chainSpec["engine"]!["Etchash"]!["params"]!.AsObject();

    /// <summary>
    /// Moves every activation (a key ending in <c>Transition</c>) at or below <paramref name="from"/> to block 0,
    /// every one above it and at or below <paramref name="to"/> to <see cref="TransitionBlock"/>, and the later
    /// ones to <see cref="Never"/>.
    /// </summary>
    private static void RebaseTransitions(JsonObject parameters, ulong from, ulong to)
    {
        foreach (string key in parameters.Select(p => p.Key).ToArray())
        {
            if (key.EndsWith("Transition", StringComparison.Ordinal) && parameters[key] is { } value)
            {
                parameters[key] = ToHex(RebaseBlock(ParseBlock(value), from, to) ?? Never);
            }
        }
    }

    private static JsonObject RebaseKeys(JsonObject byBlock, ulong from, ulong to)
    {
        JsonObject rebased = new();
        foreach ((string key, JsonNode? value) in byBlock)
        {
            if (RebaseBlock(ParseBlock(key), from, to) is { } block)
            {
                rebased[ToHex(block)] = value?.DeepClone();
            }
        }

        return rebased;
    }

    private static ulong? RebaseBlock(ulong block, ulong from, ulong to) =>
        block <= from ? 0 : block <= to ? TransitionBlock : null;

    private static ulong ParseBlock(JsonNode value) => ParseBlock(value.GetValue<string>());

    private static ulong ParseBlock(string value) =>
        value.StartsWith("0x", StringComparison.Ordinal) ? Convert.ToUInt64(value[2..], 16) : ulong.Parse(value);

    private static string ToHex(ulong value) => $"0x{value:x}";

    private static ChainSpec Load(string json) =>
        new ChainSpecLoader(new EthereumJsonSerializer(), LimboLogs.Instance).Load(new MemoryStream(Encoding.UTF8.GetBytes(json)));
}
