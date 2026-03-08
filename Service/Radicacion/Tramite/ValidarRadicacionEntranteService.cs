using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface IValidarRadicacionEntranteService
    {
        Task<AppResponses<ValidarRadicacionEntranteResponseDto>> ValidarRadicacionEntranteAsync(ValidarRadicacionEntranteRequestDto request);
    }

    public sealed class ValidarRadicacionEntranteService : IValidarRadicacionEntranteService
    {
        public Task<AppResponses<ValidarRadicacionEntranteResponseDto>> ValidarRadicacionEntranteAsync(ValidarRadicacionEntranteRequestDto request)
        {
            var errors = new List<AppError>();

            if (request == null)
            {
                errors.Add(new AppError { Field = "request", Message = "Request requerido", Type = "Validation" });
            }
            else
            {
                if (request.IdPlantilla <= 0)
                    errors.Add(new AppError { Field = "IdPlantilla", Message = "IdPlantilla requerido", Type = "Validation" });
                if (string.IsNullOrWhiteSpace(request.Remitente?.Nombre)
                    && (request.Remitente?.id_Dest_Ext ?? 0) <= 0)
                    errors.Add(new AppError { Field = "Remitente", Message = "Remitente requerido", Type = "Validation" });
                if (string.IsNullOrWhiteSpace(request.Asunto))
                    errors.Add(new AppError { Field = "Asunto", Message = "Asunto requerido", Type = "Validation" });
            }

            if (errors.Count > 0)
            {
                return Task.FromResult(new AppResponses<ValidarRadicacionEntranteResponseDto>
                {
                    success = false,
                    message = "Validacion fallida",
                    errors = [.. errors],
                    data = new ValidarRadicacionEntranteResponseDto { EsValido = false }
                });
            }

            return Task.FromResult(new AppResponses<ValidarRadicacionEntranteResponseDto>
            {
                success = true,
                message = "OK",
                errors = [],
                data = new ValidarRadicacionEntranteResponseDto { EsValido = true, Alertas = [] }
            });
        }
    }
}
