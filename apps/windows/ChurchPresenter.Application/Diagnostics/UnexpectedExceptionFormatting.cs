namespace ChurchPresenter.Diagnostics;

/// <summary>
/// Shared formatting for recoverable operator-facing error text and crash diagnostics.
/// </summary>
public static class UnexpectedExceptionFormatting
{
    public static string GetDisplayMessage(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        if (exception is AggregateException aggregate)
        {
            foreach (Exception inner in aggregate.Flatten().InnerExceptions)
            {
                if (!string.IsNullOrWhiteSpace(inner.Message))
                    return inner.Message;
            }
        }

        if (!string.IsNullOrWhiteSpace(exception.Message)
            && !IsGenericAggregateMessage(exception))
        {
            return exception.Message;
        }

        return exception.InnerException?.Message ?? string.Empty;
    }

    private static bool IsGenericAggregateMessage(Exception exception) =>
        exception is AggregateException
        && (string.IsNullOrWhiteSpace(exception.Message)
            || exception.Message.StartsWith("One or more errors occurred", StringComparison.Ordinal));

    public static string FormatStatusMessage(Exception exception, bool canRecover)
    {
        ArgumentNullException.ThrowIfNull(exception);

        string text = GetDisplayMessage(exception);
        if (string.IsNullOrWhiteSpace(text))
            text = exception.GetType().Name;

        return canRecover
            ? $"Recovered from an unexpected error: {text}"
            : $"A fatal error occurred: {text}";
    }

    public static string FormatCrashDetail(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        string hresult = exception is System.Runtime.InteropServices.COMException com
            ? $" hresult=0x{com.HResult:X8}"
            : string.Empty;

        string message = GetDisplayMessage(exception);
        if (string.IsNullOrWhiteSpace(message))
            message = "(no message)";

        string detail = $"{exception.GetType().Name} msg={message}{hresult}";
        if (exception is AggregateException aggregate)
        {
            var innerMessages = aggregate.Flatten().InnerExceptions
                .Select(static inner => inner.GetType().Name + ": " + (string.IsNullOrWhiteSpace(inner.Message) ? "(no message)" : inner.Message))
                .ToArray();
            if (innerMessages.Length > 0)
                detail += " inners=[" + string.Join("; ", innerMessages) + "]";
        }

        return detail;
    }
}
