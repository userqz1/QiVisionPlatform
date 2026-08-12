# WI-EVIDENCE-MANIFEST-V2-001 — Executable Evidence Envelope Protocol

| 项目 | 内容 |
|---|---|
| Work Item | `WI-EVIDENCE-MANIFEST-V2-001` |
| 标题 | 消除Evidence Manifest提交自引用并建立不可绕过的v2证据封装门 |
| 状态 | Review |
| Builder | Codex / Integrator |
| Reviewer | 待指定，必须独立于Builder |
| 依赖 | `main@8f44a96bd3506138f5435f74f912cbda17f6b0bc`、Evidence Manifest v1、Integrator Governance v1 |
| 风险等级 | Release |

## 1. 目标

新增`qivision.evidence-manifest/2`：把被审主体提交`audited_commit`与当前证据封装HEAD分离，机械证明主体提交是当前HEAD的严格祖先，且两者之间只有本Work Item的已跟踪、哈希正确证据文件发生变化。

## 2. 非目标

- 不修改或重新解释`qivision.evidence-manifest/1`。
- 不迁移P-003、P-004或其他既有Manifest。
- 不修改产品架构、长期契约、Decision Record、公共接口或构建语义。
- 不把机械PASS转换为Reviewer PASS或Human Approval。

## 3. 输入与权威依据

| 输入 | 版本/条款 | 用途 |
|---|---|---|
| 根`AGENTS.md` | baseline版本 | Integrator所有权、Work Item与Evidence要求 |
| [`EVIDENCE_MANIFEST_SPEC_v0.1.md`](../gates/integration/EVIDENCE_MANIFEST_SPEC_v0.1.md) | `qivision.evidence-manifest/1` | 必须保持兼容的既有语义 |
| [`EVIDENCE_MANIFEST_SPEC_v0.2.md`](../gates/integration/EVIDENCE_MANIFEST_SPEC_v0.2.md) | `qivision.evidence-manifest/2` | 本任务新增协议与负向边界 |
| `tools/governance/QiVision.Governance.psm1` | baseline实现 | 治理执行入口 |

## 4. 写入范围

```yaml
write_set:
  - tools/governance/QiVision.Governance.psm1
  - tests/governance/Test-QiVisionGovernance.Tests.ps1
  - docs/gates/integration/EVIDENCE_MANIFEST_SPEC_v0.2.md
  - docs/work-items/WI-EVIDENCE-MANIFEST-V2-001.md
  - docs/work-items/README.md
  - artifacts/evidence/WI-EVIDENCE-MANIFEST-V2-001/**
read_only:
  - AGENTS.md
  - ci/governance-check.ps1
  - tools/governance/Invoke-QiVisionGovernanceCheck.ps1
  - docs/gates/integration/EVIDENCE_MANIFEST_SPEC_v0.1.md
protected:
  - contracts/**
  - docs/architecture/**
  - decisions/**
  - CMakeLists.txt
  - CMakePresets.json
  - QiVisionPlatform.sln
  - Directory.Build.props
  - ci/**
```

## 5. 实现约束

- 保持Windows PowerShell 5.1兼容，不安装第三方依赖。
- v2允许路径只能由规范化后的`work_item`推导，不读取自由声明的允许路径。
- Git对象存在、严格祖先、diff路径、HEAD跟踪状态、工作树一致性与文件哈希必须由真实Git状态判定。
- Manifest不得包含当前HEAD，也不得把自身列为artifact。
- v1必须继续通过原有正向与哈希漂移负向测试。
- 证据封装提交不得修改本Work Item、治理器、测试、规范或任何产品文件。

## 6. 验收场景

1. 合法v2两提交结构通过：主体提交为严格祖先，封装diff仅含派生Evidence根，Manifest与artifact均在HEAD跟踪且哈希一致。
2. 不存在的`audited_commit`、非祖先提交或等于HEAD均BLOCK。
3. `audited_commit..HEAD`任一提交触碰Evidence根外文件时BLOCK；后续还原不得掩盖，merge commit不得进入封装链，即使Manifest声称额外允许路径也不得放行。
4. Manifest或artifact未被HEAD跟踪、与工作树不一致或哈希漂移时BLOCK。
5. Manifest路径不规范、artifact越界、重复路径或Manifest自列为artifact时BLOCK。
6. 任意脏工作树BLOCK；v1既有合法/哈希漂移行为保持不变。
7. 最终本Work Item使用v2 Manifest绑定主体提交，并在干净证据封装HEAD通过真实治理复跑。

## 7. 必须运行

```text
REQUIRED Governance unit and negative-path tests: powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\governance\Test-QiVisionGovernance.Tests.ps1
REQUIRED Final scoped governance: powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\governance\Invoke-QiVisionGovernanceCheck.ps1 -RepositoryRoot <worktree> -BaseRef 8f44a96bd3506138f5435f74f912cbda17f6b0bc -WorkItemPath docs\work-items\WI-EVIDENCE-MANIFEST-V2-001.md -EvidenceManifestPath artifacts\evidence\WI-EVIDENCE-MANIFEST-V2-001\evidence-manifest.json -EnforceBootstrapIsolation
REQUIRED Diff and clean-tree audit: git diff --check 8f44a96bd3506138f5435f74f912cbda17f6b0bc..HEAD; git status --short
REQUIRED UTF-8, Markdown link, and fence checks through scoped governance
REQUIRED Independent Reviewer before Done
```

## 8. 完成证据（Evidence Pack）

- 治理单元/负向测试原始输出；
- 主体提交SHA、证据封装HEAD与`audited_commit..HEAD`路径清单；
- v1回归以及v2所有要求负向场景；
- 最终Manifest与全部artifact哈希；
- 最终干净HEAD机械治理结果；
- 独立Reviewer结论保持`NOT_VERIFIED`直至实际完成。

## 9. 停止条件

- v2仍需要在Manifest内引用当前HEAD或自身文件哈希；
- 允许路径可被Manifest自由字段放宽；
- 无法机械证明严格祖先、证据外零变更、HEAD跟踪或工作树一致性；
- 需要修改v1语义、产品契约、架构或公共构建入口；
- 同一根因两轮仍未关闭。

## 10. Done Checklist

- [x] v2规范与实现一致
- [x] v1回归和v2正负测试通过
- [ ] audited主体提交与Evidence envelope分别提交
- [ ] 最终HEAD干净且Manifest机械PASS
- [ ] 独立Reviewer PASS
- [ ] 无Human Approval声明
