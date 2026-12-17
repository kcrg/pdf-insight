using System.Net;
using System.Net.Sockets;

namespace Pdf.Insight.Api.Pdf;

internal static class OllamaTransport
{
    public static SocketsHttpHandler CreateHandler(bool loopbackOnly) => new()
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = false,
        ConnectCallback = (request, cancellationToken) =>
            ConnectAsync(request.DnsEndPoint, loopbackOnly, cancellationToken),
    };

    public static bool IsPrivate(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        Span<byte> bytes = stackalloc byte[16];
        address.TryWriteBytes(bytes, out var length);
        return length switch
        {
            4 => bytes[0] == 10 ||
                (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) ||
                (bytes[0] == 192 && bytes[1] == 168) ||
                (bytes[0] == 100 && bytes[1] is >= 64 and <= 127),
            16 => (bytes[0] & 0xfe) == 0xfc,
            _ => false,
        };
    }

    private static async ValueTask<Stream> ConnectAsync(
        DnsEndPoint endpoint,
        bool loopbackOnly,
        CancellationToken cancellationToken)
    {
        var addresses = await Dns.GetHostAddressesAsync(endpoint.Host, cancellationToken);
        var allowed = addresses.Where(loopbackOnly ? IPAddress.IsLoopback : IsPrivate).ToArray();
        if (allowed.Length == 0)
        {
            throw new HttpRequestException("Ollama did not resolve to an allowed private address.");
        }

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(allowed, endpoint.Port, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
