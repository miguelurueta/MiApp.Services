using AutoMapper;
using MiApp.DTOs.DTOs.Workflow.RutaTrabajo;
using MiApp.Models.Models.Workflow.RutaTrabajo;

namespace MiApp.Services.Service.Mapping.Workflow
{
    public static class SolicitaExistenciaRadicadoRutaWorkflowMapping
    {
        public static void Register(Profile profile)
        {
            profile.CreateMap<SolicitaExistenciaRadicadoRutaWorkflow, SolicitaExistenciaRadicadoRutaWorkflowDto>();
        }
    }
}
