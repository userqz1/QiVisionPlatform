using System.Globalization;
using QiVision.Pep.WorkbenchUi.Core.Contracts;
using QiVision.Pep.WorkbenchUi.Core.UiModels;

namespace QiVision.Pep.WorkbenchUi.Core.Gateway;

/// <summary>
/// Frozen, read-only demonstration data for the Component Gallery.
///
/// Source of truth: docs/pep/examples (product-definition, capability-catalog, resolved-product-plan,
/// build-record, distribution-manifest). Values are transcribed, not invented, so that a reviewer can
/// diff a gallery screen against the approved fixture.
///
/// DETERMINISM RULES — asserted by the test runner:
///   * No Random, no DateTime.Now/UtcNow, no Guid.NewGuid anywhere in demonstration data.
///   * Every timestamp derives from <see cref="EpochUtc"/>, taken from the build-record fixture.
///   * Every generated id is a pure function of its index.
///   * Every collection is emitted in a fixed ordinal order.
/// Two independently constructed gateways therefore produce identical projections.
/// </summary>
public static class MockFixtures
{
    /// <summary>Base instant, transcribed from build-record.example.json "started_utc".</summary>
    public static readonly DateTimeOffset EpochUtc = new(2026, 8, 13, 2, 0, 0, TimeSpan.Zero);

    public const string PlatformReleaseId = "pep-mock-release-1.0.0+mock.1";
    public const string ProductId = "mock.camera-viewer";
    public const string ProductVersion = "0.1.0";
    public const string Target = "windows-x64";

    public const string SemanticDigest =
        "sha256:db7efd712325f379f31788938feb3ab161eb80dab27a1b0029660cc0a53fd595";

    public const string SourceRevision =
        "sha256:40576c68543c67effdc928832969c7439eb5d74ca0e6d0167bc3524be46968aa";

    public const string VariantId =
        "variant-sha256-070ca9b4f1698cee72424076891ef652cf60858704f36b75b7c416e7490a749e";

    public const string PlanDigest =
        "sha256:070ca9b4f1698cee72424076891ef652cf60858704f36b75b7c416e7490a749e";

    public const string BuildRecordId = "br-20260813-0001";

    public const string CandidateId =
        "candidate-sha256-75531d37a5b34987195b6c49476a6565ff7ba33ad93adbe5b6c93e8b4c42f153";

    public const string DistributionId =
        "distribution-sha256-cdfdad8045a8401c421d1ff98cbdd7c3f3faecf67d23480008f9c574dcf7431c";

    public const string RecordHash =
        "sha256:6972cb99f97a93bae54302081fec91fb1004ce7563c42aad23abd1a8f363b709";

    /// <summary>
    /// Number of synthetic capabilities added on top of the five catalogue entries, so the
    /// CapabilitySelector and the DataGrid are exercised with a virtualization-relevant list.
    /// </summary>
    public const int BulkCapabilityCount = 995;

    // --- Capability catalogue -----------------------------------------------------------------

    /// <summary>The five capabilities transcribed from capability-catalog.example.yaml.</summary>
    public static IReadOnlyList<CapabilityRow> CatalogCapabilities { get; } =
    [
        new("cap.studio.shell", "1.0.0", "Studio 桌面壳与窗口框架（Mock）", [], []),
        new("cap.viewer.2d.basic", "1.0.0", "基础 2D 图像查看（Mock）", ["cap.studio.shell"], []),
        new("cap.device.acquisition.core", "1.0.0", "采集设备接入核心（Mock）", ["cap.studio.shell"], []),
        new("cap.workflow.engine", "1.0.0", "工作流引擎（Mock，演示用）", ["cap.runtime.core"], []),
        new("cap.runtime.core", "1.0.0", "实时运行时核心（Mock，演示用）", [], [])
    ];

