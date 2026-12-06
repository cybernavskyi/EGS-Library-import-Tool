using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Recovery;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Core.Tests.Presentation;

public sealed class InterruptedImportsTests
{
    [Fact]
    public async Task BothKinds_AreListed_AndFinishedBackupsAreNot()
    {
        using var fx = new PresentationFixture();
        fx.Import.WriteFinishedBackup("20260930-100000");

        fx.Import.WriteFinishedBackup("20261001-080000");
        fx.Import.EditJournal("20261001-080000", j =>
        {
            j.Outcome = JournalOutcome.BackingUp;
            j.CreatedAt = new DateTimeOffset(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);
        });

        var unreadable = Path.Combine(fx.Import.BackupRoot, "20261001-090000");
        Directory.CreateDirectory(Path.Combine(unreadable, "registry"));
        File.WriteAllText(Path.Combine(unreadable, "journal.json"), "{ not json");

        var busy = new BusyTracker();
        var notifications = new NotificationCenter();
        var model = new InterruptedImportsViewModel(fx.Import.Settings, fx.Dependencies.Services, busy, notifications);
        var recorder = new PropertyRecorder(model);

        await model.RefreshCommand.ExecuteAsync();

        Assert.True(model.HasItems);
        Assert.Contains(nameof(InterruptedImportsViewModel.HasItems), recorder.Names);
        Assert.False(model.CheckFailed);
        Assert.Empty(notifications.Items);
        Assert.False(busy.IsBusy);
        Assert.Equal(2, model.Items.Count);

        var interrupted = Assert.Single(model.Items, i => i.Kind == InterruptedImportKind.Interrupted);
        Assert.Equal("20261001-080000", interrupted.BackupId);
        Assert.Equal(new DateTime(2026, 10, 1, 8, 0, 0), interrupted.LocalTime);
        Assert.Equal(UiText.InterruptedTitle(InterruptedImportKind.Interrupted), interrupted.Title);
        Assert.Equal(UiText.InterruptedText(InterruptedImportKind.Interrupted, UiText.FormatTime(new DateTime(2026, 10, 1, 8, 0, 0))), interrupted.Message);

        var unknown = Assert.Single(model.Items, i => i.Kind == InterruptedImportKind.UnreadableRecord);
        Assert.Equal("20261001-090000", unknown.BackupId);
        Assert.Equal(new DateTime(2026, 10, 1, 9, 0, 0), unknown.LocalTime);
        Assert.Equal(unreadable, unknown.BackupFolder);
        Assert.Contains(unreadable, unknown.Details, StringComparison.Ordinal);
        Assert.NotEqual(interrupted.Title, unknown.Title);
    }

    [Fact]
    public async Task NoBackups_GiveAnEmptyList()
    {
        using var fx = new PresentationFixture();
        var model = new InterruptedImportsViewModel(fx.Import.Settings, fx.Dependencies.Services, new BusyTracker(), new NotificationCenter());
        var recorder = new PropertyRecorder(model);
        Assert.Equal(InterruptedCheckStatus.NotChecked, model.CheckStatus);
        Assert.False(model.HasSucceededCheck);
        Assert.False(model.CheckFailed);

        await model.RefreshAsync();

        Assert.False(model.HasItems);
        Assert.False(model.CheckFailed);
        Assert.True(model.HasSucceededCheck);
        Assert.Equal(InterruptedCheckStatus.Succeeded, model.CheckStatus);
        Assert.Contains(nameof(InterruptedImportsViewModel.CheckStatus), recorder.Names);
    }

    [Fact]
    public async Task FailedCheck_BecomesAMessage()
    {
        using var fx = new PresentationFixture();
        var settings = fx.Import.Settings with { BackupsToKeep = 0 }; // the import service refuses this setting
        var notifications = new NotificationCenter();
        var model = new InterruptedImportsViewModel(settings, fx.Dependencies.Services, new BusyTracker(), notifications);

        await model.RefreshAsync();

        Assert.True(model.CheckFailed);
        Assert.Equal(InterruptedCheckStatus.Failed, model.CheckStatus);
        Assert.False(model.HasSucceededCheck);
        Assert.False(model.HasItems);
        var notice = Assert.Single(notifications.Items);
        Assert.Equal(UiText.InterruptedCheckFailed(new InvalidOperationException()).Title, notice.Title);
    }

    [Fact]
    public async Task TheWindowModel_ChecksThroughTheCommonServiceSeam()
    {
        using var fx = new PresentationFixture();
        var created = 0;
        var fail = false;
        fx.ServiceFactory = (settings, services) =>
        {
            created++;
            if (fail)
            {
                throw new InvalidOperationException("No service");
            }

            return new ImportService(settings, services);
        };
        var main = fx.CreateMain();
        await main.InterruptedImports.RefreshAsync();
        Assert.Equal(1, created);
        Assert.Equal(InterruptedCheckStatus.Succeeded, main.InterruptedImports.CheckStatus);

        fail = true;
        await main.InterruptedImports.RefreshAsync();
        Assert.Equal(2, created);
        Assert.Equal(InterruptedCheckStatus.Failed, main.InterruptedImports.CheckStatus);
        Assert.Contains("No service", Assert.Single(main.Notifications.Items).Details, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("20261001-090000", 2026, 10, 1, 9, 0, 0)]
    [InlineData("20261001-090005-12", 2026, 10, 1, 9, 0, 5)]
    public void BackupId_GivesItsTime(string id, int y, int mo, int d, int h, int mi, int s)
    {
        Assert.Equal(new DateTime(y, mo, d, h, mi, s), InterruptedImportsViewModel.TimeFromId(id));
    }

    [Fact]
    public void DamagedTimes_AreUnknown()
    {
        Assert.Null(InterruptedImportsViewModel.TimeFromId("20261399-999999"));
        Assert.Null(InterruptedImportsViewModel.TimeFromId("short"));
        Assert.Null(InterruptedImportsViewModel.ToLocal(default(DateTimeOffset), TimeZoneInfo.Utc));
        Assert.Null(InterruptedImportsViewModel.ToLocal(null, TimeZoneInfo.Utc));
    }
}
