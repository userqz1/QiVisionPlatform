# Gate A开工收口候选哈希清单

| 项目 | 值 |
|---|---|
| 候选Commit | `782284a2c7eadea5e3d0a177750276304b0e969c` |
| 基线 | `main@e44df6bfe7257de30494cd11274ca1979003ee36` |
| 状态 | **Human Approval已绑定的不可变候选输入；批准记录见五份Gate A Decision Record** |
| 取代 | `75c44413be3d6cf2a2608cdd43b45cee37a10d78`及中间修复候选`85cf3d6d7b7ed4795be8d74ebb767387a42dc2af`（均不得签署） |
| 算法 | SHA-256，小写十六进制 |

目录Manifest摘要按如下规范计算：取该组下方列出的全部文件，按仓库相对路径执行**区分大小写的Unicode ordinal升序**；每行编码为`<lowercase_sha256><两个空格><path>\n`；对全部UTF-8无BOM字节再次计算SHA-256。该算法不包含本清单自身。

## DM-E / DM-S共同输入

| 文件 | SHA-256 |
|---|---|
| `docs/architecture/QiVision_数据模型与数据管理架构_v0.1.md` | `704ac319aa469497e29423c15912efe939070979244bbad19367436d9bb7a8f4` |

DM组Manifest SHA-256：`11794c180d6129a00e47a2037f16e8e2b0fbcf7974cadaef100950a40de2838d`

## C-WORKFLOW Gate A输入

| 文件 | SHA-256 |
|---|---|
| `contracts/workflow/.gitkeep` | `661a2580e06153b1cdbc7a3ff266046f2441c9ee4fd05723a594b009234ccbb0` |
| `contracts/workflow/README.md` | `0664fb56d7edccf18f5279aeae96a0b150aab4c6c0105754fabc81df8614eecd` |
| `contracts/workflow/registries.json` | `fb2d926815a3de3f10873547094dac2bcd4ca29b22507333ce19d73b84a96a9c` |
| `contracts/workflow/state-race-table.json` | `68fd773c973458e5b266a4d5e77908880019410ec52bcb5285694461502c0ea5` |
| `contracts/workflow/workflow-gatea.schema.json` | `531a9a782defc9807a201b4811659616990b716f80354b4ada90625aa5ce6b65` |
| `docs/architecture/QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md` | `a7a94c427e45716dae97e48d62830b88b23b47c22d0d8159aa0eec57bd63c63a` |
| `tests/contract/workflow/conformance-vectors.json` | `701fa60ad86082e1dadc306f7a1540f826e55fa906a0bebdf9c5d083c5d9b00b` |
| `tests/contract/workflow/samples/publication-admission.accepted.valid.json` | `2f331e73ae15c9d98e9289c57ae2e1f9def83a6d3c206143b98d537b56843df5` |
| `tests/contract/workflow/samples/publication-admission.rejected.valid.json` | `8563c829198830225e1e99feb61640c625619987a2bd9fce209cd5150b19981e` |
| `tests/contract/workflow/samples/publication-completion.committed.valid.json` | `3df8147e2b08d8e4cd41172cf63d39849d1aa9c9229f71391e6552634f127a56` |
| `tests/contract/workflow/samples/publication-completion.incomplete.valid.json` | `1b41ec5cd8c6cf22fc45dc97dd38f654a8dae39f052a63de1d492c3c08777fe6` |
| `tests/contract/workflow/samples/replay-mock-sink.valid.json` | `b06f5263bb0c225ed7a76f2624a331e7c9c32ee679c0f8cbf5e91af72b588613` |
| `tests/contract/workflow/samples/run-fact.state-typo.schema-reject.json` | `293eea3178f33513c7a9f7daeb11180570e23327d0530ba37377b84abc72ddc6` |

Workflow组Manifest SHA-256：`46ba2442444bf4abb360e6c1bfab316aa1bb22d66c8cadf584b931f094bda7b1`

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
| `tests/contract/project-schema/samples/project.absolute-path.schema-reject.json` | `535de1492970b64fc290f9b9ea389f9f3a95cc99a57835f9f700c4aae70a2385` |
| `tests/contract/project-schema/samples/project.current.valid.json` | `4bfb10f5d43cdfecf38894692facd2de9e071d2b5181ff8f0721b7c07c2820ab` |
| `tests/contract/project-schema/samples/project.same-major-old.input.json` | `03cb8d5767b1b1f8073940bd943a316fadca65f866e03cf339d38d6dce57246f` |
| `tests/contract/project-schema/samples/project.unknown-required.schema-reject.json` | `da58233c9f77853ece6b9341a5ec3dd1a0a857c9db04ae7176b212f077569656` |

Project组Manifest SHA-256：`755d72bd4b4cef71f2159ae6322b323314459098b88cd4a98c67c7ee00ccb18c`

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
| `tests/contract/platform-protocol/samples/major-mismatch.behavior-reject.json` | `14668ab87a781d95f6fd2f9a3cb858cecee3e4c45df1a1f7c7bbca05dfc88ba0` |
| `tests/contract/platform-protocol/samples/result-not-retained.valid.json` | `b1d2ed6409d1438bb25c7308db2b29c1b94b2f3d8342e3b1214afd9f164df4b2` |

Protocol组Manifest SHA-256：`a8d06aec204f4727ca1630182fc436aa4b4693dc02ff0fc3c9076b5c0a2faecf`

## 使用限制

- 上述哈希本身只绑定候选审查输入；Human批准事实由五份Decision Record承载；
- 后续仅修改Decision Record的批准元信息不会改变本候选输入；
- 任一规范正文、Schema、Registry、状态表、向量或样本发生字节变化，都必须生成新的候选Commit和哈希清单；
- 独立Reviewer必须从候选Commit读取源文件，不以当前工作目录的后续元信息替代。
