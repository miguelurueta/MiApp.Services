using MiApp.DTOs.DTOs.Common;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Services.Service.Usuario;

namespace MiApp.Services.Service.GestionCorrespondencia.Firmas
{
    public interface IServiceSolicitaUsuarioPrincipalRespuesta
    {
        Task<AppResponses<ResponseDropdownDto?>> SolicitaUsuarioPrincipalRespuestaAsync(
            int idUsuarioGestion,
            int usuarioId,
            string defaultDbAlias);
    }

    public sealed class ServiceSolicitaUsuarioPrincipalRespuesta : IServiceSolicitaUsuarioPrincipalRespuesta
    {
        private readonly IRemitDestInternoR _repository;

        public ServiceSolicitaUsuarioPrincipalRespuesta(IRemitDestInternoR repository)
        {
            _repository = repository;
        }

        public async Task<AppResponses<ResponseDropdownDto?>> SolicitaUsuarioPrincipalRespuestaAsync(
            int idUsuarioGestion,
            int usuarioId,
            string defaultDbAlias)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return Validation("defaultDbAlias", "DefaultDbAlias requerido");
                }

                if (idUsuarioGestion <= 0)
                {
                    return Validation("idUsuarioGestion", "IdUsuarioGestion requerido");
                }

                if (usuarioId <= 0)
                {
                    return Validation("usuarioId", "UsuarioId requerido");
                }

                var repoResult = await _repository.SolicitaEstructuraIdUsuarioGestion(
                    idUsuarioGestion,
                    defaultDbAlias.Trim());

                if (!repoResult.success)
                {
                    return new AppResponses<ResponseDropdownDto?>
                    {
                        success = false,
                        message = repoResult.message,
                        data = null,
                        meta = new AppMeta { Status = "error" },
                        errors = repoResult.errors
                    };
                }

                if (repoResult.data == null || repoResult.data.Estado_Usuario != 1)
                {
                    return new AppResponses<ResponseDropdownDto?>
                    {
                        success = true,
                        message = "Usuario no encontrado",
                        data = null,
                        meta = new AppMeta { Status = "not_found" },
                        errors = []
                    };
                }

                var nombre = string.IsNullOrWhiteSpace(repoResult.data.Nombre_Remitente)
                    ? "Sin nombre"
                    : repoResult.data.Nombre_Remitente.Trim();
                var cargo = string.IsNullOrWhiteSpace(repoResult.data.Cargo_Remite)
                    ? string.Empty
                    : repoResult.data.Cargo_Remite.Trim();

                var descripcion = string.IsNullOrWhiteSpace(cargo)
                    ? nombre
                    : $"{nombre} - {cargo}";

                return new AppResponses<ResponseDropdownDto?>
                {
                    success = true,
                    message = "YES",
                    data = new ResponseDropdownDto
                    {
                        Id = repoResult.data.Id_Remit_Dest_Int,
                        Descripcion = descripcion
                    },
                    meta = new AppMeta { Status = "success" },
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<ResponseDropdownDto?>
                {
                    success = false,
                    message = "Error al ejecutar SolicitaUsuarioPrincipalRespuesta",
                    data = null,
                    meta = new AppMeta { Status = "error" },
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "idUsuarioGestion",
                            Message = ex.Message
                        }
                    ]
                };
            }
        }

        private static AppResponses<ResponseDropdownDto?> Validation(string field, string message)
        {
            return new AppResponses<ResponseDropdownDto?>
            {
                success = false,
                message = message,
                data = null,
                meta = new AppMeta { Status = "error" },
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
    }
}
