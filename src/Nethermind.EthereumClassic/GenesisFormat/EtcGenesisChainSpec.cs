// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Text.Json;
using Nethermind.Api;
using Nethermind.Config;
using Nethermind.Core;
using Nethermind.Logging;
using Nethermind.Serialization.Json;
using Nethermind.Specs.ChainSpecStyle;

namespace Nethermind.EthereumClassic.GenesisFormat;

/// <summary>Gives a genesis file in the Ethereum Classic genesis format the consensus rules of its forks.</summary>
/// <remarks>
/// Nethermind loads the chainspec before any plugin, with no way to add a format, and it reads a file with a
/// <c>config</c> as a geth genesis with the Ethash engine. A plugin is built before Nethermind asks any plugin
/// whether it is enabled, so <see cref="EthereumClassicPlugin"/> replaces the rules of that chainspec in place from
/// its constructor, and the Etchash engine it then has enables this plugin and no other consensus plugin. The
/// accounts stay as Nethermind read them, and the genesis block keeps the fields of the format.
/// </remarks>
internal static class EtcGenesisChainSpec
{
    private static readonly EthereumJsonSerializer Serializer = new();

    /// <summary>
    /// Replaces the consensus rules of <paramref name="chainSpec"/> with those of the file
    /// <see cref="IInitConfig.ChainSpecPath"/> names when the file is in this format.
    /// </summary>
    /// <returns>Whether the file is in this format.</returns>
    public static bool TryReplace(ChainSpec chainSpec, IInitConfig initConfig)
    {
        if (ResolveFile(initConfig.ChainSpecPath) is not { } path) return false;
        if (EtcGenesisFormat.Read(File.ReadAllBytes(path)) is not { } config) return false;

        ChainSpec rules = Load(config, Path.GetFileNameWithoutExtension(path));
        foreach (PropertyInfo property in typeof(ChainSpec).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.CanWrite && property.Name is not (nameof(ChainSpec.Genesis) or nameof(ChainSpec.Allocations)))
            {
                property.SetValue(chainSpec, property.GetValue(rules));
            }
        }

        chainSpec.Genesis = new Block(HeaderOfTheFormat(chainSpec.Genesis!.Header));
        if (initConfig.NetworkId is { } networkId) chainSpec.NetworkId = networkId;
        return true;
    }

    private static ChainSpec Load(EtcGenesisConfig config, string name)
    {
        byte[] translated = JsonSerializer.SerializeToUtf8Bytes(EtcGenesisTranslator.ToChainSpec(config, name));
        ChainSpec chainSpec = new ChainSpecLoader(Serializer, LimboLogs.Instance)
            .Load(new MemoryStream(translated));
        UnsetAbsentForks(chainSpec, config);
        return chainSpec;
    }

    /// <summary>
    /// The fields of <paramref name="read"/> the genesis header of the format has. Nethermind also sets those of later
    /// forks of Ethereum, such as the base fee, from keys the format ignores.
    /// </summary>
    private static BlockHeader HeaderOfTheFormat(BlockHeader read) =>
        new(read.ParentHash!, read.UnclesHash!, read.Beneficiary!, read.Difficulty, read.Number, read.GasLimit, read.Timestamp, read.ExtraData)
        {
            Author = read.Author,
            Hash = read.Hash,
            Bloom = read.Bloom,
            MixHash = read.MixHash,
            Nonce = read.Nonce,
            ReceiptsRoot = read.ReceiptsRoot,
            StateRoot = read.StateRoot,
            TxRoot = read.TxRoot,
        };

    /// <summary>
    /// Nethermind's chainspec loader activates EIP-150, EIP-155, EIP-160 and EIP-161 at genesis when the chainspec
    /// leaves them out; a fork the file leaves out never activates.
    /// </summary>
    /// <remarks>
    /// The other keys of <c>params</c> the file leaves out never activate because the geth genesis loader marks the
    /// chainspec it loads, which <see cref="TryReplace"/> changes in place, with the internal
    /// <c>ChainSpec.UnsetPreMergeForksNeverActivate</c>, which no public property copies over.
    /// </remarks>
    private static void UnsetAbsentForks(ChainSpec chainSpec, EtcGenesisConfig config)
    {
        ChainParameters parameters = chainSpec.Parameters;
        parameters.Eip150Transition = config.ActivationOf(EtcFork.GasReprice);
        parameters.Eip155Transition = config.ActivationOf(EtcFork.DieHard);
        parameters.Eip160Transition = config.ActivationOf(EtcFork.DieHard);
        parameters.Eip161abcTransition = config.ActivationOf(EtcFork.Atlantis);
        parameters.Eip161dTransition = config.ActivationOf(EtcFork.Atlantis);
        chainSpec.TangerineWhistleBlockNumber = parameters.Eip150Transition;
        chainSpec.SpuriousDragonBlockNumber = parameters.Eip160Transition;
    }

    /// <summary>
    /// The file Nethermind's <see cref="ChainSpecFileLoader"/> reads for <paramref name="chainSpecPath"/>, or
    /// <see langword="null"/> when it reads one of its own chainspecs or a compressed file.
    /// </summary>
    private static string? ResolveFile(string chainSpecPath)
    {
        string fileName = Path.GetExtension(chainSpecPath) == "" ? $"{chainSpecPath}.json" : chainSpecPath;
        if (Path.GetExtension(fileName) != ".json") return null;

        string resource = $"Nethermind.Config.{(fileName.Contains('/') ? "" : "chainspec/")}{fileName}".Replace('/', '.');
        using (Stream? embedded = typeof(IConfig).Assembly.GetManifestResourceStream(resource))
        {
            if (embedded is not null) return null;
        }

        string path = fileName.GetApplicationResourcePath();
        return File.Exists(path) ? path : null;
    }
}
