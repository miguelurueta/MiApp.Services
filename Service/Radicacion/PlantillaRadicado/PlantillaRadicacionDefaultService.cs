using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Radicacion.PlantillaRadicado.Errors;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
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

    /// <summary>Obtiene la identidad y tabla de la única plantilla entrante activa y marcada, o propaga un rechazo seguro de configuración.</summary>
    /// <param name="defaultDbAlias">Alias DA obtenido de los claims, nunca de una selección del cliente.</param>
    /// <param name="requestId">Correlación de la solicitud que se conserva en la respuesta.</param>
    /// <returns>Datos livianos de la plantilla válida o fallo funcional con diagnóstico técnico separado.</returns>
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
            var diagnosticoPlantilla = new DatabaseOperationDiagnostics();
            var result = await ErroresSeleccionPlantilla.ConsultarPlantillaConDiagnosticoAsync(
                _systemPlantillaRadicadoR, defaultDbAlias, DireccionPlantillaRadicacion.Entrante, diagnosticoPlantilla);

            if (!result.success || result.data is null)
            {
            if (result.meta?.Metadata?.GetValueOrDefault("SelectorThrew") is true)
                return ErroresSeleccionPlantilla.PropagarFalloSeleccionPlantilla<PlantillaRadicacionDefaultDto>(
                    result, requestId, UnexpectedCode,
                    "No fue posible consultar la plantilla de radicacion por defecto.", estadoMeta: UnexpectedCode, tipoError: "Technical");
                return ErroresSeleccionPlantilla.PropagarFalloSeleccionPlantilla<PlantillaRadicacionDefaultDto>(
                    result, requestId, NotFoundCode,
                "No se pudo encontrar la plantilla de radicacion por defecto.", estadoMeta: NotFoundCode, tipoError: "NotFound");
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
