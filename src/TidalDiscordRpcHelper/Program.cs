using System.Text;
using System.Windows.Forms;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var singleInstanceGuard = SingleInstanceGuard.TryAcquire("Local\\TidalDiscordRpcHelper");
        if (!singleInstanceGuard.IsAcquired)
        {
            MessageBox.Show(
                "Another TidalDiscordRpcHelper instance is already running. Close the existing helper before starting a new one.",
                "TIDAL Discord RPC Helper",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        using var controller = new HelperRuntimeController();
        Directory.CreateDirectory(AppPaths.GetLogsDirectory());
        using var logFileWriter = TextWriter.Synchronized(new StreamWriter(
            AppPaths.GetLogFilePath(),
            append: true,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
        {
            AutoFlush = true
        });
        using var logWriter = new LineBufferingTextWriter(controller.StateStore.AppendLog, logFileWriter);
        using var errorWriter = new LineBufferingTextWriter(controller.StateStore.AppendLog, logFileWriter);

        Console.SetOut(logWriter);
        Console.SetError(errorWriter);

        ApplicationConfiguration.Initialize();
        using var form = new MainForm(controller);
        try
        {
            Application.Run(form);
        }
        finally
        {
            // Stop background logging before the log writers leave their using scopes.
            controller.Dispose();
        }
    }
}
