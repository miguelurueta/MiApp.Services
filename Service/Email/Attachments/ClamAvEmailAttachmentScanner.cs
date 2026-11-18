using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Options;

namespace MiApp.Services.Service.Email.Attachments;

public sealed class EmailAttachmentScannerOptions
{
    public string Provider { get; set; } = "Disabled";
    public string Address { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 3310;
    public int TimeoutSeconds { get; set; } = 30;
    // ClamD TCP has no authentication. This adapter only permits a local daemon/tunnel.
    public bool IsValid() => Provider == "Disabled" || (Provider == "ClamD"
        && IPAddress.TryParse(Address, out var ip) && IPAddress.IsLoopback(ip)
        && Port is > 0 and <= 65535 && TimeoutSeconds is > 0 and <= 120);
}

/// <summary>Streams a PDF to a local ClamD instance; never invokes a shell or sends a cabinet path.</summary>
public sealed class ClamAvEmailAttachmentScanner(IOptions<EmailAttachmentScannerOptions> settings,
    IOptions<EmailAttachmentOptions> attachmentSettings) : IEmailAttachmentScanner
{
    public async Task<bool> IsSafeAsync(Stream content, string contentType, CancellationToken ct)
    {
        var options = settings.Value;
        if (options.Provider != "ClamD" || !options.IsValid())
            throw new EmailAttachmentException("EMAIL_ATTACHMENT_SCANNER_UNAVAILABLE", false);
        if (contentType != "application/pdf" || !content.CanSeek || content.Length < 5
            || content.Length > attachmentSettings.Value.MaxFileBytes) return false;
        var position = content.Position;
        var signature = new byte[5];
        await content.ReadExactlyAsync(signature, ct);
        content.Position = position;
        if (!signature.AsSpan().SequenceEqual("%PDF-"u8)) return false;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Parse(options.Address), options.Port, timeout.Token);
            await using var network = client.GetStream();
            await network.WriteAsync("zINSTREAM\0"u8.ToArray(), timeout.Token);
            var buffer = new byte[81920];
            var length = new byte[4];
            long total = 0;
            int read;
            while ((read = await content.ReadAsync(buffer, timeout.Token)) > 0)
            {
                total = checked(total + read);
                if (total > attachmentSettings.Value.MaxFileBytes) return false;
                BinaryPrimitives.WriteInt32BigEndian(length, read);
                await network.WriteAsync(length, timeout.Token);
                await network.WriteAsync(buffer.AsMemory(0, read), timeout.Token);
            }
            await network.WriteAsync(new byte[4], timeout.Token);
            var reply = new byte[4096];
            var used = 0;
            while (used < reply.Length)
            {
                var received = await network.ReadAsync(reply.AsMemory(used), timeout.Token);
                if (received == 0) break;
                used += received;
                var terminator = Array.IndexOf(reply, (byte)0, 0, used);
                if (terminator < 0) continue;
                var result = Encoding.ASCII.GetString(reply, 0, terminator);
                if (result == "stream: OK") return true;
                if (result.StartsWith("stream: ", StringComparison.Ordinal) && result.EndsWith(" FOUND", StringComparison.Ordinal)) return false;
                break;
            }
            throw new EmailAttachmentException("EMAIL_ATTACHMENT_SCANNER_UNAVAILABLE", false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        { throw new EmailAttachmentException("EMAIL_ATTACHMENT_SCANNER_UNAVAILABLE", false); }
        catch (Exception error) when (error is SocketException or IOException)
        { throw new EmailAttachmentException("EMAIL_ATTACHMENT_SCANNER_UNAVAILABLE", false); }
    }
}
