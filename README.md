# Nethermind Ethereum Classic Plugin

Plugin to add Ethereum Classic (ETC) support to Nethermind.

## Supported Networks

| Network | Chain ID | Config |
|---------|----------|--------|
| ETC Mainnet | 61 | `classic` |
| Mordor Testnet | 63 | `mordor` |

## Installation

1. Download the plugin from [GitHub Releases](https://github.com/ETCCooperative/nethermind-etc-plugin/releases)
2. Extract to your Nethermind installation:

```bash
# From the release archive
cp Nethermind.EthereumClassic.dll /path/to/nethermind/plugins/
mkdir -p /path/to/nethermind/chainspecs/
cp chainspecs/*.json /path/to/nethermind/chainspecs/
mkdir -p /path/to/nethermind/configs/
cp configs/*.json /path/to/nethermind/configs/
```

## Usage

Nethermind looks up `--config` names in `--configs-dir`, so pass it along with the config:

```bash
# ETC Mainnet
./nethermind --configs-dir configs --config classic

# Mordor Testnet
./nethermind --configs-dir configs --config mordor

# Or with explicit chainspec
./nethermind --Init.ChainSpecPath=chainspecs/classic.json
```

### Sync mode

The `classic` and `mordor` configs snap sync by default, from a pivot block shipped in the config and refreshed on every release. A node that already has a database keeps syncing the way it started. To full sync from genesis instead:

```bash
./nethermind --configs-dir configs --config classic --Sync.FastSync false --Sync.SnapSync false
```

### Custom chainspecs

In a chainspec, an `Etchash` engine transition that is absent never activates: without `homesteadTransition` Homestead never activates, without `eip100bTransition` the difficulty ignores uncles (EIP-100), without `dieHardTransition` the difficulty bomb is never paused, without `gothamTransition` the block reward stays at 5 ETC (the eras of ECIP-1017 start at Gotham), without `ecip1041Transition` the bomb is never removed, and without `ecip1099Transition` the chain keeps Ethash's epochs. A chain without a difficulty bomb sets `ecip1041Transition` to `0x0`, and one whose rewards follow the eras from genesis, like Mordor, sets `gothamTransition` to `0x0`.

### Ethereum Classic genesis format

`Init.ChainSpecPath` also takes a genesis file in the [Ethereum Classic genesis format](https://github.com/etc-clients#ethereum-classic-genesis-file-format): the genesis file of [EIP-7949](https://eips.ethereum.org/EIPS/eip-7949) with the forks of Ethereum Classic in `config`.

```bash
./nethermind --config none --Init.ChainSpecPath=/path/to/genesis.json --Init.BaseDbPath=/path/to/db
```

`--config none` leaves out the settings of Nethermind's default config, which is mainnet's. Give the file's absolute path, or a relative one starting with `./`: Nethermind looks up any other relative path in its own directory.

A file in this format loads with the rules of its forks; any other file, including one without `config`, loads as before. As the format specifies, the plugin reads the keys it knows and ignores the others, key names matching exactly: Nethermind reads the genesis block and `alloc` as it reads any genesis file, the genesis block keeps only the fields of the format, and the plugin reads `chainId`, `networkId`, `ecip1017EraRounds` and the fork keys of `config`. Nethermind does not start with a file in the format whose `config` has no `chainId`, or one of these keys with a value other than a JSON integer, `chainId` and `ecip1017EraRounds` from 1. `Init.NetworkId` still overrides the network identifier. Each fork key becomes these keys of a chainspec like `classic.json`, and a fork the file leaves out never activates, as an engine key a [custom chainspec](#custom-chainspecs) leaves out:

| Fork key | `params` | `engine.Etchash.params` |
|----------|----------|-------------------------|
| `homesteadBlock` | | `homesteadTransition` |
| `gasRepriceBlock` | `eip150Transition` | |
| `dieHardBlock` | `eip155Transition`, `eip160Transition` | `dieHardTransition` |
| `gothamBlock` | | `gothamTransition` |
| `defuseDifficultyBombBlock` | | `ecip1041Transition` |
| `atlantisBlock` | `eip161abcTransition`, `eip161dTransition`, `maxCodeSizeTransition`, `eip140Transition`, `eip211Transition`, `eip214Transition`, `eip658Transition` | `eip100bTransition` |
| `aghartaBlock` | `eip145Transition`, `eip1014Transition`, `eip1052Transition` | |
| `phoenixBlock` | `eip152Transition`, `eip1108Transition`, `eip1344Transition`, `eip1884Transition`, `eip2028Transition`, `eip2200Transition` | |
| `thanosBlock` | | `ecip1099Transition` |
| `magnetoBlock` | `eip2565Transition`, `eip2929Transition`, `eip2930Transition` | |
| `mystiqueBlock` | `eip3529Transition`, `eip3541Transition` | |
| `spiralBlock` | `eip3651Transition`, `eip3855Transition`, `eip3860Transition` | |
| `waspBlock` | `eip1153Transition`, `eip5656Transition`, `eip6780Transition`, `eip7702Transition` | `ecip1131Transition` |

Nethermind reads the file as any genesis file before the plugin replaces the rules, so some keys the format ignores still stop it from loading the file: Nethermind rejects a file whose forks of go-ethereum in `config` do not follow their order, such as `byzantiumBlock` without `homesteadBlock`, or whose `bootnodes` is not a list of strings, and a top-level `params`, `engine`, `genesis` or `accounts` makes it read the file as a chainspec of its own format. A genesis `gasLimit` of 0 becomes 4,712,388, as in go-ethereum.

The format has no bootnodes or MESS: Nethermind reads a `bootnodes` list in the file and the plugin drops it, the network's bootnodes go in `Network.Bootnodes`, and MESS stays off unless `EtcMess.Enabled` turns it on.

## Mining (PoW)

Set the mining mode via `EtcMining.Mode`:

| Mode | Description |
|------|-------------|
| `None` | Mining disabled (default). |
| `Remote` | External miners via the historical getwork protocol (`eth_getWork` / `eth_submitWork`). Block templates are built continuously: on startup, after each chain-head change, and every `EtcMining.WorkRefreshSeconds` (default 4) so pending transactions get picked up. |
| `Local` | Continuous built-in CPU mining, driven by the same template refresh cycle as `Remote`. |
| `Manual` | CPU sealing triggered only by `evm_mine` (requires the `Evm` JSON-RPC module), for dev/test chains that need deterministic block heights. |

Mining also requires `Mining.Enabled = true` and `EtcMining.Coinbase`, the address that receives block rewards. Only the address is needed; the node never holds its private key. `KeyStore.BlockAuthorAccount` is not used by Etchash and is rejected at startup when mining is enabled.

In `Local` and `Manual` modes, `EtcMining.Threads` sets how many threads search for a nonce; the default, 0, uses one per processor core but one. The miner builds the full dataset of the epoch (about 1 GiB at epoch 0, growing 8 MiB per epoch) once and reuses it for every block of the epoch, which can take minutes on one thread. Below the difficulty at which a block costs fewer hashes than building the dataset, about 131,072 at epoch 0, it hashes from the cache instead, as on dev chains of difficulty 1.

The dataset is saved in `EtcMining.DagDir`, by default `etchash` in the data directory, so a restart reads it instead of building it. It keeps the datasets of the current and the previous epoch, in the files and format of go-ethereum's `--ethash.dagdir`. On mainnet each takes about 4.4 GiB, so leave some 13 GiB free: a new epoch's is written before the oldest is deleted. In a directory shared with another client or network, it also deletes their datasets of epochs before the previous one. An empty `EtcMining.DagDir` keeps the dataset only in memory.

Mined blocks move the gas limit towards `Blocks.TargetBlockGasLimit`, by at most 1/1024 of the parent's per block; without it they keep the parent's. The `classic` and `mordor` configs set it to 8,000,000 by default.

In `Remote` and `Local` modes, `evm_mine` (if the `Evm` JSON-RPC module is enabled) does not mine a block itself; it forces an immediate template rebuild instead of waiting for the next refresh.

### Mining JSON-RPC methods

Whenever `EtcMining.Mode` is not `None`, the plugin exposes these methods under the `eth` namespace (enabled by default):

| Method | Description |
|--------|-------------|
| `eth_mining` | Returns whether the node is mining: `true` in `Local` and `Remote` modes, `false` in `Manual`. |
| `eth_hashrate` | Returns the hashrate of the local miner in `Local` and `Manual` modes, or the aggregated hashrate reported by external miners in `Remote` mode. Each report expires ~10s after it is made. |
| `eth_coinbase` | Returns `EtcMining.Coinbase`, in place of Nethermind's, which always returns the zero address. |

In `Remote` mode it also exposes the classic getwork mining methods:

| Method | Description |
|--------|-------------|
| `eth_getWork` | Returns `[powHash, seedHash, target, blockNumber]` for external miners. |
| `eth_submitWork` | Submits a solution `(nonce, powHash, mixDigest)`; returns `true` if accepted. |
| `eth_submitHashrate` | Records a miner's reported hashrate `(hashRate, id)`; returns `true`. |

## Build from Source

```bash
dotnet build -c Release
dotnet test

# Output: src/Nethermind.EthereumClassic/bin/Release/net10.0/Nethermind.EthereumClassic.dll
```

### Ethereum Classic execution spec fixtures

`scripts/eces-test.sh` runs the fixtures of the [Ethereum Classic execution specifications](https://github.com/classix-dev/ethereum-classic-execution-specs) (ECES) against the plugin: the blockchain fixtures of every fork from Frontier to Spiral and of the transition between each pair of consecutive forks, imported into a node built with the plugin's module; the state fixtures, whose transaction runs alone in such a node; and the difficulty fixtures.

The script downloads the release that `eces-fixtures.sha256` pins and checks its checksum, clones the Nethermind source of the version in `Directory.Packages.props`, which the test project (`test/Nethermind.EthereumClassic.Eces.Test`) builds against, and runs it. `NETHERMIND_SOURCE` names an existing checkout instead, and arguments are passed to the test application. CI runs it on every push to `main` and before an auto-update pull request is opened.

## License

GPL-3.0
