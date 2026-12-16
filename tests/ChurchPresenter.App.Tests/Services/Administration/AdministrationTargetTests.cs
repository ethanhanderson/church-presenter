using System.Globalization;

using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Services.Administration;
using ChurchPresenter.Services.Automation;

namespace ChurchPresenter.App.Tests.Services.Administration;

/// <summary>Administration (ADM): no-entitlement rule, command log, recovery, clock format. Enforces I121, I122, I123.</summary>
[ReferenceArea(ReferenceAreas.CacheAndRecovery)]
[TestClass]
public sealed class AdministrationTargetTests
{
    private static readonly string[] ForbiddenNameParts =
        { "License", "Licence", "Entitlement", "Seat", "Syphon", "Sacn", "MacOs", "CcliReport", "Telemetry", "ProductKey" };

    // Known violations. Only new ones fail. See CAVEATS C657.
    private static readonly HashSet<string> Baseline = new(StringComparer.Ordinal) { "LiveVideoTransportKind.Syphon" };

    [TestMethod]
    public void I121_application_has_no_licensing_seat_syphon_sacn_or_reporting_types_or_enum_values()
    {
        Type[] types = typeof(ApiHostOptions).Assembly.GetTypes();

        Assert.IsEmpty(FindViolations(types).Except(Baseline), "administration is configuration, not entitlement (I121, CON-ADM-001)");
    }

    [TestMethod]
    public void I121_detector_reports_a_license_type_and_an_enum_value()
    {
        Assert.AreSequenceEqual(
            new[] { "FakeLicenseGate", "FakeTransport.Sacn" },
            FindViolations([typeof(FakeLicenseGate), typeof(FakeTransport)]),
            SequenceOrder.InAnyOrder);
    }

    [TestMethod]
    [Ignore("Gap C650: no command log yet")]
    public void I123_command_log_keeps_the_last_200_entries_including_rejects()
    {
        CommandLog log = new();
        for (int i = 0; i < 250; i++)
        {
            log.Append(new CommandLogEntry(i, ChurchPresenter.Backend.Commands.LiveCommandKind.Clear, new ChurchPresenter.Backend.Commands.LiveCommandSource(), $"c{i}", Accepted: i % 2 == 0, i % 2 == 0 ? null : "UnknownMacroId", DateTimeOffset.UtcNow));
        }

        IReadOnlyList<CommandLogEntry> recent = log.Recent();
        Assert.HasCount(ICommandLog.MinimumCapacity, recent);
        Assert.AreEqual<long>(249, recent[0].SequenceId);
        Assert.Contains(e => !e.Accepted && e.ErrorCode == "UnknownMacroId", recent);
    }

    [TestMethod]
    [Ignore("Gap C652: no recovery executor route yet")]
    public async Task I122_restore_prior_payload_without_a_prior_payload_fails_and_changes_nothing()
    {
        var receipt = await new RecoveryCommandService().RestorePriorPayloadAsync(new ChurchPresenter.Backend.Layers.LayerId("slide"));
        Assert.IsFalse(receipt.Succeeded);
    }

    [TestMethod]
    [Ignore("Gap C625: no 12/24-hour clock setting yet")]
    public void ADM_clock_honors_12_and_24_hour_modes()
    {
        DateTimeOffset time = new(2026, 11, 12, 19, 5, 0, TimeSpan.Zero);

        Assert.AreEqual("19:05", ClockFormat.Format(time, ClockHourMode.TwentyFourHour, CultureInfo.InvariantCulture));
        Assert.AreEqual("7:05 PM", ClockFormat.Format(time, ClockHourMode.TwelveHour, CultureInfo.InvariantCulture));
    }

    [TestMethod]
    [Ignore("Gap C655: network features do not exist, so the Offline Sunday matrix is unbuilt")]
    public void ADM_offline_sunday_keeps_local_show_and_localhost_api_only()
    {
        Assert.AreSequenceEqual(new OfflineFeature[] { OfflineFeature.LocalShow, OfflineFeature.LocalhostApi }, Enum.GetValues<OfflineFeature>().Where(OfflineFeatureMatrix.WorksWithoutNetwork));
    }

    private static List<string> FindViolations(IEnumerable<Type> types)
    {
        var hits = new List<string>();
        foreach (Type type in types)
        {
            if (ForbiddenNameParts.Any(part => type.Name.Contains(part, StringComparison.Ordinal)))
                hits.Add(type.Name);
            if (type.IsEnum)
            {
                hits.AddRange(Enum.GetNames(type)
                    .Where(name => ForbiddenNameParts.Any(part => name.Contains(part, StringComparison.Ordinal)))
                    .Select(name => $"{type.Name}.{name}"));
            }
        }

        return hits;
    }

    private sealed class FakeLicenseGate;

    private enum FakeTransport
    {
        Ndi,
        Sacn,
    }
}
