using MiApp.Models.Models.Workflow.Terminar;

namespace MiApp.Services.Service.Workflow.Terminar;

public interface ITransitionRuleValidator
{
    Task<ConnectorRuleValidationResult> ValidateAsync(ResolvedTransitionConnector connector, IReadOnlySet<string>? satisfiedRequirements, CancellationToken cancellationToken);
}

public sealed class TransitionRuleValidator : ITransitionRuleValidator
{
    public Task<ConnectorRuleValidationResult> ValidateAsync(ResolvedTransitionConnector connector, IReadOnlySet<string>? satisfiedRequirements, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var satisfied = satisfiedRequirements ?? new HashSet<string>(StringComparer.Ordinal);
        var violations = new List<ConnectorRuleViolation>();
        var complete = new List<string>();
        var pending = new List<string>();
        Evaluate("response", connector.Rules.RequiresResponse, satisfied, complete, pending, violations);
        Evaluate("authorization", connector.Rules.RequiresAuthorization, satisfied, complete, pending, violations);
        Evaluate("digitalSignatureAuthorization", connector.Rules.RequiresDigitalSignatureAuthorization, satisfied, pending, violations);
        Evaluate("copyStructure", connector.Rules.CopiesStructure, satisfied, complete, pending, violations);
        Evaluate("assignCaseFile", connector.Rules.AssignsCaseFile, satisfied, complete, pending, violations);
        Evaluate("digitalSignature", connector.Rules.RequiresDigitalSignature, satisfied, complete, pending, violations);
        Evaluate("balancing", connector.Rules.ValidatesBalancing, satisfied, complete, pending, violations);
        Evaluate("completeStructureCopy", connector.Rules.CopiesCompleteStructure, satisfied, complete, pending, violations);
        return Task.FromResult(new ConnectorRuleValidationResult(connector, violations.Count == 0, violations, complete, pending));
    }

    private static void Evaluate(string rule, bool? configured, IReadOnlySet<string> satisfied, List<string> complete, List<string> pending, List<ConnectorRuleViolation> violations)
    {
        if (configured is null)
        {
            violations.Add(new ConnectorRuleViolation("WORKFLOW_TRANSITION_CONFIGURATION_INCOMPLETE", "La configuración de la transición está incompleta.", rule, "Error"));
            return;
        }
        if (!configured.Value || satisfied.Contains(rule)) { complete.Add(rule); return; }
        pending.Add(rule);
        violations.Add(new ConnectorRuleViolation("WORKFLOW_RULE_VALIDATION_FAILED", "La transición requiere requisitos adicionales.", rule, "Error"));
    }

    private static void Evaluate(string rule, bool? configured, IReadOnlySet<string> satisfied, List<string> pending, List<ConnectorRuleViolation> violations)
        => Evaluate(rule, configured, satisfied, [], pending, violations);
}
