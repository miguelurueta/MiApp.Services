using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Documentos.FirmaElectronica;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.Documentos.FirmaElectronica;

namespace MiApp.Services.Service.GestorDocumental.Documentos.FirmaElectronica
{
    public interface IFirmaElectronicaDocumentoService
    {
        Task<AppResponses<FirmaElectronicaDocumentoResponseDto>> GetFirmaElectronicaDocumentoAsync(
            long idArchivo,
            string nombreGabinete,
            string defaultDbAlias);
    }

    public sealed class FirmaElectronicaDocumentoService : IFirmaElectronicaDocumentoService
    {
        private static readonly Regex SqlIdentifierRegex = new("^[A-Za-z0-9_]+$", RegexOptions.Compiled);
        private readonly IFirmaElectronicaDocumentoRepository _repository;
        private readonly ILogger<FirmaElectronicaDocumentoService> _logger;

        public FirmaElectronicaDocumentoService(
            IFirmaElectronicaDocumentoRepository repository,
            ILogger<FirmaElectronicaDocumentoService> logger)
        {
            _repository = repository;
            _logger = logger;
        }

        public async Task<AppResponses<FirmaElectronicaDocumentoResponseDto>> GetFirmaElectronicaDocumentoAsync(
            long idArchivo,
            string nombreGabinete,
            string defaultDbAlias)
        {
            try
            {
                if (idArchivo <= 0)
                {
                    return Validation("idArchivo", "idArchivo invalido");
                }

                if (string.IsNullOrWhiteSpace(nombreGabinete))
                {
                    return Validation("nombreGabinete", "nombreGabinete requerido");
                }

                var gabinete = nombreGabinete.Trim();
                if (!SqlIdentifierRegex.IsMatch(gabinete))
                {
                    return Validation("nombreGabinete", "nombreGabinete invalido");
                }

                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return Validation("defaulalias", "Claim invalido: defaulalias");
                }

                _logger.LogInformation(
                    "FirmaElectronicaDocumento inicio. alias={Alias}, idArchivo={IdArchivo}, nombreGabinete={NombreGabinete}",
                    defaultDbAlias,
                    idArchivo,
                    gabinete);

                var row = await _repository.GetLatestFirmaRegistroAsync(idArchivo, gabinete, defaultDbAlias);
                var isSigned = row != null && row.IdCertificado > 0;

                var payload = new FirmaElectronicaDocumentoResponseDto
                {
                    IdArchivo = idArchivo,
                    NombreGabinete = gabinete,
                    FirmadoElectronico = isSigned,
                    IdCertificado = isSigned ? row!.IdCertificado : 0
                };

                _logger.LogInformation(
                    "FirmaElectronicaDocumento resultado. alias={Alias}, idArchivo={IdArchivo}, firmadoElectronico={FirmadoElectronico}, idCertificado={IdCertificado}",
                    defaultDbAlias,
                    idArchivo,
                    payload.FirmadoElectronico,
                    payload.IdCertificado);

                return new AppResponses<FirmaElectronicaDocumentoResponseDto>
                {
                    success = true,
                    message = "OK",
                    data = payload,
                    meta = new AppMeta { Status = "success" },
                    errors = []
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "FirmaElectronicaDocumento error. alias={Alias}, idArchivo={IdArchivo}, nombreGabinete={NombreGabinete}",
                    defaultDbAlias,
                    idArchivo,
                    nombreGabinete);

                return Error("Error validando firma electronica documento", ex.Message);
            }
        }

        private static AppResponses<FirmaElectronicaDocumentoResponseDto> Validation(string field, string message)
        {
            return new AppResponses<FirmaElectronicaDocumentoResponseDto>
            {
                success = false,
                message = message,
                data = new FirmaElectronicaDocumentoResponseDto(),
                meta = new AppMeta { Status = "validation" },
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

        private static AppResponses<FirmaElectronicaDocumentoResponseDto> Error(string message, string detail)
        {
            return new AppResponses<FirmaElectronicaDocumentoResponseDto>
            {
                success = false,
                message = message,
                data = new FirmaElectronicaDocumentoResponseDto(),
                meta = new AppMeta { Status = "error" },
                errors =
                [
                    new AppError
                    {
                        Type = "Exception",
                        Field = "FirmaElectronicaDocumento",
                        Message = detail
                    }
                ]
            };
        }
    }
}
