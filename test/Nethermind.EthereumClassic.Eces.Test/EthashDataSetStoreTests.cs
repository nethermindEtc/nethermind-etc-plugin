// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using Nethermind.Logging;
using NUnit.Framework;

namespace Nethermind.EthereumClassic.Eces.Test;

[TestFixture]
public class EthashDataSetStoreTests
{
    private const ulong DataSize = 1_024 * EthashBase.HashBytes;
    private static readonly EtchashCacheEpoch Epoch = new(DagEpoch: 1, SeedEpoch: 2);

    private readonly EthashCache _cache = new(1_021 * EthashBase.HashBytes, new byte[32]);
    private string _directory = null!;
    private EthashDataSetStore _store = null!;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"etchash-{Guid.NewGuid():N}");
        _store = new EthashDataSetStore(_directory, LimboLogs.Instance.GetClassLogger<EthashDataSetStore>());
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }

    [OneTimeTearDown]
    public void DisposeCache() => _cache.Dispose();

    [Test]
    public void Loads_the_dataset_it_saved()
    {
        EthashDataSet dataSet = Build();
        _store.Save(Epoch, dataSet);

        Assert.That(_store.TryLoad(Epoch, DataSize, _cache)!.Data.ToArray(), Is.EqualTo(dataSet.Data.ToArray()));
        Assert.That(Directory.GetFiles(_directory), Is.EqualTo(new[] { _store.PathOf(Epoch) }), "no temporary file is left");
    }

    [Test]
    public void Names_and_starts_the_file_as_go_ethereum()
    {
        _store.Save(Epoch, Build());

        Assert.That(Path.GetFileName(_store.PathOf(Epoch)), Is.EqualTo("full-R23-1-510e4e770828ddbf"));
        Assert.That(File.ReadAllBytes(_store.PathOf(Epoch))[..8], Is.EqualTo(Convert.FromHexString("fecaddbaaddee1fe")));
    }

    [Test]
    public void Loads_nothing_without_a_file() => Assert.That(_store.TryLoad(Epoch, DataSize, _cache), Is.Null);

    [TestCase("truncated")]
    [TestCase("header")]
    [TestCase("items")]
    public void Rejects_a_damaged_file(string damage)
    {
        _store.Save(Epoch, Build());
        string path = _store.PathOf(Epoch);
        byte[] bytes = File.ReadAllBytes(path);
        File.WriteAllBytes(path, damage switch
        {
            "truncated" => bytes[..^1],
            "header" => [0, .. bytes[1..]],
            _ => [.. bytes[..8], .. new byte[bytes.Length - 8]],
        });

        Assert.That(_store.TryLoad(Epoch, DataSize, _cache), Is.Null);
    }

    [Test]
    public void Keeps_the_previous_epoch_and_files_it_does_not_know()
    {
        EthashDataSet dataSet = Build();
        for (uint epoch = 0; epoch < 4; epoch++) _store.Save(new EtchashCacheEpoch(epoch, epoch * 2), dataSet);
        File.WriteAllText(Path.Combine(_directory, "full-R23-notes"), "");
        _store.Save(new EtchashCacheEpoch(4, 8), dataSet);

        Assert.That(Directory.GetFiles(_directory).Select(Path.GetFileName), Is.EquivalentTo(new[]
        {
            Path.GetFileName(_store.PathOf(new EtchashCacheEpoch(3, 6))),
            Path.GetFileName(_store.PathOf(new EtchashCacheEpoch(4, 8))),
            "full-R23-notes",
        }));
    }

    [Test]
    public void Does_not_fail_when_the_directory_cannot_be_written()
    {
        File.WriteAllText(_directory, ""); // A file where the directory should be.
        try
        {
            Assert.That(() => _store.Save(Epoch, Build()), Throws.Nothing);
            Assert.That(_store.TryLoad(Epoch, DataSize, _cache), Is.Null);
        }
        finally
        {
            File.Delete(_directory);
        }
    }

    [Test]
    public void Leaves_no_temporary_file_when_the_save_fails()
    {
        Directory.CreateDirectory(_store.PathOf(Epoch)); // A directory where the file should be.

        Assert.That(() => _store.Save(Epoch, Build()), Throws.Nothing);
        Assert.That(Directory.GetFiles(_directory), Is.Empty);
    }

    private EthashDataSet Build() => new(DataSize, _cache, threads: 2);
}
