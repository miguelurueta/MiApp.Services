using AutoMapper;
using MiApp.DTOs.DTOs.Autenticacion;
using MiApp.Models.Models.Workflow.Usuario;

namespace MiApp.Services.Service.Mapping.Workflow.Usuario
{
    public static class UsuarioWorkflowMapping
    {
        public static void Register(Profile profile)
        {
            profile.CreateMap<UsuarioWorkflow, UsuarioAutenticadoDTO>()
                .ForMember(d => d.usuarioId,
                    o => o.MapFrom(s => s.idU_suario))
                .ForMember(d => d.login,
                    o => o.MapFrom(s => s.login_Usuario))
                .ForMember(d => d.email,
                    o => o.MapFrom(s => s.Correo_Usuario))
                .ForMember(d => d.nombre,
                    o => o.MapFrom(s => s.Nombre_Usuario))
                .ForMember(d => d.fechaLimiteAcceso,
                    o => o.MapFrom(s => s.fecha_limite_acceso))
                .ForMember(d => d.activo,
                    o => o.MapFrom(s => s.ESTADO_USUARIO == 1))
                .ForMember(d => d.permisos, o => o.Ignore())
                .AfterMap((src, dest) =>
                {
                    dest.permisos.Add("WORKFLOW");

                    if (src.UTIL_ASIGNA_TAREA == 1)
                        dest.permisos.Add("ASIGNAR_TAREA");

                    if (src.Permiso_precausar == 1)
                        dest.permisos.Add("PRECAUSAR");

                    if (src.Permiso_registrar_pago == 1)
                        dest.permisos.Add("REGISTRAR_PAGO");

                    if (src.estado_envio_correo == 1)
                        dest.permisos.Add("ENVIO_CORREO");

                    if (src.estado_balanceo_grupo == 1)
                        dest.permisos.Add("BALANCEO_GRUPO");
                });
        }
    }
}
