using AutoMapper;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.DTOs.DTOs.Workflow.RutaTrabajo;
using MiApp.Models.Models.Workflow.RutaTrabajo;
using MiApp.Repository.Repositorio.Workflow.RutaTrabajo;
using System.Text.RegularExpressions;

namespace MiApp.Services.Service.Workflow.RutaTrabajo
{
    /// <summary>
    /// Servicio para resolver metadatos de gabinete de documentos workflow por radicado o por id de tarea.
    /// </summary>
    public interface ISolicitaGabineteRadicadoWorkflowService
    {
        /// <summary>
        /// Consulta metadatos de gabinete por consecutivo de radicado.
        /// </summary>
        Task<AppResponses<RadicadoGabineteWorkflowDto>> SolicitaPorRadicadoAsync(
            string consecutivoRadicado,
            string defaultDbAliasWorkflow,
            string? defaultDbAliasGabinete);

        /// <summary>
        /// Consulta metadatos de gabinete por id de tarea workflow.
        /// </summary>
        Task<AppResponses<RadicadoGabineteWorkflowDto>> SolicitaPorIdTareaWorkflowAsync(
            long idTareaWorkflow,
            string defaultDbAliasWorkflow,
            string? defaultDbAliasGabinete);
    }

    public sealed class SolicitaGabineteRadicadoWorkflowService : ISolicitaGabineteRadicadoWorkflowService
    {
        private static readonly Regex SafeRouteRegex = new("^[A-Za-z0-9_]+$", RegexOptions.Compiled);
        private readonly ISolicitaGabineteRadicadoWorkflowRepository _repository;
        private readonly ISolicitaEstructuraRutaWorkflowService _rutaWorkflowService;
        private readonly IMapper _mapper;

        public SolicitaGabineteRadicadoWorkflowService(
            ISolicitaGabineteRadicadoWorkflowRepository repository,
            ISolicitaEstructuraRutaWorkflowService rutaWorkflowService,
            IMapper mapper)
        {
            _repository = repository;
            _rutaWorkflowService = rutaWorkflowService;
            _mapper = mapper;
        }

        /// <inheritdoc />
        public async Task<AppResponses<RadicadoGabineteWorkflowDto>> SolicitaPorRadicadoAsync(
            string consecutivoRadicado,
            string defaultDbAliasWorkflow,
            string? defaultDbAliasGabinete)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(consecutivoRadicado))
                {
                    return Validation("consecutivoRadicado", "ConsecutivoRadicado requerido");
                }

                var rutaResult = await ResolveNombreRutaAsync(defaultDbAliasWorkflow);
                if (!rutaResult.success)
                {
                    return FromError(rutaResult, consecutivoRadicado.Trim(), 0);
                }

                var gabineteAlias = ResolveGabineteAlias(defaultDbAliasWorkflow, defaultDbAliasGabinete);
                var repositoryResult = await _repository.SolicitaPorRadicadoAsync(
                    consecutivoRadicado.Trim(),
                    rutaResult.data,
                    defaultDbAliasWorkflow.Trim(),
                    gabineteAlias);

