# WI-D8A-001 — D8-A Independent Review

| 项目 | 内容 |
|---|---|
| Work Item | `WI-D8A-001` |
| 标题 | 对D8-A七项索引形成可定位的独立审查报告和待签Decision Record草稿 |
| 状态 | Scope修订后待有限复核；旧六项报告不得直接签署 |
| Builder | Claude（单一独立任务会话） |
| Reviewer | 另行指定，必须与Builder隔离 |
| 依赖 | 无；D8-A与DC/DM正交 |
| 风险等级 | Contract |

## 1. 目标

只读审查`QiVision_3D_Viewer架构与验证方案_v0.1.md`中的D8-A责任边界，为七项索引分别给出PASS/BLOCK及证据，生成Review Report和**未签署**Decision Record草稿。第六项Transport责任边界与第七项明确排除均不得遗漏。已有六项报告只需对新增范围和排除项做有限复核，但源哈希与Decision Record逐项矩阵必须重建。

## 2. 非目标

- 不评审或批准D8-B。
- 不选择D3D11/D3D12/Vulkan/OpenGL、HwndHost/D3DImage/独立进程或第三方渲染库。
- 不选择共享内存、Socket、网络协议、序列化、压缩、GPU共享资源、零拷贝或Transport物理部署形态。
- 不修改D8源文档、总体架构、Gate、DC/DM或任何代码。
- 不把Reviewer PASS写成APPROVED。

## 3. 输入与权威依据

| 输入 | 版本/条款 | 用途 |
|---|---|---|
| `docs/architecture/QiVision_3D_Viewer架构与验证方案_v0.1.md` | §1.1、§15 D8-A | 被审范围 |
| `docs/architecture/QiVision通用视觉平台_总体架构设计_v0.4.md` | D8、§15 | 产品与长期边界 |
| `docs/architecture/QiVision_模块边界与依赖规则_v0.1.md` | Viewer模块与依赖 | 检查责任归属 |
| Review/Decision模板 | 当前版本 | 输出格式 |

## 4. 写入范围

```yaml
write_set:
  - docs/architecture/reviews/D8-A/**
  - docs/architecture/decisions/drafts/DR-D8-A-001.md
read_only:
  - docs/architecture/**
protected:
  - docs/architecture/QiVision_3D_Viewer架构与验证方案_v0.1.md
  - contracts/**
  - CMakeLists.txt
  - CMakePresets.json
  - QiVisionPlatform.sln
```

## 5. 实现约束

- Review Report必须逐项引用文件/条款和可观察后果。
- Decision Record状态只能是`DRAFT / NOT APPROVED`，Human Approver和UTC批准时间保持空白。
- D3D11建议必须明确排除在批准范围外。
- 不得用“WPF性能应该够”或厂商推断代替责任边界论证。

## 6. 验收场景

1. 七项D8-A索引逐项有结论，无打包式“整份通过”。
2. 报告能区分责任边界与宿主/后端/性能选择。
3. 所有BLOCK具有条款、影响和可判定修正。
4. Decision Record草稿没有APPROVED、签名或虚构批准人。

## 7. 必须运行

```text
Markdown link/fence validation: REQUIRED
Source hash (SHA-256): REQUIRED
Product build: NOT APPLICABLE
```

## 8. 完成证据

- Review Report路径和哈希；
- D8-A源文件SHA-256；
- 七项索引覆盖矩阵；
- 未签Decision Record草稿；
- 未修改受保护文件的Diff证明。

## 9. 停止条件

- 需要改变D8-A范围或夹带D8-B决定；
- 权威文档相互冲突；
- 写集外文件需要修改；
- 同一根因两轮BLOCK仍未关闭。

## 10. Done Checklist

- [ ] 七项索引逐项审查
- [ ] Review Report完整
- [ ] Decision Record保持未批准
- [ ] 链接、围栏和哈希核验
- [ ] 独立Reviewer完成复核
