using AutoMapper;
using MiApp.DTOs.DTOs.Autenticacion;
using MiApp.Models.Models.GestorDocumental.usuario;

namespace MiApp.Services.Service.Mapping.GestorDocumental.Usuario
{
    public static class RemitDestInternoMapping
    {
        public static void Register(Profile profile)
        {
            profile.CreateMap<RemitDestInterno, UsuarioAutenticadoDTO>()
                .ForMember(d => d.usuarioId,
                    o => o.MapFrom(s => s.Id_Remit_Dest_Int))
                .ForMember(d => d.IdUsuarioWorkflow,
                    o => o.MapFrom(s => s.Relacion_Workflow))
                .ForMember(d => d.IdUsuarioWorkflowExt,
                    o => o.MapFrom(s => s.Relacion_Workflow_Extend))
                .ForMember(d => d.IdUsuarioRadicador,
                    o => o.MapFrom(s => s.Relacion_Id_Usuario_Radicacion))
                .ForMember(d => d.IdUsuarioDa,
                    o => o.MapFrom(s => s.Relacion_Da))
                .ForMember(d => d.login,
                    o => o.MapFrom(s => s.Login_Usuario))
                .ForMember(d => d.email,
                    o => o.MapFrom(s => s.Correo_Electronico))
                .ForMember(d => d.nombre,
                    o => o.MapFrom(s => s.Nombre_Remitente))
                .ForMember(d => d.fechaLimiteAcceso,
                    o => o.MapFrom(s => s.Fecha_Limite_Acceso))
                .ForMember(d => d.activo,
                    o => o.MapFrom(s => s.Estado_Usuario == 1))
                .ForMember(d => d.permisos, o => o.Ignore())
                .AfterMap((src, dest) =>
                {
                    if (src.Relacion_Workflow == 1)
                        dest.permisos.Add("WORKFLOW");

                    if (src.Relacion_Da == 1)
                        dest.permisos.Add("GESTION_DOCUMENTAL");

                    if (src.Estado_Usuario_Para_Gestion_Pqr == 1)
                        dest.permisos.Add("GESTION_PQR");

                    if (src.Estado_Usuario_Para_Gestion_Respuesta == 1)
                        dest.permisos.Add("GESTION_RESPUESTA");
                });
        }
    }
}
