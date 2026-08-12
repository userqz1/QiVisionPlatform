# Gate A开工收口候选哈希清单

| 项目 | 值 |
|---|---|
| 候选Commit | `75c44413be3d6cf2a2608cdd43b45cee37a10d78` |
| 基线 | `main@e44df6bfe7257de30494cd11274ca1979003ee36` |
| 状态 | **不可变审查输入；尚未批准** |
| 算法 | SHA-256，小写十六进制 |

目录Manifest摘要按如下规范计算：取该组下方列出的全部文件，按仓库相对路径执行**区分大小写的Unicode ordinal升序**；每行编码为`<lowercase_sha256><两个空格><path>\n`；对全部UTF-8无BOM字节再次计算SHA-256。该算法不包含本清单自身。

## DM-E / DM-S共同输入

| 文件 | SHA-256 |
|---|---|
| `docs/architecture/QiVision_数据模型与数据管理架构_v0.1.md` | `131bd41dc3e8b46a9b2220c5680e2349da1ca0bee2b33740fd2767a86faff5b6` |

DM组Manifest SHA-256：`35c1ed5b12a84ee48f899cc54fc0003b78a45a0530f840c17c1c9ed41eca19c5`

## C-WORKFLOW Gate A输入

| 文件 | SHA-256 |
|---|---|
| `contracts/workflow/.gitkeep` | `661a2580e06153b1cdbc7a3ff266046f2441c9ee4fd05723a594b009234ccbb0` |
| `contracts/workflow/README.md` | `98e5e368a509ebe3f1ab0febe700a52531a671505c2be1f72420a0204ebe2530` |
| `contracts/workflow/registries.json` | `fb2d926815a3de3f10873547094dac2bcd4ca29b22507333ce19d73b84a96a9c` |
| `contracts/workflow/state-race-table.json` | `68fd773c973458e5b266a4d5e77908880019410ec52bcb5285694461502c0ea5` |
| `contracts/workflow/workflow-gatea.schema.json` | `bc551c983796d226bb86495dcdfd36c2f326c3dac1d7c6f0d64544448121ad13` |
| `docs/architecture/QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md` | `5367eb3d844222ff55d90558ef4f0295daa1469b5c3bf1711d3136d44877a577` |
| `tests/contract/workflow/conformance-vectors.json` | `ba6615a50ff77dee15e0ea5588238c95aa2ddc85187edd2462df52b2ae1c449f` |
| `tests/contract/workflow/samples/replay-mock-sink.valid.json` | `b06f5263bb0c225ed7a76f2624a331e7c9c32ee679c0f8cbf5e91af72b588613` |

Workflow组Manifest SHA-256：`a31d7b3e477b046a7715dd663677e0036a006f818c22471febf3655c9358302d`

## C-PROJECT Gate A输入

| 文件 | SHA-256 |
|---|---|
| `contracts/project-schema/.gitkeep` | `507fd222eb8def82ca37ffb64233a2ad1c77a999fe0705b9d429f680dd28db53` |
| `contracts/project-schema/README.md` | `68fbbec085e8275194900926ad81ce01a58ea731af3cbad1b1b99b84899b3125` |
| `contracts/project-schema/migration-report.schema.json` | `6933e7b87f5119844bd24b13007ad65cb733d88c6459a158ea21306d8cc40697` |
| `contracts/project-schema/project-gatea.schema.json` | `9835ef801fe1567dce63e0ce277a95186d169864d35dcf312ba9f19d8d654247` |
| `docs/architecture/QiVision_Project_Recipe_Contract_Minimal_Candidate_v0.1.md` | `300e8356001c23179d080ada3526ae249ad117b675239e66e80afff4ec01b166` |
| `tests/contract/project-schema/conformance-vectors.json` | `de3706dded48eaf1c3371afc3789973f4856211a3aaa71748aeae6bfa75b1881` |
| `tests/contract/project-schema/samples/migration.migrated-copy.valid.json` | `f60b82592cbb00418a7f0eac6d5f98e5c661abbec8e96bc1da4750e84d8ba6d3` |
| `tests/contract/project-schema/samples/migration.rejected.valid.json` | `92294f185030c4fd8b6cb50adcf9eb8b15079f139b98b7c76d61dcd04e22b1d7` |
| `tests/contract/project-schema/samples/project.absolute-path.reject.json` | `f6518b669c4baaa5a02afaef78ef91a61ef0a7fa207920b4c0977595d85bed15` |
| `tests/contract/project-schema/samples/project.current.valid.json` | `4bfb10f5d43cdfecf38894692facd2de9e071d2b5181ff8f0721b7c07c2820ab` |
| `tests/contract/project-schema/samples/project.same-major-old.input.json` | `03cb8d5767b1b1f8073940bd943a316fadca65f866e03cf339d38d6dce57246f` |
| `tests/contract/project-schema/samples/project.unknown-required.reject.json` | `f98ab0802b8fb54a7134d318062ffa5cb4c9470782b7f25b2a90d0b076ddad60` |

Project组Manifest SHA-256：`6d21b74f3d2da05e0a698ebb8200d64ce89d522a84a58dc08dea0ac0dac19f43`

## C-PROTOCOL Gate A输入

| 文件 | SHA-256 |
|---|---|
| `contracts/platform-protocol/.gitkeep` | `b0c8fe7e9aed49fbe0f493e999ea802787eb6a32c2888720ae61ceb1acf0ceb5` |
| `contracts/platform-protocol/README.md` | `b2deb2f917468ff9f21246a40bf6349d4b30721cf384191459108224220473e7` |
| `contracts/platform-protocol/namespaces.json` | `dc69bfbd168cc21289a8aa370e60468f8162ac3f46d49d8d93b419d66656231b` |
| `contracts/platform-protocol/protocol-gatea.schema.json` | `dae6b7c59738da8aa4c08c2e443ae47cc0a48a32c97eba5bd778ca670bd78edc` |
| `docs/architecture/QiVision_Platform_Protocol_Minimal_Candidate_v0.1.md` | `49b38c9e983e869a8b80861527bf2b435cdf6860b5d8a67222ebe23dd8242970` |
| `tests/contract/platform-protocol/conformance-vectors.json` | `6766479db5ca3e0707b62443224751219e7f5e2b403b7a89adcfe8801c7fa363` |
| `tests/contract/platform-protocol/samples/client-hello.valid.json` | `fd96d9b0637ebf7778a2dd0e41a54871378972526752d0f1494e0122475c1e8d` |
| `tests/contract/platform-protocol/samples/diagnostic-page.valid.json` | `c5a66389eda29a3090f59405246b5d0d89b7ad055271cafb38d167706402923c` |
| `tests/contract/platform-protocol/samples/major-mismatch.reject.json` | `14668ab87a781d95f6fd2f9a3cb858cecee3e4c45df1a1f7c7bbca05dfc88ba0` |
| `tests/contract/platform-protocol/samples/result-not-retained.valid.json` | `b1d2ed6409d1438bb25c7308db2b29c1b94b2f3d8342e3b1214afd9f164df4b2` |

Protocol组Manifest SHA-256：`15c58359d3396a1b0d2e200499966d042f461d0bc8a5765526313b309be08d5e`

## 使用限制

- 上述哈希只绑定候选审查输入，不代表Human批准；
- 后续仅修改Decision Record的批准元信息不会改变本候选输入；
- 任一规范正文、Schema、Registry、状态表、向量或样本发生字节变化，都必须生成新的候选Commit和哈希清单；
- 独立Reviewer必须从候选Commit读取源文件，不以当前工作目录的后续元信息替代。
