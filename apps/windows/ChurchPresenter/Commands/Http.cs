using System.Globalization;
using System.Text;

namespace ChurchPresenter.Commands;

/// <summary>A request that gets no result. The message is for the person who set up the device.</summary>
sealed class HttpProblem(int status, string code, string message) : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
}

/// <summary>
/// One request of HTTP/1.1, as much of it as the remote control needs: each connection brings one request, and a body says how long it is.
/// The head is read first, so that the server can refuse a stranger before it takes a body.
/// </summary>
sealed class HttpCall
{
    public const int MaxHead = 16 * 1024, MaxBody = 8 * 1024 * 1024;
    static readonly UTF8Encoding Utf8 = new(false, throwOnInvalidBytes: true);

    readonly Stream _stream;
    readonly byte[] _rest;

    public string Method { get; }
    /// <summary>The parts of the path, without the signs that a URL needs.</summary>
    public string[] Path { get; }
    public Dictionary<string, string> Query { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Headers { get; } = new(StringComparer.OrdinalIgnoreCase);

    HttpCall(Stream stream, string head, byte[] rest)
    {
        (_stream, _rest) = (stream, rest);
        var lines = head.Split("\r\n");
        if (lines[0].Split(' ') is not [var method, ['/', ..] target, "HTTP/1.1" or "HTTP/1.0"]) throw new HttpProblem(400, "usage", "This is not a request that the app can read.");
        Method = method;
        foreach (var line in lines.Skip(1))
        {
            int cut = line.IndexOf(':');
            if (cut <= 0 || char.IsWhiteSpace(line[cut - 1]) || !Headers.TryAdd(line[..cut], line[(cut + 1)..].Trim()) && line.StartsWith("Content-Length", StringComparison.OrdinalIgnoreCase))
                throw new HttpProblem(400, "usage", "This is not a request that the app can read.");
        }
        var parts = target.Split('?', 2);
        Path = parts[0].Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToArray();
        foreach (var pair in parts.Length > 1 ? parts[1].Split('&', StringSplitOptions.RemoveEmptyEntries) : [])
        {
            var (name, value) = pair.Split('=', 2) is [var n, var v] ? (n, v) : (pair, "true");
            Query[Uri.UnescapeDataString(name.Replace('+', ' '))] = Uri.UnescapeDataString(value.Replace('+', ' '));
        }
    }

    /// <summary>Reads the head. Null when the other side closed before it sent one.</summary>
    public static async Task<HttpCall?> Read(Stream stream, CancellationToken stop)
    {
        var buffer = new byte[MaxHead];
        int have = 0;
        while (have < buffer.Length)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(have), stop).ConfigureAwait(false);
            if (n == 0) return null;
            have += n;
            int end = buffer.AsSpan(0, have).IndexOf("\r\n\r\n"u8);
            if (end >= 0) return new(stream, Encoding.Latin1.GetString(buffer, 0, end), buffer[(end + 4)..have]);
        }
        throw new HttpProblem(431, "usage", "The request has too many headers.");
    }

    /// <summary>The body as text; empty when there is none.</summary>
    public async Task<string> Body(CancellationToken stop)
    {
        if (Headers.ContainsKey("Transfer-Encoding")) throw new HttpProblem(411, "usage", "Send the body with a Content-Length.");
        if (!Headers.TryGetValue("Content-Length", out var text)) return "";
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var length)) throw new HttpProblem(text.All(char.IsAsciiDigit) ? 413 : 400, "usage", "The body is too long.");
        if (length > MaxBody) throw new HttpProblem(413, "usage", $"The body is too long. It can have {MaxBody / 1024 / 1024} MB.");
        if (_rest.Length < length && Headers.TryGetValue("Expect", out var expect) && expect.Equals("100-continue", StringComparison.OrdinalIgnoreCase))
            await _stream.WriteAsync("HTTP/1.1 100 Continue\r\n\r\n"u8.ToArray(), stop).ConfigureAwait(false);
        var body = new byte[length];
        int have = Math.Min(_rest.Length, length);
        _rest.AsSpan(0, have).CopyTo(body);
        await _stream.ReadExactlyAsync(body.AsMemory(have), stop).ConfigureAwait(false);
        try { return Utf8.GetString(body); }
        catch (DecoderFallbackException) { throw new HttpProblem(400, "usage", "The body is not UTF-8 text."); }
    }

    /// <summary>The key that the request brings; empty when it has none. A key in the address would stay in histories and logs, so nothing looks for it there.</summary>
    public string Key => Headers.GetValueOrDefault("Authorization", "") is var a && a.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? a[7..].Trim() : "";
}

sealed record HttpReply(int Status, string Type, byte[] Body)
{
    public byte[] ToBytes()
    {
        var word = Status switch { 200 => "OK", 400 => "Bad Request", 401 => "Unauthorized", 403 => "Forbidden", 404 => "Not Found", 405 => "Method Not Allowed", 409 => "Conflict", 503 => "Service Unavailable", _ => "Error" };
        // The page brings all that it needs, so a browser is told to take nothing from elsewhere and to keep nothing.
        var head = $"HTTP/1.1 {Status} {word}\r\nContent-Type: {Type}\r\nContent-Length: {Body.Length}\r\nConnection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\n"
            + "Content-Security-Policy: default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' blob:; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'\r\n\r\n";
        return [.. Encoding.ASCII.GetBytes(head), .. Body];
    }
}
