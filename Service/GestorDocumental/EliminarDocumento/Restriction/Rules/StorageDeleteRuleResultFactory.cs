using MiApp.Models.Models.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction.Rules
{
    internal static class StorageDeleteRuleResultFactory
    {
        internal static StorageDeleteRestrictionResult Allow()
        {
            return StorageDeleteRestrictionResult.Allow();
        }

        internal static StorageDeleteRestrictionResult Block(
            string code,
            string message,
            int order,
            string field,
            string ruleName)
        {
            return StorageDeleteRestrictionResult.Block(
            [
                new StorageDeleteRestrictionError
                {
                    Code = code,
                    Message = message,
                    Field = field,
                    Type = "Business",
                    Order = order,
                    RuleName = ruleName
                }
            ]);
        }
    }
}
