using AutoMapper;
using MiApp.DTOs.DTOs.Workflow.Terminar;
using MiApp.Models.Models.Workflow.Terminar;

namespace MiApp.Services.Service.Mapping.Workflow.Terminar;

public static class WorkflowTransitionPreviewMapping
{
    public static void Register(Profile profile)
    {
        profile.CreateMap<WorkflowPreviewRequirement, WorkflowTransitionRequirementDto>()
            .ForMember(destination => destination.Codigo, options => options.MapFrom(source => source.Code))
            .ForMember(destination => destination.Descripcion, options => options.MapFrom(source => source.Description))
            .ForMember(destination => destination.Procedencia, options => options.MapFrom(_ => "ConfiguracionWorkflow"));

        profile.CreateMap<WorkflowPreviewConnector, WorkflowTransitionConnectorDto>()
            .ForMember(destination => destination.IdConector, options => options.MapFrom(source => source.ConnectorId))
            .ForMember(destination => destination.ConnectorSource, options => options.MapFrom(source => source.Source.ToString()))
            .ForMember(destination => destination.Nombre, options => options.MapFrom(source => $"Enviar a {source.DestinationActivityName}"))
            .ForMember(destination => destination.Destino, options => options.MapFrom(source => new WorkflowTransitionDestinationDto
            {
                NombreActividad = source.DestinationActivityName
            }))
            .ForMember(destination => destination.Permitida, options => options.MapFrom(_ => true))
            .ForMember(destination => destination.Requisitos, options => options.MapFrom(source => source.Requirements));
    }
}
