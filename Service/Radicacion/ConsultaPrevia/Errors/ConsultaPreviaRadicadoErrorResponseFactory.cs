using Microsoft.Extensions.Logging;
using System.Runtime.CompilerServices;
using MiApp.Models.Models.Radicacion.ResolucionDocumental;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Radicacion.ResolucionDocumental.Errors;
using System.Text.RegularExpressions;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Errors
{
    public sealed partial class ConsultaPreviaRadicadoErrorResponseFactory
    {
        // Capturas del scope actual, enlazadas a la respuesta por identidad de objeto; nunca a su JSON ni a un ID documental.
        private readonly ConditionalWeakTable<object, DatabaseOperationDiagnostics> _diagnosticosLectura = new();
        private static readonly Regex WindowsPathRegex = new(@"[A-Za-z]:\\[^\s""']+", RegexOptions.Compiled);
        private static readonly Regex SqlRegex = new(@"\b(SELECT|INSERT|UPDATE|DELETE|MERGE|DROP|ALTER|CREATE|TRUNCATE)\b[\s\S]*", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex SqlNearRegex = new(@"\bnear\s+'[^']*'", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex MysqlSyntaxRegex = new(@"You have an error in your SQL syntax;[^|]*", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex SecretRegex = new(@"\b(password|pwd|token|authorization|bearer|cookie|connection\s*string)\b\s*[:=]\s*[^\s,;]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex StackTraceRegex = new(@"\s+at\s+[\w\.<>\+]+\([^\)]*\)", RegexOptions.Compiled);

        public AppResponses<T> Validation<T>(string code, string field, string? requestId, string? detail = null)
        {
            return FromDescriptor<T>(ConsultaPreviaRadicadoErrorCatalog.Get(code), field, requestId, detail);
        }

        public AppResponses<T> Repository<T>(string? requestId, string? detail = null)
        {
            return FromDescriptor<T>(ConsultaPreviaRadicadoErrorCatalog.Get(ConsultaPreviaRadicadoErrorCatalog.RepositoryError), null, requestId, detail);
        }

        public AppResponses<T> Unexpected<T>(string? requestId, string? detail = null)
        {
            return FromDescriptor<T>(ConsultaPreviaRadicadoErrorCatalog.Get(ConsultaPreviaRadicadoErrorCatalog.Unexpected), null, requestId, detail);
        }

        public AppResponses<T> FromDescriptor<T>(
            ConsultaPreviaRadicadoErrorDescriptor descriptor,
            string? field,
            string? requestId,
            string? detail = null)
        {
            var effectiveRequestId = string.IsNullOrWhiteSpace(requestId) ? Guid.NewGuid().ToString("N") : requestId.Trim();
            var sanitizedDetail = Sanitize(detail);
            var message = string.IsNullOrWhiteSpace(sanitizedDetail)
                ? descriptor.TechnicalMessage
                : $"{descriptor.TechnicalMessage}: {sanitizedDetail}";

            return new AppResponses<T>
            {
                success = false,
                message = $"{message} | code={descriptor.Code} | requestId={effectiveRequestId}",
                data = default!,
                errors =
                [
                    new AppError
                    {
                        Type = descriptor.Type,
                        Code = descriptor.Code,
                        Field = string.IsNullOrWhiteSpace(field) ? descriptor.Phase : field,
                        Message = descriptor.UserMessage,
                        UserMessage = descriptor.UserMessage
                    }
                ],
                meta = new AppMeta
                {
                    Status = descriptor.MetaStatus,
                    RequestId = effectiveRequestId,
                    ResponseVersion = "1.0"
                }
            };
        }

        /// <summary>Proyecta un fallo de lectura conservando el catálogo público y diagnóstico controlado, sin serializar su causa.</summary>
        /// <typeparam name="T">Contrato de datos esperado por la operación existente.</typeparam>
        /// <param name="codigo">Código público existente seleccionado por el caso de uso.</param>
        /// <param name="campo">Campo funcional controlado del catálogo o validación.</param>
        /// <param name="requestId">Correlación HTTP que se valida una vez antes de usarla en respuesta y logs.</param>
        /// <param name="operacion">Lectura conocida: query, detalle, autocomplete o estructura.</param>
        /// <param name="causa">Excepción interna disponible, incluida su captura tipada y secundarios.</param>
        /// <param name="metaOrigen">Metadata interna segura de la resolución previa; no se copia texto arbitrario.</param>
        /// <param name="logger">Destino de eventos estructurados sin excepción cruda ni datos documentales.</param>
        /// <param name="usuarioId">Actor autenticado cuando se conoce; no se inventa si falta.</param>
        /// <param name="duracionMs">Duración observada en milisegundos o nula cuando no se ha medido.</param>
        /// <returns>AppResponses fallido con Code/UserMessage/HTTP compatibles y diagnóstico seguro también en Production.</returns>
        public AppResponses<T> CrearFalloLecturaConsultaPrevia<T>(string codigo, string campo, string? requestId,
            string operacion, Exception? causa = null, AppMeta? metaOrigen = null, ILogger? logger = null,
            long? usuarioId = null, long? duracionMs = null)
        {
            var correlacion = ErroresResolucionDocumental.NormalizarCorrelacionDocumental(requestId);
            var descriptor = ConsultaPreviaRadicadoErrorCatalog.Get(codigo);
            var diagnostico = causa is DatabaseOperationDiagnosticException fallo
                ? fallo.Diagnostic : new DatabaseOperationDiagnostics();
            if (causa is not null && causa is not DatabaseOperationDiagnosticException)
                diagnostico.Capture("read-consulta-previa", causa);
            var metadata = ProyectarDiagnosticoLecturaConsultaPrevia(diagnostico, metaOrigen, correlacion, operacion);
            if (causa is null && metaOrigen?.Metadata is null && descriptor.Type is "Validation" or "Business")
            {
                metadata["Stage"] = "validation";
                metadata["TechnicalCode"] = "VALIDACION_" + descriptor.Code;
                metadata["TechnicalDetail"] = descriptor.TechnicalMessage;
            }
            var respuesta = FromDescriptor<T>(descriptor, campo, correlacion);
            respuesta.meta.Metadata = metadata;
            if (!diagnostico.Failed) diagnostico.Capture("handled-consulta-previa-failure", null);
            try
            {
                logger?.LogWarning("ConsultaPrevia fallo de lectura. requestId={RequestId} stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus} durationMs={DurationMs} usuarioId={UsuarioId}",
                    correlacion, metadata["Stage"], metadata["Operation"], descriptor.Code,
                    descriptor.MetaStatus, duracionMs is >= 0 ? duracionMs : null, usuarioId is > 0 ? usuarioId : null);
            }
            catch (Exception secundaria) { diagnostico.CaptureSecondary("logging-consulta-previa-failure", secundaria); }
            _diagnosticosLectura.Add(respuesta, diagnostico);
            return respuesta;
        }

        /// <summary>Recupera la captura interna de una respuesta del mismo scope sin incorporarla al contrato serializado.</summary>
        /// <param name="respuesta">Objeto de respuesta creado por esta fábrica durante el recorrido.</param>
        /// <returns>Portador de la misma causa/operación/secundarios o nulo si la captura no está disponible.</returns>
        public DatabaseOperationDiagnosticException? ObtenerDiagnosticoLecturaConsultaPrevia(object respuesta)
            => _diagnosticosLectura.TryGetValue(respuesta, out var diagnostico)
                ? new DatabaseOperationDiagnosticException(diagnostico) : null;

        /// <summary>Traduce un rechazo interno sin cambiar arbitrariamente el catálogo HTTP de Consulta Previa.</summary>
        /// <param name="operacion">Operación de lectura que conserva su catálogo público.</param>
        /// <param name="codigoInterno">Código de resolución acreditado por la dependencia.</param>
        /// <returns>Código funcional conocido para validación, ausencia, configuración o fallo técnico.</returns>
        public string ResolverCodigoFalloDocumentalConsultaPrevia(string operacion, string? codigoInterno)
        {
            var entrada = codigoInterno is "DOCUMENTAL_ENTRADA_INVALIDA" or "DOCUMENTAL_CONTEXTO_INVALIDO";
            var ausente = codigoInterno == "DOCUMENTAL_REFERENCIA_NO_ENCONTRADA";
            var sinPlantilla = codigoInterno == "DOCUMENTAL_PLANTILLA_NO_ENCONTRADA";
            return operacion switch
            {
                "query" when entrada => ConsultaPreviaRadicadoErrorCatalog.QueryRequestInvalido,
                "query" when sinPlantilla => ConsultaPreviaRadicadoErrorCatalog.QueryNoConfigurada,
                "query" => ConsultaPreviaRadicadoErrorCatalog.QueryRepositoryError,
                "detalle" when entrada => ConsultaPreviaRadicadoErrorCatalog.DetalleRadicadoInvalido,
                "detalle" when ausente => ConsultaPreviaRadicadoErrorCatalog.DetalleNotFound,
                "detalle" when sinPlantilla => ConsultaPreviaRadicadoErrorCatalog.DetalleNoConfigurada,
                "detalle" => ConsultaPreviaRadicadoErrorCatalog.DetalleRepositoryError,
                "autocomplete" when entrada => ConsultaPreviaRadicadoErrorCatalog.AutocompleteRequestInvalido,
                "autocomplete" when sinPlantilla => ConsultaPreviaRadicadoErrorCatalog.AutocompleteCampoNoPermitido,
                "autocomplete" => ConsultaPreviaRadicadoErrorCatalog.AutocompleteRepositoryError,
                _ => ConsultaPreviaRadicadoErrorCatalog.RepositoryError
            };
        }

        /// <summary>Construye metadata exclusivamente desde motivos reconocidos y clasificación segura del resolvedor compartido.</summary>
        /// <param name="diagnostico">Causa interna disponible y operación controlada de persistencia.</param>
        /// <param name="metaOrigen">Motivo de la dependencia; se descartan detalles no controlados.</param>
        /// <param name="correlacion">RequestId ya normalizado para el resultado interno.</param>
        /// <param name="operacion">Lectura conocida que se publicará sin texto del cliente.</param>
        /// <returns>Stage/Operation/TechnicalCode/TechnicalDetail seguros; nunca excepciones, SQL ni mensajes crudos.</returns>
        private static Dictionary<string, object?> ProyectarDiagnosticoLecturaConsultaPrevia(DatabaseOperationDiagnostics diagnostico,
            AppMeta? metaOrigen, string correlacion, string operacion)
        {
            var motivo = MotivoResolucionDocumental.FalloConsulta;
            const string prefijo = "consulta-previa-documental-";
            if (diagnostico.Operation.StartsWith(prefijo, StringComparison.Ordinal)
                && Enum.TryParse<MotivoResolucionDocumental>(diagnostico.Operation[prefijo.Length..], out var reconocido)
                && Enum.IsDefined(reconocido)) motivo = reconocido;
            var segura = ErroresResolucionDocumental.CrearFalloResolucionDocumental<object>(motivo,
                correlacion, "resolve-document-identity", diagnostico).meta.Metadata!;
            if (metaOrigen?.Metadata?.TryGetValue("TechnicalCode", out var valor) == true && valor is string codigo)
            {
                var motivoOrigen = codigo switch
                {
                    "DOCUMENTAL_ENTRADA_INVALIDA" => MotivoResolucionDocumental.EntradaInvalida,
                    "DOCUMENTAL_CONTEXTO_INVALIDO" => MotivoResolucionDocumental.ContextoInvalido,
                    "DOCUMENTAL_PLANTILLA_NO_ENCONTRADA" => MotivoResolucionDocumental.PlantillaNoEncontrada,
                    "DOCUMENTAL_TABLA_NO_PERMITIDA" => MotivoResolucionDocumental.TablaNoPermitida,
                    "DOCUMENTAL_ESQUEMA_INCOMPATIBLE" => MotivoResolucionDocumental.EsquemaIncompatible,
                    "DOCUMENTAL_REFERENCIA_NO_ENCONTRADA" => MotivoResolucionDocumental.ReferenciaNoEncontrada,
                    "DOCUMENTAL_REFERENCIA_AMBIGUA" => MotivoResolucionDocumental.ReferenciaAmbigua,
                    "DOCUMENTAL_REFERENCIA_HUERFANA" => MotivoResolucionDocumental.ReferenciaHuerfana,
                    "DOCUMENTAL_IDENTIDAD_INCONSISTENTE" => MotivoResolucionDocumental.IdentidadInconsistente,
                    _ => MotivoResolucionDocumental.FalloConsulta
                };
                if (motivoOrigen != MotivoResolucionDocumental.FalloConsulta)
                {
                    motivo = motivoOrigen;
                    segura = ErroresResolucionDocumental.CrearFalloResolucionDocumental<object>(motivoOrigen,
                        correlacion, "resolve-document-identity", diagnostico).meta.Metadata!;
                }
                else if (codigo is "DOCUMENTAL_CONSULTA_TIMEOUT" or "DOCUMENTAL_CAUSA_NO_CLASIFICADA" or "DOCUMENTAL_CAUSA_NO_DISPONIBLE"
                    || Regex.IsMatch(codigo, "^DB_-?[0-9]{1,12}$", RegexOptions.CultureInvariant))
                {
                    segura["TechnicalCode"] = codigo;
                    segura["TechnicalDetail"] = codigo == "DOCUMENTAL_CAUSA_NO_DISPONIBLE"
                        ? "La consulta falló sin una causa técnica disponible."
                        : "La dependencia informó un fallo al consultar la información documental.";
                }
            }
            var operacionSegura = operacion is "query" or "detalle" or "autocomplete" or "estructura" ? operacion : "lectura";
            return new Dictionary<string, object?>
            {
                ["Stage"] = motivo == MotivoResolucionDocumental.FalloConsulta ? "lookup" : "validation",
                ["Operation"] = "consulta-previa." + operacionSegura,
                ["TechnicalCode"] = segura["TechnicalCode"],
                ["TechnicalDetail"] = segura["TechnicalDetail"]
            };
        }

        /// <summary>Completa errores de validación heredados en la frontera de lectura sin rehacer errores ya diagnosticados.</summary>
        /// <typeparam name="T">Tipo público de datos de la lectura.</typeparam>
        /// <param name="respuesta">Respuesta del servicio con catálogo existente.</param>
        /// <param name="requestId">Correlación HTTP del recorrido actual.</param>
        /// <param name="operacion">Operación de lectura controlada.</param>
        /// <param name="logger">Destino de eventos estructurados seguros.</param>
        /// <param name="usuarioId">Actor resuelto cuando se conoce.</param>
        /// <param name="duracionMs">Duración observada de la frontera o nula si no se ha medido.</param>
        /// <returns>La respuesta exitosa o ya diagnosticada; en otro caso un fallo equivalente con metadata segura.</returns>
        public AppResponses<T> CompletarDiagnosticoLecturaConsultaPrevia<T>(AppResponses<T> respuesta, string requestId,
            string operacion, ILogger? logger = null, long? usuarioId = null, long? duracionMs = null)
        {
            if (respuesta.success || respuesta.meta?.Metadata is { } metadata
                && new[] { "Stage", "Operation", "TechnicalCode", "TechnicalDetail" }.All(metadata.ContainsKey)) return respuesta;
            var error = respuesta.errors?.OfType<AppError>().FirstOrDefault();
            return CrearFalloLecturaConsultaPrevia<T>(error?.Code ?? ConsultaPreviaRadicadoErrorCatalog.Unexpected,
                error?.Field ?? "request", requestId, operacion, ObtenerDiagnosticoLecturaConsultaPrevia(respuesta),
                logger: logger, usuarioId: usuarioId, duracionMs: duracionMs);
        }

        public static int ResolveHttpStatus(string? code)
        {
            return ConsultaPreviaRadicadoErrorCatalog.Get(code).HttpStatus;
        }

        public static string Sanitize(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            var value = raw.Trim();
            value = WindowsPathRegex.Replace(value, "[path]");
            value = SqlRegex.Replace(value, "[sql]");
            value = MysqlSyntaxRegex.Replace(value, "[sql]");
            value = SqlNearRegex.Replace(value, "near [sql]");
            value = SecretRegex.Replace(value, "$1=[secret]");
            value = StackTraceRegex.Replace(value, " [stacktrace]");

            return value.Length <= 300 ? value : value[..300];
        }
    }
}
