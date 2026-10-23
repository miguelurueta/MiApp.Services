using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.DataAccess;
using MySql.Data.MySqlClient;

namespace MiApp.Services.Service.Radicacion.Tramite.Errors;

public static class TomarRadicadoPendienteErrors
{
    public const string Prefix = "RADICACION_TOMAR_PENDIENTE_";
    public static IReadOnlyDictionary<string, string> Catalog { get; } = new Dictionary<string, string>
    {
        [Prefix + "ACTIVE_EXISTS"] = "Tarea asignada para gestion y asignacion, debe terminar la tarea actual o subirla a estado pendiente para continuar con la asignacion.",
        [Prefix + "ALREADY_ACTIVE"] = "El radicado ya esta activo para gestion documental.",
        [Prefix + "CLAIM_INVALID"] = "No fue posible identificar el usuario autenticado.",
        [Prefix + "CONCURRENCY"] = "El radicado cambio de estado antes de completar la operacion.",
        [Prefix + "FORBIDDEN"] = "No tiene permisos para tomar este radicado pendiente.",
        [Prefix + "INVALID_STATE"] = "Solo se pueden tomar radicados en estado pendiente.",
        [Prefix + "NOT_FOUND"] = "No se encontro el radicado pendiente solicitado.",
        [Prefix + "REPOSITORY_ERROR"] = "No fue posible consultar o guardar el cambio del radicado pendiente.",
        [Prefix + "UNEXPECTED"] = "No fue posible tomar el radicado pendiente.",
        [Prefix + "VALIDATION"] = "No fue posible validar los datos o la configuración requerida para tomar el radicado.",
        [Prefix + "MODULE_TYPE_UNSUPPORTED"] = "El trámite no permite tomar este radicado pendiente. Revise su configuración.",
        [Prefix + "WORKFLOW_ACTIVITY"] = "No se encontró una actividad inicial válida para el flujo.",
        [Prefix + "WORKFLOW_ALIAS_REQUIRED"] = "No fue posible identificar la configuración Workflow requerida.",
        [Prefix + "WORKFLOW_CABINET"] = "El trámite no tiene un gabinete Workflow válido.",
        [Prefix + "WORKFLOW_CREATE"] = "No fue posible confirmar el registro de la tarea Workflow.",
        [Prefix + "WORKFLOW_ERROR"] = "No fue posible preparar el flujo documental para tomar el radicado.",
        [Prefix + "WORKFLOW_FLOW"] = "El trámite no tiene un flujo Workflow válido.",
        [Prefix + "WORKFLOW_GROUP"] = "No fue posible resolver el grupo o su actividad Workflow.",
        [Prefix + "WORKFLOW_ROUTE"] = "No fue posible resolver la ruta Workflow del trámite.",
        [Prefix + "WORKFLOW_USER"] = "No fue posible resolver el usuario Workflow relacionado.",
    };

    public static IReadOnlyDictionary<string,string> TechnicalCatalog { get; } = new Dictionary<string,string>
    {
        [Prefix + "DB_ROW_COUNT_INVALID"] = "La actualización afectó una cantidad inesperada de registros.",
        [Prefix + "DB_COMMIT_OUTCOME_UNKNOWN"] = "No fue posible confirmar el resultado de la transacción. Compruebe el estado antes de repetir el registro.",
        [Prefix + "DB_TIMEOUT"] = "El servicio de datos no completó la operación en el tiempo disponible.",
        [Prefix + "DB_SCHEMA_MISMATCH"] = "La estructura de datos no coincide con la consulta requerida.",
        [Prefix + "DB_PERMISSION_DENIED"] = "El servicio de datos rechazó el permiso requerido por la operación.",
        [Prefix + "DB_CONNECTION_FAILED"] = "No fue posible establecer o mantener la conexión con el servicio de datos.",
        [Prefix + "DEPENDENCY_FAILURE_UNCLASSIFIED"] = "Una dependencia no pudo completar la operación indicada; la causa específica no está disponible.",
        [Prefix + "DB_QUERY_FAILED"] = "No fue posible completar la consulta requerida para tomar el radicado.",
        [Prefix + "DB_UPDATE_FAILED"] = "No fue posible guardar el cambio de estado del radicado.",
        [Prefix + "WF_REGISTRATION_FAILED"] = "No fue posible completar el registro de la tarea Workflow.",
        [Prefix + "UNEXPECTED_FAILURE"] = "No fue posible completar la operación por un fallo no clasificado.",
        [Prefix + "DB_ROLLBACK_FAILED"] = "No fue posible confirmar la reversión de la transacción.",
        [Prefix + "DB_TRANSACTION_DISPOSE_FAILED"] = "No fue posible completar el cierre de la transacción.",
        [Prefix + "DB_CONNECTION_DISPOSE_FAILED"] = "No fue posible completar el cierre de la conexión.",
    };

