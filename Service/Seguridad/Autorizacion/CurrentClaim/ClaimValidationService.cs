using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim
{
    public class ClaimValidationResult<T>
    {
        public bool Success { get; set; }
        public string? ClaimValue { get; set; }
        public AppResponses<T>? Response { get; set; }
    }


    public interface IClaimValidationService
    {
        ClaimValidationResult<T> ValidateClaim<T>(string claimName);
    }

    public class ClaimValidationService : IClaimValidationService
    {
        private readonly ICurrentUserService _currentUserService;

        public ClaimValidationService(ICurrentUserService currentUserService)
        {
            _currentUserService = currentUserService;
        }

        public ClaimValidationResult<T> ValidateClaim<T>(string claimName)
        {
            var value = _currentUserService.GetClaimValue(claimName) ?? string.Empty;

            if (string.IsNullOrEmpty(value))
            {
                return new ClaimValidationResult<T>
                {
                    Success = false,
                    ClaimValue = null,
                    Response = new AppResponses<T>
                    {
                        success = false,
                        message = $"No se encontró el claim '{claimName}'.",
                        data = default!,
                        errors = new[]
                        {
                        new AppError
                        {
                            Type = "Claim",
                            Field = claimName,
                            Message = $"El claim '{claimName}' es requerido para continuar."
                        }
                    }
                    }
                };
            }

            return new ClaimValidationResult<T>
            {
                Success = true,
                ClaimValue = value,
                Response = null
            };
        }
    }


}