                return BuildResponse(repositoryResult, consecutivoRadicado.Trim(), 0);
            }
            catch (Exception ex)
            {
                return ExceptionResult("consecutivoRadicado", ex.Message, consecutivoRadicado?.Trim() ?? string.Empty, 0);
            }
        }

        /// <inheritdoc />
        public async Task<AppResponses<RadicadoGabineteWorkflowDto>> SolicitaPorIdTareaWorkflowAsync(
            long idTareaWorkflow,
            string defaultDbAliasWorkflow,
            string? defaultDbAliasGabinete)
        {
            try
            {
                if (idTareaWorkflow <= 0)
                {
                    return Validation("idTareaWorkflow", "IdTareaWorkflow requerido");
                }

                var rutaResult = await ResolveNombreRutaAsync(defaultDbAliasWorkflow);
                if (!rutaResult.success)
                {
                    return FromError(rutaResult, string.Empty, idTareaWorkflow);
                }

                var gabineteAlias = ResolveGabineteAlias(defaultDbAliasWorkflow, defaultDbAliasGabinete);
                var repositoryResult = await _repository.SolicitaPorIdTareaWorkflowAsync(
                    idTareaWorkflow,
                    rutaResult.data,
                    defaultDbAliasWorkflow.Trim(),
                    gabineteAlias);

                return BuildResponse(repositoryResult, string.Empty, idTareaWorkflow);
            }
            catch (Exception ex)
            {
                return ExceptionResult("idTareaWorkflow", ex.Message, string.Empty, idTareaWorkflow);
            }
        }

        private async Task<AppResponses<string>> ResolveNombreRutaAsync(string defaultDbAliasWorkflow)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(defaultDbAliasWorkflow))
                {
                    return new AppResponses<string>
                    {
                        success = false,
                        message = "DefaultDbAliasWorkflow requerido",
                        data = string.Empty,
                        errors =
                        [
                            new AppError
                            {
                                Type = "Validation",
                                Field = "defaultDbAliasWorkflow",
                                Message = "DefaultDbAliasWorkflow requerido"
                            }
                        ]
                    };
                }

                var rutasResult = await _rutaWorkflowService.SolicitaEstructuraRutaWorkflowAsync(defaultDbAliasWorkflow.Trim());
                if (!rutasResult.success)
                {
                    return new AppResponses<string>
                    {
                        success = false,
                        message = rutasResult.message,
                        data = string.Empty,
                        errors = rutasResult.errors
                    };
                }

                var rutaActiva = rutasResult.data?.FirstOrDefault();
                if (rutaActiva == null || string.IsNullOrWhiteSpace(rutaActiva.Nombre_Ruta))
                {
                    return new AppResponses<string>
                    {
                        success = false,
                        message = "No existe ruta workflow activa valida",
                        data = string.Empty,
                        errors =
                        [
                            new AppError
                            {
                                Type = "Validation",
                                Field = "Nombre_Ruta",
                                Message = "No existe ruta workflow activa valida"
                            }
                        ]
                    };
                }

                var nombreRuta = rutaActiva.Nombre_Ruta.Trim();
                if (!SafeRouteRegex.IsMatch(nombreRuta))
                {
                    return new AppResponses<string>
                    {
                        success = false,
                        message = "Nombre_Ruta invalido",
                        data = string.Empty,
                        errors =
                        [
                            new AppError
                            {
                                Type = "Validation",
                                Field = "Nombre_Ruta",
                                Message = "Nombre_Ruta invalido"
                            }
                        ]
                    };
                }

                return new AppResponses<string>
                {
                    success = true,
                    message = "YES",
                    data = nombreRuta,
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<string>
                {
                    success = false,
                    message = "Error al resolver ruta workflow activa",
                    data = string.Empty,
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "Nombre_Ruta",
                            Message = ex.Message
                        }
                    ]
                };
            }
        }

        private AppResponses<RadicadoGabineteWorkflowDto> BuildResponse(
            AppResponses<RadicadoGabineteWorkflow> repositoryResult,
            string fallbackRadicado,
            long fallbackIdTareaWorkflow)
        {
            try
            {
                if (!repositoryResult.success)
                {
                    return new AppResponses<RadicadoGabineteWorkflowDto>
                    {
                        success = false,
                        message = repositoryResult.message,
                        data = BuildDefaultData(fallbackRadicado, fallbackIdTareaWorkflow),
                        errors = repositoryResult.errors
                    };
                }

                var dto = _mapper.Map<RadicadoGabineteWorkflowDto>(repositoryResult.data);
                if (string.IsNullOrWhiteSpace(dto.Radicado))
                {
                    dto.Radicado = fallbackRadicado;
                }

                if (dto.IdTareaWorkflow <= 0 && fallbackIdTareaWorkflow > 0)
                {
                    dto.IdTareaWorkflow = fallbackIdTareaWorkflow;
                }

                return new AppResponses<RadicadoGabineteWorkflowDto>
                {
                    success = true,
                    message = repositoryResult.message,
                    data = dto,
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return ExceptionResult("BuildResponse", ex.Message, fallbackRadicado, fallbackIdTareaWorkflow);
            }
        }

        private static AppResponses<RadicadoGabineteWorkflowDto> FromError(
            AppResponses<string> routeResult,
            string fallbackRadicado,
            long fallbackIdTareaWorkflow)
        {
            return new AppResponses<RadicadoGabineteWorkflowDto>
            {
                success = false,
                message = routeResult.message,
                data = BuildDefaultData(fallbackRadicado, fallbackIdTareaWorkflow),
                errors = routeResult.errors
            };
        }

        private static string ResolveGabineteAlias(string defaultDbAliasWorkflow, string? defaultDbAliasGabinete)
        {
            return string.IsNullOrWhiteSpace(defaultDbAliasGabinete)
                ? defaultDbAliasWorkflow.Trim()
                : defaultDbAliasGabinete.Trim();
        }

        private static AppResponses<RadicadoGabineteWorkflowDto> Validation(string field, string message)
        {
            return new AppResponses<RadicadoGabineteWorkflowDto>
            {
                success = false,
                message = message,
                data = BuildDefaultData(string.Empty, 0),
                errors =
                [
                    new AppError
                    {
                        Type = "Validation",
                        Field = field,
                        Message = message
                    }
                ]
            };
        }

        private static AppResponses<RadicadoGabineteWorkflowDto> ExceptionResult(
            string field,
            string errorMessage,
            string fallbackRadicado,
            long fallbackIdTareaWorkflow)
        {
            return new AppResponses<RadicadoGabineteWorkflowDto>
            {
                success = false,
                message = "Error al ejecutar SolicitaGabineteRadicadoWorkflow",
                data = BuildDefaultData(fallbackRadicado, fallbackIdTareaWorkflow),
                errors =
                [
                    new AppError
                    {
                        Type = "Exception",
                        Field = field,
                        Message = errorMessage
                    }
                ]
            };
        }

        private static RadicadoGabineteWorkflowDto BuildDefaultData(string radicado, long idTareaWorkflow)
        {
            return new RadicadoGabineteWorkflowDto
            {
                Radicado = radicado,
                IdTareaWorkflow = idTareaWorkflow,
                IdGabinete = 0,
                NombreGabinete = string.Empty,
                EstadoExistenciaRadicado = "NO"
            };
        }
    }
}
