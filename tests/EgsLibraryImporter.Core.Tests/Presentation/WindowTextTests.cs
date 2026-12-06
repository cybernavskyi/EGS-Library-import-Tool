using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Core.Tests.Presentation;

/// <summary>Texts of the window's start-up settings and of the technical details in the operation panels.</summary>
public sealed class WindowTextTests
{
    [Fact]
    public void TestModeText_SaysTheRealLauncherIsNeitherCheckedNorClosed()
    {
        var text = UiText.TestModeText(@"D:\Test\epic", @"D:\Test\data");

        Assert.Contains("neither checked nor closed", text, StringComparison.Ordinal);
        Assert.Contains(@"D:\Test\epic", text, StringComparison.Ordinal);
        Assert.Contains(@"D:\Test\data", text, StringComparison.Ordinal);
        Assert.DoesNotContain("however", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ThemeSettingTexts_NameTheAllowedValues()
    {
        Assert.Contains("--theme light", UiText.ArgumentUnknown("--colour"), StringComparison.Ordinal);
        Assert.Contains("--theme dark", UiText.ArgumentUnknown("--colour"), StringComparison.Ordinal);
        Assert.Contains("light or dark", UiText.ArgumentMissingTheme, StringComparison.Ordinal);

        var invalid = UiText.ArgumentThemeInvalid("blue");
        Assert.Contains("\"blue\"", invalid, StringComparison.Ordinal);
        Assert.Contains("--theme light", invalid, StringComparison.Ordinal);
        Assert.Contains("--theme dark", invalid, StringComparison.Ordinal);

        // Shown inside the start-up error text, which adds that nothing was read or changed.
        Assert.StartsWith(invalid, UiText.StartupErrorText(invalid), StringComparison.Ordinal);
    }

    [Fact]
    public void LeavingAGameAsItIs_HasItsOwnCalmStatus_AndEveryOtherPairKeepsTheGeneralText()
    {
        Assert.Equal(UiText.GameLeftAsItIsStatus, UiText.RollbackActionStatusText(RollbackActionKind.SkipGame, RollbackActionStatus.Skipped));
        Assert.DoesNotContain("Not done", UiText.GameLeftAsItIsStatus, StringComparison.Ordinal);
        foreach (var kind in Enum.GetValues<RollbackActionKind>())
        {
            foreach (var status in Enum.GetValues<RollbackActionStatus>())
            {
                if (kind == RollbackActionKind.SkipGame && status == RollbackActionStatus.Skipped)
                {
                    continue;
                }

                Assert.Equal(UiText.RollbackActionStatusText(status), UiText.RollbackActionStatusText(kind, status));
            }
        }
    }

    [Fact]
    public void TechnicalDetailsHeaders_SayWhatTheDetailsBelongTo_AndAreAllDifferent()
    {
        string[] headers =
        [
            UiText.TechnicalDetailsHeader,
            UiText.GameTechnicalDetailsHeader,
            UiText.FolderTechnicalDetailsHeader,
            UiText.StepTechnicalDetailsHeader,
            UiText.OperationTechnicalDetailsHeader,
        ];

        Assert.All(headers, h => Assert.StartsWith(UiText.TechnicalDetailsHeader, h, StringComparison.Ordinal));
        Assert.Equal(headers.Length, headers.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Contains("game", UiText.GameTechnicalDetailsHeader, StringComparison.Ordinal);
        Assert.Contains("folder", UiText.FolderTechnicalDetailsHeader, StringComparison.Ordinal);
        Assert.Contains("step", UiText.StepTechnicalDetailsHeader, StringComparison.Ordinal);
        Assert.Contains("operation", UiText.OperationTechnicalDetailsHeader, StringComparison.Ordinal);
    }
}
