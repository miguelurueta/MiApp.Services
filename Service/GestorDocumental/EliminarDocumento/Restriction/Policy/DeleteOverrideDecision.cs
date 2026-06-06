namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction.Policy
{
    public sealed class DeleteOverrideDecision
    {
        public bool Allowed { get; init; }
        public string RuleCode { get; init; } = string.Empty;
        public string SourceModule { get; init; } = string.Empty;
        public string? PermissionCode { get; init; }
        public string Reason { get; init; } = string.Empty;

        public static DeleteOverrideDecision Allow(
            string ruleCode,
            string sourceModule,
            string permissionCode,
            string reason)
        {
            return new DeleteOverrideDecision
            {
                Allowed = true,
                RuleCode = ruleCode,
                SourceModule = sourceModule,
                PermissionCode = permissionCode,
                Reason = reason
            };
        }

        public static DeleteOverrideDecision Deny(
            string ruleCode,
            string sourceModule,
            string reason)
        {
            return new DeleteOverrideDecision
            {
                Allowed = false,
                RuleCode = ruleCode,
                SourceModule = sourceModule,
                PermissionCode = null,
                Reason = reason
            };
        }
    }
}
