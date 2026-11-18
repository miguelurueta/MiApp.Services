using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.Email;

namespace MiApp.Services.Service.Email;

/// <summary>Allowlisted projection; exception messages, SQL and arbitrary details are never copied or truncated.</summary>
public static class EmailFailureDiagnostics
{
    public static Dictionary<string, object?> CreateMetadata(string stage, string operation,
        Exception? cause = null, object[]? upstreamErrors = null)
    {
        var upstream = upstreamErrors?.OfType<EmailRepositoryDiagnostic>().FirstOrDefault();
        cause ??= upstream?.Cause;
        var secondary = new List<Exception>();
        var current = cause;
        for (var depth = 0; current is not null && depth < 32; depth++)
        {
            if (current is DatabaseOperationDiagnosticException database)
            {
                secondary.AddRange(database.Diagnostic.Secondary.Select(s => s.Cause));
                current = database.Diagnostic.Cause;
                break;
            }
            current = current.InnerException;
        }
        var primary = Classify(cause is DatabaseOperationDiagnosticException wrapper ? wrapper.Diagnostic.Cause : cause);
        var metadata = new Dictionary<string, object?> {
            ["Stage"] = stage, ["Operation"] = operation, ["TechnicalDetail"] = primary.Detail
        };
        if (primary.Code is not null) metadata["TechnicalCode"] = primary.Code;
        if (upstream?.EngineCode is int engineCode)
        {
            metadata["DependencyResultCode"] = engineCode;
            if (primary.Code is null && engineCode == 412)
            {
                metadata["TechnicalCode"] = "EMAIL_PERSISTENCE_SCHEMA_INVALID";
                metadata["TechnicalDetail"] = "La persistencia requiere tablas transaccionales y un indice unico completo de idempotencia.";
            }
        }
        if (secondary.Count > 0)
        {
            metadata["SecondaryFailureCount"] = secondary.Count;
            metadata["SecondaryTechnicalCodes"] = secondary.Select(Classify).Select(c => c.Code).Where(c => c is not null).Distinct().ToArray();
        }
        return metadata;
    }

    private static (string? Code, string Detail) Classify(Exception? cause)
    {
        for (var depth = 0; cause is not null && depth < 32; depth++)
        {
            if (cause is Attachments.EmailAttachmentException attachment)
                return (attachment.Code, "No fue posible validar los adjuntos autorizados del correo.");
            if (cause is DatabaseOperationDiagnosticException database) { cause = database.Diagnostic.Cause; continue; }
            if (cause is TimeoutException) return ("EMAIL_DEPENDENCY_TIMEOUT", "Una dependencia de correo excedio el tiempo disponible.");
            if (cause.GetType().FullName == "MySql.Data.MySqlClient.MySqlException"
                && cause.GetType().GetProperty("Number")?.GetValue(cause) is int number && number != 0)
                return ($"MYSQL_{number}", "La base de datos no pudo completar la operacion de correo.");
            cause = cause.InnerException;
        }
        return (null, "No hay una causa tecnica verificable disponible; consulte el seguimiento de la operacion.");
    }
}
