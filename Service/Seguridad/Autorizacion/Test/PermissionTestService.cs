using MiApp.DTOs.DTOs.Autenticacion;
using MiApp.DTOs.DTOs.Autenticacion.TestClaim;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Services.Service.GestorDocumental.Inicio;
using MiApp.Services.Service.Seguridad.Autorizacion.Claims;
using MiApp.Services.Service.Seguridad.Autorizacion.Metadata;
using MiApp.Services.Service.Seguridad.Autorizacion.Permisos;
using MiApp.Services.Service.Usuario;
using System.Security.Claims;

namespace MiApp.Services.Service.Seguridad.Autorizacion.Test
{
    public interface IPermissionTestService
    {
        Task<AppResponses<TestUserClaimResponseDTO>> ExecuteAsync(TestPermisosRequestDTO dto);
    }

    public class PermissionTestService : IPermissionTestService
    {
        private readonly IInicioModuloGestorL _inicioModuloGestorL;
        private readonly IRemitDestInternoR _remitDestInternoR;

        public PermissionTestService(
            IInicioModuloGestorL inicioModuloGestorL,
            IRemitDestInternoR remitDestInternoR)
        {
            _inicioModuloGestorL = inicioModuloGestorL;
            _remitDestInternoR = remitDestInternoR;
        }

        public async Task<AppResponses<TestUserClaimResponseDTO>> ExecuteAsync(TestPermisosRequestDTO dto)
        {
            // 1️⃣ Resolver usuario
            var user = await _remitDestInternoR
                .SolicitaEstructuraIdUsuarioGestion(dto.IdRemitDestInterno, dto.DefaultDbAlias);

            if (!user.success || user.data == null)
            {
                return Fail("UserResolution", "IdRemitDestInterno", user.message);
            }

            // 2️⃣ Generar claims reales
            var claimsResult = await _inicioModuloGestorL.IniciaModuloGestorToken(
                user.data,
                dto.DefaultDbAlias,
                dto.IdModulo
            );

            if (!claimsResult.Success)
            {
                return Fail("ClaimRetrieval", "InicioModuloGestorToken", claimsResult.Message);
            }

            var metadata = PermissionMetadataRegistry.All();

            var emitted = claimsResult.Data
                .Where(c => c.Type == DocuArchiClaimTypes.permisos)
                .Select(c => c.Value)
                .ToList();

            var qa = ValidateQA(emitted, metadata);

            var fatal = qa.Where(q => q.ErrorType == "METADATA_MISSING").ToList();
            var warnings = qa.Where(q => q.ErrorType == "PERMISSION_REMOVED").ToList();

            if (fatal.Any())
            {
                return new AppResponses<TestUserClaimResponseDTO>
                {
                    success = false,
                    message = "❌ QA FAIL: claims sin metadata",
                    data = new TestUserClaimResponseDTO
                    {
                        QaErrors = fatal,
                        QaWarnings = warnings
                    },
                    errors = new[]
                    {
                        new AppError
                        {
                            Type = "QA",
                            Field = "PermissionMetadata",
                            Message = "Existen claims emitidos sin metadata."
                        }
                    }
                };
            }

            // ✅ OK
            return new AppResponses<TestUserClaimResponseDTO>
            {
                success = true,
                message = "✅ Permisos verificados correctamente.",
                data = new TestUserClaimResponseDTO
                {
                    ClaimsEmitidos = claimsResult.Data.Select(c => new ClaimDTO
                    {
                        Type = c.Type,
                        Value = c.Value
                    }).ToList(),

                    CatalogoAplicado = BuildCatalog(emitted, metadata),
                    QaWarnings = warnings,
                    QaErrors = new List<PermissionQaResult>()
                }
            };
        }

        // =========================
        // Helpers privados
        // =========================

        private static AppResponses<TestUserClaimResponseDTO> Fail(
            string type, string field, string message)
            => new()
            {
                success = false,
                message = message,
                data = null,
                errors = new[]
                {
                    new AppError { Type = type, Field = field, Message = message }
                }
            };

        private static List<PermissionDebugDTO> BuildCatalog(
            List<string> emitted,
            IReadOnlyCollection<PermissionMetadata> metadata)
        {
            return emitted.Select(c =>
            {
                var n = PermissionClaimNormalizer.Normalize(c);
                var m = metadata.FirstOrDefault(x =>
                    PermissionClaimNormalizer.Normalize(x.Claim) == n);

                return new PermissionDebugDTO
                {
                    Claim = c,
                    Modulo = m?.Modulo ?? "UNKNOWN",
                    Table = m?.Table ?? "UNKNOWN",
                    Field = m?.Field ?? "UNKNOWN",
                    Description = m?.Description ?? "UNKNOWN"
                };
            })
            .OrderBy(x => x.Modulo)
            .ThenBy(x => x.Claim)
            .ToList();
        }

        private static List<PermissionQaResult> ValidateQA(
            List<string> emitted,
            IReadOnlyCollection<PermissionMetadata> metadata)
        {
            var results = new List<PermissionQaResult>();

            void Check(string modulo)
            {
                var (missing, extra) =
                    PermissionCatalogValidator.ValidateByModule(
                        emitted, metadata, modulo);

                if (missing.Any())
                    results.Add(new PermissionQaResult
                    {
                        Modulo = modulo,
                        ErrorType = "METADATA_MISSING",
                        Claims = missing
                    });

                if (extra.Any())
                    results.Add(new PermissionQaResult
                    {
                        Modulo = modulo,
                        ErrorType = "PERMISSION_REMOVED",
                        Claims = extra
                    });
            }

            Check("GD");
            Check("WF");
            Check("WFD");
            Check("RA");

            return results;
        }
    }
}