    /// <summary>
    /// Full catalogue: the five real entries plus deterministic synthetic ones.
    ///
    /// Every 37th synthetic capability declares an <c>excludes</c> against its predecessor. That is
    /// what gives the gallery a reproducible way to reach a real conflict instead of a fake one.
    /// </summary>
    public static IReadOnlyList<CapabilityRow> AllCapabilities { get; } = BuildAllCapabilities();

    private static IReadOnlyList<CapabilityRow> BuildAllCapabilities()
    {
        var rows = new List<CapabilityRow>(CatalogCapabilities.Count + BulkCapabilityCount);
        rows.AddRange(CatalogCapabilities);

        for (var index = 0; index < BulkCapabilityCount; index++)
        {
            var id = SyntheticCapabilityId(index);
            var version = string.Create(
                CultureInfo.InvariantCulture,
                $"1.{index % 7}.{index % 13}");

            // Deterministic requires edge: every third entry depends on the shell, so the
            // dependency tree has real depth rather than a flat list.
            var requires = index % 3 == 0
                ? new[] { "cap.studio.shell" }
                : Array.Empty<string>();

            var excludes = index % 37 == 36 && index > 0
                ? new[] { SyntheticCapabilityId(index - 1) }
                : Array.Empty<string>();

            rows.Add(new CapabilityRow(
                id,
                version,
                string.Create(CultureInfo.InvariantCulture, $"合成能力 {index:D4}（虚拟化与排序演示夹具）"),
                requires,
                excludes));
        }

        return rows
            .OrderBy(row => row.SortKey, StringComparer.Ordinal)
            .ToArray();
    }

    public static string SyntheticCapabilityId(int index) =>
        string.Create(CultureInfo.InvariantCulture, $"cap.mock.bulk.{index:D4}");

    // --- Product definition -------------------------------------------------------------------

    public static ProductIdentityView Identity { get; } = new(
        ProductId,
        ProductVersion,
        "Mock Camera Viewer",
        "mock",
        "mock-product-team",
        ">=1.0.0 <2.0.0",
        SemanticDigest,
        SourceRevision);

    public static ProductDefinitionView Definition { get; } = new(
        Identity,
        ["cap.studio.shell", "cap.viewer.2d.basic", "cap.device.acquisition.core"],
        [new ProductExtensionView("ext.mock.devices-panel", ">=0.1.0 <0.2.0", "Mock 签名（非受信）", IsMockSignature: true)],
        new TemplateBrandView("tpl.mock.viewer-workspace", "brand.mock.default"),
        [new LicenseFeatureMappingView("cap.device.acquisition.core", "feature.mock.camera-basic")]);

    // --- Catalog rows -------------------------------------------------------------------------

    public static IReadOnlyList<ProductCatalogRow> CatalogRows { get; } =
    [
        new(ProductId, ProductVersion, "Mock Camera Viewer", "mock", "mock-product-team", "2026-08-13 02:05Z 派生成功"),
        new("mock.camera-viewer.oem-a", "0.1.0", "Mock Camera Viewer (OEM A)", "mock", "mock-product-team", "2026-08-12 18:40Z 保存"),
        new("mock.inspection-lite", "0.2.0", "Mock Inspection Lite", "mock", "mock-product-team", "2026-08-11 09:12Z 求解冲突")
    ];

    // --- Build outputs ------------------------------------------------------------------------