    public static AppMeta? SafeProjection(AppMeta? source, string requestId)
    {
        var input=source?.Metadata;
        if (input == null || source?.RequestId != requestId) return null;
        var code=input.GetValueOrDefault("TechnicalCode") as string;
        var detail=input.GetValueOrDefault("TechnicalDetail") as string;
        if (code == null || !TechnicalCatalog.TryGetValue(code,out var expected) || detail != expected) return null;
        var operation=input.GetValueOrDefault("Operation") as string;
        var allowed=new[]{"read-da-user","read-da-template","read-wf-user","read-wf-group",
            "read-wf-initial-activity","read-wf-route","read-pending-record","read-existing-active","update-pending-state",
            "rollback-wf-task","dispose-wf-transaction","dispose-wf-connection","take-pending",
            "take-pending-http","recover-workflow","register-wf-task:Q00","register-wf-task:Q01","register-wf-task:Q02","register-wf-task:Q03","register-wf-task:Q04","register-wf-task:commit"};
        if (operation == null || !allowed.Contains(operation)) return null;
        var output=new Dictionary<string,object?>
        {
            ["Operation"]=operation,["Stage"]=Stage(operation),
            ["TechnicalCode"]=code,["TechnicalDetail"]=expected
        };
        if(input.GetValueOrDefault("CommitConfirmed") is bool committed)output["CommitConfirmed"]=committed;
        if(input.GetValueOrDefault("SecondaryErrors") is Dictionary<string,object?>[] secondary)
        {
            var projected=new List<Dictionary<string,object?>>();
            foreach(var item in secondary)
            {
                var op=item.GetValueOrDefault("Operation") as string;
                if(op is not ("rollback-wf-task" or "dispose-wf-transaction" or "dispose-wf-connection"))continue;
                var (secondaryCode,secondaryDetail)=DescribeSecondary(op);
                projected.Add(new(){["Operation"]=op,["TechnicalCode"]=Prefix+secondaryCode,["TechnicalDetail"]=secondaryDetail});
            }
            if(projected.Count>0)output["SecondaryErrors"]=projected.ToArray();
        }
        return new AppMeta{Status="ERROR",RequestId=requestId,ResponseVersion="1.0",Metadata=output};
    }

    public static string KnownCode(string? code, string fallback)
        => code != null && Catalog.ContainsKey(code) ? code : fallback;

    public static AppResponses<T> Failure<T>(string code, string requestId, string? field = null,
        object[]? delegated = null, DatabaseOperationDiagnostics? diagnostic = null)
    {
        code = KnownCode(code, Prefix + "UNEXPECTED");
        var errors = (delegated ?? []).Select(item => item is AppError e
            ? KnownCode(e.Code, code) : code).DefaultIfEmpty(code).ToArray();
        var primary = errors[0];
        var operation = diagnostic?.Operation ?? "take-pending";
        var (technicalCode, detail) = Describe(diagnostic, primary);
        var metadata = new Dictionary<string, object?>
        {
            ["Stage"] = diagnostic == null ? "validation" : Stage(operation),
            ["Operation"] = operation,
            ["TechnicalCode"] = Prefix + technicalCode,
            ["TechnicalDetail"] = detail,
        };
        if (diagnostic != null)
        {
            if (diagnostic.CommitAttempted) metadata["CommitConfirmed"] = diagnostic.CommitConfirmed;
            if (diagnostic.Secondary.Count > 0)
                metadata["SecondaryErrors"] = diagnostic.Secondary.Select(item =>
                {
                    var (secondaryCode, secondaryDetail) = DescribeSecondary(item.Operation);
                    return new Dictionary<string, object?>
                    {
                        ["Operation"] = item.Operation,
                        ["TechnicalCode"] = Prefix + secondaryCode,
                        ["TechnicalDetail"] = secondaryDetail
                    };
                }).ToArray();
        }
        return new AppResponses<T>
        {
            success = false,
            message = $"{Catalog[primary].TrimEnd('.')}. Code={primary}; requestId={requestId}",
            data = default!,
            errors = errors.Select(value => (object)new AppError
            {
                Type = "Error", Code = value, Message = Catalog[value], UserMessage = Catalog[value]
            }).ToArray(),
            meta = new AppMeta { Status = "ERROR", RequestId = requestId, ResponseVersion = "1.0", Metadata = metadata }
        };
    }

