using System.Runtime.ExceptionServices;
using System.Windows.Forms;

namespace TidalDiscordRpcHelper.Tests;

public sealed class ArtworkLatencyDiagnosticsTests
{
    [Fact]
    public void DiagnosticsMenu_OpensSelectableEmptyAndLastBreakdown_WithoutStartingRuntime()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var controller = new HelperRuntimeController(
                    () => new AppOptionsLoadResult(new AppOptions(), []),
                    (_, _) => { },
                    (_, _) => throw new InvalidOperationException("Runtime must not start during this check."),
                    "appsettings.json");
                using var form = new MainForm(controller);
                var menuItem = form.MainMenuStrip!.Items.OfType<ToolStripMenuItem>()
                    .Single(item => item.Text == "Artwork latency...");

                void CheckDialog(string expected)
                {
                    menuItem.PerformClick();
                    using var dialog = Application.OpenForms.Cast<Form>().Single(window => window.Text == "Artwork latency");
                    var text = Assert.IsType<TextBox>(Assert.Single(dialog.Controls.Cast<Control>()));
                    Assert.True(text.ReadOnly);
                    Assert.True(text.Multiline);
                    text.SelectAll();
                    Assert.Equal(expected, text.SelectedText);
                    dialog.Close();
                }

                CheckDialog("No artwork timing recorded yet.");
                const string breakdown = "[Artwork Latency] total=200ms outcome=animated";
                controller.StateStore.OnArtworkLatency(breakdown);
                controller.StateStore.SetStopped();
                CheckDialog(breakdown);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        })
        { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Diagnostics window check timed out.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