    /// <summary>Outputs transcribed from build-record.example.json, in the fixture's own order.</summary>
    public static IReadOnlyList<BuildOutputRow> Outputs { get; } =
    [
        new("bin/device-acquisition-core.dll", "mock-sha256-cap-devacq-1000", "cap.device.acquisition.core@1.0.0"),
        new("bin/mock-camera-viewer.exe", "mock-sha256-launcher-0001", "Mock Build Executor"),
        new("bin/studio-shell.dll", "mock-sha256-cap-shell-1000", "cap.studio.shell@1.0.0"),
        new("bin/viewer2d-basic.dll", "mock-sha256-cap-viewer2d-1000", "cap.viewer.2d.basic@1.0.0"),
        new("composition/brand-index.json", "mock-sha256-comp-brand-0001", "F-MATERIALIZER"),
        new("composition/composition-manifest.json", "mock-sha256-comp-manifest-0001", "F-MATERIALIZER"),
        new("composition/default-workspace.json", "mock-sha256-comp-workspace-0001", "F-MATERIALIZER"),
        new("composition/install-descriptor.json", "mock-sha256-comp-install-0001", "F-MATERIALIZER"),
        new("composition/module-registrations.json", "mock-sha256-comp-registry-0001", "F-MATERIALIZER"),
        new("distribution-manifest.json", "sha256:77de3faa185b7276f3f363d90323ff620f65527621a7ef010dc41a5fc1426a55", "F-PACKAGE"),
        new("extensions/devices-panel/devices-panel.contribution.zip", "mock-sha256-ext-devpanel-0100", "ext.mock.devices-panel@0.1.0")
    ];

    /// <summary>Conformance layers transcribed from build-record.example.json.</summary>
    public static IReadOnlyList<ConformanceLayerView> ConformanceLayers { get; } =
    [
        new("contract-vectors", ConformanceOutcome.Pass, null, "mock"),
        new("extension-envelope", ConformanceOutcome.Pass, "integrity / signature / compat", null),
        new("payload-conformance/studio-ui-contribution", ConformanceOutcome.Pass, null, "mock"),
        new("payload-conformance/runtime-plugin", ConformanceOutcome.NotApplicable, "本 Plan 未选择 Runtime Plugin 载荷", null),
        new("product-smoke", ConformanceOutcome.Pass, "offline_pep_dependency_check=PASS", "mock")
    ];

    // --- Distributions ------------------------------------------------------------------------

    public static IReadOnlyList<DistributionView> Distributions { get; } =
    [
        new("mock/camera-viewer/0.1.0/windows-x64", CandidateId, DistributionId,
            "publication-mock-0001", Target, EpochUtc.AddMinutes(6), 1, "受支持（Mock）"),
        new("mock/camera-viewer/0.0.9/windows-x64", "candidate-sha256-legacy-0009", "distribution-sha256-legacy-0009",
            "publication-mock-0000", Target, EpochUtc.AddDays(-14), 1, "已弃用（Mock）")
    ];

    // --- Precomputed resolution outputs ---------------------------------------------------------
    //
    // These are ENGINE OUTPUTS, transcribed as fixed data. The Mock gateway selects one by scenario
    // and returns it verbatim; it does not walk a requires closure, does not evaluate excludes and
    // does not project a plan. Those are F-RESOLVER's rules and must not be re-implemented behind
    // the UI (WI-PEP-WORKBENCH-UI-SPIKE-001 §3 rule 3).
    //
    // What the UI is therefore tested against is exactly what it will face in production: an opaque
    // resolution result whose origins and conflicts it must render faithfully without recomputing.

    /// <summary>
    /// Resolution for the approved fixture definition, transcribed from
    /// resolved-product-plan.example.json: three capabilities, all explicitly selected.
    /// The child nodes carry the catalogue's requires edges as the engine reports them.
    /// </summary>
    public static ResolvedPlanView PrecomputedPlan { get; } = new(
        VariantId,
        PlanDigest,
        PlatformReleaseId,
        ">=1.0.0 <2.0.0",
        [
            new CapabilityTreeNode(
                "cap.device.acquisition.core", "1.0.0", CapabilityOrigin.RootSelected, "定义中显式选择",
                [new CapabilityTreeNode("cap.studio.shell", "1.0.0", CapabilityOrigin.RootSelected, "requires", [])]),
            new CapabilityTreeNode(
                "cap.studio.shell", "1.0.0", CapabilityOrigin.RootSelected, "定义中显式选择", []),
            new CapabilityTreeNode(
                "cap.viewer.2d.basic", "1.0.0", CapabilityOrigin.RootSelected, "定义中显式选择",
                [new CapabilityTreeNode("cap.studio.shell", "1.0.0", CapabilityOrigin.RootSelected, "requires", [])])
        ],
        ResolvedCapabilityCount: 3,
        ExtensionCount: 1,
        TemplateCount: 2);

