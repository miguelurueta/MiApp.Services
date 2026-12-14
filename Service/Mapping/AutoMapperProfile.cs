using AutoMapper;
using MiApp.Services.Service.Mapping.Account;
using MiApp.Services.Service.Mapping.GeneralControl;
using MiApp.Services.Service.Mapping.GestorDocumental.Usuario;
using MiApp.Services.Service.Mapping.GestorDocumental.Editor;
using MiApp.Services.Service.Mapping.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Services.Service.Mapping.Radicacion.Configuracion;
using MiApp.Services.Service.Mapping.Radicacion.Tramite;
using MiApp.Services.Service.Mapping.Workflow;
using MiApp.Services.Service.Mapping.Workflow.Usuario;
using MiApp.Services.Service.Mapping.Workflow.Terminar;
namespace MiApp.Services.Service.Mapping
{
    public class AutoMapperProfile : Profile
    {
        /// <summary>Registra mapas existentes y proyecciones de tipologías y preferencias sin exponer identidad ni modelos operativos.</summary>
        public AutoMapperProfile()
        {
            EmpresasMapping.Register(this);
            PreferenciaSidebarMapping.RegistrarMapeoPreferenciaSidebar(this);
            RemitDestInternoMapping.Register(this);
            UsuarioWorkflowMapping.Register(this);
            CaracterizacionDestInternoMapping.Register(this);
            FlujosRelacionadosTramiteMapping.Register(this);
            RelacionTipoRestriccionMapping.Register(this);
            ReturnAutoCompleteMapping.Register(this);
            FechaLimiteRespuestaMapping.Register(this);
            ListaRadicadosPendientesMapping.Register(this);
            ConfiguracionPlantillaMapping.Register(this);
            RelacionCamposRutaWorklflowMapping.Register(this);
            SolicitaExistenciaRadicadoRutaWorkflowMapping.Register(this);
            SolicitaGabineteRadicadoWorkflowMapping.Register(this);
            SolicitaEstructuraRutaWorkflowMapping.Register(this);
            SincronizaEditorDocumentImagesMapping.Register(this);
            StorageCommandMapping.Register(this);
            StorageCabinetIndexMapping.Register(this);
            CompleteWorkflowTaskMapping.Register(this);
            WorkflowTransitionPreviewMapping.Register(this);
            GestorDocumental.TipologiasDocumentales.ActualizacionTipologiaMapping.RegistrarMapeoActualizacionTipologia(this);
        }
    }
}








