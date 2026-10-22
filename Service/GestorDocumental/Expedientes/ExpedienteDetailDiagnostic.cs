using MiApp.Repository.Repositorio.GestorDocumental.Expedientes;

namespace MiApp.Services.Service.GestorDocumental.Expedientes;

/// <summary>Projects principal context into controlled public/log values before truncation.</summary>
public sealed class ExpedienteDetailDiagnostic
{
    public string? Stage { get; }
    public string? Operation { get; }
    public string TechnicalCode { get; }
    public string TechnicalDetail { get; }

    private ExpedienteDetailDiagnostic(string? stage, string? operation, string code, string detail)
    {
        Stage = stage;
        Operation = operation;
        TechnicalCode = code;
        TechnicalDetail = detail.Length <= 300 ? detail : detail[..300];
    }

    public static ExpedienteDetailDiagnostic From(Exception exception)
    {
        ExpedienteDetailReadException? context = null;
        for (Exception? cause = exception; cause is not null; cause = cause.InnerException)
        {
            if (cause is ExpedienteDetailReadException read) { context = read; break; }
        }
        var (stage, operation, code, detail) = context?.Operation switch
        {
            "read-expediente" => ("read", "read-expediente", "EXPEDIENTE_DETAIL_QUERY_FAILED", "No fue posible consultar los datos del expediente."),
            "resolve-organization" => ("relation", "resolve-organization", "EXPEDIENTE_DETAIL_ORGANIZATION_FAILED", "No fue posible resolver la relación de organigrama."),
            "map-detail" => ("mapping", "map-detail", "EXPEDIENTE_DETAIL_MAPPING_FAILED", "No fue posible construir el detalle del expediente."),
            _ => ("read", "read-expediente", "EXPEDIENTE_DETAIL_TECHNICAL_FAILURE", "No fue posible completar la lectura del expediente.")
        };
        var providerDetail = ExpedienteWriteException.ClassifyProviderCause(exception) switch
        {
            ExpedientePersistenceCause.ColumnUnavailable => "Una columna requerida no está disponible en el esquema.",
            ExpedientePersistenceCause.TableUnavailable => "Una tabla requerida no está disponible en el esquema.",
            ExpedientePersistenceCause.PermissionDenied => "El proveedor rechazó el acceso necesario a los datos.",
            ExpedientePersistenceCause.DuplicateKey => "La operación encontró una restricción de unicidad.",
            ExpedientePersistenceCause.IntegrityConstraint => "La operación incumplió una relación de integridad.",
            ExpedientePersistenceCause.ValueTooLong => "Un valor excede la capacidad de una columna.",
            ExpedientePersistenceCause.Concurrency => "La base de datos detectó un conflicto de concurrencia.",
            _ => null
        };
        if (providerDetail is not null) detail += " " + providerDetail;
        else
        {
            for (Exception? cause = exception; cause is not null; cause = cause.InnerException)
            {
                var safeCause = cause switch
                {
                    UnauthorizedAccessException => "El sistema rechazó el acceso al recurso necesario.",
                    IOException => "Falló una operación de entrada o salida.",
                    TimeoutException => "Se agotó el tiempo de espera de la operación.",
                    OperationCanceledException => "La operación fue cancelada.",
                    _ => null
                };
                if (safeCause is not null) { detail += " " + safeCause; break; }
            }
        }
        return new(stage, operation, code, detail);
    }

    public Dictionary<string, object?> ToMetadata() => new()
    {
        ["Stage"] = Stage,
        ["Operation"] = Operation,
        ["TechnicalCode"] = TechnicalCode,
        ["TechnicalDetail"] = TechnicalDetail
    };
}