    /// <summary>
    /// Resolution for a definition that additionally selects <c>cap.workflow.engine</c>. The engine
    /// reports <c>cap.runtime.core</c> as a requires-closure member — the worked example the approved
    /// Workbench design calls out as "不是冲突". Used to test that the UI renders that distinction.
    /// </summary>
    public static ResolvedPlanView PrecomputedPlanWithRequiredClosure { get; } = new(
        VariantId,
        PlanDigest,
        PlatformReleaseId,
        ">=1.0.0 <2.0.0",
        [
            new CapabilityTreeNode(
                "cap.device.acquisition.core", "1.0.0", CapabilityOrigin.RootSelected, "定义中显式选择",
                [new CapabilityTreeNode("cap.studio.shell", "1.0.0", CapabilityOrigin.RootSelected, "requires", [])]),
            new CapabilityTreeNode(
                "cap.runtime.core", "1.0.0", CapabilityOrigin.RequiredClosure,
                "由 requires 闭包自动引入（不是冲突）：cap.workflow.engine", []),
            new CapabilityTreeNode(
                "cap.studio.shell", "1.0.0", CapabilityOrigin.RootSelected, "定义中显式选择", []),
            new CapabilityTreeNode(
                "cap.viewer.2d.basic", "1.0.0", CapabilityOrigin.RootSelected, "定义中显式选择",
                [new CapabilityTreeNode("cap.studio.shell", "1.0.0", CapabilityOrigin.RootSelected, "requires", [])]),
            new CapabilityTreeNode(
                "cap.workflow.engine", "1.0.0", CapabilityOrigin.RootSelected, "定义中显式选择",
                [new CapabilityTreeNode("cap.runtime.core", "1.0.0", CapabilityOrigin.RequiredClosure, "requires", [])])
        ],
        ResolvedCapabilityCount: 5,
        ExtensionCount: 1,
        TemplateCount: 2);

    /// <summary>Subset-minimal conflict set as the engine would report it. Fixed, not derived.</summary>
    public static IReadOnlyList<ConflictEntry> PrecomputedConflicts { get; } =
    [
        new("cap.mock.bulk.0036 ⇄ cap.mock.bulk.0035", "excludes",
            "'cap.mock.bulk.0036' 声明与 'cap.mock.bulk.0035' 互斥；当前选择同时要求两者。这是最小冲突集，移除任一项即可求解。",
            "$.capabilities"),
        new("compat_range", "range",
            "所选能力集在 '>=1.0.0 <2.0.0' 范围内没有同时满足全部约束的精确 Release。",
            "$.platform_release.compat_range")
    ];

    // --- Provenance ---------------------------------------------------------------------------

    /// <summary>The reverse-lookup chain: field locator → record → plan → every input digest.</summary>
    public static IReadOnlyList<ProvenanceStep> ProvenanceChain { get; } =
    [
        new("现场 Manifest 定位符", DistributionId, "locator"),
        new("Publication", "publication-mock-0001", "publication"),
        new("Candidate", CandidateId, "candidate"),
        new("Build Record", BuildRecordId, "record"),
        new("Resolved Plan (variant)", VariantId, "plan"),
        new("Plan digest", PlanDigest, "digest"),
        new("Platform Release", PlatformReleaseId, "release"),
        new("Definition semantic digest", SemanticDigest, "digest"),
        new("Definition source revision", SourceRevision, "digest"),
        new("Record hash", RecordHash, "digest")
    ];
}
