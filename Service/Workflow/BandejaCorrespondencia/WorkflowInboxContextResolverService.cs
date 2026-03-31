using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.DTOs.DTOs.Workflow.BandejaCorrespondencia;
using MiApp.Repository.Repositorio.Workflow.Grupo;
using MiApp.Repository.Repositorio.Workflow.RutaTrabajo;
using MiApp.Repository.Repositorio.Workflow.usuario;
using MiApp.Services.Service.Usuario;

namespace MiApp.Services.Service.Workflow.BandejaCorrespondencia
{
    /// <summary>
    /// Resuelve el contexto workflow requerido por la bandeja dinamica antes de ejecutar el query builder final.
    /// </summary>
    public interface IWorkflowInboxContextResolverService
    {
        /// <summary>
        /// Resuelve el contexto workflow a partir del usuario de gestion y los repositorios existentes.
        /// </summary>
        /// <param name="request">Solicitud base enviada por frontend.</param>
        /// <param name="defaultDbAlias">Alias de base de datos.</param>
        /// <returns>Respuesta controlada con el contexto workflow listo para consumo interno.</returns>
        Task<AppResponses<WorkflowInboxResolvedContextDto>> ResolveAsync(
            WorkflowInboxDynamicTableRequestDto request,
            string defaultDbAlias);
    }

    /// <summary>
    /// Servicio intermedio para resolver contexto workflow sin delegar esa responsabilidad al frontend.
    /// </summary>
    public sealed class WorkflowInboxContextResolverService : IWorkflowInboxContextResolverService
    {
        private readonly IRemitDestInternoR _remitDestInternoRepository;
        private readonly IUsuarioWorkflowR _usuarioWorkflowRepository;
        private readonly ISolicitaEstructuraRutaWorkflowRepository _rutaWorkflowRepository;
        private readonly IGruposWorkflowR _gruposWorkflowRepository;

        public WorkflowInboxContextResolverService(
            IRemitDestInternoR remitDestInternoRepository,
            IUsuarioWorkflowR usuarioWorkflowRepository,
            ISolicitaEstructuraRutaWorkflowRepository rutaWorkflowRepository,
            IGruposWorkflowR gruposWorkflowRepository)
        {
            _remitDestInternoRepository = remitDestInternoRepository;
            _usuarioWorkflowRepository = usuarioWorkflowRepository;
            _rutaWorkflowRepository = rutaWorkflowRepository;
            _gruposWorkflowRepository = gruposWorkflowRepository;
        }

        /// <inheritdoc />
        public async Task<AppResponses<WorkflowInboxResolvedContextDto>> ResolveAsync(
            WorkflowInboxDynamicTableRequestDto request,
            string defaultDbAlias)
        {
            if (request == null)
            {
                return Validation("request", "Request requerido");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return Validation("defaultDbAlias", "DefaultDbAlias requerido");
            }

            if (request.IdUsuarioGestion <= 0)
            {
                return Validation("request.IdUsuarioGestion", "IdUsuarioGestion requerido");
            }

            try
            {
                var usuarioGestion = await _remitDestInternoRepository
                    .SolicitaEstructuraIdUsuarioGestion(request.IdUsuarioGestion, defaultDbAlias.Trim());

                if (!usuarioGestion.success || usuarioGestion.data == null)
                {
                    return Failure(
                        "request.IdUsuarioGestion",
                        "No fue posible resolver el usuario de gestion.",
                        usuarioGestion.errors);
                }

                var idUsuarioWorkflow = usuarioGestion.data.Relacion_Workflow;
                if (idUsuarioWorkflow <= 0)
                {
                    return Failure(
                        "Relacion_Workflow",
                        "El usuario de gestion no tiene relacion workflow valida.");
                }

                var usuarioWorkflow = await _usuarioWorkflowRepository
                    .SolicitaEstructuraIdUsuarioWorkflowId(idUsuarioWorkflow, defaultDbAlias.Trim());

                if (!usuarioWorkflow.Success || usuarioWorkflow.Data == null)
                {
                    return Failure(
                        "IdUsuarioWorkflow",
                        "No fue posible resolver el usuario workflow.",
                        ToArray(usuarioWorkflow.Errors));
                }

                var idGrupoWorkflow = usuarioWorkflow.Data.Grupos_Workflow_Id_Grupo;
                if (idGrupoWorkflow <= 0)
                {
                    return Failure(
                        "IdGrupoWorkflow",
                        "El usuario workflow no tiene un grupo workflow valido.");
                }

                var rutas = await _rutaWorkflowRepository
                    .SolicitaEstructuraRutaWorkflowAsync(defaultDbAlias.Trim());

                if (!rutas.success || rutas.data == null)
                {
                    return Failure(
                        "NombreRuta",
                        "No fue posible resolver la ruta workflow.",
                        rutas.errors);
                }

                var ruta = rutas.data.FirstOrDefault(item =>
                    item.id_Ruta == usuarioWorkflow.Data.Grupos_Workflow_Rutas_Workflow_id_Ruta);

                if (ruta == null || string.IsNullOrWhiteSpace(ruta.Nombre_Ruta))
                {
                    return Failure(
                        "NombreRuta",
                        "No fue posible completar el contexto workflow con una ruta valida.");
                }

                var grupo = await _gruposWorkflowRepository
                    .SolicitaEstructuraGrupoWorkflow(idGrupoWorkflow, defaultDbAlias.Trim());

                if (!grupo.Success || grupo.Data == null)
                {
                    return Failure(
                        "IdActividad",
                        "No fue posible resolver el grupo workflow.",
                        ToArray(grupo.Errors));
                }

                if (grupo.Data.id_Actividad <= 0)
                {
                    return Failure(
                        "IdActividad",
                        "No fue posible completar el contexto workflow con una actividad valida.");
                }

                return new AppResponses<WorkflowInboxResolvedContextDto>
                {
                    success = true,
                    message = "OK",
                    data = new WorkflowInboxResolvedContextDto
                    {
                        IdUsuarioWorkflow = idUsuarioWorkflow,
                        IdGrupoWorkflow = idGrupoWorkflow,
                        NombreRuta = ruta.Nombre_Ruta,
                        IdActividad = grupo.Data.id_Actividad
                    },
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<WorkflowInboxResolvedContextDto>
                {
                    success = false,
                    message = "Error al resolver el contexto workflow de la bandeja.",
                    data = null!,
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "request.IdUsuarioGestion",
                            Message = ex.Message
                        }
                    ]
                };
            }
        }

        private static AppResponses<WorkflowInboxResolvedContextDto> Validation(string field, string message)
        {
            return new AppResponses<WorkflowInboxResolvedContextDto>
            {
                success = false,
                message = message,
                data = null!,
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

        private static AppResponses<WorkflowInboxResolvedContextDto> Failure(
            string field,
            string message,
            object[]? errors = null)
        {
            return new AppResponses<WorkflowInboxResolvedContextDto>
            {
                success = false,
                message = message,
                data = null!,
                errors = errors is { Length: > 0 }
                    ? errors
                    : [
                        new AppError
                        {
                            Type = "Functional",
                            Field = field,
                            Message = message
                        }
                    ]
            };
        }

        private static object[]? ToArray(List<object>? errors)
        {
            return errors == null || errors.Count == 0
                ? null
                : errors.ToArray();
        }
    }
}
