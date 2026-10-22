using MiApp.Repository.Repositorio.GestorDocumental.Expedientes;

namespace MiApp.Services.Service.GestorDocumental.Expedientes;

/// <summary>
/// Sanitization by projection onto a controlled vocabulary, before truncation.
/// Provider text is intentionally excluded: regex redaction cannot guarantee removal of document data.
/// Original causes remain available on the internal exception chain.
/// </summary>
public sealed class CrearExpedienteDiagnostic
{
    public string? Stage { get; }
    public string? Operation { get; }
    public string TechnicalCode { get; }
    public string TechnicalDetail { get; }
    public bool RollbackFailed { get; }
    public bool CompensationFailed { get; }
    public bool CleanupFailed { get; }

    private CrearExpedienteDiagnostic(string? stage, string? operation, string code, string detail,
        bool rollbackFailed, bool compensationFailed, bool cleanupFailed)
    {
        Stage = stage; Operation = operation; TechnicalCode = code; TechnicalDetail = detail;
        RollbackFailed = rollbackFailed; CompensationFailed = compensationFailed;
        CleanupFailed = cleanupFailed;
    }
    private static readonly IReadOnlyDictionary<string, (string Operation, string Detail)> Known =
        new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            ["EXPEDIENTE_CONNECTION_FAILED"] = ("open-connection", "No fue posible abrir la conexión de datos."),
            ["EXPEDIENTE_TRANSACTION_BEGIN_FAILED"] = ("begin-transaction", "No fue posible iniciar la transacción."),
            ["EXPEDIENTE_SEQUENCE_UNAVAILABLE"] = ("read-sequence", "No fue posible obtener y bloquear el consecutivo."),
            ["EXPEDIENTE_INSERT_FAILED"] = ("insert-expediente", "No fue posible insertar el expediente."),
            ["EXPEDIENTE_SEQUENCE_UPDATE_FAILED"] = ("update-sequence", "No fue posible actualizar el consecutivo."),
            ["EXPEDIENTE_LOG_FAILED"] = ("insert-audit", "No fue posible escribir la auditoría transaccional."),
            ["EXPEDIENTE_XML_FAILED"] = ("initialize-xml", "No fue posible inicializar el índice XML."),
            ["EXPEDIENTE_XML_BASE_PATH_NOT_FOUND"] = ("initialize-xml", "La ubicación base del índice XML no está disponible."),
            ["EXPEDIENTE_XML_PATH_INVALID"] = ("initialize-xml", "La ubicación calculada del índice XML no es válida."),
            ["EXPEDIENTE_XML_ALREADY_EXISTS"] = ("initialize-xml", "El índice XML de destino ya existe."),
            ["EXPEDIENTE_COMMIT_FAILED"] = ("commit", "No se pudo confirmar el resultado del commit; verifique el estado persistido antes de reintentar."),
            ["EXPEDIENTE_LOOKUP_FAILED"] = ("resolve-lookup", "No fue posible consultar las referencias del expediente."),
            ["EXPEDIENTE_RESOURCES_RELEASE_FAILED"] = ("release-resources", "La escritura fue confirmada, pero falló la liberación de recursos; consulte el expediente antes de reintentar.")
        };

    public static CrearExpedienteDiagnostic From(Exception exception, string stage, string? operation)
    {
        var failure = exception as ExpedienteWriteException;
        var candidateStage = failure?.Stage ?? stage;
        var safeStage = candidateStage is "authorize" or "scope" or "retention" or "lookup" or "transaction"
            ? candidateStage : null;
        var code = failure?.TechnicalCode;
        var known = code is not null && Known.ContainsKey(code);
        var safeCode = known ? code! : "EXPEDIENTE_TECHNICAL_FAILURE";
        var safeOperation = known ? Known[code!].Operation : operation switch
        {
            "resolve-identity" or "resolve-scope" or "read-instrument" or "read-retention"
                or "calculate-retention" or "resolve-lookup" or "create-expediente" => operation,
            _ => null
        };
        var detail = known ? Known[code!].Detail : "No se pudo completar la operación en la etapa indicada.";
        var providerDetail = ExpedienteWriteException.ClassifyProviderCause(exception) switch
        {
            ExpedientePersistenceCause.ColumnUnavailable => "Una columna requerida no está disponible en el esquema.",
            ExpedientePersistenceCause.TableUnavailable => "Una tabla requerida no está disponible en el esquema.",
            ExpedientePersistenceCause.PermissionDenied => "El proveedor rechazó el acceso necesario a los datos.",
            ExpedientePersistenceCause.DuplicateKey => "La escritura encontró una restricción de unicidad.",
            ExpedientePersistenceCause.IntegrityConstraint => "La escritura incumplió una relación de integridad.",
            ExpedientePersistenceCause.ValueTooLong => "Un valor excede la capacidad de una columna.",
            ExpedientePersistenceCause.Concurrency => "La base de datos detectó un conflicto de concurrencia.",
            _ => null
        };
        if (providerDetail is not null) detail += " " + providerDetail;
        // Walk the preserved principal cause only; cleanup must not replace it.
        for (Exception? current = providerDetail is null ? exception : null; current is not null; current = current.InnerException)
        {
            var cause = current switch
            {
                UnauthorizedAccessException => "El sistema rechazó el acceso al recurso necesario.",
                IOException => "Falló una operación de entrada o salida.",
                TimeoutException => "Se agotó el tiempo de espera de la operación.",
                OperationCanceledException => "La operación fue cancelada.",
                _ => null
            };
            if (cause is not null) { detail += " " + cause; break; }
        }
        return new(safeStage, safeOperation, safeCode, detail.Length <= 300 ? detail : detail[..300],
            failure?.RollbackFailure is not null, failure?.CompensationFailure is not null,
            failure?.CleanupFailures.Count > 0);
    }

    public Dictionary<string, object?> ToMetadata()
    {
        var metadata = new Dictionary<string, object?>
        {
            ["TechnicalCode"] = TechnicalCode,
            ["TechnicalDetail"] = TechnicalDetail
        };
        if (Stage is not null) metadata["Stage"] = Stage;
        if (Operation is not null) metadata["Operation"] = Operation;
        if (RollbackFailed) metadata["RollbackFailed"] = true;
        if (CompensationFailed) metadata["CompensationFailed"] = true;
        return metadata;
    }
}