    private static string Stage(string operation) => operation.StartsWith("read-") ? "lookup"
        : operation == "take-pending-http" ? "http"
        : operation is "take-pending" or "recover-workflow" ? "execution" : "transaction";

    private static (string Code, string Detail) Describe(DatabaseOperationDiagnostics? d, string code)
    {
        if (d == null) return (code[Prefix.Length..], Catalog[code]);
        if (d.Operation.StartsWith("dispose-") || d.Operation.StartsWith("rollback-"))
            return DescribeSecondary(d.Operation);
        if (d.CommitAttempted && !d.CommitConfirmed)
            return ("DB_COMMIT_OUTCOME_UNKNOWN", "No fue posible confirmar el resultado de la transacción. Compruebe el estado antes de repetir el registro.");
        for (var cause = d.Cause; cause != null; cause = cause.InnerException)
        {
            if (cause is TimeoutException)
                return ("DB_TIMEOUT", "El servicio de datos no completó la operación en el tiempo disponible.");
            if (cause is MySqlException mysql)
                return mysql.Number switch
                {
                    1054 or 1146 => ("DB_SCHEMA_MISMATCH", "La estructura de datos no coincide con la consulta requerida."),
                    1044 or 1045 or 1142 => ("DB_PERMISSION_DENIED", "El servicio de datos rechazó el permiso requerido por la operación."),
                    1042 or 2002 or 2003 or 2006 => ("DB_CONNECTION_FAILED", "No fue posible establecer o mantener la conexión con el servicio de datos."),
                    1205 or 3024 => ("DB_TIMEOUT", "El servicio de datos no completó la operación en el tiempo disponible."),
                    _ => OperationFailure(d.Operation)
                };
        }
        return d.Cause == null
            ? ("DEPENDENCY_FAILURE_UNCLASSIFIED", "Una dependencia no pudo completar la operación indicada; la causa específica no está disponible.")
            : OperationFailure(d.Operation);
    }

    public static AppResponses<T> InvalidRowCount<T>(string requestId)
    {
        var response=Failure<T>(Prefix+"REPOSITORY_ERROR",requestId);
        response.meta!.Metadata = new Dictionary<string,object?>
        {
            ["Stage"]="transaction", ["Operation"]="update-pending-state",
            ["TechnicalCode"]=Prefix+"DB_ROW_COUNT_INVALID",
            ["TechnicalDetail"]="La actualización afectó una cantidad inesperada de registros."
        };
        return response;
    }
    private static (string, string) OperationFailure(string operation)
        => operation.StartsWith("read-")
            ? ("DB_QUERY_FAILED", "No fue posible completar la consulta requerida para tomar el radicado.")
            : operation.StartsWith("update-")
                ? ("DB_UPDATE_FAILED", "No fue posible guardar el cambio de estado del radicado.")
                : operation.StartsWith("register-")
                    ? ("WF_REGISTRATION_FAILED", "No fue posible completar el registro de la tarea Workflow.")
                    : ("UNEXPECTED_FAILURE", "No fue posible completar la operación por un fallo no clasificado.");
    private static (string, string) DescribeSecondary(string operation)
        => operation.StartsWith("rollback-")
            ? ("DB_ROLLBACK_FAILED", "No fue posible confirmar la reversión de la transacción.")
            : operation.Contains("transaction")
                ? ("DB_TRANSACTION_DISPOSE_FAILED", "No fue posible completar el cierre de la transacción.")
                : ("DB_CONNECTION_DISPOSE_FAILED", "No fue posible completar el cierre de la conexión.");
}

internal static class TomarDatabaseCall
{
    public static async Task<T> Run<T>(Func<DatabaseOperationDiagnostics, Task<T>> operation)
    {
        var diagnostic = new DatabaseOperationDiagnostics();
        var result = await operation(diagnostic);
        diagnostic.ThrowIfFailed();
        return result;
    }
}
