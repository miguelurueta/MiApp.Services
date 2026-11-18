using System.Net;
using System.Net.Sockets;
using Azure;

namespace MiApp.Services.Service.Email.Queue;

/// <summary>Bounded, allowlisted diagnostics. Never projects exception text, stack, data or response bodies.</summary>
public sealed record EmailProviderFailureDiagnostic(string Stage, string ExceptionType, string CauseType,
    int? HttpStatus, string? SocketCode, string? TransportCode, string? RequestId)
{
    public static EmailProviderFailureDiagnostic FromException(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        int? http = null;
        string? socket = null, transport = null, requestId = null;
        var cause = TypeCode(error);
        var pending = new List<Exception> { error };
        for (var index = 0; index < pending.Count && index < 32; index++)
        {
            var current = pending[index];
            if (TypeCode(current) is var known && known != "OtherException") cause = known;
            if (current is RequestFailedException azure)
            {
                if (http is null && azure.Status is >= 100 and <= 599) http = azure.Status;
                // Read only the standard request-id header, accepting UUIDs only. Ignore arbitrary IDs.
                try
                {
                    var response = azure.GetRawResponse();
                    if (requestId is null && response is not null
                        && response.Headers.TryGetValue("x-ms-request-id", out var value)
                        && value.Length <= 38 && Guid.TryParse(value, out var guid)) requestId = guid.ToString("D");
                }
                catch (Exception) { /* A broken response accessor must not prevent quarantine. */ }
            }
            if (http is null && current is HttpRequestException { StatusCode: { } status }
                && (int)status is >= 100 and <= 599) http = (int)status;
            if (current is SocketException network && Enum.IsDefined(network.SocketErrorCode))
                socket ??= network.SocketErrorCode.ToString();
            if (current is WebException web && Enum.IsDefined(web.Status)) transport ??= web.Status.ToString();
            if (current is AggregateException aggregate)
                pending.AddRange(aggregate.InnerExceptions.Take(32 - pending.Count));
            else if (current.InnerException is not null && pending.Count < 32) pending.Add(current.InnerException);
        }
        return new("provider_send", TypeCode(error), cause, http, socket, transport, requestId);
    }

    private static string TypeCode(Exception error) => error switch
    {
        RequestFailedException => "RequestFailedException",
        HttpRequestException => "HttpRequestException",
        SocketException => "SocketException",
        WebException => "WebException",
        TaskCanceledException => "TaskCanceledException",
        OperationCanceledException => "OperationCanceledException",
        TimeoutException => "TimeoutException",
        System.Security.Authentication.AuthenticationException => "AuthenticationException",
        FormatException => "FormatException",
        ArgumentException => "ArgumentException",
        InvalidOperationException => "InvalidOperationException",
        IOException => "IOException",
        AggregateException => "AggregateException",
        _ when error.GetType() == typeof(Exception) => "Exception",
        _ => "OtherException"
    };
}
