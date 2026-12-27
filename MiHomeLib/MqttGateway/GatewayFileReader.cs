using System;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MiHomeLib.MqttGateway;

internal sealed class GatewayFileReader(string host, int port, string login, string endMarker, TimeSpan silenceTimeout)
{
    // Give up when the gateway sends nothing for this long; any received data restarts the wait
    private readonly TimeSpan _silenceTimeout = silenceTimeout;
    private const string END_LINE = "\r\n";
    private const string PROMPT = ": ";

    /// <summary>The largest answer accepted for one command; a gateway that never prints its prompt is not read forever.</summary>
    internal int MaxResponseChars { get; set; } = 16 * 1024 * 1024;

    /// <summary>Upper bound for reading one file, in addition to the silence timeout.</summary>
    internal TimeSpan TotalTimeout { get; set; } = TimeSpan.FromSeconds(60);

    private async Task<string> ReadUntilAsync(NetworkStream stream, string endMarker, string operation,
        CancellationToken cancellationToken, string failString = "Password: ")
    {
        var response = new StringBuilder();
        var buffer = new byte[4096];
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int count;
            using (var silence = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            using (silence.Token.Register(stream.Dispose))
            {
                silence.CancelAfter(TimeSpan.FromMilliseconds(Math.Max(1, _silenceTimeout.TotalMilliseconds)));
                try
                {
                    count = await stream.ReadAsync(buffer, 0, buffer.Length, silence.Token).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (silence.IsCancellationRequested)
                        throw new TimeoutException($"No data ending with marker '{endMarker}' detected within {_silenceTimeout.TotalSeconds} seconds");
                }
                catch (Exception exception) when (silence.IsCancellationRequested && exception is not TimeoutException)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    throw new TimeoutException($"No data ending with marker '{endMarker}' detected within {_silenceTimeout.TotalSeconds} seconds", exception);
                }
            }
            if (count == 0) throw new EndOfStreamException("Gateway closed the telnet connection.");
            response.Append(Encoding.ASCII.GetString(buffer, 0, count));
            if (response.Length > MaxResponseChars)
                throw new InvalidDataException($"The gateway answer to '{operation}' exceeded {MaxResponseChars} characters.");
            if (EndsWith(response, failString))
                throw new UnauthorizedAccessException("Gateway telnet requires password authentication.");
            if (EndsWith(response, endMarker))
                return response.ToString(0, response.Length - endMarker.Length).TrimEnd('\r', '\n');
        }
    }

    private static bool EndsWith(StringBuilder text, string suffix)
    {
        if (text.Length < suffix.Length) return false;
        var offset = text.Length - suffix.Length;
        for (var i = 0; i < suffix.Length; i++)
            if (text[offset + i] != suffix[i]) return false;
        return true;
    }
    private async Task WriteStringToStreamAsync(NetworkStream stream, string s, CancellationToken cancellationToken)
    {
        var bytes = Encoding.ASCII.GetBytes(s + END_LINE);
        await stream.WriteAsync(bytes, 0, bytes.Length, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }
    internal async Task<byte[]> ReadFileAsync(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var total = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        total.CancelAfter(TotalTimeout);
        var token = total.Token;
        using var client = new TcpClient();
        using var cancellation = token.Register(client.Dispose);
        try
        {
            await GatewayConnection.ConnectAsync(client, host, port, "telnet",
                " (see the gateway page in the project wiki)", token).ConfigureAwait(false);
            using var stream = client.GetStream();
            await ReadUntilAsync(stream, PROMPT, "login prompt", token).ConfigureAwait(false);
            await WriteStringToStreamAsync(stream, login, token).ConfigureAwait(false);
            await ReadUntilAsync(stream, endMarker, "login", token).ConfigureAwait(false);
            await WriteStringToStreamAsync(stream, "", token).ConfigureAwait(false);
            await ReadUntilAsync(stream, endMarker, "empty line", token).ConfigureAwait(false);
            var listCommand = $"ls {path}";
            await WriteStringToStreamAsync(stream, listCommand, token).ConfigureAwait(false);
            var listing = await ReadUntilAsync(stream, endMarker, listCommand, token).ConfigureAwait(false);
            if (listing.EndsWith("No such file or directory", StringComparison.Ordinal))
                throw new FileNotFoundException($"Looks like file '{path}' is not found on your device");
            var command = $"cat {path} | base64";
            await WriteStringToStreamAsync(stream, command, token).ConfigureAwait(false);
            var response = await ReadUntilAsync(stream, endMarker, command, token).ConfigureAwait(false);
            var data = response.Replace(command + END_LINE, string.Empty).Replace(END_LINE, string.Empty);
            // For an empty file base64 prints nothing, and the answer is only the echo of the command.
            if (data.Length == 0 || data == command) return Array.Empty<byte>();
            return DecodeBase64(path, response, data);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception exception) when (total.IsCancellationRequested && exception is not TimeoutException)
        {
            throw new TimeoutException($"Reading '{path}' from the gateway took longer than {TotalTimeout.TotalSeconds} seconds.", exception);
        }
    }

    // The gateway answers with an error text instead of base64 when the command fails, e.g. without a base64 binary.
    private static byte[] DecodeBase64(string path, string response, string data)
    {
        try
        {
            if (data.Length > 0 && data.All(IsBase64Character)) return Convert.FromBase64String(data);
            throw NotBase64(path, response, null);
        }
        catch (FormatException exception)
        {
            throw NotBase64(path, response, exception);
        }
    }

    private static bool IsBase64Character(char c) =>
        c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '+' or '/' or '=';

    private static InvalidDataException NotBase64(string path, string response, Exception? inner)
    {
        var lines = response.Split(new[] { END_LINE, "\n" }, StringSplitOptions.RemoveEmptyEntries);
        // The first line echoes the command; the gateway's own answer follows it.
        var answer = lines.Skip(1).FirstOrDefault(line => line.Trim().Length > 0) ?? lines.FirstOrDefault() ?? string.Empty;
        if (answer.Length > 200) answer = answer.Substring(0, 200);
        return new InvalidDataException(
            $"The gateway did not return '{path}' as base64. First line of its answer: '{answer.Trim()}'. " +
            "Make sure the gateway firmware has the 'base64' command.", inner);
    }
}
