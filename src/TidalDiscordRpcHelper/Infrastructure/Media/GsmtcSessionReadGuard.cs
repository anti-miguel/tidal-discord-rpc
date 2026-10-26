public static class GsmtcSessionReadGuard
{
    public static async Task<SessionObservation?> TryReadAsync(
        string sourceAppId,
        Func<Task<SessionObservation?>> readAsync,
        Action<string>? logWarning = null)
    {
        try
        {
            return await readAsync();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            var message = string.IsNullOrWhiteSpace(ex.Message) ? "no message" : ex.Message;
            logWarning?.Invoke(
                $"Skipping session '{sourceAppId}' because media properties could not be read. " +
                $"Type={ex.GetType().Name} HResult=0x{ex.HResult:X8} Message={message}");
            return null;
        }
    }
}
