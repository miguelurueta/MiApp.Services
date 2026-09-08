using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.PlatillaRadicado;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.Radicador.PlantillaRadicado;

namespace MiApp.Services.Service.Radicacion.PlantillaRadicado;

public interface IPlantillaRadicacionDefaultService
{
    Task<AppResponses<PlantillaRadicacionDefaultDto>> SolicitarPlantillaDefaultAsync(
        string defaultDbAlias,
        string requestId);
}

public sealed class PlantillaRadicacionDefaultService : IPlantillaRadicacionDefaultService
{
    public const string NotFoundCode = "PLANTILLA_RADICACION_DEFAULT_NOT_FOUND";
    public const string ClaimRequiredCode = "PLANTILLA_RADICACION_DEFAULT_CLAIM_REQUIRED";
    public const string UnexpectedCode = "PLANTILLA_RADICACION_DEFAULT_UNEXPECTED";

    private readonly ISystemPlantillaRadicadoR _systemPlantillaRadicadoR;

    public PlantillaRadicacionDefaultService(ISystemPlantillaRadicadoR systemPlantillaRadicadoR)
    {
        _systemPlantillaRadicadoR = systemPlantillaRadicadoR;
    }

    public async Task<AppResponses<PlantillaRadicacionDefaultDto>> SolicitarPlantillaDefaultAsync(
        string defaultDbAlias,
        string requestId)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return Error(
                    ClaimRequiredCode,
                    "Claim defaulalias requerido.",
                    "Validation",
                    requestId);
            }

            var result = await _systemPlantillaRadicadoR
                .SolicitaEstructuraPlantillaRadicacionDefault(defaultDbAlias);

            if (!result.success || result.data == null)
            {
                return Error(
                    NotFoundCode,
                    "No se pudo encontrar la plantilla de radicacion por defecto.",
                    "NotFound",
                    requestId);
            }

            return new AppResponses<PlantillaRadicacionDefaultDto>
            {
                success = true,
                message = "YES",
                data = new PlantillaRadicacionDefaultDto
                {
                    IdPlantillaRadicado = result.data.id_Plantilla,
                    NombrePlantilla = result.data.Nombre_Plantilla_Radicado,
                    TipoPlantilla = result.data.Tipo_Plantilla
                },
                meta = new AppMeta
                {
                    Status = "OK",
                    RequestId = requestId,
                    Total = 1
                },
                errors = Array.Empty<object>()
            };
        }
        catch
        {
            return Error(
                UnexpectedCode,
                "No fue posible consultar la plantilla de radicacion por defecto.",
                "Technical",
                requestId);
        }
    }

    private static AppResponses<PlantillaRadicacionDefaultDto> Error(
        string code,
        string message,
        string type,
        string requestId)
    {
        return new AppResponses<PlantillaRadicacionDefaultDto>
        {
            success = false,
            message = message,
            data = null,
            meta = new AppMeta
            {
                Status = code,
                RequestId = requestId
            },
            errors = new object[]
            {
                new AppError
                {
                    Type = type,
                    Field = code,
                    Code = code,
                    Message = message,
                    UserMessage = message
                }
            }
        };
    }
}
