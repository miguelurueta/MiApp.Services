using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.ConsultaPrevia;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.ConsultaPrevia;
using MiApp.Repository.Repositorio.Radicador.ConsultaPrevia.Acciones;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Models.Models.Radicacion.ResolucionDocumental;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Detalle;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Errors;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Estructura;
using MiApp.Services.Service.Seguridad.Autorizacion.Claims;
using MiApp.Services.Service.Usuario;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Acciones
{
    public sealed partial class ConsultaPreviaRadicadoActionService : IConsultaPreviaRadicadoActionService
    {
        private static readonly HashSet<string> CamposOperativosNoCopiables =
            new(StringComparer.OrdinalIgnoreCase)
            {
                "radicado",
                "codigoBarras",
                "fechaRadicacion",
                "idRadicado",
                "idPlantilla",
                "tipo",
                "idExpedienteActual",
                "idEstadoRadicado",
                "idTarea",
                "acciones"
            };

        private readonly IConsultaPreviaRadicadoDetalleService _detalleService;
        private readonly IConsultaPreviaRadicadoEstructuraService _estructuraService;
        private readonly IConsultaPreviaRadicadoActionRepository? _actionRepository;
        private readonly ConsultaPreviaRadicadoErrorResponseFactory _errorFactory;
        private readonly ILogger<ConsultaPreviaRadicadoActionService>? _logger;
        private readonly IRemitDestInternoR? _remitDestInternoRepository;

        public ConsultaPreviaRadicadoActionService(
            IConsultaPreviaRadicadoDetalleService detalleService,
            IConsultaPreviaRadicadoEstructuraService estructuraService,
            ConsultaPreviaRadicadoErrorResponseFactory errorFactory,
            IConsultaPreviaRadicadoActionRepository? actionRepository = null,
            ILogger<ConsultaPreviaRadicadoActionService>? logger = null,
            IRemitDestInternoR? remitDestInternoRepository = null)
        {
            _detalleService = detalleService;
            _estructuraService = estructuraService;
            _actionRepository = actionRepository;
            _errorFactory = errorFactory;
            _logger = logger;
            _remitDestInternoRepository = remitDestInternoRepository;
        }

        /// <summary>Prepara una copia de lectura con IDs acreditados y sugerencias seguras; conserva el nombre de la interfaz existente.</summary>
        /// <param name="request">Solicitud de origen y plantilla destino, sin tablas físicas.</param>
        /// <param name="defaultDbAlias">Alias autenticado de todas las lecturas.</param>
        /// <param name="usuarioId">Actor positivo del contexto autenticado.</param>
        /// <param name="requestId">Correlación HTTP que se valida antes de responder o registrar.</param>
        /// <param name="cancellationToken">Cancelación propagada por las dependencias.</param>
        /// <returns>Preview compatible sin persistencia o error seguro del catálogo previo.</returns>
        public Task<AppResponses<ConsultaPreviaRadicadoCopiarDatosResponseDto>> CopiarDatosAsync(
            ConsultaPreviaRadicadoCopiarDatosRequestDto request, string defaultDbAlias, long usuarioId,
            string requestId, CancellationToken cancellationToken)
            => PrepararCopiaDatosRadicadoAsync(request, defaultDbAlias, usuarioId, requestId, cancellationToken);

        /// <summary>Anexa el expediente entre documentos acreditados conservando la confirmación explícita.</summary>
        /// <param name="request">Solicitud pública existente; no admite nombres de tabla ni alias físicos.</param>
        /// <param name="defaultDbAlias">Alias autenticado para preparar y confirmar ambas identidades.</param>
        /// <param name="usuarioId">Actor positivo del contexto autenticado.</param>
        /// <param name="permisos">Claims vigentes de la acción o permiso compatible de edición.</param>
        /// <param name="requestId">Correlación de respuesta y diagnóstico seguro.</param>
        /// <param name="cancellationToken">Cancelación de preparación y persistencia.</param>
        /// <returns>DTO compatible de preview/confirmación o fallo con causa interna y diagnóstico público seguro.</returns>
        public async Task<AppResponses<ConsultaPreviaRadicadoAnexarExpedienteResponseDto>> AnexarExpedienteAsync(
            ConsultaPreviaRadicadoAnexarExpedienteRequestDto request,
            string defaultDbAlias,
            long usuarioId,
            IReadOnlyCollection<string> permisos,
            string requestId,
            CancellationToken cancellationToken)
        {
            var command = BuildAnexarCommand(request, usuarioId);
            var validation = ValidarSolicitudAnexoExpediente(command, defaultDbAlias, requestId);
            if (validation != null)
            {
                return validation;
            }

            var permission = ValidatePermissions<ConsultaPreviaRadicadoAnexarExpedienteResponseDto>(
                permisos,
                DocuArchiRAClaims.ConsultaPreviaAnexarExpediente,
                requestId);
            if (permission != null)
            {
                return permission;
            }

            if (_actionRepository == null)
            {
                return _errorFactory.FromDescriptor<ConsultaPreviaRadicadoAnexarExpedienteResponseDto>(
                    ConsultaPreviaRadicadoErrorCatalog.Get(ConsultaPreviaRadicadoErrorCatalog.RelacionRepositoryError),
                    "repository",
                    requestId,
                    "servicio_acciones_no_configurado");
            }

            var elapsed = Stopwatch.StartNew();
            try
            {
                var origen = await _actionRepository.GetRadicadoAsync(command.RadicadoOrigen, defaultDbAlias, requestId, cancellationToken);
                if (origen == null)
                {
                    return _errorFactory.FromDescriptor<ConsultaPreviaRadicadoAnexarExpedienteResponseDto>(
                        ConsultaPreviaRadicadoErrorCatalog.Get(ConsultaPreviaRadicadoErrorCatalog.RelacionRadicadoOrigenNotFound),
                        "radicadoOrigen",
                        requestId);
                }

                var destinoRadicado = string.IsNullOrWhiteSpace(command.RadicadoDestino) ? command.RadicadoOrigen : command.RadicadoDestino!;
                var destino = string.Equals(destinoRadicado, command.RadicadoOrigen, StringComparison.OrdinalIgnoreCase)
                    ? origen : await _actionRepository.GetRadicadoAsync(destinoRadicado, defaultDbAlias, requestId, cancellationToken);
                if (destino is null)
                    return _errorFactory.Validation<ConsultaPreviaRadicadoAnexarExpedienteResponseDto>(
                        ConsultaPreviaRadicadoErrorCatalog.RelacionDestinoInvalido, "radicadoDestino", requestId);
                AcreditarPreparacionAccion(origen, destino, defaultDbAlias);
                command.IdentidadOrigen = origen.IdentidadDocumental;
                command.IdentidadDestino = destino.IdentidadDocumental;
                command.AliasDa = defaultDbAlias;

                if (origen.IdExpediente.GetValueOrDefault() <= 0 || string.IsNullOrWhiteSpace(origen.CodigoExpediente))
                {
                    return _errorFactory.FromDescriptor<ConsultaPreviaRadicadoAnexarExpedienteResponseDto>(
                        ConsultaPreviaRadicadoErrorCatalog.Get(ConsultaPreviaRadicadoErrorCatalog.RelacionExpedienteNoExiste),
                        "expedienteOrigen",
                        requestId);
                }

                if (!string.IsNullOrWhiteSpace(command.CodigoExpediente) &&
                    !string.Equals(command.CodigoExpediente, origen.CodigoExpediente, StringComparison.OrdinalIgnoreCase))
                {
                    return _errorFactory.FromDescriptor<ConsultaPreviaRadicadoAnexarExpedienteResponseDto>(
                        ConsultaPreviaRadicadoErrorCatalog.Get(ConsultaPreviaRadicadoErrorCatalog.RelacionExpedienteNoExiste),
                        "expedienteOrigen",
                        requestId);
                }

                command.IdExpediente = origen.IdExpediente.Value;
                command.CodigoExpediente = origen.CodigoExpediente!;
                var result = await _actionRepository.AnexarExpedienteAsync(command, defaultDbAlias, requestId, cancellationToken);

                var respuesta = Success(new ConsultaPreviaRadicadoAnexarExpedienteResponseDto
                {
                    RadicadoOrigen = command.RadicadoOrigen,
                    RadicadoDestino = string.IsNullOrWhiteSpace(command.RadicadoDestino) ? null : command.RadicadoDestino,
                    IdRadicacionTemporal = command.IdRadicacionTemporal,
                    ExpedienteRelacionado = result.CodigoExpediente ?? command.CodigoExpediente,
                    Modo = command.Modo,
                    Aplicado = result.Aplicado,
                    RequiereConfirmacion = result.RequiereConfirmacion,
                    TotalExpedientesRelacionados = result.TotalRelaciones,
                    RequestId = requestId
                }, requestId);
                return _errorFactory.CompletarDiagnosticoAccionConsultaPrevia(respuesta, requestId, "anexar-expediente", _logger, usuarioId, elapsed.ElapsedMilliseconds);
            }
            catch (OperationCanceledException cancelada)
            {
                _ = _errorFactory.CrearFalloAccionConsultaPrevia<ConsultaPreviaRadicadoAnexarExpedienteResponseDto>(
                    ConsultaPreviaRadicadoErrorCatalog.RelacionRepositoryError, "repository", requestId,
                    "anexar-expediente", cancelada, _logger, usuarioId, elapsed.ElapsedMilliseconds);
                throw;
            }
            catch (Exception ex)
            {
                return _errorFactory.CrearFalloAccionConsultaPrevia<ConsultaPreviaRadicadoAnexarExpedienteResponseDto>(
                    ConsultaPreviaRadicadoErrorCatalog.RelacionRepositoryError, "repository", requestId,
                    "anexar-expediente", ex, _logger, usuarioId, elapsed.ElapsedMilliseconds);
            }
        }

        /// <summary>Relaciona dos identidades documentales acreditadas sin cambiar contrato, modos o permisos.</summary>
        /// <param name="request">Solicitud pública existente; no admite nombres de tabla ni alias físicos.</param>
        /// <param name="defaultDbAlias">Alias autenticado para preparar y confirmar ambas identidades.</param>
        /// <param name="usuarioId">Actor positivo del contexto autenticado.</param>
        /// <param name="permisos">Claims vigentes de la acción o permiso compatible de edición.</param>
        /// <param name="requestId">Correlación de respuesta y diagnóstico seguro.</param>
        /// <param name="cancellationToken">Cancelación de preparación y persistencia.</param>
        /// <returns>DTO compatible de preview/confirmación o fallo con causa interna y diagnóstico público seguro.</returns>
        public async Task<AppResponses<ConsultaPreviaRadicadoRelacionResponseDto>> RelacionarAsync(
            ConsultaPreviaRadicadoRelacionRequestDto request,
            string defaultDbAlias,
            long usuarioId,
            IReadOnlyCollection<string> permisos,
            string requestId,
            CancellationToken cancellationToken)
        {
            var command = BuildRelacionCommand(request, usuarioId);
            var validation = ValidarSolicitudRelacionRadicados(command, defaultDbAlias, requestId);
            if (validation != null)
            {
                return validation;
            }

            var permission = ValidatePermissions<ConsultaPreviaRadicadoRelacionResponseDto>(
                permisos,
                DocuArchiRAClaims.ConsultaPreviaRelacionarRadicado,
                requestId);
            if (permission != null)
            {
                return permission;
            }

            if (_actionRepository == null)
            {
                return _errorFactory.FromDescriptor<ConsultaPreviaRadicadoRelacionResponseDto>(
                    ConsultaPreviaRadicadoErrorCatalog.Get(ConsultaPreviaRadicadoErrorCatalog.RelacionRepositoryError),
                    "repository",
                    requestId,
                    "servicio_acciones_no_configurado");
            }

            var elapsed = Stopwatch.StartNew();
            try
            {
                var origen = await _actionRepository.GetRadicadoAsync(command.RadicadoOrigen, defaultDbAlias, requestId, cancellationToken);
                if (origen is null)
                {
                    return _errorFactory.FromDescriptor<ConsultaPreviaRadicadoRelacionResponseDto>(
                        ConsultaPreviaRadicadoErrorCatalog.Get(ConsultaPreviaRadicadoErrorCatalog.RelacionRadicadoOrigenNotFound),
                        "radicadoOrigen",
                        requestId);
                }

                var destino = await _actionRepository.GetRadicadoAsync(command.RadicadoDestino!, defaultDbAlias, requestId, cancellationToken);
                if (destino is null)
                {
                    return _errorFactory.Validation<ConsultaPreviaRadicadoRelacionResponseDto>(
                        ConsultaPreviaRadicadoErrorCatalog.RelacionDestinoInvalido,
                        "radicadoDestino",
                        requestId);
                }

                AcreditarPreparacionAccion(origen, destino, defaultDbAlias);
                command.IdentidadOrigen = origen.IdentidadDocumental;
                command.IdentidadDestino = destino.IdentidadDocumental;
                command.AliasDa = defaultDbAlias;
                var result = await _actionRepository.RelacionarRadicadosAsync(command, defaultDbAlias, requestId, cancellationToken);

                var respuesta = Success(new ConsultaPreviaRadicadoRelacionResponseDto
                {
                    RadicadoOrigen = command.RadicadoOrigen,
                    RadicadoDestino = command.RadicadoDestino,
                    IdRadicacionTemporal = command.IdRadicacionTemporal,
                    Modo = command.Modo,
                    TipoRelacion = command.TipoRelacion,
                    TotalRelaciones = result.TotalRelaciones,
                    Aplicado = result.Aplicado,
                    DuplicadoEvitado = result.DuplicadoEvitado,
                    RequestId = requestId
                }, requestId);
                return _errorFactory.CompletarDiagnosticoAccionConsultaPrevia(respuesta, requestId, "relacionar", _logger, usuarioId, elapsed.ElapsedMilliseconds);
            }
            catch (OperationCanceledException cancelada)
            {
                _ = _errorFactory.CrearFalloAccionConsultaPrevia<ConsultaPreviaRadicadoRelacionResponseDto>(
                    ConsultaPreviaRadicadoErrorCatalog.RelacionRepositoryError, "repository", requestId,
                    "relacionar", cancelada, _logger, usuarioId, elapsed.ElapsedMilliseconds);
                throw;
            }
            catch (Exception ex)
            {
                return _errorFactory.CrearFalloAccionConsultaPrevia<ConsultaPreviaRadicadoRelacionResponseDto>(
                    ConsultaPreviaRadicadoErrorCatalog.RelacionRepositoryError, "repository", requestId,
                    "relacionar", ex, _logger, usuarioId, elapsed.ElapsedMilliseconds);
            }
        }

        /// <summary>Exige que la preparación conserve identidades completas del alias autenticado antes de delegar la escritura.</summary>
        /// <param name="origen">Documento origen acreditado por el repositorio de acciones.</param>
        /// <param name="destino">Documento destino acreditado, independiente de la tabla del origen.</param>
        /// <param name="alias">Alias autenticado que debe coincidir en ambos contextos preparados.</param>
        private static void AcreditarPreparacionAccion(ConsultaPreviaRadicadoRelacionRadicadoModel origen,
            ConsultaPreviaRadicadoRelacionRadicadoModel destino, string alias)
        {
            if (new[] { origen, destino }.Any(d => d.IdentidadDocumental is null
                || !string.Equals(d.AliasDa, alias, StringComparison.OrdinalIgnoreCase)
                || d.IdentidadDocumental.IdDocumento != d.IdRadicado || d.IdentidadDocumental.IdPlantilla != d.IdPlantilla
                || d.IdentidadDocumental.Consecutivo != d.Radicado))
            {
                var diagnostico = new DatabaseOperationDiagnostics();
                diagnostico.Capture("consulta-previa-accion-documental-ContextoInvalido", null);
                throw new DatabaseOperationDiagnosticException(diagnostico);
            }
        }

        private static ConsultaPreviaRadicadoCopiarDatosCommand BuildCommand(ConsultaPreviaRadicadoCopiarDatosRequestDto? request)
        {
            return new ConsultaPreviaRadicadoCopiarDatosCommand
            {
                RadicadoOrigen = NormalizeRadicado(request?.RadicadoOrigen),
                IdPlantillaOrigen = request?.IdPlantillaOrigen ?? 0,
                IdPlantillaDestino = request?.IdPlantillaDestino ?? 0,
                TipoDestino = NormalizeTipo(request?.TipoDestino),
                Modo = NormalizeModo(request?.Modo),
                CamposDestinoActuales = new Dictionary<string, object?>(
                    request?.CamposDestinoActuales ?? new Dictionary<string, object?>(),
                    StringComparer.OrdinalIgnoreCase)
            };
        }

        private static ConsultaPreviaRadicadoAnexarExpedienteCommand BuildAnexarCommand(
            ConsultaPreviaRadicadoAnexarExpedienteRequestDto? request,
            long usuarioId)
        {
            return new ConsultaPreviaRadicadoAnexarExpedienteCommand
            {
                RadicadoOrigen = NormalizeRadicado(request?.RadicadoOrigen),
                RadicadoDestino = NormalizeNullableRadicado(request?.RadicadoDestino),
                IdRadicacionTemporal = request?.IdRadicacionTemporal,
                CodigoExpediente = NormalizeRadicado(request?.ExpedienteOrigen),
                Modo = NormalizeModo(request?.Modo),
                Confirmar = request?.Confirmar == true,
                UsuarioId = usuarioId
            };
        }

        private static ConsultaPreviaRadicadoRelacionCommand BuildRelacionCommand(
            ConsultaPreviaRadicadoRelacionRequestDto? request,
            long usuarioId)
        {
            return new ConsultaPreviaRadicadoRelacionCommand
            {
                RadicadoOrigen = NormalizeRadicado(request?.RadicadoOrigen),
                RadicadoDestino = NormalizeNullableRadicado(request?.RadicadoDestino),
                IdRadicacionTemporal = request?.IdRadicacionTemporal,
                Modo = NormalizeModo(request?.Modo),
                TipoRelacion = NormalizeTipoRelacion(request?.TipoRelacion),
                Confirmar = request?.Confirmar == true,
                UsuarioId = usuarioId
            };
        }

        private AppResponses<ConsultaPreviaRadicadoCopiarDatosResponseDto>? ValidateCopiarDatosRequest(
            ConsultaPreviaRadicadoCopiarDatosCommand command,
            string defaultDbAlias,
            long usuarioId,
            string requestId)
        {
            if (string.IsNullOrWhiteSpace(command.RadicadoOrigen) || command.RadicadoOrigen.Length > 60)
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoCopiarDatosResponseDto>(ConsultaPreviaRadicadoErrorCatalog.CopiarRadicadoOrigenInvalido, "radicadoOrigen", requestId);
            }

            if (command.IdPlantillaOrigen <= 0)
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoCopiarDatosResponseDto>(ConsultaPreviaRadicadoErrorCatalog.CopiarPlantillaOrigenInvalida, "idPlantillaOrigen", requestId);
            }

            if (command.IdPlantillaDestino <= 0)
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoCopiarDatosResponseDto>(ConsultaPreviaRadicadoErrorCatalog.CopiarPlantillaDestinoInvalida, "idPlantillaDestino", requestId);
            }

            if (command.TipoDestino is not ("entrante" or "saliente"))
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoCopiarDatosResponseDto>(ConsultaPreviaRadicadoErrorCatalog.CopiarTipoDestinoInvalido, "tipoDestino", requestId);
            }

            if (command.Modo is not ("remplaza" or "agrega"))
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoCopiarDatosResponseDto>(ConsultaPreviaRadicadoErrorCatalog.CopiarModoInvalido, "modo", requestId);
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias) || usuarioId <= 0)
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoCopiarDatosResponseDto>(
                    ConsultaPreviaRadicadoErrorCatalog.CopiarClaimRequired,
                    string.IsNullOrWhiteSpace(defaultDbAlias) ? "defaulalias" : "usuarioid",
                    requestId);
            }

            return null;
        }

        /// <summary>Valida el contrato existente de la acción y rechaza destinos que exceden la capacidad del resolvedor antes de consultar.</summary>
        /// <param name="command">Comando normalizado con origen, destino real, modo y actor.</param>
        /// <param name="defaultDbAlias">Alias autenticado requerido para consultar y confirmar.</param>
        /// <param name="requestId">Correlación del rechazo de validación.</param>
        /// <returns>Fallo 400 del catálogo vigente o nulo cuando la solicitud puede continuar.</returns>
        private AppResponses<ConsultaPreviaRadicadoAnexarExpedienteResponseDto>? ValidarSolicitudAnexoExpediente(
            ConsultaPreviaRadicadoAnexarExpedienteCommand command,
            string defaultDbAlias,
            string requestId)
        {
            if (string.IsNullOrWhiteSpace(command.RadicadoOrigen) || command.RadicadoOrigen.Length > 60)
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoAnexarExpedienteResponseDto>(ConsultaPreviaRadicadoErrorCatalog.RelacionRadicadoOrigenInvalido, "radicadoOrigen", requestId);
            }

            if (command.RadicadoDestino?.Length > 120)
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoAnexarExpedienteResponseDto>(ConsultaPreviaRadicadoErrorCatalog.RelacionDestinoInvalido, "radicadoDestino", requestId);
            }

            if (string.IsNullOrWhiteSpace(command.RadicadoDestino) && command.IdRadicacionTemporal.GetValueOrDefault() <= 0)
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoAnexarExpedienteResponseDto>(ConsultaPreviaRadicadoErrorCatalog.RelacionDestinoInvalido, "radicadoDestino", requestId);
            }

            if (command.IdRadicacionTemporal.GetValueOrDefault() > 0 && string.IsNullOrWhiteSpace(command.RadicadoDestino))
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoAnexarExpedienteResponseDto>(ConsultaPreviaRadicadoErrorCatalog.RelacionDestinoInvalido, "idRadicacionTemporal", requestId);
            }

            if (command.Modo is not ("remplaza" or "agrega"))
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoAnexarExpedienteResponseDto>(ConsultaPreviaRadicadoErrorCatalog.RelacionModoInvalido, "modo", requestId);
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias) || command.UsuarioId <= 0)
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoAnexarExpedienteResponseDto>(
                    ConsultaPreviaRadicadoErrorCatalog.RelacionClaimRequired,
                    string.IsNullOrWhiteSpace(defaultDbAlias) ? "defaulalias" : "usuarioid",
                    requestId);
            }

            return null;
        }

        /// <summary>Valida el contrato existente de la acción y rechaza destinos que exceden la capacidad del resolvedor antes de consultar.</summary>
        /// <param name="command">Comando normalizado con origen, destino real, modo y actor.</param>
        /// <param name="defaultDbAlias">Alias autenticado requerido para consultar y confirmar.</param>
        /// <param name="requestId">Correlación del rechazo de validación.</param>
        /// <returns>Fallo 400 del catálogo vigente o nulo cuando la solicitud puede continuar.</returns>
        private AppResponses<ConsultaPreviaRadicadoRelacionResponseDto>? ValidarSolicitudRelacionRadicados(
            ConsultaPreviaRadicadoRelacionCommand command,
            string defaultDbAlias,
            string requestId)
        {
            if (string.IsNullOrWhiteSpace(command.RadicadoOrigen) || command.RadicadoOrigen.Length > 60)
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoRelacionResponseDto>(ConsultaPreviaRadicadoErrorCatalog.RelacionRadicadoOrigenInvalido, "radicadoOrigen", requestId);
            }

            if (command.RadicadoDestino?.Length > 120)
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoRelacionResponseDto>(ConsultaPreviaRadicadoErrorCatalog.RelacionDestinoInvalido, "radicadoDestino", requestId);
            }

            if (string.IsNullOrWhiteSpace(command.RadicadoDestino) && command.IdRadicacionTemporal.GetValueOrDefault() <= 0)
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoRelacionResponseDto>(ConsultaPreviaRadicadoErrorCatalog.RelacionDestinoInvalido, "radicadoDestino", requestId);
            }

            if (command.IdRadicacionTemporal.GetValueOrDefault() > 0 && string.IsNullOrWhiteSpace(command.RadicadoDestino))
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoRelacionResponseDto>(ConsultaPreviaRadicadoErrorCatalog.RelacionDestinoInvalido, "idRadicacionTemporal", requestId);
            }

            if (command.Modo is not ("remplaza" or "agrega"))
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoRelacionResponseDto>(ConsultaPreviaRadicadoErrorCatalog.RelacionModoInvalido, "modo", requestId);
            }

            if (command.TipoRelacion is not ("relacionado" or "antecedente" or "respuesta" or "otro"))
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoRelacionResponseDto>(ConsultaPreviaRadicadoErrorCatalog.RelacionTipoInvalido, "tipoRelacion", requestId);
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias) || command.UsuarioId <= 0)
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoRelacionResponseDto>(
                    ConsultaPreviaRadicadoErrorCatalog.RelacionClaimRequired,
                    string.IsNullOrWhiteSpace(defaultDbAlias) ? "defaulalias" : "usuarioid",
                    requestId);
            }

            return null;
        }

        private AppResponses<T>? ValidatePermissions<T>(IReadOnlyCollection<string> permisos, string requiredClaim, string requestId)
        {
            var normalized = new HashSet<string>(permisos ?? [], StringComparer.OrdinalIgnoreCase);
            if (normalized.Contains(requiredClaim) || normalized.Contains(DocuArchiRAClaims.RadicadoEditar))
            {
                return null;
            }

            return _errorFactory.FromDescriptor<T>(
                ConsultaPreviaRadicadoErrorCatalog.Get(ConsultaPreviaRadicadoErrorCatalog.RelacionForbidden),
                "permisos",
                requestId);
        }

        private Task<AppResponses<ConsultaPreviaRadicadoDetalleDto>> LoadOrigenDetalle(
            ConsultaPreviaRadicadoCopiarDatosCommand command,
            string defaultDbAlias,
            long usuarioId,
            string requestId,
            CancellationToken cancellationToken)
        {
            return _detalleService.GetDetalleAsync(command.RadicadoOrigen, command.IdPlantillaOrigen, command.TipoDestino, defaultDbAlias, usuarioId, requestId, cancellationToken);
        }

        private Task<AppResponses<ConsultaPreviaRadicadoEstructuraDto>> LoadPlantillaDestino(
            ConsultaPreviaRadicadoCopiarDatosCommand command,
            string defaultDbAlias,
            long usuarioId,
            string requestId,
            CancellationToken cancellationToken)
        {
            return _estructuraService.GetEstructuraAsync(command.IdPlantillaDestino, command.TipoDestino, defaultDbAlias, usuarioId, requestId, cancellationToken);
        }

        private static ConsultaPreviaRadicadoCopiarDatosResult BuildCampoMapping(
            ConsultaPreviaRadicadoDetalleDto origen,
            ConsultaPreviaRadicadoEstructuraDto destino,
            ConsultaPreviaRadicadoCopiarDatosCommand command)
        {
            var destinoPorCanonico = destino.Campos
                .Where(c => c.Visible)
                .GroupBy(c => c.NombreCanonico, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var copiables = new List<ConsultaPreviaRadicadoCampoCopiableModel>();
            var noMapeados = new List<ConsultaPreviaRadicadoCampoNoMapeadoModel>();

            foreach (var origenCampo in origen.Campos.Where(c => c.Visible).OrderBy(c => c.Orden))
            {
                if (CamposOperativosNoCopiables.Contains(origenCampo.NombreCanonico))
                {
                    noMapeados.Add(NoMapeado(origenCampo, "campo_operativo_no_copiable"));
                    continue;
                }

                if (!destinoPorCanonico.TryGetValue(origenCampo.NombreCanonico, out var destinoCampo))
                {
                    noMapeados.Add(NoMapeado(origenCampo, "sin_campo_destino_compatible"));
                    continue;
                }

                copiables.Add(new ConsultaPreviaRadicadoCampoCopiableModel
                {
                    NombreCampoOrigen = origenCampo.NombreCampo,
                    NombreCampoDestino = destinoCampo.NombreCampo,
                    NombreCanonico = origenCampo.NombreCanonico,
                    Etiqueta = string.IsNullOrWhiteSpace(destinoCampo.Etiqueta) ? origenCampo.Etiqueta : destinoCampo.Etiqueta,
                    Valor = NormalizeJsonValue(origenCampo.Valor),
                    Estrategia = "copiar",
                    SobrescribeValorExistente = DetectSobrescritura(command.CamposDestinoActuales, destinoCampo, origenCampo.Valor)
                });
            }

            return new ConsultaPreviaRadicadoCopiarDatosResult
            {
                Campos = copiables,
                CamposNoMapeados = noMapeados,
                RequiereConfirmacionSobrescritura = copiables.Any(c => c.SobrescribeValorExistente)
            };
        }

        private static ConsultaPreviaRadicadoCampoNoMapeadoModel NoMapeado(ConsultaPreviaRadicadoDetalleCampoDto campo, string motivo)
        {
            return new ConsultaPreviaRadicadoCampoNoMapeadoModel
            {
                NombreCampoOrigen = campo.NombreCampo,
                NombreCanonico = string.IsNullOrWhiteSpace(campo.NombreCanonico) ? null : campo.NombreCanonico,
                Etiqueta = campo.Etiqueta,
                Motivo = motivo
            };
        }

        private static bool DetectSobrescritura(IReadOnlyDictionary<string, object?> actuales, ConsultaPreviaRadicadoCampoDto destinoCampo, object? nuevoValor)
        {
            if (actuales.Count == 0)
            {
                return false;
            }

            if (!actuales.TryGetValue(destinoCampo.NombreCanonico, out var actual) && !actuales.TryGetValue(destinoCampo.NombreCampo, out actual))
            {
                return false;
            }

            var actualText = NormalizeComparable(actual);
            var nuevoText = NormalizeComparable(nuevoValor);

            return !string.IsNullOrWhiteSpace(actualText) && !string.Equals(actualText, nuevoText, StringComparison.Ordinal);
        }

        private static ConsultaPreviaRadicadoCopiarDatosResponseDto BuildCopiarDatosResponse(
            ConsultaPreviaRadicadoCopiarDatosCommand command,
            ConsultaPreviaRadicadoCopiarDatosResult result,
            string requestId)
        {
            return new ConsultaPreviaRadicadoCopiarDatosResponseDto
            {
                RadicadoOrigen = command.RadicadoOrigen,
                IdPlantillaOrigen = command.IdPlantillaOrigen,
                IdPlantillaDestino = command.IdPlantillaDestino,
                TipoDestino = command.TipoDestino,
                Modo = command.Modo,
                Campos = result.Campos.Select(c => new ConsultaPreviaRadicadoCampoCopiableDto
                {
                    NombreCampoOrigen = c.NombreCampoOrigen,
                    NombreCampoDestino = c.NombreCampoDestino,
                    NombreCanonico = c.NombreCanonico,
                    Etiqueta = c.Etiqueta,
                    Valor = NormalizeJsonValue(c.Valor),
                    Referencia = c.Referencia == null
                        ? null
                        : new ConsultaPreviaRadicadoReferenciaCampoCopiableDto
                        {
                            Rol = c.Referencia.Rol,
                            Tipo = c.Referencia.Tipo,
                            Id = checked((int)c.Referencia.Id),
                            NombreCampoIdDestino = c.Referencia.NombreCampoIdDestino
                        },
                    Estrategia = c.Estrategia,
                    SobrescribeValorExistente = c.SobrescribeValorExistente
                }).ToArray(),
                CamposNoMapeados = result.CamposNoMapeados.Select(c => new ConsultaPreviaRadicadoCampoNoMapeadoDto
                {
                    NombreCampoOrigen = c.NombreCampoOrigen,
                    NombreCanonico = c.NombreCanonico,
                    Etiqueta = c.Etiqueta,
                    Motivo = c.Motivo
                }).ToArray(),
                RequiereConfirmacionSobrescritura = result.RequiereConfirmacionSobrescritura,
                RequestId = requestId
            };
        }

        /// <summary>Conserva catálogo y causa de una dependencia de copia sin serializar su portador interno.</summary>
        /// <typeparam name="T">Contrato de detalle o estructura recibido.</typeparam>
        /// <param name="source">Fallo de dependencia del mismo scope de la fábrica.</param>
        /// <param name="requestId">Correlación normalizada de la copia.</param>
        /// <param name="fallbackCode">Código previo cuando no hay un error reconocido.</param>
        /// <param name="usuarioId">Actor acreditado del recorrido.</param>
        /// <param name="duracionMs">Duración observada de la preparación.</param>
        /// <returns>Fallo compatible con causa interna y diagnóstico seguro correlacionado.</returns>
        private AppResponses<ConsultaPreviaRadicadoCopiarDatosResponseDto> CrearFalloDependenciaCopia<T>(AppResponses<T> source, string requestId, string fallbackCode, long usuarioId, long duracionMs)
        {
            var code = source.errors?.OfType<AppError>().Select(error => error.Code).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
            var mappedCode = code switch
            {
                ConsultaPreviaRadicadoErrorCatalog.DetalleNotFound => ConsultaPreviaRadicadoErrorCatalog.CopiarRadicadoOrigenNotFound,
                ConsultaPreviaRadicadoErrorCatalog.DetalleRadicadoInvalido => ConsultaPreviaRadicadoErrorCatalog.CopiarRadicadoOrigenInvalido,
                ConsultaPreviaRadicadoErrorCatalog.DetalleIdPlantillaInvalido => ConsultaPreviaRadicadoErrorCatalog.CopiarPlantillaOrigenInvalida,
                ConsultaPreviaRadicadoErrorCatalog.DetalleTipoInvalido => ConsultaPreviaRadicadoErrorCatalog.CopiarTipoDestinoInvalido,
                ConsultaPreviaRadicadoErrorCatalog.DetalleClaimRequired => ConsultaPreviaRadicadoErrorCatalog.CopiarClaimRequired,
                ConsultaPreviaRadicadoErrorCatalog.DetalleRepositoryError => ConsultaPreviaRadicadoErrorCatalog.CopiarRepositoryError,
                ConsultaPreviaRadicadoErrorCatalog.NoConfigurada => ConsultaPreviaRadicadoErrorCatalog.CopiarPlantillaDestinoInvalida,
                ConsultaPreviaRadicadoErrorCatalog.IdPlantillaInvalido => ConsultaPreviaRadicadoErrorCatalog.CopiarPlantillaDestinoInvalida,
                ConsultaPreviaRadicadoErrorCatalog.TipoInvalido => ConsultaPreviaRadicadoErrorCatalog.CopiarTipoDestinoInvalido,
                ConsultaPreviaRadicadoErrorCatalog.ClaimRequired => ConsultaPreviaRadicadoErrorCatalog.CopiarClaimRequired,
                ConsultaPreviaRadicadoErrorCatalog.RepositoryError => ConsultaPreviaRadicadoErrorCatalog.CopiarRepositoryError,
                _ => fallbackCode
            };

            return _errorFactory.CrearFalloCopiaConsultaPrevia<ConsultaPreviaRadicadoCopiarDatosResponseDto>(mappedCode, "dependency", requestId,
                _errorFactory.ObtenerDiagnosticoLecturaConsultaPrevia(source), source.meta, _logger, usuarioId, duracionMs);
        }

        private static AppResponses<T> Success<T>(T data, string requestId)
        {
            return new AppResponses<T>
            {
                success = true,
                message = "OK",
                data = data,
                errors = [],
                meta = new AppMeta
                {
                    Status = "ok",
                    RequestId = requestId,
                    ResponseVersion = "1.0",
                    Metadata = new Dictionary<string, object?>
                    {
                        ["responseType"] = typeof(T).Name
                    }
                }
            };
        }

        private static string NormalizeRadicado(string? radicado) => (radicado ?? string.Empty).Trim();

        private static string? NormalizeNullableRadicado(string? radicado)
        {
            var normalized = NormalizeRadicado(radicado);
            return string.IsNullOrWhiteSpace(normalized) ? null : normalized;
        }

        private static string NormalizeTipo(string? tipo) => (tipo ?? string.Empty).Trim().ToLowerInvariant();

        private static string NormalizeModo(string? modo) => (modo ?? string.Empty).Trim().ToLowerInvariant();

        private static string NormalizeTipoRelacion(string? tipoRelacion) => (tipoRelacion ?? string.Empty).Trim().ToLowerInvariant();

        private static object? NormalizeJsonValue(object? value)
        {
            if (value is JsonElement element)
            {
                return element.ValueKind switch
                {
                    JsonValueKind.String => element.GetString(),
                    JsonValueKind.Number when element.TryGetInt64(out var longValue) => longValue,
                    JsonValueKind.Number when element.TryGetDouble(out var doubleValue) => doubleValue,
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    JsonValueKind.Null => null,
                    _ => element.ToString()
                };
            }

            return value;
        }

        private static string NormalizeComparable(object? value)
        {
            var normalized = NormalizeJsonValue(value);
            return normalized switch
            {
                null => string.Empty,
                string text => text.Trim(),
                DateTime date => date.ToString("O"),
                _ => Convert.ToString(normalized, System.Globalization.CultureInfo.InvariantCulture)?.Trim() ?? string.Empty
            };
        }

        private static string HashRadicado(string radicado)
        {
            if (string.IsNullOrWhiteSpace(radicado))
            {
                return string.Empty;
            }

            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(radicado.Trim()));
            return Convert.ToHexString(hash)[..12].ToLowerInvariant();
        }
    }
}
